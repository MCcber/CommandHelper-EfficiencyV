using CBHK.CustomControl.Container;
using CBHK.CustomControl.VectorCheckBox;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Model.Constant;
using CBHK.Model.Data;
using CBHK.Model.Generator.FireworkRokect;
using CBHK.Utility.Common;
using CBHK.Utility.Visual.MessageTip;
using CBHK.View;
using CBHK.View.Component.FireworkRocket;
using CBHK.View.Generator;
using CBHK.ViewModel.Component.FireworkRocket;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Prism.Ioc;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Newtonsoft.Json.Linq;
using System.Text.RegularExpressions;

namespace CBHK.ViewModel.Generator
{
    public partial class FireworkRocketViewModel : ObservableObject
    {
        #region Field
        private MessagePopup messagePopup = new();
        /// <summary>
        /// 本生成器的图标路径
        /// </summary>
        string iconPath = "pack://application:,,,/CBHK;component/Resource/Common/Image/SpawnerIcon/IconFirework.png";

        /// <summary>
        /// 主页引用
        /// </summary>
        private Window home = null;

        /// <summary>
        /// 原版颜色库面板
        /// </summary>
        public List<VectorTextCheckBox> StructureColorList = [];
        private IContainerProvider container;
        #endregion

        #region Property
        /// <summary>
        /// 是否展示生成结果
        /// </summary>
        [ObservableProperty]
        private bool showGeneratorResult = false;

        /// <summary>
        /// 烟花火箭标签页
        /// </summary>
        [ObservableProperty]
        public ObservableCollection<VectorTextTabItem> fireworkRocketPageList = 
        [ 
            new VectorTextTabItem() { Title = "烟花",
                BorderThickness = new(4, 4, 4, 0),
                Foreground = new SolidColorBrush(Colors.White),
                Style = Application.Current.Resources["VectorTextTabItemStyle"] as Style
            } 
        ];

        [ObservableProperty]
        private VectorTextTabItem selectedFireworkRocketPage;

        /// <summary>
        /// 形状数据源
        /// </summary>
        [ObservableProperty]
        public ObservableCollection<VectorTextComboBoxItem> shapeList = [];

        #region 版本数据源
        [ObservableProperty]
        public ObservableCollection<VectorTextComboBoxItem> versionSource = [
            new VectorTextComboBoxItem() { Text = "1.20.5"},
            new VectorTextComboBoxItem() { Text = "1.20.2"},
            new VectorTextComboBoxItem() { Text = "1.12.0"}
            ];
        #endregion

        #endregion

        #region Method
        public Resource Resource { get; }

        public FireworkRocketViewModel(IContainerProvider Container,MainView mainView, Resource resource)
        {
            Resource = resource;
            container = Container;
            home = mainView;
            foreach (string label in FireworkConfig.ShapeLabels)
                ShapeList.Add(new VectorTextComboBoxItem() { Text = label });
            FireworkRocketPageView fireworkRocketPages = container.Resolve<FireworkRocketPageView>();
            FireworkRocketPageViewModel page = container.Resolve<FireworkRocketPageViewModel>();
            PreparePage(page);
            fireworkRocketPages.DataContext = page;
            FireworkRocketPageList[0].Content = fireworkRocketPages;
            FireworkRocketPageList[0].FontWeight = FontWeights.Normal;
            SelectedFireworkRocketPage = FireworkRocketPageList[0];
        }

        private void PreparePage(FireworkRocketPageViewModel page)
        {
            page.ShapeList = ShapeList;
            page.VersionSource = VersionSource;
            page.SelectedVersion = VersionSource.FirstOrDefault(item => item.Text == page.SelectedVersion?.Text) ?? VersionSource.FirstOrDefault();
        }
        #endregion

        #region Event
        [RelayCommand]
        /// <summary>
        /// 添加烟花火箭
        /// </summary>
        private void AddFireworkRocket()
        {
            FireworkRocketPageView fireworkRocketPages = new() { FontWeight = FontWeights.Normal };
            FireworkRocketPageViewModel page = container.Resolve<FireworkRocketPageViewModel>();
            PreparePage(page);
            fireworkRocketPages.DataContext = page;
            VectorTextTabItem textTabItem = new()
            {
                Title = "烟花" + (FireworkRocketPageList.Count + 1),
                Content = fireworkRocketPages,
                BorderThickness = new(4, 4, 4, 0),
                Foreground = new SolidColorBrush(Colors.White),
                Style = Application.Current.Resources["VectorTextTabItemStyle"] as Style
            };
            FireworkRocketPageList.Add(textTabItem);
            SelectedFireworkRocketPage = textTabItem;
        }

