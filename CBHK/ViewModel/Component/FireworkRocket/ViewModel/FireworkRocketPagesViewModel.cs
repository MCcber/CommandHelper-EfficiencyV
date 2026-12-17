using CBHK.CustomControl.Input;
using CBHK.CustomControl.VectorButton;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Interface.Visual;
using CBHK.Model.Constant;
using CBHK.Model.Data;
using CBHK.Model.Generator.FireworkRokect;
using CBHK.Utility.Visual.MessageTip;
using CBHK.View;
using CBHK.ViewModel.Component.FireworkRocket.Event;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using Prism.Events;
using Prism.Ioc;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CBHK.ViewModel.Component.FireworkRocket
{
    public partial class FireworkRocketPageViewModel(IContainerProvider container, IEventAggregator eventAggregator, Resource Resource) : ObservableObject, IPageViewModel
    {
        #region Field
        private bool stateLock = false;
        /// <summary>
        /// 存储生成结果
        /// </summary>
        public string Result = "";
        /// <summary>
        /// 本生成器的图标路径
        /// </summary>
        string iconPath = "pack://application:,,,/CBHK;component/Resource/Common/Image/SpawnerIcon/IconFirework.png";
        /// <summary>
        /// 淡入和淡出的粒子数量
        /// </summary>
        public int ParticleCount = 220;
        UniformGrid StructureColorGrid = null;
        private IContainerProvider container = container;
        private IEventAggregator eventAggregator = eventAggregator;
        private VectorColorPicker colorPicker = null;
        private LinearGradientBrush diagonalBrush = new();
        private bool importApplied = false;
        private bool diagonalBrushReady = false;

        #region 淡入淡出滚动视图引用
        ScrollViewer mainScrollViewer = null;
        ScrollViewer fadeScrollViewer = null;
        #endregion

        #endregion

        #region Property
        /// <summary>
        /// 已选版本
        /// </summary>
        [ObservableProperty]
        private ObservableCollection<VectorTextComboBoxItem> versionSource = [
            new VectorTextComboBoxItem() { Text = "1.20.5" },
            new VectorTextComboBoxItem() { Text = "1.20.2" },
            new VectorTextComboBoxItem() { Text = "1.12.0" }
            ];

        /// <summary>
        /// 版本数据源
        /// </summary>
        [ObservableProperty]
        private VectorTextComboBoxItem selectedVersion = new() { Text = "1.20.5" };

        /// <summary>
        /// 形状数据源
        /// </summary>
        [ObservableProperty]
        private ObservableCollection<VectorTextComboBoxItem> shapeList = [.. FireworkConfig.ShapeLabels.Select(label => new VectorTextComboBoxItem() { Text = label })];

        /// <summary>
        /// 给予烟花
        /// </summary>
        [ObservableProperty]
        private bool give = true;
        /// <summary>
        /// 召唤烟花
        /// </summary>
        [ObservableProperty]
        private bool summon = false;

        /// <summary>
        /// 生成烟火之星
        /// </summary>
        [ObservableProperty]
        private bool generatorFireStar = false;
        /// <summary>
        /// 生成烟花火箭
        /// </summary>
        [ObservableProperty]
        private bool generatorFireWork = true;

        /// <summary>
        /// 是否展示生成结果
        /// </summary>
        [ObservableProperty]
        private bool showGeneratorResult = false;

        /// <summary>
        /// 导入模式
        /// </summary>
        public bool ImportMode { get; set; } = false;
        /// <summary>
        /// 导入的命令所属的游戏版本（与 VersionSource 的项对应），空串表示不切换版本
        /// </summary>
        public string ImportVersion { get; set; } = "";
        /// <summary>
        /// 外部文件路径
        /// </summary>
        public string ExternFilePath { get; set; } = "";
        /// <summary>
        /// 闪烁
        /// </summary>
        [ObservableProperty]
        private bool flicker = false;
        /// <summary>
        /// 拖尾
        /// </summary>
        [ObservableProperty]
        private bool trail = false;
        /// <summary>
        /// 时长
        /// </summary>
        [ObservableProperty]
        private double duration = 1;

        #region 已飞行刻数
        [ObservableProperty]
        private double life = 0;
        #endregion

        #region 发射时长
        [ObservableProperty]
        private double lifeTime = 20;
        #endregion

        #region 按角度飞出
        /// <summary>
        /// 按角度飞出
        /// </summary>
        [ObservableProperty]
        public bool flyAngle = false;
        #endregion

        #region 点/连续(模式切换)
        private bool selectedModeLock = true;
        private bool pointMode = true;
        public bool PointMode
        {
            get => pointMode;
            set
            {
                SetProperty(ref pointMode, value);
                if (selectedModeLock)
                {
                    selectedModeLock = false;
                    ContinuousMode = !pointMode;
                    selectedModeLock = true;
                }
            }
        }

        private bool continuousMode = false;
        public bool ContinuousMode
        {
            get => continuousMode;
            set
            {
                SetProperty(ref continuousMode, value);
                if (selectedModeLock)
                {
                    selectedModeLock = false;
                    PointMode = !continuousMode;
                    selectedModeLock = true;
                }
            }
        }
        #endregion

        #region 已选择颜色
        private Color selectedColor = (Color)ColorConverter.ConvertFromString("#FF0000");
        public Color SelectedColor
        {
            get => selectedColor;
            set
            {
                SetProperty(ref selectedColor, value);
                if (ContinuousMode)
                {
                    if (AddInMain)
                    {
                        AddColorMember(new SolidColorBrush(selectedColor),"Main");
                    }
                    if(AddInFade)
                    {
                        AddColorMember(new SolidColorBrush(selectedColor), "Fade");
                    }
                }
            }
        }
        #endregion

        #region 最终形状数据
        /// <summary>
        /// 已选择的形状
        /// </summary>
        [ObservableProperty]
        private int selectedShape = 0;
        #endregion

        #region 主颜色库与备选颜色库
        [ObservableProperty]
        private ObservableCollection<Border> mainColorList = [];
        [ObservableProperty]
        private ObservableCollection<Border> fadeColorList = [];

        private static Color GetBorderColor(Border item) => (item.Background as SolidColorBrush)?.Color ?? Colors.Black;
        #endregion

        #region 加入淡入或淡出
        [ObservableProperty]
        private bool addInMain = true;
        [ObservableProperty]
        private bool addInFade = false;
        #endregion

        #region 滚轮缩放倍率
        private double viewScale = 0;
        private double ViewScale
        {
            get => viewScale;
            set
            {
                viewScale = value;
                if (viewScale < 0.1)
                {
                    viewScale = 0.1;
                }
                if (viewScale > 2)
                {
                    viewScale = 2;
                }
            }
        }
        #endregion

        /// <summary>
        /// 外部数据
        /// </summary>
        public JObject ExternallyReadEntityData { get; set; }
        /// <summary>
        /// 预览效果的粒子集合
        /// </summary>
        public List<ModelVisual3D> Particles { get; set; } = [];
        public MessagePopup MessagePopup { get; set; }
        #endregion

        #region Method
        private void AddColorMember(SolidColorBrush brush,string AddTarget)
        {
            ObservableCollection<Border> targetList = AddTarget == "Main" ? MainColorList : FadeColorList;
            if (brush is null || targetList.Count >= ParticleCount || targetList.Any(item => GetBorderColor(item) == brush.Color))
            {
                return;
            }
            Border border = new()
            {
                Background = brush,
                Width = 25,
                Uid = AddTarget
            };
            border.MouseEnter += (sender,e) =>
            {
                if(sender is Border currentBorder)
                {
                    currentBorder.BorderBrush = diagonalBrush;
                    currentBorder.BorderThickness = new(3);
                }
            };
            border.MouseLeave += (sender, e) =>
            {
                if (sender is Border currentBorder)
                {
                    currentBorder.BorderThickness = new(0);
                }
            };
            border.MouseRightButtonUp += DeleteColorMouseRightButtonUp;
            ToolTipService.SetInitialShowDelay(border,0);
            ToolTipService.SetBetweenShowDelay(border, 0);
            border.ToolTip = "右击删除";

            targetList.Add(border);
        }
        #endregion

        #region Event
        /// <summary>
        /// 载入时读取外部数据
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void FireworkRocket_Loaded(object sender,RoutedEventArgs e)
        {
            if (sender is Control control && MessagePopup is null)
            {
                Window window = Window.GetWindow(control);
                if (window is not null)
                {
                    MessagePopup = new(window);
                }
            }
            if (!diagonalBrushReady)
            {
                diagonalBrush.StartPoint = new Point(0, 0);
                diagonalBrush.EndPoint = new Point(1, 1);
                diagonalBrush.GradientStops.Add(new GradientStop(Colors.Red, 0.0));
                diagonalBrush.GradientStops.Add(new GradientStop(Colors.Orange, 0.16));
                diagonalBrush.GradientStops.Add(new GradientStop(Colors.Yellow, 0.33));
                diagonalBrush.GradientStops.Add(new GradientStop(Colors.Green, 0.5));
                diagonalBrush.GradientStops.Add(new GradientStop(Colors.Cyan, 0.66));
                diagonalBrush.GradientStops.Add(new GradientStop(Colors.Blue, 0.83));
                diagonalBrush.GradientStops.Add(new GradientStop(Colors.Purple, 1.0));
                diagonalBrushReady = true;
            }
        }

        /// <summary>解析外部导入数据，只执行一次</summary>
        public void ApplyImport()
        {
            if (!ImportMode || importApplied)
            {
                return;
            }
            importApplied = true;
            ImportMode = false;
                JObject root = ExternallyReadEntityData;
                if (root is null)
                {
                    return;
                }

                JToken SelectToken(params string[] paths)
                {
                    foreach (string path in paths)
                    {
                        JToken token = root.SelectToken(path);
                        if (token is not null && token.Type != JTokenType.Null)
                        {
                            return token;
                        }
                    }
                    return null;
                }

                // 1.20.5+ 的组件在物品 NBT 的 components 里（召唤），或者就是解析出来的根本身（give 方括号里的组件值）
                JToken GetComponent(string componentId)
                {
                    string shortId = componentId.StartsWith("minecraft:") ? componentId["minecraft:".Length..] : componentId;
                    foreach (string prefix in new[] { "", "Item.", "FireworksItem.", "itemView." })
                    {
                        JToken components = prefix.Length == 0 ? root["components"] : root.SelectToken(prefix + "components");
                        if (components is JObject bag)
                        {
                            JToken value = bag[componentId] ?? bag[shortId];
                            if (value is not null && value.Type != JTokenType.Null)
                            {
                                return value;
                            }
                        }
                    }
                    return null;
                }

                // 1.13–1.20.4 的旧 NBT 写法
                JObject starData = SelectToken("Explosion", "Item.tag.Explosion", "itemView.tag.Explosion") as JObject;
                JObject rocketData = SelectToken("Fireworks", "Item.tag.Fireworks", "FireworksItem.tag.Fireworks", "itemView.tag.Fireworks", "itemView.Fireworks") as JObject;

                // 1.20.5+ 的组件写法
                starData ??= GetComponent("minecraft:firework_explosion") as JObject;
                rocketData ??= GetComponent("minecraft:fireworks") as JObject;

                if (starData is null && rocketData is null)
                {
                    if (root["explosions"] is not null || root["Explosions"] is not null || root["flight_duration"] is not null || root["Flight"] is not null)
                    {
                        rocketData = root;
                    }
                    else if (root["shape"] is not null || root["Type"] is not null)
                    {
                        starData = root;
                    }
                }

                GeneratorFireStar = starData is not null && rocketData is null;

                JObject explosion = null;
                JToken flight = null;
                if (!GeneratorFireStar)
                {
                    JArray explosions = (rocketData?["explosions"] ?? rocketData?["Explosions"]) as JArray;
                    if (explosions is { Count: > 0 })
                    {
                        explosion = explosions[0] as JObject;
                    }
                    flight = rocketData?["flight_duration"] ?? rocketData?["Flight"] ?? SelectToken("Flight", "itemView.Flight");
                }
                else
                {
                    explosion = starData;
                }

                JArray colors = (explosion?["colors"] ?? explosion?["Colors"]) as JArray;
                JArray fadeColors = (explosion?["fade_colors"] ?? explosion?["FadeColors"] ?? explosion?["FadeColorList"]) as JArray;
                JToken flicker = explosion?["has_twinkle"] ?? explosion?["Flicker"];
                JToken trail = explosion?["has_trail"] ?? explosion?["Trail"];
                JToken type = explosion?["shape"] ?? explosion?["Type"];
                JToken life = SelectToken("Life", "itemView.Life");
                JToken lifeTime = SelectToken("LifeTime", "itemView.LifeTime");
                JToken shotAtAngle = SelectToken("ShotAtAngle", "itemView.ShotAtAngle");

                #region 添加主淡入颜色和淡出颜色集合
                if (colors is not null)
                {
                    foreach (JValue item in colors.Cast<JValue>())
                    {
                        int rgb = (int)(item.Value<long>() & 0xFFFFFF);
                        AddColorMember(new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)), "Main");
                    }
                }
                if (fadeColors is not null)
                {
                    foreach (JValue item in fadeColors.Cast<JValue>())
                    {
                        int rgb = (int)(item.Value<long>() & 0xFFFFFF);
                        AddColorMember(new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)), "Fade");
                    }
                }
                #endregion

                #region 设置剩余数据
                if (flight is not null && TryParseNumber(flight, out double flightValue))
                {
                    Duration = FireworkConfig.NormalizeDuration(flightValue);
                }
                if (flicker is not null)
                {
                    Flicker = IsTrue(flicker);
                }
                if (trail is not null)
                {
                    Trail = IsTrue(trail);
                }
                if (type is not null)
                {
                    string typeText = type.ToString();
                    int shapeIndex = FireworkCommandBuilder.FindShapeIndex(typeText);
                    if (shapeIndex < 0 && !int.TryParse(typeText, NumberStyles.Integer, CultureInfo.InvariantCulture, out shapeIndex))
                    {
                        shapeIndex = 0;
                    }
                    SelectedShape = FireworkConfig.NormalizeShape(shapeIndex);
                }

                if (!Give)
                {
                    if (life is not null && TryParseNumber(life, out double lifeValue))
                    {
                        Life = FireworkConfig.NormalizeCount(lifeValue);
                    }
                    if (lifeTime is not null && TryParseNumber(lifeTime, out double lifeTimeValue))
                    {
                        LifeTime = FireworkConfig.NormalizeCount(lifeTimeValue);
                    }
                    if (shotAtAngle is not null)
                    {
                        FlyAngle = IsTrue(shotAtAngle);
                    }
                }
                #endregion
        }

        private static bool TryParseNumber(JToken token, out double value) =>
            double.TryParse(token.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || double.TryParse(token.ToString(), NumberStyles.Float, CultureInfo.CurrentCulture, out value);

        private static bool IsTrue(JToken token)
        {
            string text = token.ToString();
            return text == "1" || text.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 预览当前分页的烟花爆炸效果
        /// </summary>
        [RelayCommand]
        public void PreviewEffect()
        {
            FireworkExplosionDataContext context = new()
            {
                Shape = (FireworkExplosionShape)SelectedShape,
                Duration = Duration,
                ParticleCount = ParticleCount,
                Flicker = Flicker,
                Trail = Trail,
                MainColorList = [.. MainColorList.Select(GetBorderColor)],
                FadeColorList = [.. FadeColorList.Select(GetBorderColor)]
            };

            //窗口的创建、数据上下文和复用都在 View 层的 FireworkPreviewPresenter 里
            eventAggregator.GetEvent<FireworkPreviewRequestedEvent>().Publish(context);
        }

        /// <summary>
        /// 载入结构色
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void StructureColor_Loaded(object sender,RoutedEventArgs e)
        {
            if(StructureColorGrid is not null)
            {
                return;
            }
            StructureColorGrid = sender as UniformGrid;
            if (StructureColorGrid is null)
            {
                return;
            }
            foreach (KeyValuePair<string, string> item in FireworkConfig.Colors)
            {
                string colorName = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(item.Value.Replace('_', ' ')).Replace(" ", "");
                SolidColorBrush backgroundBrush = new((Color)ColorConverter.ConvertFromString(item.Key));
                VectorTextButton button = new()
                {
                    IsManualBackground = true,
                    Background = backgroundBrush,
                    SnapsToDevicePixels = true,
                    Height = 40,
                    OriginBottomHeight = 4,
                    UseLayoutRounding = true,
                    Tag = item.Key,
                    Text = colorName,
                    Style = Application.Current.Resources["VectorTextButtonStyle"] as Style
                };
                button.Click += StructureColor_Clicked;
                RenderOptions.SetBitmapScalingMode(button, BitmapScalingMode.NearestNeighbor);
                RenderOptions.SetClearTypeHint(button, ClearTypeHint.Enabled);
                ToolTipService.SetShowDuration(button, 1000);
                ToolTipService.SetInitialShowDelay(button, 0);
                StructureColorGrid.Children.Add(button);
            }
        }

        /// <summary>
        /// 载入淡入颜色滚动视图引用
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void MainColorGridScrollViewer_Loaded(object sender, RoutedEventArgs e) => mainScrollViewer = sender as ScrollViewer;

        /// <summary>
        /// 载入淡出颜色滚动视图引用
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void FadeColorGridScrollViewer_Loaded(object sender, RoutedEventArgs e) => fadeScrollViewer = sender as ScrollViewer;

        /// <summary>
        /// 为拾色器的矩形选择面板订阅左击抬起事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void ColorPicker_Loaded(object sender, RoutedEventArgs e)
        {
            colorPicker = sender as VectorColorPicker;
            if (colorPicker is null)
            {
                return;
            }
            colorPicker.SelectedColorChanged -= ColorPickers_PreviewMouseLeftButtonUp;
            colorPicker.SelectedColorChanged += ColorPickers_PreviewMouseLeftButtonUp;
        }

        protected override void OnPropertyChanged(PropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            switch (e.PropertyName)
            {
                case "Summon":
                    {
                        if (!stateLock)
                        {
                            stateLock = true;
                            Give = !Summon;
                            stateLock = false;
                        }
                        break;
                    }
                case "Give":
                    {
                        if (!stateLock)
                        {
                            stateLock = true;
                            Summon = !Give;
                            stateLock = false;
                        }
                        break;
                    }
                case "GeneratorFireStar":
                    {
                        if (!stateLock)
                        {
                            stateLock = true;
                            GeneratorFireWork = !GeneratorFireStar;
                            stateLock = false;
                        }
                        break;
                    }
                case "GeneratorFireWork":
                    {
                        if (!stateLock)
                        {
                            stateLock = true;
                            GeneratorFireStar = !GeneratorFireWork;
                            stateLock = false;
                        }
                        break;
                    }
            }
        }

        /// <summary>
        /// 已选择结构色
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void StructureColor_Clicked(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.Tag is not string colorValue)
            {
                return;
            }
            if (ColorConverter.ConvertFromString(colorValue) is not Color color)
            {
                return;
            }
            SolidColorBrush brush = new(color);
            if (AddInMain)
            {
                AddColorMember(brush, "Main");
            }
            if (AddInFade)
            {
                AddColorMember(brush, "Fade");
            }
        }

        /// <summary>
        /// 右击删除指定颜色
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void DeleteColorMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Border border)
            {
                return;
            }
            if (border.Uid == "Main")
            {
                MainColorList.Remove(border);
            }
            else
            {
                FadeColorList.Remove(border);
            }
        }

        [RelayCommand]
        /// <summary>
        /// 保存烟花火箭或烟火之星
        /// </summary>
        private async Task Save()
        {
            Result = BuildResult();

            Microsoft.Win32.SaveFileDialog saveFileDialog = new()
            {
                AddExtension = true,
                RestoreDirectory = true,
                CheckPathExists = true,
                DefaultExt = "command",
                Filter = "Command files (*.command;)|*.command;",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyComputer),
                Title = "保存为命令文件"
            };
            if (saveFileDialog.ShowDialog() != true)
            {
                return;
            }
            try
            {
                await File.WriteAllTextAsync(saveFileDialog.FileName, Result);
                string backupDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "resources", "saves", "EntityView");
                Directory.CreateDirectory(backupDirectory);
                await File.WriteAllTextAsync(Path.Combine(backupDirectory, Path.GetFileName(saveFileDialog.FileName)), Result);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessagePopup?.PushMessage(new GeneratorMessage
                {
                    Message = "保存失败：" + ex.Message,
                    SubMessage = "烟花火箭生成器",
                    MessageBrush = Brushes.Red,
                    Icon = Resource.GetGeneratorIcon("firework")
                });
            }
        }

        [RelayCommand]
        /// <summary>
        /// 执行生成
        /// </summary>
        private void Run()
        {
            Result = BuildResult();

            if (ShowGeneratorResult)
            {
                DisplayerView displayer = container.Resolve<DisplayerView>();
                if (displayer is not null && displayer.DataContext is DisplayerViewModel displayerViewModel)
                {
                    displayer.Show();
                    displayerViewModel.GeneratorResult(Result, "烟花火箭", iconPath);
                }
            }
            else
            {
                Clipboard.SetText(Result);
                MessagePopup?.PushMessage(new GeneratorMessage()
                {
                    Message = "烟花生成成功！数据已进入剪切板",
                    SubMessage = "烟花火箭生成器",
                    Icon = Resource.GetGeneratorIcon("firework")
                });
            }
        }

        /// <summary>
        /// 按当前生成模式与所选游戏版本拼装命令
        /// </summary>
        public string BuildResult()
        {
            FireworkGenerationRequest request = new()
            {
                Version = SelectedVersion?.Text ?? "",
                Give = Give,
                GenerateFireworkStar = GeneratorFireStar,
                Duration = Duration,
                Life = Life,
                LifeTime = LifeTime,
                FlyAngle = FlyAngle,
                Flicker = Flicker,
                Trail = Trail,
                ShapeIndex = SelectedShape,
                MainColors = [.. MainColorList.Select(GetBorderColor)],
                FadeColors = [.. FadeColorList.Select(GetBorderColor)]
            };
            return FireworkCommandBuilder.Build(request);
        }

        /// <summary>
        /// 滚轮缩放色谱视图
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void Canvas_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!Keyboard.IsKeyDown(Key.LeftCtrl))
            {
                return;
            }
            if (sender is not Canvas canvas || canvas.Children.OfType<ScrollViewer>().FirstOrDefault() is not ScrollViewer scrollViewer)
            {
                return;
            }
            if (e.Delta < 0)
            {
                ViewScale -= 0.1;
            }
            else
            {
                ViewScale += 0.1;
            }
            scrollViewer.RenderTransform = new ScaleTransform { ScaleX = ViewScale };
        }

        /// <summary>
        /// 左击并抬起拾色器
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void ColorPickers_PreviewMouseLeftButtonUp()
        {
            if (colorPicker is null || !colorPicker.IsShowColorPopup || !PointMode)
            {
                return;
            }
            SolidColorBrush brush = new(colorPicker.SelectedColor);
            if (AddInMain)
            {
                AddColorMember(brush, "Main");
            }
            if (AddInFade)
            {
                AddColorMember(brush, "Fade");
            }
        }

        [RelayCommand]
        /// <summary>
        /// 清空淡出颜色
        /// </summary>
        private void ClearFadeColor(FrameworkElement obj)
        {
            FadeColorList.Clear();
        }

        [RelayCommand]
        /// <summary>
        /// 清空淡入颜色
        /// </summary>
        private void ClearMainColor(FrameworkElement obj)
        {
            MainColorList.Clear();
        }

        [RelayCommand]
        /// <summary>
        /// 全选所有结构色
        /// </summary>
        private void SelectedAllStructureColor(FrameworkElement obj)
        {
            if (StructureColorGrid is null)
            {
                return;
            }
            foreach (var item in StructureColorGrid.Children)
            {
                if (item is not Button button)
                {
                    continue;
                }
                StructureColor_Clicked(button, null);
            }
        }

        /// <summary>
        /// 淡入颜色视图滚动到最右侧
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void MainColorItemsControl_SizeChanged(object sender, SizeChangedEventArgs e) => mainScrollViewer?.ScrollToHorizontalOffset(mainScrollViewer.ExtentWidth);

        /// <summary>
        /// 淡出颜色视图滚动到最右侧
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void FadeColorItemsControl_SizeChanged(object sender, SizeChangedEventArgs e) => fadeScrollViewer?.ScrollToHorizontalOffset(fadeScrollViewer.ExtentWidth);
        #endregion
    }
}
