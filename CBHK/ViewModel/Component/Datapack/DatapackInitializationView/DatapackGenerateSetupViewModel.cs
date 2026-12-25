using CBHK.CustomControl;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Interface.Visual;
using CBHK.Model.Data;
using CBHK.Model.Datapack;
using CBHK.Utility.Common;
using CBHK.Utility.Data.Datapack;
using CBHK.Utility.Visual.MessageTip;
using CBHK.View.Component.Datapack.EditPage;
using CBHK.View.Generator;
using CBHK.ViewModel.Component.Datapack.EditPage;
using CBHK.ViewModel.Generator;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CBHK.Model.Constant;

namespace CBHK.ViewModel.Component.Datapack.DatapackInitializationView
{
    /// <summary>
    /// 属性设置窗体逻辑处理
    /// </summary>
    public partial class DatapackGenerateSetupPageViewModel : ObservableObject, IPageViewModel
    {
        #region Field
        public string SolutionTemplatePath = AppDomain.CurrentDomain.BaseDirectory + @"Resource\Configs\Datapack\Data\SolutionTemplates.json";
        /// <summary>
        /// 历史生成目录
        /// </summary>
        private readonly string DatapackGeneratorFilePath = AppDomain.CurrentDomain.BaseDirectory + @"Resource\Configs\Datapack\Data\GeneratorPathes.ini";
        /// <summary>
        /// 空白解决方案路径
        /// </summary>
        private readonly string BlankSolutionFolder = AppDomain.CurrentDomain.BaseDirectory + @"Resource\Configs\Datapack\Data\Template";
        private readonly DatapackTemplateService templateService = new();
        private CancellationTokenSource templateDownloadCts;
        private Task templateDownloadTask;
        private DatapackTemplateDescriptor downloadingDescriptor;
        private readonly Action languageRefreshHandler;
        private LocalizedMessage templateStatusDescriptor;
        #endregion

        #region Property

        public MessagePopup MessagePopup { get; set; }

        #region 存储解决方案的名称
        private string solutionName = "DatapackView";
        public string SolutionName
        {
            get => solutionName;
            set
            {
                SetProperty(ref solutionName, value);
                if (solutionName.Trim() == "")
                {
                    SolutionNameIsNull = Visibility.Visible;
                }
                else
                {
                    SolutionNameIsNull = Visibility.Hidden;
                }
            }
        }
        #endregion

        #region 存储解决方案的保存路径
        [ObservableProperty]
        private VectorTextComboBoxItem selectedSolutionPath;
        #endregion

        #region 解决方案名称为空时的提示可见性
        [ObservableProperty]
        private Visibility solutionNameIsNull = Visibility.Hidden;
        #endregion

        #region 生成路径、描述等数据
        [ObservableProperty]
        public ObservableCollection<VectorTextComboBoxItem> generatorPathList = [];
        [ObservableProperty]
        public string description = "";
        #endregion

        #region 模板下载状态
        [ObservableProperty]
        private string templateDownloadStatus = "";

        [ObservableProperty]
        private bool isTemplateDownloading;
        #endregion

        #endregion

        #region Method
        public Resource Resource { get; }

        public DatapackGenerateSetupPageViewModel(Resource resource)
        {
            Resource = resource;
            languageRefreshHandler = RefreshLocalizedStatus;
            LocalizationLanguageMonitor.Register(languageRefreshHandler);
            #region 初始化数据
            List<string> generatorList = [];
            if (File.Exists(DatapackGeneratorFilePath))
            {
                generatorList.AddRange(File.ReadAllLines(DatapackGeneratorFilePath));
            }
            foreach (var item in generatorList)
            {
                GeneratorPathList.Add(new VectorTextComboBoxItem() { Text = item });
            }
            #endregion
        }

        /// <summary>本地模板无需下载，直接作为配置页的模板来源。</summary>
        public async Task SetLocalTemplateAsync(string localPath, string templateName)
        {
            await CancelTemplateDownloadAsync();
            SolutionTemplatePath = localPath;
            SetTemplateDownloadStatus(string.IsNullOrWhiteSpace(templateName)
                ? LocalizedMessage.Template("Message.Datapack.LocalTemplateReady", "本地模板已就绪")
                : LocalizedMessage.Template("Message.Datapack.LocalTemplateReadyNamed", "本地模板已就绪：{name}", ("name", templateName)));
        }