        [RelayCommand]
        /// <summary>
        /// 清空烟花火箭
        /// </summary>
        private void ClearFireworkRocket()
        {
            FireworkRocketPageList.Clear();
            SelectedFireworkRocketPage = null;
        }

        [RelayCommand]
        /// <summary>
        /// 从文件导入烟花火箭
        /// </summary>
        /// <exception cref="NotImplementedException"></exception>
        private void ImportFireworkRocketFromFile()
        {
            OpenFileDialog dialog = new()
            {
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyComputer),
                RestoreDirectory = true,
                DefaultExt = ".command",
                Multiselect = false,
                Title = "请选择一个Minecraft烟花火箭数据文件"
            };
            if (dialog.ShowDialog().Value)
            {
                if (File.Exists(dialog.FileName))
                {
                    ImportFireworkData(dialog.FileName, messagePopup);
                }
            }
        }

        [RelayCommand]
        /// <summary>
        /// 从剪切板导入烟花火箭
        /// </summary>
        private void ImportFireworkRocketFromClipboard()
        {
            ImportFireworkData(Clipboard.GetText(), messagePopup, isPath: false);
        }

        [RelayCommand]
        /// <summary>
        /// 返回主页
        /// </summary>
        /// <param name="win"></param>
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
        /// 执行生成
        /// </summary>
        private async Task Run()
        {
            StringBuilder Result = new();
            foreach (var itemPage in FireworkRocketPageList)
            {
                string result = await itemPage.Dispatcher.InvokeAsync(() =>
                {
                    FireworkRocketPageViewModel context = (itemPage.Content as FireworkRocketPageView)?.DataContext as FireworkRocketPageViewModel;
                    return context?.BuildResult();
                });
                if (!string.IsNullOrEmpty(result))
                {
                    Result.Append(result).Append("\r\n");
                }
            }
            if (ShowGeneratorResult)
            {
                DisplayerView displayer = container.Resolve<DisplayerView>();
                if (displayer is not null && displayer.DataContext is DisplayerViewModel displayerViewModel)
                {
                    displayer.Show();
                    displayerViewModel.GeneratorResult(Result.ToString(), "烟花", iconPath);
                }
            }
            else
            {
                Clipboard.SetText(Result.ToString());
                messagePopup.PushMessage(new GeneratorMessage()
                {
                    Message = "烟花全部生成成功！数据已进入剪切板",
                    SubMessage = "烟花火箭生成器",
                    Icon = Resource.GetGeneratorIcon("firework")
                });
            }
        }

