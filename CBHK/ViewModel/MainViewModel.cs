using CBHK.CustomControl.Container;
using CBHK.CustomControl.VectorButton;
using CBHK.Domain;
using CBHK.Domain.DataContext;
using CBHK.Domain.Model;
using CBHK.Model.Constant;
using CBHK.Model.Data;
using CBHK.Utility;
using CBHK.Utility.Common;
using CBHK.Utility.Data.Mcdoc;
using CBHK.Utility.Visual;
using CBHK.Utility.Visual.MessageTip;
using CBHK.View.Common;
using CBHK.ViewModel.Common;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Prism.Ioc;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace CBHK.ViewModel
{
    public partial class MainViewModel : ObservableObject
    {
        #region Field
        private readonly IContainerProvider container;
        private readonly EnvironmentSettingsService settingsService;
        private RegistryDataService dataRegistry;
        private readonly Resource resource;
        /// <summary>语言切换时刷新展示文本；分类/排序的维度索引与筛选 ID 保持不变。</summary>
        private readonly IDisposable localizationSubscription;

        /// <summary>
        /// 注册表 JSON 体量很大（约 27 MB）：改成真正用到时再解析（版本分类/页面按需），
        /// 不在主窗体构造期同步解析，避免窗口出现前先卡一次。
        /// </summary>
        private RegistryDataService DataRegistry => dataRegistry ??= container.Resolve<RegistryDataService>();

        /// <summary>提示器要等窗口存在才建（AdornerLayer 挂在窗口上），构造期直接 new 会在启动阶段拿不到层。</summary>
        private MessagePopup messagePopup;
        private MessagePopup Messages => messagePopup ??= new MessagePopup(Application.Current?.MainWindow);
        private int categoryKindIndex;
        /// <summary>分类维度 → 标题、按钮工厂、过滤谓词。新增维度只往这里加一项。</summary>
        private readonly Dictionary<int, CategoryStrategy> categoryStrategies;
        /// <summary>当前分类维度下选中的过滤项；null/All 表示不筛选。</summary>
        private string selectedCategoryId;
        /// <summary>「全部」按钮的 Id，三个分类维度共用（版本维度也用它）。</summary>
        private const string AllCategoryId = "All";

        private static readonly LocalizedText AllCategoryText = LocalizedText.From("Data.Category.All", "全部");

        private sealed record CategoryStrategy(
            LocalizedText Title,
            Func<List<CategoryButtonModel>> CreateButtons,
            Func<GeneratorEntry, string, bool> Matches);

        private int sortKindIndex;
        /// <summary>排序维度 → 标题、排序键。新增排序只往这里加一项。</summary>
        private readonly List<SortStrategy> sortStrategies;
        /// <summary>
        /// 拼音比较走 zh-CN 文化序：ChinaPinyin 填了就是字段本身的字母序，没填时退回中文名也还是拼音序。
        /// </summary>
        private static readonly StringComparer PinyinComparer =
            StringComparer.Create(CultureInfo.GetCultureInfo("zh-CN"), ignoreCase: true);

        private sealed record SortStrategy(
            LocalizedText Title,
            Func<IEnumerable<GeneratorEntry>, IEnumerable<GeneratorEntry>> Order,
            string IconKey);

        private bool languageServerStartupTriggered;
        private bool startupFinished;
        private bool startupNoticeShown;
        private Color SkeletonLighterColor = new();
        private Color SkeletonDarkerColor = new();
        /// <summary>
        /// 窗体属性设置
        /// </summary>
        public EnvironmentSettings config = null;
        private Grid SkeletonGrid;
        private Grid GeneratorTable;
        private Grid InnerGeneratorTable = new();
        /// <summary>
        /// 初始化界面数据
        /// </summary>
        private IProgress<byte> InitUIDataProgress = null;
        #endregion

        #region Property
        [ObservableProperty]
        public WindowState windowState = WindowState.Normal;
        [ObservableProperty]
        private bool showInTaskBar = true;
        [ObservableProperty]
        private string searchString = string.Empty;
        [ObservableProperty]
        private ObservableCollection<CategoryButtonModel> categoryButtonList = [];
        [ObservableProperty]
        private string selectedCategoryTitle = string.Empty;
        [ObservableProperty]
        private string selectedSortTitle = string.Empty;
        [ObservableProperty]
        private Geometry selectedSortIcon;
        #endregion

        #region Method
        public MainViewModel(IContainerProvider Container, Resource Resource, EnvironmentSettingsService SettingsService)
        {
            container = Container;
            resource = Resource;
            settingsService = SettingsService;
            sortStrategies =
            [
                new(LocalizedText.From("Data.Sort.Default", "默认排序"), entries => entries, "UpArrow"),
                new(LocalizedText.From("Data.Sort.EnglishAscending", "按英文字母升序"), entries => entries.OrderBy(SortEnglish, StringComparer.OrdinalIgnoreCase), "UpArrow"),
                new(LocalizedText.From("Data.Sort.EnglishDescending", "按英文字母降序"), entries => entries.OrderByDescending(SortEnglish, StringComparer.OrdinalIgnoreCase), "DownArrow"),
                new(LocalizedText.From("Data.Sort.PinyinAscending", "按中文拼音升序"), entries => entries.OrderBy(SortPinyin, PinyinComparer), "UpArrow"),
                new(LocalizedText.From("Data.Sort.PinyinDescending", "按中文拼音降序"), entries => entries.OrderByDescending(SortPinyin, PinyinComparer), "DownArrow")
            ];
            categoryStrategies = new()
            {
                [0] = new(
                    LocalizedText.From("Data.CategoryTitle.Function", "按功能分类"),
                    () => BuildCategoryButtons(
                        (GeneratorCategory.Entity, "Creeper"),
                        (GeneratorCategory.Item, "Diamond"),
                        (GeneratorCategory.Resource, "ResourceChest"),
                        (GeneratorCategory.World, "World"),
                        (GeneratorCategory.Datapack, "Folder"),
                        (GeneratorCategory.Command, "Command")),
                    (entry, id) => HasAnyCategory(entry.FunctionCategory, id)),
                [1] = new(
                    LocalizedText.From("Data.CategoryTitle.Output", "按产出分类"),
                    () => BuildCategoryButtons(
                        (GeneratorCategory.Command, "Command"),
                        (GeneratorCategory.JsonFile, "JsonFile"),
                        (GeneratorCategory.NbtFile, "NBTFile")),
                    (entry, id) => HasAnyCategory(entry.OutputCategory, id)),
                [2] = new(LocalizedText.From("Data.CategoryTitle.Version", "按版本分类"), BuildVersionCategoryButtons, IsAvailableInVersion)
            };
            ShowCategoryButtons();
            ShowSortMode();
            localizationSubscription = LocalizationObserver.Subscribe(RefreshLocalization);
        }

        private void ShowCategoryButtons()
        {
            CategoryStrategy strategy = categoryStrategies[categoryKindIndex];
            SelectedCategoryTitle = strategy.Title.Resolve();
            selectedCategoryId = null;
            CategoryButtonList = new(strategy.CreateButtons());
            SyncCategoryButtonSelection();
            RebuildGeneratorButtons();
        }

        private void ShowSortMode()
        {
            SortStrategy strategy = sortStrategies[sortKindIndex];
            SelectedSortTitle = strategy.Title.Resolve();
            SelectedSortIcon = SortIcon(strategy.IconKey);
            RebuildGeneratorButtons();
        }

        /// <summary>
        /// 语言切换：只刷新展示文本。分类维度/排序维度索引、当前分类筛选 ID 都保持原值，
        /// 按钮按 ID 回填选中态，生成器按钮的稳定 Id 与过滤/排序语义不受影响。
        /// </summary>
        private void RefreshLocalization()
        {
            CategoryStrategy categoryStrategy = categoryStrategies[categoryKindIndex];
            SelectedCategoryTitle = categoryStrategy.Title.Resolve();
            CategoryButtonList = new(categoryStrategy.CreateButtons());
            SyncCategoryButtonSelection();
            SelectedSortTitle = sortStrategies[sortKindIndex].Title.Resolve();
            if (startupFinished)
            {
                RebuildGeneratorButtons(SearchString);
            }
        }

        /// <summary>
        /// ToggleButton 会自行翻转被点的那一项，所以过滤状态变化后要统一回写：
        /// 当前过滤项保持选中，其余项全部取消。没有具体过滤项时回到“全部”。
        /// </summary>
        private void SyncCategoryButtonSelection()
        {
            string targetId = string.IsNullOrEmpty(selectedCategoryId) ? AllCategoryId : selectedCategoryId;
            CategoryButtonModel selected = CategoryButtonList.FirstOrDefault(
                item => string.Equals(item.ID, targetId, StringComparison.Ordinal));
            foreach (CategoryButtonModel item in CategoryButtonList)
            {
                item.IsChecked = ReferenceEquals(item, selected);
            }
        }

        /// <summary>功能/产出两个维度共用「全部」按钮；其余按钮的 Id 就是枚举名。</summary>
        private static List<CategoryButtonModel> BuildCategoryButtons(params (GeneratorCategory Category, string IconKey)[] definitions)
            => [CreateCategoryButton(AllCategoryText, AllCategoryId, "Category"),
                .. definitions.Select(definition => CreateCategoryButton(CategoryText(definition.Category), definition.Category, definition.IconKey))];

        private static LocalizedText CategoryText(GeneratorCategory category)
            => EnumDisplayAdapter.CreateText(category, "Data.Category", includeTypeName: false);

        /// <summary>
        /// 版本按钮按“可用生成器集合完全相同”合并：连续且集合一致的版本显示成一个区间，
        /// 集合只覆盖一个版本的仍单独显示，避免 19 个版本按钮铺满分类栏。
        /// 区间的 ID 取区间内最低版本，过滤时用该版本判断即可（集合一致）。
        /// </summary>
        private List<CategoryButtonModel> BuildVersionCategoryButtons()
        {
            List<CategoryButtonModel> buttons = [CreateCategoryButton(AllCategoryText, AllCategoryId, "Version")];
            List<string> versions = [.. DataRegistry.Versions
                .Where(version => !string.IsNullOrWhiteSpace(version))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(version => version, Comparer<string>.Create(McdocAttributeRegistry.CompareVersions))];

            if (versions.Count == 0)
            {
                return buttons;
            }

            List<List<string>> groups = [];
            List<string> currentGroup = null;
            string currentSignature = null;
            foreach (string version in versions)
            {
                string signature = string.Join("|", GeneratorCatalog.Entries
                    .Where(entry => IsAvailableInVersion(entry, version))
                    .Select(entry => entry.Id));
                if (currentGroup is null || !string.Equals(signature, currentSignature, StringComparison.Ordinal))
                {
                    currentGroup = [];
                    groups.Add(currentGroup);
                    currentSignature = signature;
                }
                currentGroup.Add(version);
            }

            for (int i = groups.Count - 1; i >= 0; i--)
            {
                List<string> group = groups[i];
                string text = group.Count == 1 ? group[0] : group[0] + " – " + group[^1];
                buttons.Add(CreateCategoryButton(text, group[0], "Version"));
            }
            return buttons;
        }

        private static CategoryButtonModel CreateCategoryButton(LocalizedText text, string id, string iconKey)
            => new() { Text = text.Resolve(), ID = id, Icon = CategoryIcon(iconKey) };

        private static CategoryButtonModel CreateCategoryButton(string text, string id, string iconKey)
            => new() { Text = text, ID = id, Icon = CategoryIcon(iconKey) };

        private static CategoryButtonModel CreateCategoryButton(LocalizedText text, GeneratorCategory category, string iconKey)
            => CreateCategoryButton(text, category.ToString(), iconKey);

        /// <summary>入口挂了多个类别时，任一类别的按钮都该列出它（魔咒既在资源下也在数据包下）。</summary>
        private static bool HasAnyCategory(GeneratorCategory categories, string categoryId)
            => Enum.TryParse(categoryId, out GeneratorCategory filter)
                && (categories & filter) != GeneratorCategory.None;

        /// <summary>英文单词没填时退回入口 Id（本身就是英文），空值不会全挤到最前面。</summary>
        private static string SortEnglish(GeneratorEntry entry)
            => string.IsNullOrWhiteSpace(entry.EnglishWord) ? entry.Id : entry.EnglishWord;

        /// <summary>拼音没填时退回中文名，配合 zh-CN 文化序仍是拼音序。</summary>
        private static string SortPinyin(GeneratorEntry entry)
            => string.IsNullOrWhiteSpace(entry.ChinaPinyin) ? entry.Name : entry.ChinaPinyin;

        private static ImageSource CategoryIcon(string key)
            => Application.Current?.TryFindResource(key) as ImageSource;

        private static Geometry SortIcon(string key)
            => Application.Current?.TryFindResource(key) as Geometry;

        /// <summary>
        /// 按当前分类/版本重建生成器面板。分类切换和 mcdoc 索引就绪都会走到这里，
        /// 所以必须先清空旧的 RowDefinition/按钮，不能像原来那样只追加一次。
        /// <paramref name="searchText">搜索文本</paramref>
        /// </summary>
        private void RebuildGeneratorButtons(string searchText = "")
        {
            if (GeneratorTable is null)
            {
                return;
            }

            if (!GeneratorTable.Children.Contains(InnerGeneratorTable))
            {
                GeneratorTable.Children.Add(InnerGeneratorTable);
            }

            InnerGeneratorTable.Children.Clear();
            InnerGeneratorTable.RowDefinitions.Clear();
            InnerGeneratorTable.ColumnDefinitions.Clear();
            for (int i = 0; i < 4; i++)
            {
                InnerGeneratorTable.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(1, GridUnitType.Star) });
            }

            DistributorGenerator generatorFunction = container.Resolve<DistributorGenerator>();
            int rowIndex = 0;
            int columnIndex = 0;

            IEnumerable<GeneratorEntry> entries = GeneratorCatalog.Entries.Where(MatchesSelectedCategory);
            foreach (GeneratorEntry entry in sortStrategies[sortKindIndex].Order(entries))
            {
                string displayName = entry.DisplayName;
                if (!string.IsNullOrEmpty(searchText)
                    && !entry.Name.StartsWith(searchText, StringComparison.OrdinalIgnoreCase)
                    && !entry.Id.StartsWith(searchText, StringComparison.OrdinalIgnoreCase)
                    && !displayName.StartsWith(searchText, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (columnIndex == 0)
                {
                    InnerGeneratorTable.RowDefinitions.Add(new RowDefinition() { Height = new GridLength(80, GridUnitType.Pixel) });
                }

                GeneratorVectorButton button = new()
                {
                    Style = Application.Current.Resources["GeneratorVectorButtonStyle"] as Style,
                    Title = displayName,
                    SubTitle = entry.Id
                };
                button.Icon = resource.GetGeneratorIcon(entry.Id);
                button.Command = generatorFunction.GetGeneratorClickCommand(entry.Id);

                InnerGeneratorTable.Children.Add(button);
                Grid.SetRow(button, rowIndex);
                Grid.SetColumn(button, columnIndex);

                columnIndex++;
                if (columnIndex == InnerGeneratorTable.ColumnDefinitions.Count)
                {
                    columnIndex = 0;
                    rowIndex++;
                }
            }
        }

        private bool MatchesSelectedCategory(GeneratorEntry entry)
        {
            if (string.IsNullOrEmpty(selectedCategoryId) || string.Equals(selectedCategoryId, AllCategoryId, StringComparison.Ordinal))
            {
                return true;
            }

            return categoryStrategies[categoryKindIndex].Matches(entry, selectedCategoryId);
        }

        private bool IsAvailableInVersion(GeneratorEntry entry, string version)
        {
            (string since, string until) = ResolveEntryVersionRange(entry);
            return McdocVersionRange.Contains(version, since, until);
        }

        /// <summary>
        /// 入口的版本区间。优先用 GeneratorCatalog 上的静态 since/until：主页启动时 mcdoc 索引可能还没就绪，
        /// 而且部分入口的 dispatch 不在 minecraft:resource 下。没有静态元数据时才退回 mcdoc 索引。
        /// since 是包含下限，until 是排除上限；都取不到时返回 (null, null) 并按所有版本可用处理。
        /// </summary>
        private (string Since, string Until) ResolveEntryVersionRange(GeneratorEntry entry)
        {
            if (!string.IsNullOrEmpty(entry.SinceVersion) || !string.IsNullOrEmpty(entry.UntilVersion))
            {
                return (entry.SinceVersion, entry.UntilVersion);
            }

            if (string.IsNullOrEmpty(entry.McdocEntryId) || resource?.McdocTypes is null)
            {
                return (null, null);
            }

            McdocType root = McdocHelpers.GetRootType(entry.McdocEntryId);
            if (root is null || root.Kind != McdocTypeKind.Dispatcher)
            {
                return (null, null);
            }

            string index = root.Indices?.FirstOrDefault(item => item is { Kind: McdocIndexKind.Static })?.Value;
            if (string.IsNullOrEmpty(index))
            {
                return (null, null);
            }

            IReadOnlyDictionary<string, McdocType> members = resource.McdocTypes.GetDispatcherMembers(root.Registry, null);
            if (members is null || !members.TryGetValue(index, out McdocType member) || member?.Attributes is null)
            {
                return (null, null);
            }

            return McdocVersionRange.FromAttributes(member.Attributes);
        }


        /// <summary>
        /// 发布版在后台把语言服务器拉起来（Debug 保持惰性启动，免得每次调试都多拉一个进程）。
        /// </summary>
        private void StartLanguageServerInBackground()
        {
            if (languageServerStartupTriggered)
            {
                return;
            }
            languageServerStartupTriggered = true;
            _ = System.Threading.Tasks.Task.Run(() =>
            {
                MinecraftLanguageServerStatus status = MinecraftLanguageServerHost.Shared.EnsureRunning(
                    AppDomain.CurrentDomain.BaseDirectory, TimeSpan.FromSeconds(15));
                if (status.IsRunning)
                {
                    return;
                }
                Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                    Messages.PushMessage(new GeneratorMessage()
                    {
                        MessageBrush = Brushes.Red,
                        SubMessage = "启动失败",
                        Message = "语言服务器不可用：" + status.Reason,
                        SubMessageBrush = Brushes.Gray
                    })));
            });
        }

        /// <summary>
        /// 收起骨架屏。索引可能极快结束（语言服务器不可用时 40ms 就返回），
        /// 那时视图的 Loaded 还没跑，SkeletonGrid/GeneratorTable 还是 null —— 直接解引用会在 async void 回调里
        /// 抛未处理异常把应用打死。所以这里只记状态，真正收起由两个 Loaded 回调补。
        /// </summary>
        private void StopSkeletonScreen()
        {
            startupFinished = true;
            TryFinishSkeleton();
        }

        private void TryFinishSkeleton()
        {
            if (!startupFinished || SkeletonGrid is null || GeneratorTable is null)
            {
                return;
            }
            SkeletonGrid.Visibility = Visibility.Collapsed;
            GeneratorTable.Visibility = Visibility.Visible;
            ShowStartupNotice();
        }

        private void ShowStartupNotice()
        {
            if (startupNoticeShown || config is null)
            {
                return;
            }
            startupNoticeShown = true;
            if (!bool.TryParse(config.ShowNotice, out bool showNotice) || !showNotice)
            {
                return;
            }
            NoticeToUsersView noticeToUsers = container.Resolve<NoticeToUsersView>();
            noticeToUsers.Topmost = true;
            NoticeToUsersViewModel notichViewModel = noticeToUsers.DataContext as NoticeToUsersViewModel;
            if (noticeToUsers.ShowDialog().Value)
            {
                config.ShowNotice = (!notichViewModel.DonotShowNextTime).ToString();
            }
        }

        /// <summary>
        /// 读取启动器配置
        /// </summary>
        private void ReadDataSource() => InitUIDataProgress.Report(0);

        /// <summary>
        /// 按当前的 CommonBackground 重算骨架屏两档颜色并重挂动画。
        /// 颜色是代码算出来的（不是 DynamicResource），所以主题变化时只能主动重算。
        /// </summary>
        private void RefreshSkeletonColors()
        {
            if (SkeletonGrid is null
                || Application.Current.Resources[Theme.CommonBackground] is not SolidColorBrush commonBackgroundBrush)
            {
                return;
            }

            SkeletonDarkerColor = ColorTool.Darken(commonBackgroundBrush.Color, 0.4f);
            SkeletonLighterColor = ColorTool.Lighten(commonBackgroundBrush.Color, 0.4f);

            for (int i = 0; i < SkeletonGrid.Children.Count; i++)
            {
                if (SkeletonGrid.Children[i] is not Rectangle rectangle)
                {
                    continue;
                }

                if (rectangle.Uid == "SkeletonBlock")
                {
                    rectangle.ApplyBreathAnimation(SkeletonLighterColor, SkeletonDarkerColor, new Duration(TimeSpan.FromSeconds(0.5)));
                }
                else if (rectangle.Uid == "SkeletonLine")
                {
                    rectangle.ApplySweepAnimation(SkeletonLighterColor, SkeletonDarkerColor, new Duration(TimeSpan.FromSeconds(0.5)));
                }
            }
        }
        #endregion

        #region Event
        /// <summary>
        /// 载入窗体内容
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        [RelayCommand]
        private void MainWindowLoaded()
        {
#if !DEBUG
            StartLanguageServerInBackground();
#endif

            #region 处理界面
            InitUIDataProgress = new Progress<byte>(async (number) =>
            {
                try
                {
                    // Init 内部自带语言服务器拉起、单文档记账与总预算；这里只保证启动流程一定往下走
                    await resource.Init();
                }
                catch (Exception error)
                {
                    System.Diagnostics.Debug.WriteLine("mcdoc 索引失败：" + error);
                }
                finally
                {
                    StopSkeletonScreen();
                }

                #region 加载用户数据
                //if (File.Exists(AppDomain.CurrentDomain.BaseDirectory + @"Resource\UserHead.png"))
                //{
                //    UserHead = new BitmapImage(new Uri(AppDomain.CurrentDomain.BaseDirectory + @"Resource\UserHead.png", UriKind.RelativeOrAbsolute));
                //}
                //if (UserData.TryGetValue("UserID", out string userID))
                //    UserID = userID;
                //if (UserData.TryGetValue("Description", out string Description))
                //    UserDescription = Description;
                //if (File.Exists(AppDomain.CurrentDomain.BaseDirectory + @"Resource\UserBackground.png"))
                //    UserBackground = new BitmapImage(new Uri(AppDomain.CurrentDomain.BaseDirectory + @"Resource\UserBackground.png"));
                #endregion

                #region 载入生成器按钮
                RebuildGeneratorButtons();
                #endregion

                // 主页已经可见：mcdoc 索引在后台构建，完成后只刷新依赖它的版本分类
                try
                {
                    await RefreshAfterMcdocIndexAsync();
                }
                catch (Exception error)
                {
                    System.Diagnostics.Debug.WriteLine("mcdoc 索引刷新失败：" + error);
                }
            });
            #endregion

            ReadDataSource();
        }

        /// <summary>
        /// 等窗口首帧空闲后再启动 mcdoc 索引，避免和 WPF 初始化/渲染抢 CPU；
        /// 索引到位后版本分类依赖的 since/until 才完整，此时只重建当前正显示的版本分类。
        /// </summary>
        private async System.Threading.Tasks.Task RefreshAfterMcdocIndexAsync()
        {
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            await resource.EnsureMcdocIndexAsync();
            if (categoryKindIndex != 2)
            {
                return;
            }

            string previousSelection = selectedCategoryId;
            CategoryStrategy strategy = categoryStrategies[categoryKindIndex];
            SelectedCategoryTitle = strategy.Title.Resolve();
            CategoryButtonList = new(strategy.CreateButtons());
            if (!string.IsNullOrEmpty(previousSelection)
                && !string.Equals(previousSelection, AllCategoryId, StringComparison.Ordinal)
                && !CategoryButtonList.Any(item => string.Equals(item.ID, previousSelection, StringComparison.Ordinal)))
            {
                selectedCategoryId = null;
            }
            SyncCategoryButtonSelection();
            RebuildGeneratorButtons();
        }

        /// <summary>
        /// 关窗时把本进程内改过的设置写回 Configuration.json 的 Environment 段。
        /// </summary>
        [RelayCommand]
        private void MainWindowClosing()
        {
            settingsService.Save(settingsService.Current);
            // 语言服务器进程不在这里关：MinecraftLanguageServerHost 注册了 ProcessExit/DomainUnload，
            // 只回收"本进程起的那个实例"，用户手工起的不会被误杀。
        }

        [RelayCommand]
        private void MainWindowActivated(object sender)
        {
            var window = sender as VectorWindow;
            config = settingsService.Current;
            // 配置里可能是空串或旧版本留下的未知名字：解析不出来就保留窗口当前外观。
            // 直接把 null 交给 Enum.Parse 会抛 ArgumentNullException，窗口在第一帧就没了。
            if (Enum.TryParse(config.ThemeType, out WindowThemeType themeType))
            {
                // 赋值会同步触发 OnThemeType_Changed → ApplyNewTheme，CustomTheme.xaml 此时已合并，
                // 所以紧接着把设置里存的自定义配色写进去即可
                window.ThemeType = themeType;
                if (themeType is WindowThemeType.Custom)
                {
                    ThemeManager.TryApplyCustomColors(config.CustomForeground, config.CustomBackground);
                }
            }
            if (Enum.TryParse(config.VisualType, out WindowVisualType visualType))
            {
                window.VisualType = visualType;
            }
            if (Enum.TryParse(config.CornerPreferenceType, out WindowCornerPreference cornerPreference))
            {
                window.CornerPreference = cornerPreference;
            }

            // 窗体背景色跟主题无关（它定义在一直合并着的 Visual.xaml 里），所以不看 ThemeType，直接还原
            if (ThemeManager.TryParseColor(config.CustomWindowBackground, out Color windowBackground))
            {
                ThemeManager.ApplyCustomWindowBackground(windowBackground);
            }

            // 主题字典一旦被重建（子窗体激活会抄主窗体的 ThemeType 并触发 ApplyNewTheme），
            // 写进 CustomTheme.xaml 的自定义配色就没了；这里跟着补回去。
            ThemeManager.ThemeChanged -= RestoreCustomColors;
            ThemeManager.ThemeChanged += RestoreCustomColors;
        }

        /// <summary>
        /// 主题字典被重建后，把设置里的自定义前景/背景重新写进新的 CustomTheme.xaml。
        /// 当前不是 Custom 主题时 ApplyCustomColors 自己会返回 false，不用额外判断。
        /// </summary>
        private void RestoreCustomColors()
        {
            if (config is null || !string.Equals(config.ThemeType, nameof(WindowThemeType.Custom), StringComparison.Ordinal))
            {
                return;
            }

            ThemeManager.TryApplyCustomColors(config.CustomForeground, config.CustomBackground);
        }

        [RelayCommand]
        private void GeneratorTableLoaded(object sender)
        {
            GeneratorTable = sender as Grid;
            if (GeneratorTable is null)
            {
                return;
            }
            // 启动阶段骨架屏还盖在上面，先不在 UI 线程批量建 25 个按钮和图标；
            // 等 resource.Init() 完成收起骨架屏后再由 MainWindowLoaded 统一重建，避免骨架动画掉帧。
            if (startupFinished)
            {
                RebuildGeneratorButtons();
            }
            TryFinishSkeleton();
        }

        [RelayCommand]
        private void SkeletonGridLoaded(object sender)
        {
            SkeletonGrid = sender as Grid;
            TryFinishSkeleton();

            // Loaded 早于主题应用（MainWindowActivated 要等 Activated），所以不能只算一次：
            // 主题换了必须重算，否则骨架屏会一直停在 App.xaml 里默认那套颜色上。
            ThemeManager.ThemeChanged -= RefreshSkeletonColors;
            ThemeManager.ThemeChanged += RefreshSkeletonColors;
            RefreshSkeletonColors();
        }

        /// <summary>
        /// 搜索生成器
        /// </summary>
        [RelayCommand]
        private void SearchGenerator()
        {
            RebuildGeneratorButtons(SearchString);
        }

        /// <summary>
        /// 清空搜索文本
        /// </summary>
        [RelayCommand]
        private void ClearSearch()
        {
            SearchString = string.Empty;
            RebuildGeneratorButtons();
        }

        [RelayCommand]
        private void SwitchCategoryList()
        {
            categoryKindIndex = (categoryKindIndex + 1) % categoryStrategies.Count;
            ShowCategoryButtons();
        }

        [RelayCommand]
        private void SwitchSortList()
        {
            sortKindIndex = (sortKindIndex + 1) % sortStrategies.Count;
            ShowSortMode();
        }

        [RelayCommand]
        private void SwitchCategory(CategoryButtonModel model)
        {
            if (model?.ID is null)
            {
                return;
            }

            // 再点一次当前项等于取消过滤，省掉一个额外的“全部”状态。
            selectedCategoryId = string.Equals(model.ID, AllCategoryId, StringComparison.Ordinal)
                || string.Equals(selectedCategoryId, model.ID, StringComparison.Ordinal)
                ? null
                : model.ID;
            SyncCategoryButtonSelection();
            RebuildGeneratorButtons();
        }
        #endregion
    }
}
