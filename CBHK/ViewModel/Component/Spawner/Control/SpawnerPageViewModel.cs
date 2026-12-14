using CBHK.CustomControl.VectorComboBox;
using CBHK.Interface.Visual;
using CBHK.Model.Data;
using CBHK.Utility.Common;
using CBHK.Utility.Visual.MessageTip;
using CBHK.View;
using CBHK.View.Component.Spawner.Control;
using CBHK.ViewModel.Generator;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;
using Prism.Ioc;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using CBHK.Model.Constant;

namespace CBHK.ViewModel.Component.Spawner.Control
{
    public partial class SpawnerPageViewModel(IContainerProvider container, Resource Resource) : ObservableObject, IPageViewModel
    {
        #region Field
        private IContainerProvider container = container;
        private int CurrentMinVersion = 1205;
        /// <summary>
        /// 存储结果
        /// </summary>
        public string Result = "";
        /// <summary>
        /// 存储外部数据
        /// </summary>
        public JObject ExternalSpawnerData = null;
        /// <summary>
        /// 导入模式
        /// </summary>
        public bool ImportMode = false;
        /// <summary>
        /// 本生成器的图标路径
        /// </summary>
        string iconPath = "pack://application:,,,/CBHK;component/Resource/Common/Image/SpawnerIcon/IconSpawner.png";
        #endregion

        #region Property
        /// <summary>
        /// 显示结果
        /// </summary>
        [ObservableProperty]
        private bool showResult = false;
        /// <summary>
        /// 选中版本以及版本数据源
        /// </summary>
        [ObservableProperty]
        private VectorTextComboBoxItem selectedVersion;
        [ObservableProperty]
        private ObservableCollection<VectorTextComboBoxItem> versionSource = [];
        /// <summary>
        /// 潜在实体数据源
        /// </summary>
        [ObservableProperty]
        public ObservableCollection<SpawnPotentialViewModel> spawnPotentialList = [];
        [ObservableProperty]
        private short delay = 0;
        [ObservableProperty]
        private bool? isDefaultDelay = true;

        [ObservableProperty]
        private short maxNearbyEntities = 0;
        [ObservableProperty]
        private bool? isDefaultMaxNearbyEntities = true;

        [ObservableProperty]
        private short maxSpawnDelay = 0;
        [ObservableProperty]
        private bool? isDefaultMaxSpawnDelay = true;

        [ObservableProperty]
        private short minSpawnDelay = 0;
        [ObservableProperty]
        private bool? isDefaultMinSpawnDelay = true;

        [ObservableProperty]
        private short requiredPlayerRange = 0;
        [ObservableProperty]
        private bool? isDefaultRequiredPlayerRange = true;

        [ObservableProperty]
        private short spawnCount = 0;
        [ObservableProperty]
        private bool? isDefaultSpawnCount = true;

        [ObservableProperty]
        private short spawnRange = 0;
        [ObservableProperty]
        private bool? isDefaultSpawnRange = true;

        /// <summary>SpawnData 里那个实体槽：文本与图标都在它自己的 ViewModel 里，页面只读它的 Tag。</summary>
        public ReferenceEntityViewModel EntitySlot { get; } = new() { Resource = Resource };

        public MessagePopup MessagePopup { get; set; }
        #endregion

        #region  Event
        /// <summary>
        /// 载入刷怪笼页面
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void SpawnerPage_Loaded(object sender,RoutedEventArgs e)
        {
            SpawnerViewModel spawnerDataContext = Window.GetWindow(sender as SpawnerPageView).DataContext as SpawnerViewModel;
            VersionSource = spawnerDataContext.VersionSource;
        }

        /// <summary>
        /// 载入控件面板
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void ComponentsGrid_Loaded(object sender, RoutedEventArgs e)
        {
            if (ImportMode && ExternalSpawnerData is not null)
            {
                if(ExternalSpawnerData.SelectToken("Delay") is JToken delayToken)
                {
                    Delay = short.Parse(delayToken.ToString());
                }
                if (ExternalSpawnerData.SelectToken("MaxNearbyEntities") is JToken maxNearbyEntitiesToken)
                {
                    MaxNearbyEntities = short.Parse(maxNearbyEntitiesToken.ToString());
                }
                if (ExternalSpawnerData.SelectToken("MaxSpawnDelay") is JToken maxSpawnDelayToken)
                {
                    MaxSpawnDelay = short.Parse(maxSpawnDelayToken.ToString());
                }
                if (ExternalSpawnerData.SelectToken("MinSpawnDelay") is JToken minSpawnDelayToken)
                {
                    MinSpawnDelay = short.Parse(minSpawnDelayToken.ToString());
                }
                if (ExternalSpawnerData.SelectToken("RequiredPlayerRange") is JToken requiredPlayerRangeToken)
                {
                    RequiredPlayerRange = short.Parse(requiredPlayerRangeToken.ToString());
                }
                if (ExternalSpawnerData.SelectToken("SpawnCount") is JToken spawnCountToken)
                {
                    SpawnCount = short.Parse(spawnCountToken.ToString());
                }
                if (ExternalSpawnerData.SelectToken("SpawnRange") is JToken spawnRangeToken)
                {
                    SpawnRange = short.Parse(spawnRangeToken.ToString());
                }
                if (ExternalSpawnerData.SelectToken("SpawnData") is JToken spawnDataToken)
                {
                    EntitySlot.ApplyEntityData(spawnDataToken.ToString());
                }
            }
        }

