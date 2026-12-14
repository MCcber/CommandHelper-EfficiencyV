using CBHK.CustomControl.Input;
using CBHK.CustomControl.VectorButton;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Interface.Visual;
using CBHK.Model.Data;
using CBHK.Model.Generator.FireworkRokect;
using CBHK.Utility.Visual.MessageTip;
using CBHK.View;
using CBHK.View.Component.FireworkRocket;
using CBHK.ViewModel.Component.FireworkRocket.Event;
using CBHK.ViewModel.Generator;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using Prism.Events;
using Prism.Ioc;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CBHK.Model.Constant;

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
        string iconPath = "pack://application:,,,/CBHK;component/Resource/Data/Image/SpawnerIcon/IconFireworks.png";
        /// <summary>
        /// 原版颜色库路径
        /// </summary>
        string colorStoragePath = AppDomain.CurrentDomain.BaseDirectory + @"Resource\Configs\FireworkRocket\Image";
        /// <summary>
        /// 颜色映射表路径
        /// </summary>
        string colorTablePath = AppDomain.CurrentDomain.BaseDirectory + @"Resource\Configs\FireworkRocket\Data\structureColorDictionary.ini";
        /// <summary>
        /// 淡入和淡出的粒子数量
        /// </summary>
        public int ParticleCount = 220;
        UniformGrid StructureColorGrid = null;
        /// <summary>
        /// 原版颜色映射库
        /// </summary>
        private Dictionary<string, string> OriginColorDictionary = [];
        private IContainerProvider container = container;
        private IEventAggregator eventAggregator = eventAggregator;
        private VectorColorPicker colorPicker = null;
        private LinearGradientBrush diagonalBrush = new();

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
        private VectorTextComboBoxItem selectedVersion;

        /// <summary>
        /// 版本数据源
        /// </summary>
        [ObservableProperty]
        private ObservableCollection<VectorTextComboBoxItem> versionSource = [];

        /// <summary>
        /// 形状数据源
        /// </summary>
        [ObservableProperty]
        private ObservableCollection<VectorTextComboBoxItem> shapeList = [];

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
        /// 外部文件路径
        /// </summary>
        public string ExternFilePath { get; set; } = "";
        /// <summary>
        /// 闪烁
        /// </summary>
        public bool Flicker { get; set; } = false;
        /// <summary>
        /// 拖尾
        /// </summary>
        public bool Trail { get; set; } = false;
        /// <summary>
        /// 时长
        /// </summary>
        [ObservableProperty]
        private double duration = 1;

        #region 时长字符串
        private string FireworkDurationString
        {
            get
            {
                string result;
                result = "Flight:" + Duration;
                return result;
            }
        }
        #endregion

        #region 轨迹
        private string FireworkTrajectoryString
        {
            get
            {
                string result = (Flicker ? "Flicker:1b," : "") + (Trail ? "Trail:1b," : "");
                return result;
            }
        }
        #endregion

        #region 已飞行刻数
        [ObservableProperty]
        private double life = 0;
        private string LifeString
        {
            get
            {
                string result = Life > 0 ? "Life:" + Life + "," : "";
                return result;
            }
        }
        #endregion

        #region 发射时长
        [ObservableProperty]
        private double lifeTime = 20;
        private string LifeTimeString
        {
            get
            {
                string result = LifeTime > 0 ? "LifeTime:" + LifeTime + "," : "";
                return result;
            }
        }
        #endregion

        #region 主颜色
        private string MainColorsString
        {
            get
            {
                string result = "Colors:[I;";
                if (MainColorList.Count > 0)
                {
                    result += string.Join(',', MainColorList.Select(item => Convert.ToUInt64(item.Background.ToString()[2..], 16)));
                    result += "],";
                }
                else
                {
                    result = "";
                }
                return result;
            }
        }
        #endregion

        #region 备选颜色
        private string FadeColorsString
        {
            get
            {
                string result = "FadeColorList:[I;";
                if (FadeColorList.Count > 0)
                {
                    result += string.Join(',', FadeColorList.Select(item => Convert.ToUInt64(item.Background.ToString()[2..], 16)));
                    result += "],";
                }
                else
                {
                    result = "";
                }
                return result;
            }
        }
        #endregion

        #region 按角度飞出
        /// <summary>
        /// 按角度飞出
        /// </summary>
        [ObservableProperty]
        public bool flyAngle = false;
        private string FlyAngleString
        {
            get
            {
                string result;
                result = FlyAngle ? "ShotAtAngle:true," : "";
                return result;
            }
        }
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
        private string FireworkShapeString
        {
            get
            {
                string result = "Type:" + SelectedShape + ",";
                return result;
            }
        }
        #endregion

        #region 主颜色库与备选颜色库
        [ObservableProperty]
        private ObservableCollection<Border> mainColorList = [];
        [ObservableProperty]
        private ObservableCollection<Border> fadeColorList = [];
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
                    viewScale = 0.1;
                if (viewScale > 2)
                    viewScale = 2;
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

            if (AddTarget == "Main")
            {
                MainColorList.Add(border);
            }
            else
            {
                FadeColorList.Add(border);
            }
        }
        #endregion

        #region Event
        /// <summary>
        /// 载入时读取外部数据
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public async void FireworkRocket_Loaded(object sender,RoutedEventArgs e)
        {
            #region 载入形状数据
            FireworkRocketPageView fireworkRocketPage = sender as FireworkRocketPageView;
            FireworkRocketViewModel fireworkRocketDataContext = Window.GetWindow(fireworkRocketPage).DataContext as FireworkRocketViewModel;
            ShapeList = fireworkRocketDataContext.ShapeList;
            #endregion

            #region 载入版本数据
            VersionSource = fireworkRocketDataContext.VersionSource;
            #endregion

            #region 是否需要导入数据
            if (ImportMode)
                await Task.Run(() =>
            {
                Give = ExternallyReadEntityData["itemView"] is null;
                JObject Explosion = ExternallyReadEntityData.SelectToken("itemView.tag.Explosion") as JObject;
                JArray Explosions = ExternallyReadEntityData.SelectToken("itemView.tag.Fireworks.Explosions") as JArray;
                GeneratorFireStar = Explosion is not null;

                if (Give)
                {
                    Explosion = ExternallyReadEntityData.SelectToken("Explosion") as JObject;
                    Explosions = ExternallyReadEntityData.SelectToken("Fireworks.Explosions") as JArray;
                }

                JArray colors = null;
                JArray fadeColors = null;
                JToken flight = null;
                JToken flicker = null;
                JToken trail = null;
                JToken type = null;
                JToken life = null;
                JToken lifeTime = null;
                JToken shotAtAngle = null;

                if (Explosions is { Count: > 0 })
                    Explosion = Explosions[0] as JObject;

                colors = Explosion?.SelectToken("Colors") as JArray;
                fadeColors = Explosion?.SelectToken("FadeColorList") as JArray;
                flight = ExternallyReadEntityData.SelectToken("itemView.Flight");
                flicker = Explosion?.SelectToken("Flicker");
                trail = Explosion?.SelectToken("Trail");
                type = Explosion?.SelectToken("Type");
                life = ExternallyReadEntityData.SelectToken("itemView.Life");
                lifeTime = ExternallyReadEntityData.SelectToken("itemView.LifeTime");
                shotAtAngle = ExternallyReadEntityData.SelectToken("itemView.ShotAtAngle");

                #region 添加主淡入颜色和淡出颜色集合
                FireworkRocketPageView page = sender as FireworkRocketPageView;
                page.Dispatcher.InvokeAsync(() =>
                {
                    if (colors is not null)
                        foreach (JValue item in colors.Cast<JValue>())
                        {
                            string colorString = item.Value<long>().ToString("X");
                            AddColorMember(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F" + colorString)),"Main");
                        }
                    if (fadeColors is not null)
                        foreach (JValue item in fadeColors.Cast<JValue>())
                        {
                            string colorString = item.Value<long>().ToString("X");
                            AddColorMember(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F" + colorString)),"Fade");
                        }
                });
                #endregion

                #region 设置剩余数据
                if (flight is not null)
                    Duration = double.Parse(flight.ToString());
                if (flicker is not null)
                    Flicker = flicker.ToString() == "1" || flicker.ToString().Equals("true", StringComparison.CurrentCultureIgnoreCase);
                if (trail is not null)
                    Trail = trail.ToString() == "1" || trail.ToString().Equals("true", StringComparison.CurrentCultureIgnoreCase);
                if (type is not null)
                    SelectedShape = int.Parse(type.ToString());

                if (!Give)
                {
                    if (life is not null)
                        Life = double.Parse(life.ToString());
                    if (lifeTime is not null)
                        LifeTime = double.Parse(lifeTime.ToString());
                    if (shotAtAngle is not null)
                        FlyAngle = shotAtAngle.ToString() == "1" || shotAtAngle.ToString().Equals("true", StringComparison.CurrentCultureIgnoreCase);
                }
                #endregion
            });
            #endregion

            #region 初始化彩色画刷
            diagonalBrush.StartPoint = new Point(0, 0);
            diagonalBrush.EndPoint = new Point(1, 1);
            diagonalBrush.GradientStops.Add(new GradientStop(Colors.Red, 0.0));
            diagonalBrush.GradientStops.Add(new GradientStop(Colors.Orange, 0.16));
            diagonalBrush.GradientStops.Add(new GradientStop(Colors.Yellow, 0.33));
            diagonalBrush.GradientStops.Add(new GradientStop(Colors.Green, 0.5));
            diagonalBrush.GradientStops.Add(new GradientStop(Colors.Cyan, 0.66));
            diagonalBrush.GradientStops.Add(new GradientStop(Colors.Blue, 0.83));
            diagonalBrush.GradientStops.Add(new GradientStop(Colors.Purple, 1.0));
            #endregion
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
                MainColorList = [.. MainColorList],
                FadeColorList = [.. FadeColorList]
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
            string[] colorArray = Directory.GetFiles(colorStoragePath);
            string[] colorTable = File.ReadAllLines(colorTablePath);
            foreach (var item in colorArray)
            {
                if (item.Contains("dye"))
                {
                    string colorName = Path.GetFileNameWithoutExtension(item);
                    string[] colorNameList = colorName.Split('_');
                    colorName = string.Join("", colorNameList.Select(item => item[0].ToString().ToUpperInvariant() + item[1..]));
                    colorName = colorName.Replace("Dye","");
                    BitmapImage bitmapImage = new(new Uri(item, UriKind.Absolute));

                    SolidColorBrush backgroundBrush = Brushes.Black;
                    if(new BrushConverter().ConvertFromString(colorName) is Brush existBrush)
                    {
                        backgroundBrush = existBrush as SolidColorBrush;
                    }

                    VectorTextButton button = new()
                    {
                        IsManualBackground = true,
                        Background = backgroundBrush,
                        SnapsToDevicePixels = true,
                        Height = 40,
                        OriginBottomHeight = 4,
                        UseLayoutRounding = true,
                        Tag = colorName,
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

            string colorID = "";
            string colorString = "";
            foreach (var item in colorTable)
            {
                colorID = item.Split(':')[0];
                string[] colorNameList = item.Split(':')[1].Split('_');
                colorString = string.Join("", colorNameList.Select(item => item[0].ToString().ToUpperInvariant() + item[1..]));
                colorString = colorString.Replace("Dye", "");
                OriginColorDictionary.TryAdd(colorID, colorString);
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
            Button button = sender as Button;
            string searchTarget = button.Tag.ToString();
            string colorValue = OriginColorDictionary.Where(item => item.Value == searchTarget).Select(item => item.Key).First();
            if (AddInMain && MainColorList.Count < ParticleCount)
            {
                AddColorMember(new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorValue)),"Main");
            }
            if (AddInFade && FadeColorList.Count < ParticleCount)
            {
                AddColorMember(new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorValue)), "Fade");
            }

        }

        /// <summary>
        /// 右击删除指定颜色
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void DeleteColorMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            Border border = sender as Border;
            if (border.Uid == "Main")
                MainColorList.Remove(border);
            else
                FadeColorList.Remove(border);
        }

        [RelayCommand]
        /// <summary>
        /// 保存烟花火箭或烟火之星
        /// </summary>
        /// <exception cref="NotImplementedException"></exception>
        private void Save()
        {
            Run(false);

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
            if (saveFileDialog.ShowDialog().Value)
            {
                if(Directory.Exists(Path.GetDirectoryName(saveFileDialog.FileName)))
                _ = File.WriteAllTextAsync(saveFileDialog.FileName, Result);
                _ = File.WriteAllTextAsync(AppDomain.CurrentDomain.BaseDirectory + "resources\\saves\\EntityView\\" + Path.GetFileName(saveFileDialog.FileName), Result);
            }
        }

        [RelayCommand]
        /// <summary>
        /// 执行生成
        /// </summary>
        private void Run()
        {
            string ExplosionsData = FireworkShapeString + FireworkTrajectoryString + MainColorsString + FadeColorsString;
            if (ExplosionsData.Length > 0)
            {
                if (!GeneratorFireStar)
                    ExplosionsData = "Explosions:[{" + ExplosionsData.Trim(',') + "}],";
                else
                    ExplosionsData = "Explosion:{" + ExplosionsData.Trim(',') + "},";
            }
            else
                ExplosionsData = "";
            Result = ExplosionsData;
            if (Give)
            {
                if (ExplosionsData.Length > 0)
                    Result += FireworkDurationString;
                Result = Result.Trim(',');
                if (!GeneratorFireStar)
                {
                    if (SelectedVersion.Text == "1.13+")
                        Result = "give @p " + "firework_rocket{Fireworks:{" + Result + "}}";
                    else
                        Result = "give @p " + "firework_rocket" + " 1 0 {Fireworks:{" + Result + "}}";
                }
                else
                {
                    if (SelectedVersion.Text == "1.13+")
                        Result = "give @p " + "firework_star{" + Result + "}";
                    else
                        Result = "give @p " + "firework_star" + " 1 0 {" + Result + "}";
                }
            }
            else
            if (!Give)
            {
                Result = Result.Trim(',');
                if (!GeneratorFireStar)
                {
                    Result = "oldID:\"minecraft:firework_rocket\",Count:1b,tag:{Fireworks:{" + Result + "}},";
                    Result = "summon item ~ ~ ~ {itemView:{" + (LifeTimeString + LifeString + FlyAngleString + Result + FireworkDurationString).Trim(',') + "}}";
                }
                else
                {
                    Result = "oldID:\"minecraft:firework_star\",Count:1b,tag:{" + Result + "},";
                    Result = "summon item ~ ~ ~ {itemView:{" + Result + "}}";
                }
            }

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
                MessagePopup.PushMessage(new GeneratorMessage()
                {
                    Message = "烟花生成成功！数据已进入剪切板",
                    SubMessage = "烟花火箭生成器",
                    Icon = new BitmapImage(new Uri(Resource.ImageSetDirectoryPath + "firework_rocket.png", UriKind.RelativeOrAbsolute))
                });
            }
        }

        public string Run(bool showResult)
        {
            string ExplosionsData = FireworkShapeString + FireworkTrajectoryString + MainColorsString + FadeColorsString;
            if (ExplosionsData.Length > 0)
            {
                if (!GeneratorFireStar)
                    ExplosionsData = "Explosions:[{" + ExplosionsData.Trim(',') + "}],";
                else
                    ExplosionsData = "Explosion:{" + ExplosionsData.Trim(',') + "},";
            }
            else
                ExplosionsData = "";
            Result = ExplosionsData;
            if (Give)
            {
                if (ExplosionsData.Length > 0)
                    Result += FireworkDurationString;
                Result = Result.Trim(',');
                if (!GeneratorFireStar)
                {
                    if (SelectedVersion.Text == "1.13+")
                        Result = "give @p " + "firework_rocket{Fireworks:{" + Result + "}}";
                    else
                        Result = "give @p " + "firework_rocket" + " 1 0 {Fireworks:{" + Result + "}}";
                }
                else
                {
                    if (SelectedVersion.Text == "1.13+")
                        Result = "give @p " + "firework_star{" + Result + "}";
                    else
                        Result = "give @p " + "firework_star" + " 1 0 {" + Result + "}";
                }
            }
            else
            if (!Give)
            {
                Result = Result.Trim(',');
                if (!GeneratorFireStar)
                {
                    Result = "oldID:\"minecraft:firework_rocket\",Count:1b,tag:{Fireworks:{" + Result + "}},";
                    Result = "summon item ~ ~ ~ {itemView:{" + (LifeTimeString + LifeString + FlyAngleString + Result + FireworkDurationString).Trim(',') + "}}";
                }
                else
                {
                    Result = "oldID:\"minecraft:firework_star\",Count:1b,tag:{" + Result + "},";
                    Result = "summon item ~ ~ ~ {itemView:{" + Result + "}}";
                }
            }

            if (showResult)
            {
                DisplayerView displayer = container.Resolve<DisplayerView>();
                if (displayer is not null && displayer.DataContext is DisplayerViewModel displayerViewModel)
                {
                    displayerViewModel.GeneratorResult(Result, "烟花火箭", iconPath);
                }
            }
            else
                Clipboard.SetText(Result);
            return Result;
        }

        /// <summary>
        /// 滚轮缩放色谱视图
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void Canvas_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (Keyboard.IsKeyDown(Key.LeftCtrl))
            {
                if (e.Delta < 0)
                    ViewScale -= 0.1;
                else
                    ViewScale += 0.1;
                ScaleTransform scaleTransform = new()
                {
                    ScaleX = ViewScale
                };
                Canvas canvas = sender as Canvas;
                ScrollViewer scrollViewer = canvas.Children[0] as ScrollViewer;
                scrollViewer.RenderTransform = scaleTransform;
            }
        }

        /// <summary>
        /// 左击并抬起拾色器
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void ColorPickers_PreviewMouseLeftButtonUp()
        {
            if (colorPicker.IsShowColorPopup && PointMode)
            {
                if (AddInMain)
                {
                    AddColorMember(new SolidColorBrush(colorPicker.SelectedColor),"Main");
                }
                if (AddInFade)
                {
                    AddColorMember(new SolidColorBrush(colorPicker.SelectedColor),"Fade");
                }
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
            if (StructureColorGrid is null) return;
            foreach (var item in StructureColorGrid.Children)
            {
                if (item is not Button button) continue;
                StructureColor_Clicked(button, null);
            }
        }

        /// <summary>
        /// 淡入颜色视图滚动到最右侧
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void MainColorItemsControl_SizeChanged(object sender, SizeChangedEventArgs e) => mainScrollViewer.ScrollToHorizontalOffset(mainScrollViewer.ExtentWidth);

        /// <summary>
        /// 淡出颜色视图滚动到最右侧
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void FadeColorItemsControl_SizeChanged(object sender, SizeChangedEventArgs e) => fadeScrollViewer.ScrollToHorizontalOffset(fadeScrollViewer.ExtentWidth);
        #endregion
    }
}