        [RelayCommand]
        /// <summary>
        /// 保存所有烟花火箭
        /// </summary>
        private async Task SaveAll()
        {
            List<(string Name, string Command)> Result = [];

            foreach (var itemPage in FireworkRocketPageList)
            {
                (string Name, string Command) item = await itemPage.Dispatcher.InvokeAsync(() =>
                {
                    FireworkRocketPageViewModel context = (itemPage.Content as FireworkRocketPageView)?.DataContext as FireworkRocketPageViewModel;
                    return context is null ? default : (context.Give ? "FireworkStar" : "FireworkRocket", context.BuildResult());
                });
                if (item.Command is not null)
                {
                    Result.Add(item);
                }
            }
            OpenFolderDialog openFolderDialog = new()
            {
                Title = "请选择要保存的目录",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                ShowHiddenItems = true
            };
            if (openFolderDialog.ShowDialog() == true && Directory.Exists(openFolderDialog.FolderName))
            {
                HashSet<string> usedNames = new(StringComparer.OrdinalIgnoreCase);
                try
                {
                    foreach ((string name, string command) in Result)
                    {
                        string fileName = name;
                        int suffix = 2;
                        while (usedNames.Contains(fileName) || File.Exists(Path.Combine(openFolderDialog.FolderName, fileName + ".command")))
                            fileName = name + "_" + suffix++;
                        usedNames.Add(fileName);
                        await File.WriteAllTextAsync(Path.Combine(openFolderDialog.FolderName, fileName + ".command"), command);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    messagePopup.PushMessage(new GeneratorMessage()
                    {
                        Message = "保存失败：" + ex.Message,
                        MessageBrush = Brushes.Red,
                        SubMessage = "烟花火箭生成器",
                        SubMessageBrush = Brushes.DarkGray,
                        Icon = Resource.GetGeneratorIcon("firework")
                    });
                }
            }
        }
        #endregion

        #region 外部数据导入（并入本类，不再单独成文件）
        public void ImportFireworkData(string filePathOrData, MessagePopup messagePopup, bool isPath = true)
        {
            string GeneratorMode;
            string importVersion;


            string data = isPath ? File.ReadAllText(filePathOrData) : filePathOrData;

            //1.20.5+ 组件写法：[fireworks=...]/[firework_explosion=...]、物品 NBT 的 components，或组件字段名本身
            bool isComponentSyntax = Regex.IsMatch(data, @"\b(firework_rocket|firework_star)\s*\[")
                || Regex.IsMatch(data, @"\bcomponents\s*:")
                || Regex.IsMatch(data, @"\b(flight_duration|fade_colors|has_twinkle|has_trail)\b");
            //旧版格式特征：旧版物品ID或带独立数据值的 1.12 give 语法
            bool version1_12 = !isComponentSyntax && (Regex.IsMatch(data, @"\b(fireworks|firework_charge)\b")
                || Regex.IsMatch(data, @"\s1\s+0\s*\{"));
            importVersion = version1_12 ? "1.12.0" : isComponentSyntax ? "1.20.5" : "1.20.2";

            #region 提取可用NBT数据和烟花ID
            string nbtData = "";
            if (data.Contains('{') && data.Contains('}'))
            {
                nbtData = data[data.IndexOf('{')..(data.LastIndexOf('}') + 1)];
            }
            //补齐缺失双引号对的key
            nbtData = Regex.Replace(nbtData, @"([\{\[,])([\s+]?\w+[\s+]?):", "$1\"$2\":");
            //旧版 summon 的物品 id 值不带引号（如 id:fireworks），补成合法的 JSON 字符串
            nbtData = Regex.Replace(nbtData, "(\"id\"\\s*:\\s*)([^\"\\s,}\\[\\{]+)", "$1\"$2\"");
            //清除数值型数据的单位
            nbtData = Regex.Replace(nbtData, @"(\d+[\,\]\}]?)([a-zA-Z])", "$1").Replace("I;", "");

            //召唤实体
            if (Regex.IsMatch(data, @"^/?summon"))
            {
                GeneratorMode = "Summon";
            }
            else//给予怪物蛋
                if (Regex.IsMatch(data, @"^/?give (@[apesr])|(\w+) ((minecraft:)?(firework_rocket))"))
            {
                GeneratorMode = "Give";
            }
            else
            {
                messagePopup.PushMessage(new GeneratorMessage()
                {
                    Message = "导入失败！文件内容格式不合法",
                    MessageBrush = Brushes.Red,
                    SubMessage = "烟花火箭生成器",
                    SubMessageBrush = Brushes.DarkGray,
                    Icon = Resource.GetGeneratorIcon("firework")
                });
                return;
            }

            try
            {
                JToken itemTagID = JObject.Parse(nbtData).SelectToken("itemView.oldID");
            }
            catch
            {
                messagePopup.PushMessage(new GeneratorMessage()
                {
                    Message = "导入失败！文件内容格式不合法",
                    MessageBrush = Brushes.Red,
                    SubMessage = "烟花火箭生成器",
                    SubMessageBrush = Brushes.DarkGray,
                    Icon = Resource.GetGeneratorIcon("firework")
                });
                return;
            }
            #endregion

            try
            {
                JObject nbtObj = JObject.Parse(nbtData);
                //添加实体命令
                AddFireworkCommand(nbtObj, importVersion, GeneratorMode, isPath ? filePathOrData : "");
            }
            catch
            {
                messagePopup.PushMessage(new GeneratorMessage()
                {
                    Message = "导入失败！文件内容格式不合法",
                    MessageBrush = Brushes.Red,
                    SubMessage = "烟花火箭生成器",
                    SubMessageBrush = Brushes.DarkGray,
                    Icon = Resource.GetGeneratorIcon("firework")
                });
            }
        }

        /// <summary>
        /// 添加烟花
        /// </summary>
        private void AddFireworkCommand(JObject externData, string importVersion, string mode, string filePath)
        {
            VectorTextTabItem richTabItems = new()
            {
                Style = Application.Current.Resources["VectorTextTabItemStyle"] as Style,
                Title = "烟花",
                Foreground = new SolidColorBrush(Colors.White)
            };
            FireworkRocketPageView itemPages = new() { FontWeight = FontWeights.Normal };
            FireworkRocketPageViewModel context = container.Resolve<FireworkRocketPageViewModel>();
            PreparePage(context);
            itemPages.DataContext = context;
            if (externData is not null)
            {
                context.Give = mode != "Summon";
                context.ImportMode = true;
                context.ImportVersion = importVersion;
                context.SelectedVersion = VersionSource.FirstOrDefault(item => item.Text == importVersion) ?? VersionSource.FirstOrDefault();
                if (filePath.Length > 0 && File.Exists(filePath))
                {
                    context.ExternFilePath = filePath;
                }
                context.ExternallyReadEntityData = externData;
                context.ApplyImport();
            }
            richTabItems.Content = itemPages;
            FireworkRocketPageList.Add(richTabItems);
            SelectedFireworkRocketPage = richTabItems;
        }
        #endregion
    }
}