        public void VersionComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            CurrentMinVersion = int.Parse(SelectedVersion.Text.Replace(".", "").Replace("+", "").Split('-')[0]);
        }

        public void SliderValue_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            UIElement element = sender as UIElement;
            switch (element.Uid)
            {
                case "Delay":
                    {
                        IsDefaultDelay = Delay == 0;
                        break;
                    }
                case "MaxNearbyEntities":
                    {
                        IsDefaultMaxNearbyEntities = MaxNearbyEntities == 0;
                        break;
                    }
                case "MaxSpawnDelay":
                    {
                        IsDefaultMaxSpawnDelay = MaxSpawnDelay == 0;
                        break;
                    }
                case "MinSpawnDelay":
                    {
                        IsDefaultMinSpawnDelay = MinSpawnDelay == 0;
                        break;
                    }
                case "RequiredPlayerRange":
                    {
                        IsDefaultRequiredPlayerRange = RequiredPlayerRange == 0;
                        break;
                    }
                case "SpawnCount":
                    {
                        IsDefaultSpawnCount = SpawnCount == 0;
                        break;
                    }
                case "SpawnRange":
                    {
                        IsDefaultSpawnRange = SpawnRange == 0;
                        break;
                    }
            }
        }

        [RelayCommand]
        /// <summary>
        /// 添加潜在实体
        /// </summary>
        public void AddSpawnPotential(FrameworkElement ele = null)
            => SpawnPotentialList.Add(new SpawnPotentialViewModel(item => SpawnPotentialList.Remove(item), Resource));

        [RelayCommand]
        /// <summary>
        /// 清空潜在实体
        /// </summary>
        private void ClearSpawnPotential(FrameworkElement ele) => SpawnPotentialList.Clear();

        [RelayCommand]
        /// <summary>
        /// 执行生成
        /// </summary>
        public void Run()
        {
            Result = $"Delay:{Delay},MaxNearbyEntities:{MaxNearbyEntities},MaxSpawnDelay:{MaxSpawnDelay},RequiredPlayerRange:{RequiredPlayerRange},SpawnCount:{SpawnCount},SpawnRange:{SpawnRange}";
            Result += "SpawnData:{entity:" + (EntitySlot.Tag ?? "") + "},";

            string SpawnPotentialsData = "";
            if (SpawnPotentialList.Count > 0)
            {
                SpawnPotentialsData = "SpawnPotentialList:[" + string.Join(",", SpawnPotentialList.Select(item => item.BuildResult())) + "],";
            }
            Result += SpawnPotentialsData;

            if (CurrentMinVersion >= 1130)
            {
                Result = "/setblock ~ ~ ~ minecraft:spawner{" + Result.Trim(',') + "}";
            }
            else
            {
                Result = "/setblock ~ ~ ~ minecraft:mob_spawner 0 replace {" + Result.Trim(',') + "}";
            }

            #region 显示生成结果
            if (ShowResult)
            {
                DisplayerView displayer = container.Resolve<DisplayerView>();
                if (displayer is not null && displayer.DataContext is DisplayerViewModel displayerViewModel)
                {
                    displayer.Show();
                    displayerViewModel.GeneratorResult(Result.Trim(','), "刷怪笼", iconPath);
                }
            }
            else
            {
                Clipboard.SetText(Result.Trim(','));
                MessagePopup.PushMessage(new GeneratorMessage()
                {
                    Message = "生成成功！",
                    SubMessage = "刷怪笼生成器",
                    Icon = new BitmapImage(new Uri(Resource.ImageSetDirectoryPath + "spawner.png", UriKind.RelativeOrAbsolute))
                });
            }
            #endregion
        }

        [RelayCommand]
        /// <summary>
        /// 执行保存
        /// </summary>
        private void Save()
        {
            ShowResult = false;
            Run();
            OpenFolderDialog openFolderDialog = new()
            {
                Title = "请选择要保存的目录",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyComputer),
                ShowHiddenItems = true
            };
            if (openFolderDialog.ShowDialog().Value)
            {
                string entityID = "";
                ExternalCommandParser.TryGetSpawnerNbt(Result, out string data, out _);
                if (JObject.Parse(data).SelectToken("SpawnData.entity.oldID") is JToken id)
                    entityID = id.ToString().Replace("minecraft:", "");
                File.WriteAllTextAsync(openFolderDialog.FolderName + entityID + "SpawnerPageView" + ".command", Result);
            }
        }
        #endregion
    }
}