        /// <summary>进入配置页后立即在后台下载远程模板，配置页标题右侧展示下载状态。</summary>
        public void StartRemoteTemplateDownload(DatapackTemplateDescriptor descriptor, string minecraftVersion)
        {
            if (descriptor == null)
            {
                return;
            }
            CancelActiveTemplateDownload();
            SolutionName = string.IsNullOrWhiteSpace(descriptor.Name) ? "未命名模板" : descriptor.Name.Trim();
            CancellationTokenSource current = new();
            templateDownloadCts = current;
            downloadingDescriptor = descriptor;
            SolutionTemplatePath = null;
            IsTemplateDownloading = true;
            SetTemplateDownloadStatus(string.IsNullOrWhiteSpace(descriptor.Name)
                ? LocalizedMessage.Template("Message.Datapack.Downloading", "正在下载模板…")
                : LocalizedMessage.Template("Message.Datapack.DownloadingNamed", "正在下载模板：{name}…", ("name", descriptor.Name)));
            templateDownloadTask = RunTemplateDownloadAsync(descriptor, minecraftVersion ?? "", current);
        }

        private async Task RunTemplateDownloadAsync(DatapackTemplateDescriptor descriptor, string minecraftVersion, CancellationTokenSource cts)
        {
            CancellationToken token = cts.Token;
            try
            {
                string localPath = await templateService.DownloadAsync(descriptor, minecraftVersion, templateService.TemplateFolder, token);
                if (token.IsCancellationRequested || !ReferenceEquals(templateDownloadCts, cts))
                {
                    templateService.DeleteCachedTemplate(descriptor);
                    return;
                }
                SolutionTemplatePath = localPath;
                SetTemplateDownloadStatus(string.IsNullOrWhiteSpace(descriptor.Name)
                    ? LocalizedMessage.Template("Message.Datapack.DownloadCompleted", "模板下载完成")
                    : LocalizedMessage.Template("Message.Datapack.DownloadCompletedNamed", "模板下载完成：{name}", ("name", descriptor.Name)));
            }
            catch (OperationCanceledException)
            {
                templateService.DeleteCachedTemplate(descriptor);
            }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested && ReferenceEquals(templateDownloadCts, cts))
                {
                    SolutionTemplatePath = null;
                    SetTemplateDownloadStatus(LocalizedMessage.Template("Message.Datapack.DownloadFailed", "下载失败：{error}", ("error", error.Message)));
                }
                else
                {
                    templateService.DeleteCachedTemplate(descriptor);
                }
            }
            finally
            {
                if (ReferenceEquals(templateDownloadCts, cts))
                {
                    IsTemplateDownloading = false;
                }
            }
        }

        private void CancelActiveTemplateDownload()
        {
            if (templateDownloadCts == null)
            {
                return;
            }
            templateDownloadCts.Cancel();
            templateDownloadCts = null;
            templateDownloadTask = null;
            downloadingDescriptor = null;
        }

        /// <summary>放弃尚未完成的下载并清理本地缓存文件；已完成或失败的下载不会重复清理。</summary>
        private async Task CancelTemplateDownloadAsync()
        {
            CancellationTokenSource cts = templateDownloadCts;
            Task task = templateDownloadTask;
            DatapackTemplateDescriptor descriptor = downloadingDescriptor;
            templateDownloadCts = null;
            templateDownloadTask = null;
            downloadingDescriptor = null;
            if (cts != null)
            {
                bool wasPending = task != null && !task.IsCompleted;
                if (wasPending)
                {
                    cts.Cancel();
                }
                if (task != null)
                {
                    try
                    {
                        await task;
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (Exception)
                    {
                    }
                }
                cts.Dispose();
                if (wasPending && descriptor != null)
                {
                    templateService.DeleteCachedTemplate(descriptor);
                }
            }
            IsTemplateDownloading = false;
            SetTemplateDownloadStatus(null);
        }

        private void SetTemplateDownloadStatus(LocalizedMessage message)
        {
            templateStatusDescriptor = message;
            TemplateDownloadStatus = message is null ? string.Empty : message.Resolve();
        }

        private void RefreshLocalizedStatus()
        {
            if (templateStatusDescriptor is not null)
            {
                TemplateDownloadStatus = templateStatusDescriptor.Resolve();
            }
        }

        private void ShowMessage(string message)
        {
            MessagePopup ??= new MessagePopup();
            MessagePopup.PushMessage(new GeneratorMessage()
            {
                Message = message,
                MessageBrush = Brushes.Red,
                SubMessage = LocalizedMessageFacade.Format("Message.Datapack.EditorSubtitle", "数据包编辑器"),
                SubMessageBrush = Brushes.DarkGray,
                Icon = new BitmapImage(new Uri(Resource.ImageSetDirectoryPath + "firework_rocket.png", UriKind.Relative))
            });
        }

        /// <summary>
        /// 复制文件夹及文件
        /// </summary>
        /// <param name="sourceFolder">原文件路径</param>
        /// <param name="destFolder">目标文件路径</param>
        /// <returns></returns>
        public void CopyFolder(string sourceFolder, string destFolder)
        {
            try
            {
                //如果目标路径不存在,则创建目标路径
                if (!Directory.Exists(destFolder))
                {
                    Directory.CreateDirectory(destFolder);
                }
                //得到原文件根目录下的所有文件
                string[] files = Directory.GetFiles(sourceFolder);
                foreach (string file in files)
                {
                    string name = Path.GetFileName(file);
                    string dest = Path.Combine(destFolder, name);
                    File.Copy(file, dest);//复制文件
                }
                //得到原文件根目录下的所有文件夹
                string[] folders = Directory.GetDirectories(sourceFolder);
                foreach (string folder in folders)
                {
                    string name = Path.GetFileName(folder);
                    string dest = Path.Combine(destFolder, name);
                    CopyFolder(folder, dest);//构建目标路径,递归复制文件
                }
            }
            catch { }
        }
        #endregion

        #region Event
        [RelayCommand]
        /// <summary>
        /// 设置解决方案的路径
        /// </summary>
        private void SetSolutionPath()
        {
            OpenFolderDialog openFolderDialog = new()
            {
                Title = "请选择当前解决方案生成路径",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyComputer),
                ShowHiddenItems = true
            };

            if (openFolderDialog.ShowDialog().Value)
            {
                if (Directory.Exists(openFolderDialog.FolderName))
                {
                    string selectedPath = openFolderDialog.FolderName;
                    if (!GeneratorPathList.Any(item => item.Text == selectedPath))
                    {
                        GeneratorPathList.Insert(0, new VectorTextComboBoxItem() { Text = selectedPath });
                    }
                    else
                    {
                        SelectedSolutionPath = GeneratorPathList.Where(item => item.Text == selectedPath).First();
                    }

                    if (GeneratorPathList.Count > 100)
                    {
                        GeneratorPathList.Remove(GeneratorPathList.Last());
                    }
                }
            }
        }

        [RelayCommand]
        /// <summary>
        /// 属性设置窗体进入下一步
        /// </summary>
        private async Task AttributeNextStep(FrameworkElement ele)
        {
            if (IsTemplateDownloading)
            {
                ShowMessage(LocalizedMessageFacade.Format("Message.Datapack.TemplateBusy", "生成失败！模板正在下载，请稍候再试"));
                return;
            }
            if (string.IsNullOrWhiteSpace(SolutionTemplatePath) || !File.Exists(SolutionTemplatePath))
            {
                ShowMessage(LocalizedMessageFacade.Format("Message.Datapack.TemplateUnavailable", "生成失败！模板文件不可用，请返回上一步重新选择"));
                return;
            }
            #region 解决方案无名称不生成
            string targetFolder = SelectedSolutionPath?.Text;
            if (SolutionName.Trim().Length == 0 || GeneratorPathList.Count == 0 || string.IsNullOrWhiteSpace(targetFolder))
            {
                ShowMessage(LocalizedMessageFacade.Format("Message.Datapack.NameOrLocationMissing", "生成失败！解决方案名称或位置未设置"));
                return;
            }
            #endregion
            string targetSolutionFolder = Path.Combine(targetFolder, SolutionName);

            #region 复制解决方案到指定目录,并转移数据包，新建编辑页数据包节点
            if (File.Exists(SolutionTemplatePath))
            {
                File.Copy(SolutionTemplatePath, Path.Combine(targetFolder, SolutionName + ".sln"), true);
            }

            string solutionContent = File.ReadAllText(SolutionTemplatePath);
            DatapackView datapack = Window.GetWindow(ele) as DatapackView;
            DatapackViewModel context = datapack.DataContext as DatapackViewModel;
            context.EditPage ??= new();
            EditPageViewModel editContext = context.EditPage.DataContext as EditPageViewModel;
            if (solutionContent.Length > 0)
            {
                JObject data = JObject.Parse(solutionContent);
                if(data.SelectToken("Datapacks") is JArray Datapacks)
                {
                    //把数据包转移到生成目录
                    if (Datapacks.Count == 0)
                    {
                        string solutionName = Path.GetFileNameWithoutExtension(SolutionTemplatePath);
                        CopyFolder(Path.Combine(Path.GetDirectoryName(SolutionTemplatePath), solutionName), targetSolutionFolder);
                        #region 为编辑页添加数据包节点
                        DatapackTreeItem datapackTreeItems = new();
                        datapackTreeItems.HeadText.Text = SolutionName;
                        TreeViewItem treeViewItem = new()
                        {
                            Header = datapackTreeItems,
                            Uid = targetSolutionFolder
                        };
                        if (Directory.Exists(targetSolutionFolder) && Directory.GetFileSystemEntries(targetSolutionFolder).Length > 0)
                        {
                            treeViewItem.Items.Add(new TreeViewItem());
                            treeViewItem.Expanded += ContentReader.DatapackTreeItems_Expanded;
                        }
                        editContext.DatapackTreeViewItems.Add(treeViewItem);
                        #endregion
                    }
                    else
                    {
                        foreach (JValue item in Datapacks.Cast<JValue>())
                        {
                            string solutionPath = item.ToString();
                            string DatapackName = solutionPath[(solutionPath.LastIndexOf('\\') + 1)..];
                            if (DatapackName.Trim().Length == 0)
                            {
                                DatapackName = "DatapackView";
                            }
                            //把数据包转移到生成目录
                            CopyFolder(solutionPath, targetSolutionFolder);
                            #region 为编辑页添加数据包节点
                            DatapackTreeItem datapackTreeItems = new();
                            datapackTreeItems.HeadText.Text = SolutionName;
                            TreeViewItem treeViewItem = new()
                            {
                                Header = datapackTreeItems,
                                Uid = targetSolutionFolder
                            };
                            if (Directory.Exists(targetSolutionFolder) && Directory.GetFileSystemEntries(targetSolutionFolder).Length > 0)
                            {
                                treeViewItem.Items.Add(new TreeViewItem());
                                treeViewItem.Expanded += ContentReader.DatapackTreeItems_Expanded;
                            }
                            editContext.DatapackTreeViewItems.Add(treeViewItem);
                            #endregion
                        }
                    }
                }
            }
            #endregion

            #region 把当前生成路径集合写入指定文件
            await File.WriteAllLinesAsync(DatapackGeneratorFilePath, GeneratorPathList.Select(item=>item.Text));
            #endregion

            #region 导航到编辑页
            context.Navigation.Navigate(context.EditPage);
            #endregion
        }

        [RelayCommand]
        /// <summary>
        /// 属性设置窗体进入上一步
        /// </summary>
        private async Task AttributeLastStep(FrameworkElement ele)
        {
            await CancelTemplateDownloadAsync();
            //返回模板选择页
            DatapackView datapack = Window.GetWindow(ele) as DatapackView;
            DatapackViewModel context = datapack?.DataContext as DatapackViewModel;
            context?.Navigation?.Navigate(context.TemplateSelectPage);
        }
        #endregion
    }
}
