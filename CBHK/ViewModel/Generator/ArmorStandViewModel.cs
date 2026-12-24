using CBHK.CustomControl.Container;
using CBHK.CustomControl.Input;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Domain;
using CBHK.Interface.Data;
using CBHK.Model.Constant;
using CBHK.Model.Data;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Geo;
using CBHK.Model.Preview;
using CBHK.Utility;
using CBHK.Utility.Common;
using CBHK.Utility.Data;
using CBHK.Utility.Data.Mcdoc;
using CBHK.Utility.Visual;
using CBHK.Utility.Visual.MessageTip;
using CBHK.View;
using CBHK.View.Component.Item;
using CBHK.View.Generator;
using CBHK.ViewModel.Component.Item;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DryIoc;
using Newtonsoft.Json.Linq;
using Prism.Events;
using Prism.Ioc;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace CBHK.ViewModel.Generator
{
    public partial class ArmorStandViewModel : ObservableObject
    {
        #region Field
        /// <summary>撤销与重做。一步的边界全在它里面，界面只做投影与回填。</summary>
        private readonly ArmorStandEditHistory editHistory = new();
        private MessagePopup messagePopup;
        /// <summary>
        /// 本生成器的图标路径
        /// </summary>
        string iconPath = "pack://application:,,,/CBHK;component/Resource/Common/Image/SpawnerIcon/IconArmorStand.png";
        private bool isSelectedAll = false;
        /// <summary>
        /// 主页引用
        /// </summary>
        private Window home = null;
        /// <summary>
        /// 当前绑定的视图
        /// </summary>
        private VectorWindow currentWindow = null;

        private TextStyleEditor textStyleEditor = null;

        /// <summary>
        /// 布尔型NBT链表
        /// </summary>
        List<string> BoolTypeNBT = [];
        /// <summary>
        /// 盔甲架的全部 NBT 声明，构造时读一次，切版本只做过滤
        /// </summary>
        ImmutableArray<NbtFieldDescriptor> armorStandNbtFields = ImmutableArray<NbtFieldDescriptor>.Empty;

        /// <summary>
        /// 声明读不出来时的原因，原样显示在 NBT 页顶部
        /// </summary>
        private string nbtDeclarationError = "";

        private readonly IContainerProvider container;
        /// <summary>
        /// 标签文本框
        /// </summary>
        TagRichTextBox tagRichTextBox = null;

        //版本切换锁,防止属性之间无休止更新
        private bool permission_switch_lock = false;

        #endregion

        #region Property
        /// <summary>
        /// 生成器标题
        /// </summary>
        [ObservableProperty]
        public string title = "盔甲架生成器";

        /// <summary>
        /// 显示结果
        /// </summary>
        [ObservableProperty]
        private bool showGeneratorResult = false;

        /// <summary>
        /// 名称
        /// </summary>
        [ObservableProperty]
        private string customName = "";

        /// <summary>
        /// 标签列表
        /// </summary>
        [ObservableProperty]
        private string tagList = "";

        /// <summary>
        /// 整体水平旋转
        /// </summary>
        [ObservableProperty]
        private float rotationX = 0f;

        /// <summary>
        /// 当前版本号。版本下拉的搜索过滤可能把选中项顶成 null（过滤恢复后控件会放回去），
        /// 这期间按列表首项（默认最新版本）兜底，别让 F5 或换版本回调静默失效。
        /// </summary>
        private string SelectedVersionText => SelectedVersion?.Text ?? VersionSource[0].Text;

        #region 是否拥有副手权限
        private Visibility haveOffHandPermission = Visibility.Visible;
        public Visibility HaveOffHandPermission
        {
            get => haveOffHandPermission;
            set
            {
                SetProperty(ref haveOffHandPermission, value);
                if (!permission_switch_lock)
                {
                    permission_switch_lock = !permission_switch_lock;
                    UseMainHandPermission = SelectedVersionText == "1.9.0" ? Visibility.Collapsed : Visibility.Visible;
                    permission_switch_lock = false;
                }
            }
        }
        #endregion

        #region 是否与主手共用权限
        private Visibility useMainHandPermission = Visibility.Collapsed;
        public Visibility UseMainHandPermission
        {
            get => useMainHandPermission;
            set
            {
                SetProperty(ref useMainHandPermission, value);
                if (!permission_switch_lock)
                {
                    permission_switch_lock = !permission_switch_lock;
                    HaveOffHandPermission = SelectedVersionText == "1.8.0" ? Visibility.Collapsed : Visibility.Visible;
                    permission_switch_lock = false;
                }
            }
        }
        #endregion

        #region 名称可见性
        [ObservableProperty]
        private bool customNameVisible = false;
        #endregion

        #region 权限位掩码
        // 三个和都由十八个开关算出来，不再累加：累加式 setter 一旦被重复调用（回填、绑定重放）
        // 就会多记一次或少减一次，而算出来的值永远与复选框一致。位值与 DisabledSlotsMask 逐位对应。
        /// <summary>禁止"放入或更换"，低组。</summary>
        private int CannotPlaceOrReplaceSum =>
            (CannotPlaceOrReplaceMainHand ? (int)DisabledSlotsMask.AddOrChangeMainHand : 0)
            | (CannotPlaceOrReplaceBoots ? (int)DisabledSlotsMask.AddOrChangeFeet : 0)
            | (CannotPlaceOrReplaceLegs ? (int)DisabledSlotsMask.AddOrChangeLegs : 0)
            | (CannotPlaceOrReplaceBody ? (int)DisabledSlotsMask.AddOrChangeChest : 0)
            | (CannotPlaceOrReplaceHead ? (int)DisabledSlotsMask.AddOrChangeHead : 0)
            | (CannotPlaceOrReplaceOffHand ? (int)DisabledSlotsMask.AddOrChangeOffHand : 0);

        /// <summary>禁止"取出或更换"，中组。</summary>
        private int CannotTakeOrReplceSum =>
            (CannotTakeOrReplaceMainHand ? (int)DisabledSlotsMask.RemoveOrChangeMainHand : 0)
            | (CannotTakeOrReplaceBoots ? (int)DisabledSlotsMask.RemoveOrChangeFeet : 0)
            | (CannotTakeOrReplaceLegs ? (int)DisabledSlotsMask.RemoveOrChangeLegs : 0)
            | (CannotTakeOrReplaceBody ? (int)DisabledSlotsMask.RemoveOrChangeChest : 0)
            | (CannotTakeOrReplaceHead ? (int)DisabledSlotsMask.RemoveOrChangeHead : 0)
            | (CannotTakeOrReplaceOffHand ? (int)DisabledSlotsMask.RemoveOrChangeOffHand : 0);

        /// <summary>禁止"放入"，高组。</summary>
        private int CannotPlaceSum =>
            (CannotPlaceMainHand ? (int)DisabledSlotsMask.AddMainHand : 0)
            | (CannotPlaceBoots ? (int)DisabledSlotsMask.AddFeet : 0)
            | (CannotPlaceLegs ? (int)DisabledSlotsMask.AddLegs : 0)
            | (CannotPlaceBody ? (int)DisabledSlotsMask.AddChest : 0)
            | (CannotPlaceHead ? (int)DisabledSlotsMask.AddHead : 0)
            | (CannotPlaceOffHand ? (int)DisabledSlotsMask.AddOffHand : 0);
        #endregion

        #region 重置按钮属性

        #region 是否可以重置所有姿态
        private bool canResetAllPose;
        public bool CanResetAllPose
        {
            get => canResetAllPose;
            set
            {
                SetProperty(ref canResetAllPose, value);
                ResetAllPoseButtonForeground = CanResetAllPose ? Brushes.Black : Brushes.White;
            }
        }
        #endregion

        /// <summary>
        /// 重置所有姿态的按钮前景
        /// </summary>
        [ObservableProperty]
        private Brush resetAllPoseButtonForeground;

        #region 是否可以重置头部姿态
        private bool canResetHeadPose;
        public bool CanResetHeadPose
        {
            get => canResetHeadPose;
            set
            {
                SetProperty(ref canResetHeadPose, value);
                ResetHeadPoseButtonForeground = CanResetHeadPose ? Brushes.Black : Brushes.White;
            }
        }
        #endregion

        /// <summary>
        /// 重置头部姿态的按钮前景
        /// </summary>
        [ObservableProperty]
        private Brush resetHeadPoseButtonForeground;

        #region 是否可以重置身体姿态
        private bool canResetBodyPose;
        public bool CanResetBodyPose
        {
            get => canResetBodyPose;
            set
            {
                SetProperty(ref canResetBodyPose, value);
                ResetBodyPoseButtonForeground = CanResetBodyPose ? Brushes.Black : Brushes.White;
            }
        }
        #endregion

        #region 重置身体姿态的按钮前景
        [ObservableProperty]
        private Brush resetBodyPoseButtonForeground;
        #endregion

        #region 是否可以重置左臂姿态
        private bool canResetLeftArmPose;
        public bool CanResetLeftArmPose
        {
            get => canResetLeftArmPose;
            set
            {
                SetProperty(ref canResetLeftArmPose, value);
                ResetLeftArmPoseButtonForeground = CanResetLeftArmPose ? Brushes.Black : Brushes.White;
            }
        }
        #endregion

        /// <summary>
        /// 重置左臂姿态的按钮前景
        /// </summary>
        [ObservableProperty]
        private Brush resetLeftArmPoseButtonForeground;

        #region 是否可以重置右臂姿态
        private bool canResetRightArmPose;
        public bool CanResetRightArmPose
        {
            get => canResetRightArmPose;
            set
            {
                SetProperty(ref canResetRightArmPose, value);
                ResetRightArmPoseButtonForeground = CanResetRightArmPose ? Brushes.Black : Brushes.White;
            }
        }
        #endregion

        /// <summary>
        /// 重置右臂姿态的按钮前景
        /// </summary>
        [ObservableProperty]
        private Brush resetRightArmPoseButtonForeground;

        #region 是否可以重置左腿姿态
        private bool canResetLeftLegPose;
        public bool CanResetLeftLegPose
        {
            get => canResetLeftLegPose;
            set
            {
                SetProperty(ref canResetLeftLegPose, value);
                ResetLeftLegPoseButtonForeground = CanResetLeftLegPose ? Brushes.Black : Brushes.White;
            }
        }
        #endregion

        /// <summary>
        /// 重置左臂姿态的按钮前景
        /// </summary>
        [ObservableProperty]
        private Brush resetLeftLegPoseButtonForeground;

        #region 是否可以重置右腿姿态
        private bool canResetRightLegPose;
        public bool CanResetRightLegPose
        {
            get => canResetRightLegPose;
            set
            {
                SetProperty(ref canResetRightLegPose, value);
                ResetRightLegPoseButtonForeground = CanResetRightLegPose ? Brushes.Black : Brushes.White;
            }
        }
        #endregion
        
        /// <summary>
        /// 重置右臂姿态的按钮前景
        /// </summary>
        [ObservableProperty]
        private Brush resetRightLegPoseButtonForeground;
        #endregion

        /// <summary>姿态编辑：十八根轴属性与 PreviewPose 的唯一归属。界面滑块、视口拖拽、撤销回填都从这里过。</summary>
        public ArmorStandPoseEditor PoseEditor { get; } = new();

        #region 装备

        /// <summary>
        /// 六个槽位的唯一真相。界面行、纹饰页、命令写出都从这一份派生——
        /// 以前是"六个字符串字段 + 一个拼接属性"，两处各说各话，整条 give 命令还会被当成物品塞进去。
        /// </summary>
        private EquipmentState equipment = EquipmentState.Empty;

        /// <summary>
        /// 六个槽位各自的纹饰。与装备分两份存：换同槽位的装备保留已选纹饰，
        /// 撤销与重做也只回填纹饰，不必把装备一起拖进来。
        /// </summary>
        private TrimState trimState = TrimState.Empty;

        /// <summary>装备页的行。顺序固定：头、胸、腿、脚、主手、副手。</summary>
        public ObservableCollection<EquipmentSlotRow> EquipmentSlots { get; } = [];

        /// <summary>纹饰页正在编辑的槽位。</summary>
        [ObservableProperty]
        private EquipmentSlotRow selectedEquipmentSlot;

        /// <summary>装备页顶部的一句状态：放了什么、或者物品生成器给的文本为什么用不了。</summary>
        [ObservableProperty]
        private string equipmentNote = "";

        /// <summary>纹饰花纹候选（trim_pattern 注册表）。</summary>
        public ObservableCollection<VectorTextComboBoxItem> TrimPatterns { get; } = [];

        /// <summary>纹饰材质候选（trim_material 注册表）。</summary>
        public ObservableCollection<VectorTextComboBoxItem> TrimMaterials { get; } = [];

        [ObservableProperty]
        private VectorTextComboBoxItem selectedTrimPattern;

        [ObservableProperty]
        private VectorTextComboBoxItem selectedTrimMaterial;

        /// <summary>纹饰页的一句状态：当前纹饰、为什么不能编辑。</summary>
        [ObservableProperty]
        private string trimNote = "";

        /// <summary>纹饰编辑器可见性：版本支持纹饰，且选中的是吃纹饰的盔甲槽位。</summary>
        [ObservableProperty]
        private Visibility trimEditorVisibility = Visibility.Collapsed;

        /// <summary>版本太早、根本没有纹饰时的说明。</summary>
        [ObservableProperty]
        private Visibility trimUnavailableVisibility = Visibility.Collapsed;

        /// <summary>合成后的纹饰预览图（物品图标 + 着色遮罩）。</summary>
        [ObservableProperty]
        private ImageSource trimPreview;

        #endregion


        #region 禁止移除或改变头部、身体、手部、腿部、脚部装备
        private bool cannotTakeOrReplaceHead;
        public bool CannotTakeOrReplaceHead
        {
            get => cannotTakeOrReplaceHead;
            set
            {
                SetProperty(ref cannotTakeOrReplaceHead, value);
            }
        }

        private bool cannotTakeOrReplaceBody;
        public bool CannotTakeOrReplaceBody
        {
            get => cannotTakeOrReplaceBody;
            set
            {
                SetProperty(ref cannotTakeOrReplaceBody, value);
            }
        }

        private bool cannotTakeOrReplaceMainhand;
        public bool CannotTakeOrReplaceMainHand
        {
            get => cannotTakeOrReplaceMainhand;
            set
            {
                SetProperty(ref cannotTakeOrReplaceMainhand, value);
            }
        }

        private bool cannotTakeOrReplaceOffHand;
        public bool CannotTakeOrReplaceOffHand
        {
            get => cannotTakeOrReplaceOffHand;
            set
            {
                SetProperty(ref cannotTakeOrReplaceOffHand, value);
            }
        }

        private bool cannotTakeOrReplaceLegs;
        public bool CannotTakeOrReplaceLegs
        {
            get => cannotTakeOrReplaceLegs;
            set
            {
                SetProperty(ref cannotTakeOrReplaceLegs, value);
            }
        }

        private bool cannotTakeOrReplaceBoots;
        public bool CannotTakeOrReplaceBoots
        {
            get => cannotTakeOrReplaceBoots;
            set
            {
                SetProperty(ref cannotTakeOrReplaceBoots, value);
            }
        }
        #endregion

        #region 禁止添加或改变头部、身体、手部、腿部、脚部装备
        private bool cannotPlaceOrReplacehead;
        public bool CannotPlaceOrReplaceHead
        {
            get => cannotPlaceOrReplacehead;
            set
            {
                SetProperty(ref cannotPlaceOrReplacehead, value);
            }
        }

        private bool cannotPlaceOrReplacebody;
        public bool CannotPlaceOrReplaceBody
        {
            get => cannotPlaceOrReplacebody;
            set
            {
                SetProperty(ref cannotPlaceOrReplacebody, value);
            }
        }

        private bool cannotPlaceOrReplaceMainHand;
        public bool CannotPlaceOrReplaceMainHand
        {
            get => cannotPlaceOrReplaceMainHand;
            set
            {
                SetProperty(ref cannotPlaceOrReplaceMainHand, value);
            }
        }

        private bool cannotPlaceOrReplaceOffHand;
        public bool CannotPlaceOrReplaceOffHand
        {
            get => cannotPlaceOrReplaceOffHand;
            set
            {
                SetProperty(ref cannotPlaceOrReplaceOffHand, value);
            }
        }

        private bool cannotPlaceOrReplaceLegs;
        public bool CannotPlaceOrReplaceLegs
        {
            get => cannotPlaceOrReplaceLegs;
            set
            {
                SetProperty(ref cannotPlaceOrReplaceLegs, value);
            }
        }

        private bool cannotPlaceOrReplaceBoots;
        public bool CannotPlaceOrReplaceBoots
        {
            get => cannotPlaceOrReplaceBoots;
            set
            {
                SetProperty(ref cannotPlaceOrReplaceBoots, value);
            }
        }
        #endregion

        #region 禁止添加头部、身体、手部、腿部、脚部装备
        private bool cannotPlaceHead;
        public bool CannotPlaceHead
        {
            get => cannotPlaceHead;
            set
            {
                SetProperty(ref cannotPlaceHead, value);
            }
        }

        private bool cannotPlaceBody;
        public bool CannotPlaceBody
        {
            get => cannotPlaceBody;
            set
            {
                SetProperty(ref cannotPlaceBody, value);
            }
        }

        private bool cannotPlaceMainHand;
        public bool CannotPlaceMainHand
        {
            get => cannotPlaceMainHand;
            set
            {
                SetProperty(ref cannotPlaceMainHand, value);
            }
        }

        private bool cannotPlaceOffHand;
        public bool CannotPlaceOffHand
        {
            get => cannotPlaceOffHand;
            set
            {
                SetProperty(ref cannotPlaceOffHand, value);
            }
        }

        private bool cannotPlaceLegs;
        public bool CannotPlaceLegs
        {
            get => cannotPlaceLegs;
            set
            {
                SetProperty(ref cannotPlaceLegs, value);
            }
        }

        private bool cannotPlaceBoots;
        public bool CannotPlaceBoots
        {
            get => cannotPlaceBoots;
            set
            {
                SetProperty(ref cannotPlaceBoots, value);
            }
        }
        #endregion

        #region 版本数据源
        [ObservableProperty]
        public ObservableCollection<VectorTextComboBoxItem> versionSource =
            CreateVersionSource(GameVersionList.Fallback);
        #endregion

        #region 已选择的版本
        [ObservableProperty]
        private VectorTextComboBoxItem selectedVersion;

        #endregion

        #endregion

        #region Method
        private static readonly System.Diagnostics.Stopwatch StartupClock = new();

        /// <summary>从点击生成器入口开始计时，配合 [启动] 日志定位完整初始化耗时。</summary>
        internal static void BeginStartupTiming()
        {
            StartupClock.Restart();
            PreviewLog.Write("[启动] 入口");
        }

        internal static void MarkStartup(string stage)
        {
            if (StartupClock.IsRunning)
            {
                PreviewLog.Write("[启动] " + stage + " 累计=" + StartupClock.ElapsedMilliseconds + "ms");
            }
        }

        public Resource Resource { get; }

        public ImageSource LanternLightIcon { get; }
        public ImageSource CandleLightIcon { get; }
        public ImageSource TorchLightIcon { get; }
        public ImageSource FireplaceLightIcon { get; }

        public ArmorStandViewModel(IContainerProvider container,MainView mainView, Resource resource)
        {
            System.Diagnostics.Stopwatch ctorWatch = System.Diagnostics.Stopwatch.StartNew();
            Resource = resource;
            LanternLightIcon = LoadImageSetIcon(Resource.ImageSetDirectoryPath + "lantern.png");
            CandleLightIcon = LoadImageSetIcon(Resource.ImageSetDirectoryPath + "red_candle.png");
            TorchLightIcon = LoadImageSetIcon(Resource.ImageSetDirectoryPath + "torch.png");
            FireplaceLightIcon = LoadImageSetIcon(Resource.ImageSetDirectoryPath + "campfire.png");
            MarkStartup("视图模型构造 图标 " + ctorWatch.ElapsedMilliseconds + "ms");
            this.container = container;
            home = mainView;

            ResetAllPoseButtonForeground = ResetHeadPoseButtonForeground = ResetLeftArmPoseButtonForeground = ResetRightArmPoseButtonForeground = ResetBodyPoseButtonForeground = ResetLeftLegPoseButtonForeground = ResetRightLegPoseButtonForeground = Brushes.White;

            // 版本清单与进度、维度这些 mcdoc 页面同源；NBT 字段再按选中的版本过滤。
            // 撤销栈的变动统一从这一个出口刷新按钮可用性，界面上不另存一份。
            editHistory.Changed += (_, _) => RefreshHistoryState();
            PoseEditor.PropertyChanged += OnPoseEditorPropertyChanged;

            LoadVersionSource();
            MarkStartup("视图模型构造 版本源 " + ctorWatch.ElapsedMilliseconds + "ms");
            LoadNbtDeclaration();
            MarkStartup("视图模型构造 NBT声明 " + ctorWatch.ElapsedMilliseconds + "ms");
            RebuildEquipmentSlots();
            MarkStartup("视图模型构造 完成 " + ctorWatch.ElapsedMilliseconds + "ms");
        }

        private static ImageSource LoadImageSetIcon(string path)
        {
            if (!File.Exists(path))
            {
                return null;
            }
            try
            {
                BitmapImage image = new();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public StringBuilder Create()
        {
            return new();
        }

        public void CollectionData(StringBuilder Result)
        {
        }

        public void Build(StringBuilder Result)
        {
        }

        #region 装备与纹饰
        /// <summary>槽位 → 界面标题。顺序就是 ArmorItems / HandItems 的书写顺序，只在 EquipmentSlots 里定义一份。</summary>
        private static readonly (EquipmentSlot Slot, string Title)[] SlotTitles = BuildSlotTitles();

        private static (EquipmentSlot Slot, string Title)[] BuildSlotTitles()
        {
            ImmutableArray<EquipmentSlot> order = CBHK.Model.Generator.ArmorStand.EquipmentSlots.CanonicalOrder;
            (EquipmentSlot Slot, string Title)[] titles = new (EquipmentSlot, string)[order.Length];
            for (int i = 0; i < order.Length; i++)
            {
                titles[i] = (order[i], CBHK.Model.Generator.ArmorStand.EquipmentSlots.TitleOf(order[i]));
            }
            return titles;
        }

        /// <summary>当前版本该用哪种纹饰写法。界面与命令写出共用这一条判断。</summary>
        private TrimSyntax CurrentTrimSyntax => ArmorStandOutputProfile.TrimSyntaxFor(SelectedVersionText);

        /// <summary>切到会写纹饰的版本时，清掉该版本注册表里没有的花纹或材质；切回旧版本不做这一步，状态留着。</summary>
        private void DropUnsupportedTrims()
        {
            if (CurrentTrimSyntax == TrimSyntax.None || trimState.IsEmpty)
            {
                return;
            }

            RegistryDataService registryData = container.Resolve<RegistryDataService>();
            HashSet<string> patterns = [.. registryData.GetIds("trim_pattern", SelectedVersionText)];
            HashSet<string> materials = [.. registryData.GetIds("trim_material", SelectedVersionText)];
            foreach (TrimEntry entry in trimState.Entries)
            {
                if (!patterns.Contains(entry.Trim.Pattern) || !materials.Contains(entry.Trim.Material))
                {
                    trimState = trimState.Without(entry.Slot);
                }
            }
        }

        /// <summary>纹饰物品遮罩的目录（部署目录下，由 csproj 拷过去）。</summary>
        private static string TrimMaskDirectory =>
            System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resource", "Common", "Image", "Trims", "items");

        private static string TitleOf(EquipmentSlot slot)
        {
            foreach ((EquipmentSlot each, string title) in SlotTitles)
            {
                if (each == slot)
                {
                    return title;
                }
            }
            return slot.ToString();
        }

        /// <summary>
        /// 按状态重建六行。图标走纹饰合成：有纹饰就叠遮罩，没有或读不到图就退回本体图标，
        /// 连本体图标都没有就只留文字——界面不因为缺一张图而空掉。
        /// </summary>
        private void RebuildEquipmentSlots()
        {
            EquipmentSlot previous = SelectedEquipmentSlot?.Slot ?? EquipmentSlot.Head;
            TrimSyntax syntax = CurrentTrimSyntax;

            RebuildTrimOptions();
            EquipmentSlots.Clear();
            foreach ((EquipmentSlot slot, string title) in SlotTitles)
            {
                ItemStack item = equipment.Get(slot);
                // 当前版本表达不了纹饰时只藏起来：状态里留着，切回支持的版本还在。
                ArmorTrim trim = item is null || syntax == TrimSyntax.None ? null : trimState.Get(slot);

                EquipmentSlots.Add(new EquipmentSlotRow(slot, title, item, trim,
                    BuildSlotIcon(slot, item, trim, syntax)));
            }

            SelectedEquipmentSlot = FindRow(previous) ?? (EquipmentSlots.Count > 0 ? EquipmentSlots[0] : null);
            RefreshTrimEditor();
            RefreshArmorPreview();
        }

        private EquipmentSlotRow FindRow(EquipmentSlot slot)
        {
            foreach (EquipmentSlotRow row in EquipmentSlots)
            {
                if (row.Slot == slot)
                {
                    return row;
                }
            }
            return null;
        }

        /// <summary>槽位图标：物品本体图标 + 纹饰遮罩。装备本体图标缺失时返回 null，界面显示占位。</summary>
        private ImageSource BuildSlotIcon(EquipmentSlot slot, ItemStack item, ArmorTrim trim, TrimSyntax syntax)
        {
            if (item is null)
            {
                return null;
            }

            string iconPath = ItemIconPathOf(item);
            string maskFile = TrimIconComposer.MaskFileNameOf(slot);
            if (trim is null || syntax == TrimSyntax.None || maskFile is null)
            {
                return iconPath is null ? null : LoadImage(iconPath);
            }

            return TrimIconComposer.Render(iconPath,
                       System.IO.Path.Combine(TrimMaskDirectory, maskFile),
                       TrimIconComposer.TintOf(trim.Material))
                   ?? (iconPath is null ? null : LoadImage(iconPath));
        }

        /// <summary>物品本体图标的路径（ImageSet 下的 16×16 图）；没有这张图就返回 null。</summary>
        private string ItemIconPathOf(ItemStack item)
        {
            if (item is null || string.IsNullOrEmpty(item.ItemId))
            {
                return null;
            }

            string id = item.ItemId;
            int colon = id.IndexOf(':');
            if (colon >= 0)
            {
                id = id[(colon + 1)..];
            }

            string path = Resource.ImageSetDirectoryPath + id + ".png";
            return File.Exists(path) ? path : null;
        }

        /// <summary>读一张本地图。OnLoad + Freeze：不锁文件，跨线程可显示。</summary>
        private static ImageSource LoadImage(string path)
        {
            try
            {
                BitmapImage image = new();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>纹饰候选跟着版本走：注册表里没有这个版本的数据时，下拉是空的而不是旧的。</summary>
        private void RebuildTrimOptions()
        {
            RegistryDataService registryData = container.Resolve<RegistryDataService>();
            string version = SelectedVersionText;

            FillOptions(TrimPatterns, registryData.GetIds("trim_pattern", version));
            FillOptions(TrimMaterials, registryData.GetIds("trim_material", version));

            SelectedTrimPattern = FindOption(TrimPatterns, SelectedTrimPattern?.Text);
            SelectedTrimMaterial = FindOption(TrimMaterials, SelectedTrimMaterial?.Text);
        }

        private static void FillOptions(ObservableCollection<VectorTextComboBoxItem> options, IReadOnlyList<string> ids)
        {
            options.Clear();
            if (ids is null)
            {
                return;
            }

            foreach (string id in ids)
            {
                options.Add(new VectorTextComboBoxItem { ItemID = id, Text = id });
            }
        }

        private static VectorTextComboBoxItem FindOption(ObservableCollection<VectorTextComboBoxItem> options, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            foreach (VectorTextComboBoxItem option in options)
            {
                if (option.Text == text)
                {
                    return option;
                }
            }
            return null;
        }

        /// <summary>
        /// 纹饰页当前能做什么。三种情形分开说：版本太早、槽位不吃纹饰、槽位还空着——
        /// 一律折叠编辑器，并在顶部说明为什么，而不是给一个点了没反应的界面。
        /// </summary>
        private void RefreshTrimEditor()
        {
            if (CurrentTrimSyntax == TrimSyntax.None)
            {
                TrimEditorVisibility = Visibility.Collapsed;
                TrimUnavailableVisibility = Visibility.Visible;
                TrimPreview = null;
                TrimNote = "1.20 之前没有盔甲纹饰，这个版本只能写装备本体";
                return;
            }

            TrimUnavailableVisibility = Visibility.Collapsed;
            EquipmentSlotRow row = SelectedEquipmentSlot;
            if (row is null)
            {
                TrimEditorVisibility = Visibility.Collapsed;
                TrimPreview = null;
                TrimNote = "先选一个槽位";
                return;
            }
            if (!row.HasItem)
            {
                TrimEditorVisibility = Visibility.Collapsed;
                TrimPreview = null;
                TrimNote = row.Title + " 还空着，先到装备页放一件装备";
                return;
            }
            if (!TrimIconComposer.SupportsTrim(row.Slot))
            {
                TrimEditorVisibility = Visibility.Collapsed;
                TrimPreview = null;
                TrimNote = row.Title + " 不吃纹饰：只有头盔、胸甲、护腿、靴子可以";
                return;
            }

            TrimEditorVisibility = Visibility.Visible;
            if (row.Trim is not null)
            {
                SelectedTrimPattern = FindOption(TrimPatterns, row.Trim.Pattern) ?? SelectedTrimPattern;
                SelectedTrimMaterial = FindOption(TrimMaterials, row.Trim.Material) ?? SelectedTrimMaterial;
            }

            TrimPreview = TrimIconComposer.Render(ItemIconPathOf(row.Item),
                System.IO.Path.Combine(TrimMaskDirectory, TrimIconComposer.MaskFileNameOf(row.Slot)),
                TrimIconComposer.TintOf(SelectedTrimMaterial?.Text ?? row.Trim?.Material), 4);
            TrimNote = row.Trim is null ? "这个槽位还没有纹饰" : "当前纹饰：" + row.Trim.Text;
        }

        /// <summary>
        /// 换掉一个槽位（传 null 即清空），然后重建界面。所有写入都走这里。
        /// <para>
        /// 物品自带纹饰文本时读宽收进 <see cref="trimState"/>，随后把物品上的纹饰文本抹掉：
        /// 纹饰只认状态这一份真相。换同槽位的装备而新物品没带纹饰时，已选纹饰保留；
        /// 清空槽位则连纹饰一起清掉。
        /// </para>
        /// </summary>
        private void SetSlotItem(EquipmentSlot slot, ItemStack item)
        {
            if (item is null)
            {
                equipment = equipment.Without(slot);
                trimState = trimState.Without(slot);
            }
            else
            {
                if (ArmorTrimCodec.TryGetAny(item, out ArmorTrim carried))
                {
                    trimState = trimState.With(slot, carried);
                }
                equipment = equipment.With(slot, ArmorTrimCodec.Remove(item));
            }
            RebuildEquipmentSlots();
            RecordState();
        }

        [RelayCommand]
        /// <summary>选中某个槽位，纹饰页跟着换。</summary>
        private void SelectEquipmentSlot(EquipmentSlotRow row)
        {
            if (row is not null)
            {
                SelectedEquipmentSlot = row;
            }
        }

        [RelayCommand]
        /// <summary>清空某个槽位。</summary>
        private void ClearEquipmentSlot(EquipmentSlotRow row)
        {
            if (row is null || !row.HasItem)
            {
                return;
            }

            SetSlotItem(row.Slot, null);
            EquipmentNote = TitleOf(row.Slot) + " 已清空";
        }

        [RelayCommand]
        /// <summary>给当前槽位定一个纹饰。只改状态里的纹饰，不碰物品本体；算一步，可撤销。</summary>
        private void ApplyTrim()
        {
            EquipmentSlotRow row = SelectedEquipmentSlot;
            if (row?.Item is null)
            {
                return;
            }

            ArmorTrim trim = new(SelectedTrimPattern?.Text, SelectedTrimMaterial?.Text);
            if (!trim.IsComplete)
            {
                TrimNote = "花纹与材质都要选";
                return;
            }

            trimState = trimState.With(row.Slot, trim);
            RebuildEquipmentSlots();
            RecordState();
        }

        [RelayCommand]
        /// <summary>抹掉当前槽位的纹饰。同样算一步，可撤销。</summary>
        private void RemoveTrim()
        {
            EquipmentSlotRow row = SelectedEquipmentSlot;
            if (row?.Item is null || trimState.Get(row.Slot) is null)
            {
                return;
            }

            trimState = trimState.Without(row.Slot);
            RebuildEquipmentSlots();
            RecordState();
        }

        partial void OnSelectedEquipmentSlotChanged(EquipmentSlotRow value) => RefreshTrimEditor();
        #endregion

        #region 版本清单
        /// <summary>
        /// 版本清单与进度、维度这些 mcdoc 页面同源：注册表目录 <c>Resource\Registries\*.json</c>
        /// 的文件名即版本键，新的放前面，第一项就是默认版本。注册表一份都没读到时退回兜底清单，
        /// 不能让下拉是空的。
        /// </summary>
        private void LoadVersionSource()
        {
            RegistryDataService registryData = container.Resolve<RegistryDataService>();
            VersionSource = CreateVersionSource(GameVersionList.From(registryData.Versions));
        }

        /// <summary>版本名 → 下拉项。ItemID 一并填上，与告示牌页同一口径。</summary>
        private static ObservableCollection<VectorTextComboBoxItem> CreateVersionSource(
            ImmutableArray<string> versions)
        {
            ObservableCollection<VectorTextComboBoxItem> result = [];
            foreach (string version in versions)
            {
                result.Add(new VectorTextComboBoxItem { ItemID = version, Text = version });
            }
            return result;
        }
        #endregion

        #region NBT 声明
        /// <summary>NBT 页的字段行。版本一换就整份重建，行内不缓存版本判断结果。</summary>
        public ObservableCollection<NbtFieldItem> NbtFields { get; } = [];

        private string nbtDeclarationNote = "";
        /// <summary>
        /// NBT 页顶部的说明：只在读不到声明、或当前版本没有可勾字段时出现；正常有字段时不显示来源/数量。
        /// </summary>
        public string NbtDeclarationNote
        {
            get => nbtDeclarationNote;
            private set
            {
                SetProperty(ref nbtDeclarationNote, value);
                OnPropertyChanged(nameof(NbtDeclarationNoteVisibility));
            }
        }

        public Visibility NbtDeclarationNoteVisibility =>
            string.IsNullOrEmpty(nbtDeclarationNote) ? Visibility.Collapsed : Visibility.Visible;

        /// <summary>
        /// 读一次盔甲架的 NBT 声明。读失败不抛：原因留在 <see cref="NbtDeclarationNote"/> 上，
        /// 页面其余部分照常工作——缺语料是部署问题，不该让整页打不开。
        /// </summary>
        private void LoadNbtDeclaration()
        {
            if (ArmorStandNbtDeclaration.TryLoad(
                    AppDomain.CurrentDomain.BaseDirectory,
                    Resource.MCDocumentLeadingPath,
                    out ImmutableArray<NbtFieldDescriptor> fields,
                    out string error))
            {
                armorStandNbtFields = fields;
                nbtDeclarationError = "";
            }
            else
            {
                armorStandNbtFields = ImmutableArray<NbtFieldDescriptor>.Empty;
                nbtDeclarationError = error;
            }

            RebuildNbtFields();
        }

        /// <summary>
        /// 按当前版本重建字段行。字段存不存在由声明里的 since/until 决定，界面不做二次判断。
        /// <para>
        /// 勾选初值取自 <see cref="BoolTypeNBT"/> 而不是"一眼看上去没勾"：切版本重建之后，
        /// 已经勾上的字段仍然勾着，命令里有什么界面上就有什么。
        /// </para>
        /// </summary>
        private void RebuildNbtFields()
        {
            string version = SelectedVersionText;

            // 读不到声明时不做补齐：这时页面顶上已经写着原因，不该再摆两个来源不明的开关。
            ImmutableArray<NbtFieldDescriptor> declared = armorStandNbtFields.IsDefaultOrEmpty
                ? armorStandNbtFields
                : ArmorStandNbtDeclaration.CompleteWithGeneratorFlags(armorStandNbtFields, EntityFlags.Names);

            NbtFields.Clear();
            foreach (NbtFieldDescriptor field in declared)
            {
                if (!field.IsAvailableAt(version))
                {
                    continue;
                }
                // 继承链上的字段（血量、速度、药水效果……）不是盔甲架自己的，本页只留盔甲架自有字段与生成器那 11 个开关。
                if (!field.IsOwn && !EntityFlags.CanWrite(field.Name))
                {
                    continue;
                }
                // 控制部位交互的权限位由「姿态」页的开关维护，本页不列这一条。
                if (field.Name == "DisabledSlots")
                {
                    continue;
                }
                // 本页只留复选框：Pose、equipment 这类由专用界面维护的字段没有可勾的东西，也不列。
                if (!field.CanToggle)
                {
                    continue;
                }

                string hint = DescribeFor(field.Name);

                NbtFields.Add(new NbtFieldItem(
                    field,
                    BoolTypeNBT.Contains(field.Name),
                    hint,
                    OnNbtFieldChecked));
            }

            if (!string.IsNullOrEmpty(nbtDeclarationError))
            {
                NbtDeclarationNote = nbtDeclarationError;
            }
            else if (NbtFields.Count == 0)
            {
                NbtDeclarationNote = "版本 " + version + " 下没有可显示的 NBT 字段";
            }
            else
            {
                NbtDeclarationNote = "";
            }

            PreviewLog.Write("[NBT] 版本=" + version + " 字段数=" + NbtFields.Count + " 说明=" + NbtDeclarationNote);
        }

        /// <summary>
        /// 版本一变就重建 NBT 页。挂在属性变更上而不是下拉的 SelectionChanged 事件上：
        /// 绑定写入、代码赋值都能触发，不依赖某个控件有没有把事件发出来。
        /// </summary>
        partial void OnSelectedVersionChanged(VectorTextComboBoxItem value)
        {
            // 切版本是重建而不是编辑：这期间的属性变动一律不入栈，
            // 否则撤销会把界面退回另一个版本的样子。
            using (editHistory.Restoring())
            {
                RebuildNbtFields();
                // 目标版本写不出的纹饰不能留在状态里，否则下拉、预览和写出的命令会各说各话。
                DropUnsupportedTrims();
                // 装备行也依赖版本：纹饰写法（标签 / 组件）和候选清单都跟着版本走。
                RebuildEquipmentSlots();
            }

            // 架体图集也分版本：1.14 换木纹，1.18 换底盘石纹。
            RefreshStandTexture();
        }

        /// <summary>勾选回写：布尔型 NBT 的唯一写入点，写出层仍从这份集合取值。</summary>
        private void OnNbtFieldChecked(string name, bool isChecked)
        {
            if (isChecked)
            {
                if (!BoolTypeNBT.Contains(name))
                {
                    BoolTypeNBT.Add(name);
                }
            }
            else
            {
                BoolTypeNBT.Remove(name);
            }

            // 勾一次 = 一步。全选与反选在外面套了 Batch，所以那两条命令仍只算一步。
            RecordState();
            RefreshPreviewFlags();
        }

        /// <summary>NBT 页只留复选框，字段名背后的含义放在悬停提示里说清。</summary>
        private static string DescribeFor(string name)
        {
            return name switch
            {
                "Invisible" => "隐身：隐藏盔甲架，身上的装备照常渲染",
                "Marker" => "碰撞箱标记：没有碰撞箱，不能被选中",
                "NoBasePlate" => "不显示底盘",
                "ShowArms" => "显示双臂（默认隐藏双臂，勾选后显示）",
                "Small" => "小号盔甲架：架体和装备一起缩成小僵尸的尺寸（成人一半）",
                "NoAI" => "禁用 AI：不会自己转身或移动",
                "Silent" => "静音：不发出任何声音",
                "Glowing" => "发光：盔甲架描边发白光",
                "NoGravity" => "无重力：不会往下掉",
                "Invulnerable" => "无敌：不受任何伤害",
                "LeftHanded" => "左手持物：主手物品放到左手",
                _ => "",
            };
        }
        #endregion

        #region NBT 字段行
        /// <summary>
        /// NBT 页上的一行：字段名、类型与版本约束、维护入口提示，布尔字段带一个复选框。
        /// <para>
        /// 它只认识 <see cref="NbtFieldDescriptor"/>，不认识视图模型——勾选状态怎么落到命令里
        /// 由构造时注入的回调决定，行本身不掺业务。
        /// </para>
        /// </summary>
        public sealed class NbtFieldItem : ObservableObject
        {
            private readonly Action<string, bool> onCheckedChanged;
            private bool isCheckedField;

            public NbtFieldItem(NbtFieldDescriptor field, bool isChecked, string hint,
                Action<string, bool> onCheckedChanged)
            {
                Field = field;
                Hint = hint;
                this.onCheckedChanged = onCheckedChanged;
                isCheckedField = isChecked;
            }

            /// <summary>字段声明本体：需要类型文本或版本区间时直接问它。</summary>
            public NbtFieldDescriptor Field { get; }

            public string Name => Field.Name;

            /// <summary>类型与版本约束合成的一行说明，跟语料逐字对得上。</summary>
            public string TypeText => string.IsNullOrEmpty(Field.VersionText)
                ? Field.TypeName
                : Field.TypeName + " · " + Field.VersionText;

            /// <summary>悬停提示里的中文解释；没有可说的内容时是空串。</summary>
            public string Hint { get; }

            /// <summary>悬停提示：一句中文解释，加上类型与版本约束；不可勾时补上原因。</summary>
            public string ToolTipText
            {
                get
                {
                    string text = (string.IsNullOrEmpty(Hint) ? Name : Hint) + "\n" + TypeText;
                    if (!IsWritable)
                    {
                        text += "\n" + DisabledReason;
                    }
                    return text;
                }
            }

            /// <summary>
            /// 布尔字段给复选框；名称那两行归页头，只列出来并指路。
            /// 判定在描述符上：界面与门禁问的是同一个 <see cref="NbtFieldDescriptor.CanToggle"/>。
            /// </summary>
            public bool IsToggleable => Field.CanToggle;

            public Visibility ToggleVisibility => IsToggleable ? Visibility.Visible : Visibility.Collapsed;

            /// <summary>只读行要把字段名当作正文显示，布尔行由复选框自己带名字。</summary>
            public Visibility ReadOnlyVisibility => IsToggleable ? Visibility.Collapsed : Visibility.Visible;

            /// <summary>复选框能不能勾：写出层认得的名字才能勾，否则勾了命令也不会变。</summary>
            public bool IsWritable => Field.IsWritable;

            /// <summary>写不出的布尔字段给出的原因；能勾的行与只读行都是空串。</summary>
            public string DisabledReason => IsToggleable && !IsWritable
                ? "本生成器不写这个字段：勾选不会进入命令"
                : "";

            public Visibility DisabledReasonVisibility =>
                string.IsNullOrEmpty(DisabledReason) ? Visibility.Collapsed : Visibility.Visible;

            public Visibility HintVisibility => string.IsNullOrEmpty(Hint) ? Visibility.Collapsed : Visibility.Visible;

            public bool IsChecked
            {
                get => isCheckedField;
                set
                {
                    if (!SetProperty(ref isCheckedField, value))
                    {
                        return;
                    }
                    if (IsWritable)
                    {
                        onCheckedChanged?.Invoke(Name, value);
                    }
                }
            }
        }
        #endregion

        #endregion

        #region 撤销与重做
        /// <summary>还能不能撤销。按钮可用性只读这一份，界面上不各算一次。</summary>
        private bool canUndoEdit;
        public bool CanUndoEdit
        {
            get => canUndoEdit;
            private set => SetProperty(ref canUndoEdit, value);
        }

        /// <summary>还能不能重做。</summary>
        private bool canRedoEdit;
        public bool CanRedoEdit
        {
            get => canRedoEdit;
            private set => SetProperty(ref canRedoEdit, value);
        }

        /// <summary>还能不能清空操作缓存：撤销栈、重做栈或尚未落地的编辑有一处就算。</summary>
        public bool CanClearEditHistory => editHistory.CanUndo || editHistory.CanRedo || editHistory.HasPendingChange;

        /// <summary>视口按下：这一整段拖拽算一步。控件只报按下与抬起，怎么记由这里说了算。</summary>
        public void BeginPoseDrag()
        {
            editHistory.BeginDrag();
            RefreshHistoryState();
        }

        /// <summary>视口抬起：先记下最后一帧，再收尾。拖了但值没变就什么都不压。</summary>
        public void EndPoseDrag()
        {
            RecordState();
            editHistory.EndDrag();
            RefreshHistoryState();
        }

        [RelayCommand(CanExecute = nameof(CanUndoEdit))]
        /// <summary>
        /// 撤销一步。合并窗口里还没落地的那一步由栈自己先收尾：
        /// 用户按下撤销，想撤掉的正是刚才那次编辑。
        /// </summary>
        private void UndoEdit()
        {
            if (!editHistory.Undo())
            {
                return;
            }

            ApplyHistoryState(editHistory.Current);
        }

        [RelayCommand(CanExecute = nameof(CanRedoEdit))]
        /// <summary>重做一步。</summary>
        private void RedoEdit()
        {
            if (!editHistory.Redo())
            {
                return;
            }

            ApplyHistoryState(editHistory.Current);
        }

        /// <summary>
        /// Ctrl+Z 快捷键。文本框优先：焦点在文本输入框里时不碰盔甲架状态，让文本框自己撤销；
        /// 焦点不在输入框里才等同于点一下「撤销」。
        /// 按钮不走这里，免得点按钮时焦点还留在某个输入框里被误挡。
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanUndoEdit))]
        private void UndoShortcut()
        {
            if (TextInputFocus.IsEditingCurrent)
            {
                return;
            }

            UndoEdit();
        }

        /// <summary>Ctrl+Y 快捷键，规则同 <see cref="UndoShortcut"/>。</summary>
        [RelayCommand(CanExecute = nameof(CanRedoEdit))]
        private void RedoShortcut()
        {
            if (TextInputFocus.IsEditingCurrent)
            {
                return;
            }

            RedoEdit();
        }

        /// <summary>
        /// 清空操作缓存：撤销栈、重做栈与尚未落地的编辑一起丢掉，当前界面状态成为新的基线。
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanClearEditHistory))]
        private void ClearEditHistory()
        {
            editHistory.Reset(BuildState());
            ApplyHistoryState(editHistory.Current);
            RefreshHistoryState();
        }

        /// <summary>离散编辑：一次调用一步。</summary>
        private void RecordState()
        {
            if (editHistory.IsRestoring)
            {
                return;
            }

            editHistory.Record(BuildState());
            RefreshHistoryState();
        }

        /// <summary>连续编辑：同一个键在合并窗口内的连续改值算一步。键就是属性名。</summary>
        private void RecordProperty(string key)
        {
            if (editHistory.IsRestoring)
            {
                return;
            }

            editHistory.Record(BuildState(), key);
            RefreshHistoryState();
        }

        private void RefreshHistoryState()
        {
            CanUndoEdit = editHistory.CanUndo;
            CanRedoEdit = editHistory.CanRedo;
            UndoEditCommand.NotifyCanExecuteChanged();
            RedoEditCommand.NotifyCanExecuteChanged();
            UndoShortcutCommand.NotifyCanExecuteChanged();
            RedoShortcutCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(CanClearEditHistory));
            ClearEditHistoryCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// 把撤销/重做拿到的状态摊回界面。
        /// <see cref="ArmorStandEditHistory.Restoring"/> 圈住的范围里属性变更不入栈，
        /// 否则撤销自己会变成一步新的编辑，撤一次得按两下。
        /// </summary>
        private void ApplyHistoryState(ArmorStandState state)
        {
            using (editHistory.Restoring())
            {
                PoseEditor.Apply(state.Pose);
                ApplyFlags(state.Flags);
                ApplyDisabledSlots(state.Disabled);
                // 装备与纹饰都进撤销：状态里的两份摊回字段，装备行、纹饰页与视口一起重建。
                equipment = state.Equipment;
                trimState = state.Trims;
                RebuildEquipmentSlots();
            }

            RefreshHistoryState();
        }

        /// <summary>布尔开关摊回集合与 NBT 页复选框。两者是同一份值，只改一边就会出现"勾着但命令里没有"。</summary>
        private void ApplyFlags(EntityFlags flags)
        {
            BoolTypeNBT.Clear();
            foreach (string name in flags.Enabled()) BoolTypeNBT.Add(name);

            foreach (NbtFieldItem item in NbtFields)
            {
                if (item.IsWritable)
                {
                    item.IsChecked = BoolTypeNBT.Contains(item.Name);
                }
            }

            // 撤销/重做把开关摊回来之后，视口也要跟着回到当时的样子。
            RefreshPreviewFlags();
        }

        /// <summary>位掩码摊回十八个开关。三个和是算出来的，所以只要把布尔值放对。</summary>
        private void ApplyDisabledSlots(DisabledSlotsMask mask)
        {
            CannotPlaceOrReplaceMainHand = (mask & DisabledSlotsMask.AddOrChangeMainHand) != 0;
            CannotPlaceOrReplaceBoots = (mask & DisabledSlotsMask.AddOrChangeFeet) != 0;
            CannotPlaceOrReplaceLegs = (mask & DisabledSlotsMask.AddOrChangeLegs) != 0;
            CannotPlaceOrReplaceBody = (mask & DisabledSlotsMask.AddOrChangeChest) != 0;
            CannotPlaceOrReplaceHead = (mask & DisabledSlotsMask.AddOrChangeHead) != 0;
            CannotPlaceOrReplaceOffHand = (mask & DisabledSlotsMask.AddOrChangeOffHand) != 0;

            CannotTakeOrReplaceMainHand = (mask & DisabledSlotsMask.RemoveOrChangeMainHand) != 0;
            CannotTakeOrReplaceBoots = (mask & DisabledSlotsMask.RemoveOrChangeFeet) != 0;
            CannotTakeOrReplaceLegs = (mask & DisabledSlotsMask.RemoveOrChangeLegs) != 0;
            CannotTakeOrReplaceBody = (mask & DisabledSlotsMask.RemoveOrChangeChest) != 0;
            CannotTakeOrReplaceHead = (mask & DisabledSlotsMask.RemoveOrChangeHead) != 0;
            CannotTakeOrReplaceOffHand = (mask & DisabledSlotsMask.RemoveOrChangeOffHand) != 0;

            CannotPlaceMainHand = (mask & DisabledSlotsMask.AddMainHand) != 0;
            CannotPlaceBoots = (mask & DisabledSlotsMask.AddFeet) != 0;
            CannotPlaceLegs = (mask & DisabledSlotsMask.AddLegs) != 0;
            CannotPlaceBody = (mask & DisabledSlotsMask.AddChest) != 0;
            CannotPlaceHead = (mask & DisabledSlotsMask.AddHead) != 0;
            CannotPlaceOffHand = (mask & DisabledSlotsMask.AddOffHand) != 0;
        }
        #endregion

        #region Event
        public async void ArmorStandView_Loaded(object sender,RoutedEventArgs e)
        {
            MarkStartup("Loaded 进入");
            currentWindow = sender as VectorWindow;
            messagePopup = new(currentWindow);
            // 先载入盔甲架模型把窗口显示出来，让出一次消息循环后再构建室内小景并挂上。
            EnsurePreviewStage();
            LoadPreviewScene();
            MarkStartup("LoadPreviewScene 返回");
            // 撤销栈必须先有一份基线：入栈时 Name/Tags 钉在基线上（装备与纹饰随状态一起进撤销），当前为空时 Covered 会空引用。
            editHistory.Reset(BuildState());
            RefreshHistoryState();
            MarkStartup("撤销基线 完成");
            await ApplyPreviewStageAsync();
            MarkStartup("ApplyPreviewStageAsync 返回");
        }

        public void CustomNameBox_Loaded(object sender, RoutedEventArgs e)
        {
            if(sender is TextStyleEditor editor)
            {
                textStyleEditor = editor;
                editor.Version = SelectedVersionText;
            }
        }

        /// <summary>
        /// 载入标签文本框
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void TagRichTextBox_Loaded(object sender, RoutedEventArgs e) => tagRichTextBox = sender as TagRichTextBox;

        /// <summary>
        /// 版本更新事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void Version_SelectionChanged(object sender, RoutedEventArgs e)
        {
            if (textStyleEditor is null)
            {
                return;
            }

            textStyleEditor.Version = SelectedVersionText;
        }

        [RelayCommand]
        /// <summary>
        /// 给某个槽位换装备。
        /// <para>
        /// 物品生成器交出来的是一整条 give／summon 命令，这里只取物品本体（id、数量、物品数据）
        /// 存进 <see cref="EquipmentState"/>；认不出就一件都不改，并在页顶说明。
        /// 以前是把整条命令赋给槽位字段，写出时再拼进 ArmorItems——等于往 NBT 里塞了一张命令纸条。
        /// </para>
        /// </summary>
        private void SetItem(EquipmentSlotRow row)
        {
            if (row is null)
            {
                return;
            }

            ItemView item = new() { AsInternalTool = true };
            if (item.ShowDialog() != true)
            {
                return;
            }

            if (item.DataContext is not ItemViewModel itemContext
                || itemContext.ItemPageList.Count == 0
                || itemContext.ItemPageList[0].Content is not ItemPageView page
                || page.DataContext is not ItemPageViewModel pageContext)
            {
                EquipmentNote = "物品生成器没有给出可用的页面，这次没有改动";
                return;
            }

            if (!ItemStackTextParser.TryParse(pageContext.Result, out ItemStack stack))
            {
                EquipmentNote = "物品生成器给的文本里找不到物品本体，这次没有改动";
                return;
            }

            SetSlotItem(row.Slot, stack);
            EquipmentNote = TitleOf(row.Slot) + " 换成了 " + stack.ItemId;
        }

        [RelayCommand]
        /// <summary>
        /// 反选所有bool类NBT
        /// </summary>
        public void ReverseAllNBT()
        {
            isSelectedAll = false;

            // 一条命令 = 一步：反选一次改了十八个开关，历史里不该出现十八条。
            using (editHistory.Batch())
            {
                foreach (NbtFieldItem item in NbtFields)
                {
                    if (item.IsWritable)
                    {
                        item.IsChecked = !item.IsChecked;
                    }
                }
            }
        }

        [RelayCommand]
        /// <summary>
        /// 全选所有bool类NBT
        /// </summary>
        /// <param name="obj"></param>
        public void SelectAllNBT(FrameworkElement frameworkElement)
        {
            isSelectedAll = !isSelectedAll;

            using (editHistory.Batch())
            {
                foreach (NbtFieldItem item in NbtFields)
                {
                    if (item.IsWritable)
                    {
                        item.IsChecked = isSelectedAll;
                    }
                }
            }
        }

        [RelayCommand]
        /// <summary>
        /// 生成ArmorStand
        /// </summary>
        private async Task Run()
        {
            await tagRichTextBox.GetResult();

            #region 拼接指令数据
            // 字符串拼接到此为止：状态交给写出层，版本差异只剩"书写形态"这一个岔口。
            ArmorStandState state = BuildState();
            ArmorStandOutputProfile profile = ArmorStandOutputProfile.ForVersion(SelectedVersionText);
            string Result = ArmorStandCommandWriter.Write(state, profile);
            #endregion

            #region 生成结果
            if (ShowGeneratorResult)
            {
                DisplayerView displayerView = container.Resolve<DisplayerView>();
                if (displayerView is not null && displayerView.DataContext is DisplayerViewModel displayerViewModel)
                {
                    displayerView.Show();
                    displayerViewModel.GeneratorResult(Result.ToString(), "盔甲架", iconPath);
                }
            }
            else
            {
                Clipboard.SetText(Result.ToString());
                messagePopup.PushMessage(new GeneratorMessage()
                {
                    Message = "盔甲架生成成功！数据已进入剪切板",
                    SubMessage = "盔甲架生成器",
                    Icon = Resource.GetGeneratorIcon("armorstand")
                });
            }
            #endregion
        }

        [RelayCommand]
        /// <summary>
        /// 返回主页
        /// </summary>
        private void Return(Window win)
        {
            home.WindowState = WindowState.Normal;
            home.Show();
            home.ShowInTaskbar = true;
            home.Focus();
            win.Close();
        }

        [RelayCommand]
        /// <summary>
        /// 重置所有姿态
        /// </summary>
        private void ResetAllPose()
        {
            if (!CanResetAllPose)
            {
                return;
            }

            // 一条命令 = 一步：这些轴一起归零，历史里不该留下这么多条。
            using (editHistory.Batch())
            {
                PoseEditor.HeadX = PoseEditor.HeadY = PoseEditor.HeadZ = PoseEditor.BodyX = PoseEditor.BodyY = PoseEditor.BodyZ = PoseEditor.LArmX = PoseEditor.LArmY = PoseEditor.LArmZ = PoseEditor.RArmX = PoseEditor.RArmY = PoseEditor.RArmZ = PoseEditor.LLegX = PoseEditor.LLegY = PoseEditor.LLegZ = PoseEditor.RLegX = PoseEditor.RLegY = PoseEditor.RLegZ = 0f;
                CanResetAllPose = false;
            }
        }

        [RelayCommand]
        /// <summary>
        /// 重置头部姿态
        /// </summary>
        private void ResetHeadPose()
        {
            if (!CanResetHeadPose)
            {
                return;
            }

            // 一条命令 = 一步：这些轴一起归零，历史里不该留下这么多条。
            using (editHistory.Batch())
            {
                PoseEditor.HeadX = PoseEditor.HeadY = PoseEditor.HeadZ = 0f;
                CanResetHeadPose = false;
            }
        }

        [RelayCommand]
        /// <summary>
        /// 重置身体姿态
        /// </summary>
        private void ResetBodyPose()
        {
            if (!CanResetBodyPose)
            {
                return;
            }

            // 一条命令 = 一步：这些轴一起归零，历史里不该留下这么多条。
            using (editHistory.Batch())
            {
                PoseEditor.BodyX = PoseEditor.BodyY = PoseEditor.BodyZ = 0f;
                CanResetBodyPose = false;
            }
        }

        [RelayCommand]
        /// <summary>
        /// 重置左臂姿态
        /// </summary>
        private void ResetLeftArmPose()
        {
            if (!CanResetLeftArmPose)
            {
                return;
            }

            // 一条命令 = 一步：这些轴一起归零，历史里不该留下这么多条。
            using (editHistory.Batch())
            {
                PoseEditor.LArmX = PoseEditor.LArmY = PoseEditor.LArmZ = 0f;
                CanResetLeftArmPose = false;
            }
        }

        [RelayCommand]
        /// <summary>
        /// 重置右臂姿态
        /// </summary>
        private void ResetRightArmPose()
        {
            if (!CanResetRightArmPose)
            {
                return;
            }

            // 一条命令 = 一步：这些轴一起归零，历史里不该留下这么多条。
            using (editHistory.Batch())
            {
                PoseEditor.RArmX = PoseEditor.RArmY = PoseEditor.RArmZ = 0f;
                CanResetRightArmPose = false;
            }
        }

        [RelayCommand]
        /// <summary>
        /// 重置左腿姿态
        /// </summary>
        private void ResetLeftLegPose()
        {
            if (!CanResetLeftLegPose)
            {
                return;
            }

            // 一条命令 = 一步：这些轴一起归零，历史里不该留下这么多条。
            using (editHistory.Batch())
            {
                PoseEditor.LLegX = PoseEditor.LLegY = PoseEditor.LLegZ = 0f;
                CanResetLeftLegPose = false;
            }
        }

        [RelayCommand]
        /// <summary>
        /// 重置右腿姿态
        /// </summary>
        private void ResetRightLegPose()
        {
            if (!CanResetRightLegPose)
            {
                return;
            }

            // 一条命令 = 一步：这些轴一起归零，历史里不该留下这么多条。
            using (editHistory.Batch())
            {
                PoseEditor.RLegX = PoseEditor.RLegY = PoseEditor.RLegZ = 0f;
                CanResetRightLegPose = false;
            }
        }

        #region 预览

        /// <summary>
        /// 预览用的模型场景。模型源由发布包携带（见 ADR-0002），仓库里只有一份占位夹具；
        /// 拿不到就留一句提示，生成器的其他部分照常工作。
        /// </summary>
        private ModelScene previewScene;
        public ModelScene PreviewScene
        {
            get => previewScene;
            private set => SetProperty(ref previewScene, value);
        }

        private PreviewStage previewStage;

        /// <summary>预览区底层的室内小景（只在载入预览时建一次；缺贴图时纯色回退并把提示并入场景提示）。</summary>
        public PreviewStage PreviewStage
        {
            get => previewStage;
            private set => SetProperty(ref previewStage, value);
        }

        /// <summary>小景的缺图提示；为空表示贴图齐全。每次写场景提示都会把它并进去。</summary>
        private string stageNote = "";

        /// <summary>准备中的室内小景任务（含缺图提示）；只启动一次，等待完成后挂到 <see cref="PreviewStage"/>。</summary>
        private Task<(PreviewStage Stage, string Note)> previewStageTask;

        /// <summary>视口角落那几行提示。三类来源各占一个槽位，见 <see cref="PreviewNotes"/>。</summary>
        private readonly PreviewNotes previewNotes = new();

        /// <summary>第一行：场景与资源目录的提示。模型缺失、解析失败、attachable 目录读不成，都落在这里。</summary>
        public string PreviewSceneNote => previewNotes.ResourceText;

        public Visibility PreviewSceneNoteVisibility =>
            previewNotes.HasResourceText ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>第二行：装备自身的提示，比如某件盔甲的几何或图集不在资源包里。</summary>
        public string PreviewArmorNote => previewNotes.ArmorText;

        public Visibility PreviewArmorNoteVisibility =>
            previewNotes.HasArmorText ? Visibility.Visible : Visibility.Collapsed;

        private void SetSceneNote(string value)
        {
            previewNotes.SetScene(JoinNotes(value, stageNote));
            RefreshNoteVisibility();
        }

        private static string JoinNotes(string first, string second)
        {
            if (string.IsNullOrEmpty(first))
            {
                return second ?? "";
            }
            if (string.IsNullOrEmpty(second))
            {
                return first;
            }
            return first + PreviewNotes.Separator + second;
        }

        /// <summary>首次载入预览时启动室内小景的准备；之后一直复用同一份任务与成景，不随版本、装备或姿态重建。</summary>
        private void EnsurePreviewStage()
        {
            if (previewStageTask is null || previewStageTask.IsFaulted || previewStageTask.IsCanceled)
            {
                previewStageTask = CBHK.Model.Preview.PreviewStage.CreateDefaultAsync();
            }
        }

        /// <summary>等小景准备完成，挂上小景并记下缺图提示。</summary>
        private async Task ApplyPreviewStageAsync()
        {
            if (previewStage is not null)
            {
                return;
            }

            EnsurePreviewStage();
            try
            {
                (PreviewStage stage, string note) = await previewStageTask;
                MarkStartup("小景任务完成");
                if (previewStage is not null)
                {
                    return;
                }

                PreviewStage = stage;
                MarkStartup("小景已挂到 PreviewStage 属性");
                stageNote = note;
                if (string.IsNullOrEmpty(stageNote))
                {
                    return;
                }

                previewNotes.SetScene(JoinNotes(previewNotes.Scene, stageNote));
                RefreshNoteVisibility();
                PreviewLog.Write("[场景] 小景 提示=" + stageNote);
            }
            catch (Exception exception)
            {
                // 失败的任务不能留在缓存里，否则之后每次载入都会 await 同一个异常。
                previewStageTask = null;
                previewNotes.SetScene(JoinNotes(previewNotes.Scene, "小景准备失败：" + exception.Message));
                RefreshNoteVisibility();
                PreviewLog.Write("[场景] 小景准备失败：" + exception.Message);
            }
        }

        /// <summary>
        /// 资源包与 attachable 目录的提示。与装备提示分开写：
        /// 两件事同时成立时要都看得见，挤在一个槽位里就会被后写的那条顶掉。
        /// </summary>
        private void SetCatalogNote(string value)
        {
            previewNotes.SetCatalog(value);
            RefreshNoteVisibility();
        }

        private void SetArmorNote(string value)
        {
            previewNotes.SetArmor(value);
            RefreshNoteVisibility();
        }

        private void RefreshNoteVisibility()
        {
            OnPropertyChanged(nameof(PreviewSceneNote));
            OnPropertyChanged(nameof(PreviewSceneNoteVisibility));
            OnPropertyChanged(nameof(PreviewArmorNote));
            OnPropertyChanged(nameof(PreviewArmorNoteVisibility));
        }

        /// <summary>换版本时把架体格子的材质换成该版本对应的图集（木纹 1.14 起、底盘石纹 1.18 起）。</summary>
        private void RefreshStandTexture()
        {
            if (PreviewScene is null)
            {
                return;
            }

            string version = SelectedVersionText;
            HelixToolkit.Wpf.SharpDX.Material material = ArmorStandPreviewAssets.LoadStandMaterial(version, out string textureNote);
            PreviewScene.SetStandMaterial(material);
            string sceneNote = string.Join("；", PreviewScene.Notes);
            SetSceneNote(string.IsNullOrEmpty(textureNote) ? sceneNote : textureNote + "；" + sceneNote);
            PreviewLog.Write("[场景] 架体贴图 版本=" + version + " 样式=" + ArmorStandTextureSet.FileNameFor(version)
                + " 贴图=" + (string.IsNullOrEmpty(textureNote) ? "已加载" : textureNote));
        }

        /// <summary>预览素材：架体模型、架体贴图与盔甲渲染器。资源路径与读取都在它里面。</summary>
        private readonly ArmorStandPreviewAssets previewAssets = new();

        /// <summary>载入预览模型。失败只记账，不抛：模型是辅助视图，命令写出不依赖它。</summary>
        private void LoadPreviewScene()
        {
            // 模型源优先用渲染资源包自带的架体：它与玩家形态的盔甲同比例（身体 12–24、头 24–32），
            // 换成别处的架体时盔甲会整体错位。资源包缺失时退回旧位置，视口至少还有裸架体。
            try
            {
                if (!ArmorStandPreviewAssets.TryLoadModel(out GeoModel model, out string relative, out string error))
                {
                    SetSceneNote(error);
                    return;
                }

                GeoMeshSet meshes = GeoMeshBuilder.Build(model);
                ArmorStandPartBinding binding = ArmorStandPartBinding.Bind(meshes);
                PoseEditor.PreviewPose = PoseEditor.BuildPose();
                string standVersion = SelectedVersionText;
                HelixToolkit.Wpf.SharpDX.Material standMaterial = ArmorStandPreviewAssets.LoadStandMaterial(standVersion, out string textureNote);
                PreviewScene = new ModelScene(meshes, binding, standMaterial);
                string sceneNote = string.Join("；", PreviewScene.Notes);
                SetSceneNote(string.IsNullOrEmpty(textureNote) ? sceneNote : textureNote + "；" + sceneNote);
                PreviewLog.Write("[场景] 模型=" + relative + " 部位=" + PreviewScene.Parts.Length
                    + " 包围盒=" + PreviewLog.Number(PreviewScene.Bounds.SizeX) + "x" + PreviewLog.Number(PreviewScene.Bounds.SizeY)
                    + "x" + PreviewLog.Number(PreviewScene.Bounds.SizeZ)
                    + " 提示=" + (sceneNote.Length == 0 ? "无" : sceneNote)
                    + " 贴图=" + (string.IsNullOrEmpty(textureNote) ? "已加载" : textureNote)
                    + " 样式=" + ArmorStandTextureSet.FileNameFor(standVersion));

                LoadArmorRenderer();
                RefreshArmorPreview();
                RefreshPreviewFlags();
            }
            catch (Exception exception)
            {
                SetSceneNote("预览模型载入失败：" + exception.Message);
                PreviewLog.Write("[场景] 载入失败：" + exception.Message);
            }
        }

        /// <summary>读盔甲渲染包。失败只记账：没有它也能编辑与写出命令，只是视口没有盔甲。</summary>
        private void LoadArmorRenderer()
        {
            if (!previewAssets.TryCreateRenderer(out string note))
            {
                SetCatalogNote(note);
                return;
            }

            SetCatalogNote(note);
            PreviewLog.Write("[盔甲] 渲染器就绪 提示=" + (string.IsNullOrEmpty(note) ? "无" : note));
        }

        /// <summary>
        /// 装备或纹饰一变，视口里那身盔甲就整份换掉。没有装备时清空。
        /// 只在预览场景建好之后才动手：构造函数里那次重建还没有场景。
        /// </summary>
        private void RefreshArmorPreview()
        {
            if (PreviewScene is null)
            {
                return;
            }

            if (previewAssets.Renderer is null)
            {
                PreviewScene.SetArmor(ImmutableArray<ArmorPiece>.Empty);
                // 没有渲染器时装备这一条不成立，清掉；资源包为什么没读成由目录那条说明。
                SetArmorNote("");
                PreviewLog.Write("[盔甲] 没有渲染器，视口只显示架体");
                return;
            }

            ImmutableArray<ArmorPiece> pieces = previewAssets.BuildArmor(equipment, trimState, CurrentTrimSyntax,
                out ImmutableArray<string> notes);
            PreviewScene.SetArmor(pieces);
            SetArmorNote(string.Join("；", notes));
            PreviewLog.Write("[盔甲] 件数=" + pieces.Length + " 纹饰=" + CurrentTrimSyntax
                + " 提示=" + (notes.Length == 0 ? "无" : string.Join("；", notes)));
        }

        /// <summary>
        /// 把 NBT 页的开关落到视口上：ShowArms 控制双臂、NoBasePlate 控制底盘、Invisible 只隐藏架体
        /// （装备挂在部位节点下面，照常渲染）、Small 把架体和装备一起缩成小僵尸的尺寸（成人一半）、
        /// Glowing 给架体套一圈白色描边。勾选、撤销/重做、载入都从这里过。
        /// </summary>
        private void RefreshPreviewFlags()
        {
            if (PreviewScene is null)
            {
                return;
            }

            EntityFlags flags = BuildFlags();
            StandAppearance appearance = StandAppearance.From(flags);
            PreviewScene.SetAppearance(appearance);
            PreviewLog.Write("[旗标] ShowArms=" + appearance.ShowArms + " ShowBasePlate=" + appearance.ShowBasePlate
                + " HideStand=" + appearance.HideStand + " Small=" + appearance.Small + " Glowing=" + appearance.Glowing);
        }

        /// <summary>十八个 DisabledSlots 开关的名字。它们在撤销里与姿态同级：改一下就一步。</summary>
        private static readonly HashSet<string> DisabledSlotNames =
        [
            "CannotTakeOrReplaceHead", "CannotTakeOrReplaceBody", "CannotTakeOrReplaceMainHand",
            "CannotTakeOrReplaceOffHand", "CannotTakeOrReplaceLegs", "CannotTakeOrReplaceBoots",
            "CannotPlaceOrReplaceHead", "CannotPlaceOrReplaceBody", "CannotPlaceOrReplaceMainHand",
            "CannotPlaceOrReplaceOffHand", "CannotPlaceOrReplaceLegs", "CannotPlaceOrReplaceBoots",
            "CannotPlaceHead", "CannotPlaceBody", "CannotPlaceMainHand",
            "CannotPlaceOffHand", "CannotPlaceLegs", "CannotPlaceBoots",
        ];

        /// <summary>界面滑块改了姿态轴：按部位合并记一步。同步回填（视口拖拽写 PreviewPose、撤销回填）不算用户编辑。</summary>
        private void OnPoseEditorPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is null || PoseEditor.IsSyncing)
            {
                return;
            }
            if (ArmorStandPoseEditor.PoseAxisNames.Contains(e.PropertyName))
            {
                RecordProperty(ArmorStandPoseEditor.PartKeyOf(e.PropertyName));
            }
        }

        protected override void OnPropertyChanged(PropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.PropertyName is null)
            {
                return;
            }

            if (DisabledSlotNames.Contains(e.PropertyName))
            {
                RecordState();
            }
        }

        /// <summary>
        /// 界面上的一堆值收拢成一份状态。控件、动态复选框、位置算式都止步于此：
        /// 往下走的是域模型，不再随界面结构变。
        /// </summary>
        private ArmorStandState BuildState()
        {
            string nameJson = textStyleEditor is null || textStyleEditor.IsCurrentItemDefault ? "" : textStyleEditor.GetCurrentItemJson().Trim();

            return new ArmorStandState(
                PoseEditor.BuildPose(),
                BuildEquipment(),
                trimState,
                BuildFlags(),
                new NameState(nameJson, CustomNameVisible),
                ParseTags(TagList),
                (DisabledSlotsMask)(CannotPlaceOrReplaceSum | CannotTakeOrReplceSum | CannotPlaceSum));
        }

        /// <summary>装备直接取自状态。唯一真相就在 <c>equipment</c> 里，这里不再反解析任何文本。</summary>
        private EquipmentState BuildEquipment() => equipment;

        /// <summary>布尔开关按名字映射。名字与记录参数的对应关系只此一份，在 <see cref="EntityFlags"/> 里。</summary>
        private EntityFlags BuildFlags() => EntityFlags.From(BoolTypeNBT);

        /// <summary>
        /// 标签框给出的是一整段 <c>Tags:["a","b"],</c> 文本，这里拆回一个个标签。
        /// 写法由 <see cref="TagRichTextBox"/> 决定：标签里不允许出现裸引号。
        /// </summary>
        private static ImmutableArray<string> ParseTags(string fragment)
        {
            const string Head = "Tags:[";
            if (string.IsNullOrWhiteSpace(fragment))
            {
                return ImmutableArray<string>.Empty;
            }

            string text = fragment.Trim().TrimEnd(',');
            if (!text.StartsWith(Head, StringComparison.Ordinal) || !text.EndsWith(']'))
            {
                return ImmutableArray<string>.Empty;
            }

            string inner = text[Head.Length..^1];
            if (inner.Length == 0)
            {
                return ImmutableArray<string>.Empty;
            }

            ImmutableArray<string>.Builder builder = ImmutableArray.CreateBuilder<string>();
            foreach (string part in inner.Split("\",\""))
            {
                string tag = part.Trim('"');
                if (tag.Length > 0)
                {
                    builder.Add(tag);
                }
            }
            return builder.ToImmutable();
        }

        #endregion
        #region 装备行
        /// <summary>
        /// 装备页与纹饰页共用的一行：槽位、里面有什么、纹饰与合成后的图标。
        /// <para>
        /// 行是快照：状态一变就整份重建，行内不持有可变状态——界面不会出现
        /// "文字说换了、图标还是旧的那张"。
        /// </para>
        /// </summary>
        public sealed class EquipmentSlotRow
        {
            public EquipmentSlotRow(EquipmentSlot slot, string title, ItemStack item, ArmorTrim trim, ImageSource icon)
            {
                Slot = slot;
                Title = title;
                Item = item;
                Trim = trim;
                Icon = icon;
            }

            public EquipmentSlot Slot { get; }

            /// <summary>界面上的部位名：头部 / 身体 / 主手……</summary>
            public string Title { get; }

            public ItemStack Item { get; }

            /// <summary>这件装备上的纹饰；没有就是 <c>null</c>。</summary>
            public ArmorTrim Trim { get; }

            /// <summary>合成好的图标（本体 + 纹饰），缺图时是 <c>null</c>。</summary>
            public ImageSource Icon { get; }

            public bool HasItem => Item is not null;

            /// <summary>一行文字：物品 id，数量大于 1 时带上数量。</summary>
            public string ItemText => Item is null
                ? "空"
                : ShortId(Item.ItemId) + (Item.Count > 1 ? " ×" + Item.Count : "");

            public string TrimText => Trim?.Text ?? "";

            public Visibility IconVisibility => Icon is null ? Visibility.Collapsed : Visibility.Visible;

            public Visibility PlaceholderVisibility => Icon is null ? Visibility.Visible : Visibility.Collapsed;

            public Visibility TrimVisibility => Trim is null ? Visibility.Collapsed : Visibility.Visible;

            public Visibility ClearVisibility => HasItem ? Visibility.Visible : Visibility.Collapsed;

            private static string ShortId(string itemId)
            {
                return MinecraftId.StripNamespace(itemId);
            }
        }
        #endregion
        #endregion
    }
}
