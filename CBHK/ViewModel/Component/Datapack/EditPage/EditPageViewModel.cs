using MinecraftLanguageModelLibrary.Data;
using MinecraftLanguageModelLibrary.Utility;
using CBHK.CustomControl.Container;
using CBHK.CustomControl.Input;
using CBHK.CustomControl.Input.McFunction;
using CBHK.Domain;
using CBHK.Utility.Common;
using CBHK.View;
using CBHK.View.Component.Datapack.EditPage;
using CBHK.View.Generator;
using CBHK.ViewModel.Generator;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ICSharpCode.AvalonEdit;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace CBHK.ViewModel.Component.Datapack.EditPage
{
    public partial class EditPageViewModel : ObservableObject
    {
        #region Field

        /// <summary>
        /// 初始标签页
        /// </summary>
        private VectorRichTabItem WelComeTab = new()
        {
            Style = Application.Current.Resources["RichTabItemStyle"] as Style,
            Uid = "DemonstrationPage",
            FontSize = 12,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFFFF")),
            Header = "欢迎使用",
            FontWeight = FontWeights.Normal
        };
        private SolidColorBrush whiteBrush = new((Color)ColorConverter.ConvertFromString("#FFFFFF"));
        private SolidColorBrush transparentBrush = new((Color)ColorConverter.ConvertFromString("Transparent"));
        private SolidColorBrush darkGrayBrush = new((Color)ColorConverter.ConvertFromString("#1E1E1E"));
        private DataService dataService = null;
        private MainView home;
        /// <summary>
        /// 记录剪切状态
        /// </summary>
        bool IsCuted = false;
        /// <summary>
        /// 被剪切的节点
        /// </summary>
        TreeViewItem BeCopyOrCutNode = null;
        private DatapackView datapack = null;

        #endregion

        #region Property
        /// <summary>
        /// 数据包搜索文本框内容
        /// </summary>
        [ObservableProperty]
        private string datapackSeacherText = "";
        [ObservableProperty]
        public ObservableCollection<VectorRichTabItem> functionModifyTabItems = [];
        [ObservableProperty]
        public ObservableCollection<TreeViewItem> datapackTreeViewItems = [];
        [ObservableProperty]
        public ObservableCollection<TreeViewItem> datapackTreeViewSearchResult = [];
        /// <summary>
        /// 函数编辑器标签页容器可见性
        /// </summary>
        [ObservableProperty]
        private Visibility functionModifyTabControlVisibility = Visibility.Visible;

        /// <summary>
        /// 当前选中的文本编辑器
        /// </summary>
        [ObservableProperty]
        private VectorRichTabItem selectedFileItem = null;
        /// <summary>
        /// 后台加载的不可变补全目录快照，供新打开的编辑器共享。
        /// </summary>
        public McFunctionCompletionCatalog CompletionCatalog { get; } = new();
        /// <summary>
        /// 解决方案视图被选中的成员
        /// </summary>
        [ObservableProperty]
        TreeViewItem solutionViewSelectedItem = null;
        #endregion

        #region Method
        public EditPageViewModel(MainView mainView, DataService dataService)
        {
            this.dataService = dataService;
            home = mainView;
        }


        /// <summary>
        /// 搜索拥有指定数据的节点
        /// </summary>
        private async void SearchForSpecifyDatapackNode()
        {
            if (datapack is not null)
            {
                List<string> allSolutionEntries = [];
                List<string> searchResult = [];
                // Collect all file system entries
                foreach (TreeViewItem item in DatapackTreeViewItems)
                {
                    if (Directory.Exists(item.Uid) || File.Exists(item.Uid))
                    {
                        allSolutionEntries.AddRange(Directory.GetFileSystemEntries(item.Uid, "*.*", SearchOption.AllDirectories));
                    }
                }
                // Search for matching items
                foreach (string item in allSolutionEntries)
                {
                    if (item[(item.LastIndexOf('\\') + 1)..].Contains(DatapackSeacherText))
                    {
                        searchResult.Add(item);
                    }
                }
                await SearchForSpecifyDatapackNodeAsync(searchResult);
            }
        }

        /// <summary>
        /// 搜索拥有指定数据的节点
        /// </summary>
        /// <returns></returns>
        private async Task SearchForSpecifyDatapackNodeAsync(List<string> searchResult)
        {
            await Task.Run(() =>
            {
                // Invoke UI-related logic on the UI thread
                datapack.Dispatcher.Invoke(() =>
                {
                    List<TreeViewItem> nodesToDisplay = [];

                    // Perform breadth-first search
                    Queue<TreeViewItem> queue = new(DatapackTreeViewItems);
                    while (queue.Count > 0)
                    {
                        TreeViewItem currentNode = queue.Dequeue();
                        // If the node is null, skip it
                        if (currentNode.Header is null)
                        {
                            continue;
                        }
                        // Check if the current node matches the search criteria
                        if (NodeMatchesSearchCriteria(currentNode, searchResult))
                        {
                            currentNode.IsExpanded = searchResult.Select(item => item.Contains(currentNode.Uid)).Any();
                            DatapackTreeItem header = currentNode.Header as DatapackTreeItem;
                            string test = header.HeadText.Text;
                            nodesToDisplay.Add(currentNode);
                        }

                        // Enqueue child nodes for further exploration
                        foreach (TreeViewItem childNode in currentNode.Items)
                            queue.Enqueue(childNode);
                    }

                    // Update the UI after processing all nodes
                    queue = new(DatapackTreeViewItems);
                    while (queue.Count > 0)
                    {
                        TreeViewItem currentNode = queue.Dequeue();
                        if (nodesToDisplay.Contains(currentNode))
                        {
                            currentNode.Visibility = Visibility.Visible;
                        }
                        else
                        {
                            currentNode.Visibility = Visibility.Collapsed;
                        }
                        foreach (TreeViewItem childNode in currentNode.Items)
                            queue.Enqueue(childNode);
                    }
                });
            });
        }

        /// <summary>
        /// 判断节点是否可以显示
        /// </summary>
        /// <param name="currentNode"></param>
        /// <param name="searchResult"></param>
        /// <returns></returns>
        private bool NodeMatchesSearchCriteria(TreeViewItem currentNode, List<string> searchResult)
        {
            DatapackTreeItem header = currentNode.Header as DatapackTreeItem;
            string targetValue = header.HeadText.Text;
            bool matchHeaderContent = false;
            for (int i = 0; i < searchResult.Count; i++)
            {
                if ((searchResult[i][(searchResult[i].LastIndexOf('\\') + 1)..].Contains(DatapackSeacherText) && searchResult[i].StartsWith(currentNode.Uid)) || DatapackSeacherText.Length == 0)
                {
                    matchHeaderContent = true;
                    break;
                }
            }
            return matchHeaderContent;
        }
        #endregion

        #region Event
        /// <summary>
        /// 数据包内容结构树视图搜索文本更新
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void DatapackSeacherTextBox_TextChanged(object sender, TextChangedEventArgs e) => SearchForSpecifyDatapackNode();

        [RelayCommand]
        /// <summary>
        /// 返回主页
        /// </summary>
        private void Return()
        {
            DatapackViewModel context = datapack.DataContext as DatapackViewModel;
            home.WindowState = WindowState.Normal;
            home.ShowInTaskbar = true;
            home.Show();
            home.Focus();
            datapack.Close();
        }

        [RelayCommand]
        /// <summary>
        /// 返回起始页
        /// </summary>
        private async Task BackToHomePage()
        {
            DatapackViewModel context = datapack.DataContext as DatapackViewModel;
            await datapack.Dispatcher.InvokeAsync(() =>
            {
                context.DatapackGenerateSetupPage ??= new();
                DatapackTreeViewItems.Clear();
                FunctionModifyTabItems.Clear();
                context.Navigation.Navigate(context.HomePage);
            });
        }

        /// <summary>
        /// 初始化数据
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void InitData_Loaded(object sender, RoutedEventArgs e)
        {
            datapack = Window.GetWindow(sender as Page) as DatapackView;

            #region 文本编辑区
            if(WelComeTab.Content is null)
            {
                FunctionModifyTabItems.Add(WelComeTab);
                FlowDocument document = WelComeTab.FindParent<Page>().FindResource("WelcomeDocument") as FlowDocument;
                RichTextBox richTextBox = new()
                {
                    Document = document,
                    IsReadOnly = true,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
                    BorderThickness = new Thickness(0),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("Transparent"))
                };
                WelComeTab.Content = richTextBox;
            }
            else
            {
                FunctionModifyTabItems.Add(WelComeTab);
                FunctionModifyTabControlVisibility = Visibility.Visible;
                SelectedFileItem = FunctionModifyTabItems[0];
            }
            #endregion

            #region 补全目录
            Task.Run(() => CompletionCatalog.Load(dataService));
            #endregion

            //#region 数据包管理器树
            //TreeViewItem item = new();
            //DatapackTreeViewItems.Add(item);
            //DatapackTreeViewItems.Remove(item);
            //#endregion
        }

        /// <summary>
        /// 左侧编辑区选中标签页更新事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void FunctionModifyTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            FunctionModifyTabControlVisibility = FunctionModifyTabItems.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// 解决方案视图选中成员更新事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void SolutionViewer_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            SolutionViewSelectedItem = (sender as TreeView).SelectedItem as TreeViewItem;
        }

        [RelayCommand]
        /// <summary>
        /// 新建项
        /// </summary>
        private void AddItem()
        {
            if (SolutionViewSelectedItem is null)
            {
                return;
            }
            if(Directory.Exists(SolutionViewSelectedItem.Uid))
            {
                AddFileForm addFileForm = new();
                AddFileFormDataContext context = addFileForm.DataContext as AddFileFormDataContext;
                DatapackTreeItem header = SolutionViewSelectedItem.Header as DatapackTreeItem;
                TreeViewItem root = addFileForm.FileTypeViewer.Items[0] as TreeViewItem;
                foreach (TreeViewItem item in root.Items)
                {
                    if ((item.Uid.Contains('\\') && item.Uid.Contains(header.HeadText.Text)) || (!item.Uid.Contains('\\') && item.Uid == header.HeadText.Text))
                    {
                        context.DefaultSelectedNewFile = "new " + (header.HeadText.Text.EndsWith('s')? header.HeadText.Text[0..(header.HeadText.Text.Length - 1)] : header.HeadText.Text);
                        break;
                    }
                }
                if (addFileForm.ShowDialog().Value)
                {
                    if(File.Exists(context.SelectedNewFile.Path) && Directory.Exists(SolutionViewSelectedItem.Uid))
                    {
                        File.Copy(context.SelectedNewFile.Path,SolutionViewSelectedItem.Uid + "\\" + context.NewFileName);
                        DatapackTreeItem datapackTreeItems = new();
                        datapackTreeItems.HeadText.Text = context.NewFileName;
                        datapackTreeItems.DatapackMarker.Visibility = Visibility.Collapsed;
                        datapackTreeItems.Icon.Visibility = Visibility.Visible;
                        TreeViewItem newViewItem = new()
                        {
                            Header = datapackTreeItems,
                            Uid = SolutionViewSelectedItem.Uid + "\\" + context.NewFileName
                        };
                        newViewItem.MouseDoubleClick += DoubleClickAnalysisAndOpenAsync;
                        SolutionViewSelectedItem.Items.Add(newViewItem);
                    }
                }
            }
        }

        [RelayCommand]
        /// <summary>
        /// 现有项
        /// </summary>
        private void AddExistingItems()
        {
            if (SolutionViewSelectedItem is null)
            {
                return;
            }
            Microsoft.Win32.OpenFileDialog openFileDialog = new()
            {
                Filter = "Json文件|*.json;|Mcfunction文件|*.mcfunction;|Mcmeta文件|*.mcmeta;",
                DefaultExt = ".json",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyComputer),
                Multiselect = true,
                RestoreDirectory = true,
                Title = "添加现有项"
            };
            if(openFileDialog.ShowDialog().Value && Directory.Exists(SolutionViewSelectedItem.Uid))
            {
                string extension;
                foreach (string item in openFileDialog.FileNames)
                {
                    if(File.Exists(item))
                    {
                        DatapackTreeItem datapackTreeItems = new();
                        datapackTreeItems.DatapackMarker.Visibility = Visibility.Collapsed;
                        datapackTreeItems.Icon.Visibility = Visibility.Visible;
                        extension = Path.GetFileNameWithoutExtension(item);
                        if (Application.Current.Resources[extension] is DrawingImage drawingImage)
                        {
                            datapackTreeItems.Icon.Source = drawingImage;
                        }
                        TreeViewItem newItem = new()
                        {
                            Uid = SolutionViewSelectedItem.Uid + "\\" + Path.GetFileName(item),
                            Header = datapackTreeItems
                        };
                        SolutionViewSelectedItem.Items.Add(newItem);
                    };
                }
            }
        }

        [RelayCommand]
        /// <summary>
        /// 添加文件夹
        /// </summary>
        private void AddFolder()
        {
            if (SolutionViewSelectedItem is null)
            {
                return;
            }
            if(Directory.Exists(SolutionViewSelectedItem.Uid))
            {
                string newUid = SolutionViewSelectedItem.Uid + (SolutionViewSelectedItem.Uid.EndsWith('\\') ? "" : "\\") + "新文件夹";
                DatapackTreeItem datapackTreeItems = new();
                datapackTreeItems.DatapackMarker.Visibility = Visibility.Collapsed;
                datapackTreeItems.Icon.Visibility = Visibility.Visible;
                datapackTreeItems.Icon.Source = Application.Current.Resources["FolderClosed"] as ImageSource;
                datapackTreeItems.HeadText.Visibility = Visibility.Collapsed;
                datapackTreeItems.FileNameEditor.Visibility = Visibility.Visible;
                datapackTreeItems.FileNameEditor.Focus();
                datapackTreeItems.FileNameEditor.Text = datapackTreeItems.HeadText.Text = "新文件夹";
                TreeViewItem folderItem = new()
                {
                    Uid = newUid,
                    Header = datapackTreeItems
                };
                folderItem.MouseDoubleClick += DoubleClickAnalysisAndOpenAsync;
                SolutionViewSelectedItem.Items.Add(folderItem);
            }
        }

        [RelayCommand]
        /// <summary>
        /// 剪切
        /// </summary>
        private void Cut()
        {
            if (SolutionViewSelectedItem is null)
            {
                return;
            }
            Clipboard.SetText(SolutionViewSelectedItem.Uid);
            BeCopyOrCutNode = SolutionViewSelectedItem;
            IsCuted = true;
        }

        [RelayCommand]
        /// <summary>
        /// 复制对象
        /// </summary>
        private void Copy()
        {
            if (SolutionViewSelectedItem is null)
            {
                return;
            }
            Clipboard.SetText(SolutionViewSelectedItem.Uid);
            BeCopyOrCutNode = SolutionViewSelectedItem;
        }

        [RelayCommand]
        /// <summary>
        /// 粘贴对象
        /// </summary>
        private void Paste()
        {
            if (SolutionViewSelectedItem is null)
            {
                return;
            }
            string path = Clipboard.GetText();
            TreeViewItem currentParent;
            if (!Directory.Exists(SolutionViewSelectedItem.Uid) && File.Exists(SolutionViewSelectedItem.Uid) && SolutionViewSelectedItem.Parent is TreeViewItem)
            {
                currentParent = SolutionViewSelectedItem.Parent as TreeViewItem;
            }
            else
            {
                currentParent = SolutionViewSelectedItem;
            }
            if ((Directory.Exists(path) || File.Exists(path)) && path != currentParent.Uid)
            {
                if (IsCuted)
                {
                    //移动被剪切的节点到当前节点的子级
                    if(BeCopyOrCutNode is not null && BeCopyOrCutNode.Parent is not null)
                    {
                        #region 操作被剪切的节点
                        if (BeCopyOrCutNode.Parent is TreeViewItem beCutParent)
                        {
                            beCutParent.Items.Remove(BeCopyOrCutNode);
                        }
                        else if (BeCopyOrCutNode.Parent is TreeView cutParent)
                        {
                            cutParent.Items.Remove(BeCopyOrCutNode);
                        }
                        currentParent.Items.Add(BeCopyOrCutNode);
                        #endregion

                        //更新本地磁盘的文件
                        File.Move(path,currentParent.Uid + Path.GetFileName(path));

                        #region 更新编辑区文件的UID路径数据
                        foreach (VectorRichTabItem tab in FunctionModifyTabItems)
                        {
                            if (tab.Uid == path)
                            {
                                if (!Directory.Exists(SolutionViewSelectedItem.Uid))
                                {
                                    Directory.CreateDirectory(SolutionViewSelectedItem.Uid);
                                }
                                tab.Uid = SolutionViewSelectedItem.Uid + "\\" + tab.Header.ToString();
                                break;
                            }
                        }
                        #endregion
                    }
                    IsCuted = false;
                }
                else
                {
                    TreeViewItem treeViewItem = new()
                    {
                        Uid = path,
                        Header = BeCopyOrCutNode.Header
                    };
                    SolutionViewSelectedItem.Items.Add(treeViewItem);
                    //复制本地磁盘的文件
                    File.Copy(path, currentParent.Uid + Path.GetFileName(path));
                }
            }
        }

        [RelayCommand]
        /// <summary>
        /// 复制完整路径
        /// </summary>
        private void CopyFullPath()
        {
            if (SolutionViewSelectedItem is null)
            {
                return;
            }
            Clipboard.SetText(SolutionViewSelectedItem.Uid);
        }

        [RelayCommand]
        /// <summary>
        /// 从资源管理器打开
        /// </summary>
        private void OpenWithResourceManagement()
        {
            if (SolutionViewSelectedItem is null)
            {
                return;
            }
            if (File.Exists(SolutionViewSelectedItem.Uid))
            {
                OpenFolderThenSelectFiles.ExplorerFile(SolutionViewSelectedItem.Uid);
            }
            else
            {
                Process.Start("explorer.exe",SolutionViewSelectedItem.Uid);
            }
        }

        [RelayCommand]
        /// <summary>
        /// 从项目中排除
        /// </summary>
        private void ExcludeFromProject()
        {
            if (SolutionViewSelectedItem is null)
            {
                return;
            }
            #region 编辑区对应标签页改为未保存
            foreach (VectorRichTabItem tab in FunctionModifyTabItems)
            {
                if (tab.Uid == SolutionViewSelectedItem.Uid)
                {
                    //tab.IsContentSaved = false;
                    break;
                }
            }
            #endregion
            if (SolutionViewSelectedItem.Parent is TreeViewItem parent)
            {
                parent.Items.Remove(SolutionViewSelectedItem);
            }
            else if (SolutionViewSelectedItem.Parent is TreeView tree)
            {
                tree.Items.Remove(SolutionViewSelectedItem);
            }
        }

        [RelayCommand]
        /// <summary>
        /// 在终端打开
        /// </summary>
        private void OpenWithTerminal()
        {
            //TemplateItems templateItems = TreeViewItem.Header as TemplateItems;
            //if(Directory.Exists(templateItems.Uid))
            //Process.Start(@"explorer.exe", "cd " + templateItems.Uid);
        }

        [RelayCommand]
        /// <summary>
        /// 删除对象
        /// </summary>
        private void Delete()
        {
            if (SolutionViewSelectedItem is null)
            {
                return;
            }
            #region 删除文件或文件夹
            if (Directory.Exists(SolutionViewSelectedItem.Uid))
            {
                Directory.Delete(SolutionViewSelectedItem.Uid, true);
            }
            else
                if(File.Exists(SolutionViewSelectedItem.Uid))
                {
                    File.Delete(SolutionViewSelectedItem.Uid);
                }
            #endregion
            //删除右侧树视图中对应的节点
            ExcludeFromProject();
        }

        [RelayCommand]
        /// <summary>
        /// 查看属性
        /// </summary>
        private void Attribute()
        {

        }

        /// <summary>
        /// 双击分析文件并打开
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public async void DoubleClickAnalysisAndOpenAsync(object sender, MouseButtonEventArgs e)
        {
            TreeViewItem currentItem = sender as TreeViewItem;
            DatapackView datapack = Window.GetWindow(currentItem) as DatapackView;
            if (File.Exists(currentItem.Uid))
            {
                await datapack.Dispatcher.InvokeAsync(() =>
                {
                    string fileContent = File.ReadAllText(currentItem.Uid);
                    VectorRichTabItem item = new()
                    {
                        Style = Application.Current.Resources["RichTabItemStyle"] as Style,
                        Uid = currentItem.Uid,
                        FontSize = 12,
                        Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFFFF")),
                        Header = Path.GetFileName(currentItem.Uid),
                        FontWeight = FontWeights.Normal
                    };

                    McfunctionIntellisenseCodeEditor textEditor = new(CompletionCatalog, new McFunctionLanguageClient())
                    {
                        ShowLineNumbers = true,
                        Background = transparentBrush,
                        Foreground = whiteBrush,
                        LineNumbersForeground = whiteBrush,
                        BorderThickness = new Thickness(0),
                        Text = fileContent,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                    };
                    textEditor.TextChanged += TextEditor_TextChanged;
                    textEditor.KeyDown += TextEditor_KeyDown;
                    item.Content = textEditor;
                    FunctionModifyTabItems.Add(item);
                    SelectedFileItem = item;
                });
            }
        }

        /// <summary>
        /// 检测快捷键
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async void TextEditor_KeyDown(object sender, KeyEventArgs e)
        {
            TextEditor textEditor = sender as TextEditor;
            VectorRichTabItem parent = textEditor.Parent as VectorRichTabItem;
            DatapackView datapack = Window.GetWindow(parent) as DatapackView;
            #region 保存
            if (e.KeyboardDevice.Modifiers == ModifierKeys.Control && e.Key == Key.S)
            {
                await datapack.Dispatcher.InvokeAsync(() =>
                {
                    string folder = Path.GetDirectoryName(parent.Uid);
                    if (!Directory.Exists(folder))
                    {
                        Directory.CreateDirectory(folder);
                    }
                    _ = File.WriteAllTextAsync(parent.Uid, textEditor.Text);
                    //parent.IsContentSaved = true;
                });
            }
            #endregion
        }

        /// <summary>
        /// 文件编辑事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void TextEditor_TextChanged(object sender, EventArgs e)
        {
            TextEditor textEditor = sender as TextEditor;
            VectorRichTabItem parent = textEditor.Parent as VectorRichTabItem;
            //parent.IsContentSaved = false;
        }
        #endregion
    }
}
