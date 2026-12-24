using CBHK.Interface.Visual;
using CBHK.Utility.Visual.MessageTip;
using CBHK.View.Component.Datapack.EditPage;
using CBHK.View.Generator;
using CBHK.ViewModel.Component.Datapack.EditPage;
using CBHK.ViewModel.Generator;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace CBHK.ViewModel.Component.Datapack.HomePage
{
    public partial class HomePageViewModel : ObservableObject, IPageViewModel
    {
        private readonly string recentFolder = Path.Combine(AppContext.BaseDirectory, @"Resource\Configs\Datapack\Data\RecentTemplates");
        private DatapackView dataPack;
        private List<RecentProject> projects = [];
        private bool initialized;

        public MessagePopup MessagePopup { get; set; }

        [ObservableProperty]
        private string searchText = "";

        [ObservableProperty]
        private IReadOnlyList<RecentGroup> groups = [];

        [ObservableProperty]
        private string status = "";

        [ObservableProperty]
        private string updateDate = HomePageDate.GetLocalDate();

        [ObservableProperty]
        private string emptyHint = "正在读取最近的项目…";

        public async Task InitializeAsync(DatapackView window)
        {
            dataPack = window;
            if (initialized)
            {
                return;
            }
            initialized = true;
            await Task.WhenAll(LoadProjectsAsync(), LoadUpdateDateAsync(window));
        }

        private async Task LoadUpdateDateAsync(DatapackView window)
        {
            using CancellationTokenSource cancellation = new();
            void CancelLookup(object sender, EventArgs args)
            {
                cancellation.Cancel();
            }

            window.Closed += CancelLookup;
            try
            {
                // 系统代理发现也可能阻塞，和项目加载分开执行。
                string date = await Task.Run(() => HomePageDate.GetRemoteDateAsync(cancellation.Token));
                if (!cancellation.IsCancellationRequested && date != null)
                {
                    UpdateDate = date;
                }
            }
            finally
            {
                window.Closed -= CancelLookup;
            }
        }

        private async Task LoadProjectsAsync()
        {
            try
            {
                projects = await Task.Run(ReadRecentProjects);
                RefreshGroups();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                EmptyHint = "无法读取最近的项目";
                Status = error.Message;
            }
        }

        private List<RecentProject> ReadRecentProjects()
        {
            List<RecentProject> result = [];
            if (!Directory.Exists(recentFolder))
            {
                return result;
            }

            foreach (string path in Directory.EnumerateFiles(recentFolder))
            {
                try
                {
                    JObject data = JObject.Parse(File.ReadAllText(path));
                    bool.TryParse(data["stable"]?.ToString(), out bool pinned);
                    string folder = (data["Datapacks"] as JArray)?.First?.ToString();
                    result.Add(new RecentProject(path, string.IsNullOrWhiteSpace(folder) ? Path.GetDirectoryName(path) : folder,
                        File.GetLastWriteTime(path), pinned));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
                {
                    // 单个损坏或正在写入的记录不影响其他项目。
                    System.Diagnostics.Trace.TraceWarning("读取最近项目 {0} 失败：{1}", path, error.Message);
                }
            }
            return result.OrderByDescending(item => item.Modified).ToList();
        }

        partial void OnSearchTextChanged(string value)
        {
            RefreshGroups();
        }

        [RelayCommand]
        private void ClearSearch()
        {
            SearchText = "";
        }

        [RelayCommand]
        private void RefreshGroups()
        {
            string query = SearchText.Trim();
            DateTime today = DateTime.Today;
            DateTime monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            string[] labels = ["已固定", "今天", "昨天", "本周", "上周", "更早"];
            int GroupIndex(RecentProject item)
            {
                if (item.IsPinned) return 0;
                DateTime day = item.Modified.Date;
                if (day >= today) return 1;
                if (day == today.AddDays(-1)) return 2;
                if (day >= monday) return 3;
                return day >= monday.AddDays(-7) ? 4 : 5;
            }

            // 保留原有的名称正则搜索；输入路径或尚未输完的表达式时仍可按字面匹配。
            Regex pattern = null;
            if (query.Length > 0)
            {
                try
                {
                    pattern = new Regex(query, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(40));
                }
                catch (ArgumentException) { }
            }
            bool Matches(RecentProject item)
            {
                if (item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    item.Folder.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                try
                {
                    return pattern?.IsMatch(item.Name) == true;
                }
                catch (RegexMatchTimeoutException)
                {
                    pattern = null;
                    return false;
                }
            }

            Groups = projects.Where(Matches).GroupBy(GroupIndex).OrderBy(group => group.Key)
                .Select(group => new RecentGroup(labels[group.Key], group.ToList())).ToList();
            EmptyHint = query.Length == 0 ? "暂无最近使用的项目" : "没有匹配的项目";
            Status = query.Length == 0 ? "" : $"找到 {Groups.Sum(group => group.Items.Count)} 个项目";
        }

        [RelayCommand]
        private void TogglePin(RecentProject project)
        {
            int index = projects.IndexOf(project);
            if (index >= 0)
            {
                projects[index] = project with { IsPinned = !project.IsPinned };
                RefreshGroups();
            }
        }

        [RelayCommand]
        private void OpenRecent(RecentProject project)
        {
            if (!File.Exists(project.FilePath))
            {
                projects.Remove(project);
                RefreshGroups();
                Status = $"找不到项目文件 {project.Name}";
                return;
            }

            List<TreeViewItem> items;
            try
            {
                items = ContentReader.ReadTheContentOfTheSpecifiedPath(project.FilePath);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                Status = error.Message;
                return;
            }
            if (items.Count == 0)
            {
                Status = $"找不到 {project.Name} 中的数据包目录";
                return;
            }
            NavigationToEditPage();
            DatapackViewModel context = (DatapackViewModel)dataPack.DataContext;
            EditPageViewModel editor = (EditPageViewModel)context.EditPage.DataContext;
            foreach (TreeViewItem item in items)
            {
                editor.DatapackTreeViewItems.Add(item);
            }
            dataPack.Width = Math.Max(dataPack.Width, 1024);
            dataPack.Height = Math.Max(dataPack.Height, 700);
        }

        [RelayCommand]
        private void NavigationToEditPage()
        {
            DatapackViewModel context = (DatapackViewModel)dataPack.DataContext;
            context.EditPage ??= new();
            context.Navigation.Navigate(context.EditPage);
        }

        /// <summary>
        /// 循环载入本地数据包文件
        /// </summary>
        /// <param name="filePathes"></param>
        /// <returns></returns>
        private async Task LoadLocalFileLoop(string[] filePathes)
        {
            NavigationToEditPage();
            DatapackViewModel context = dataPack.DataContext as DatapackViewModel;
            EditPageViewModel editContext = context.EditPage.DataContext as EditPageViewModel;
            await dataPack.Dispatcher.InvokeAsync(() =>
            {
                foreach (string fileName in filePathes)
                {
                    string externsion = Path.GetExtension(fileName);
                    if ((!File.Exists(fileName) || !ContentReader.ReadableFileExtensionList.Contains(externsion)) && !Directory.Exists(fileName))
                    {
                        continue;
                    }
                    List<TreeViewItem> result = ContentReader.ReadTheContentOfTheSpecifiedPath(fileName,editContext);
                    foreach (TreeViewItem item in result)
                        editContext.DatapackTreeViewItems.Add(item);
                }
            });
        }

        [RelayCommand]
        /// <summary>
        /// 打开本地文件
        /// </summary>
        private async Task OpenLocalFile()
        {
            OpenFileDialog fileBrowser = new()
            {
                Multiselect = true,
                RestoreDirectory = true,
                Title = "请选择一个或多个与Minecraft相关的文件",
                Filter = "Minecraft函数文件|*.mcfunction;|JSON文件|*.json"
            };

            if (fileBrowser.ShowDialog() == true)
            {
                await LoadLocalFileLoop(fileBrowser.FileNames);
            }
        }

        [RelayCommand]
        /// <summary>
        /// 打开本地文件夹
        /// </summary>
        /// <exception cref="NotImplementedException"></exception>
        private async Task OpenLocalFolder()
        {
            OpenFolderDialog openFolderDialog = new()
            {
                Title = "请选择要编辑的Minecraft相关文件夹",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyComputer),
                ShowHiddenItems = true,
            };
            if (openFolderDialog.ShowDialog().Value && Directory.Exists(openFolderDialog.FolderName))
            {
                string[] files = Directory.GetFileSystemEntries(openFolderDialog.FolderName);
                await LoadLocalFileLoop(files);
            }
        }

        [RelayCommand]
        /// <summary>
        /// 打开本地项目
        /// </summary>
        private void OpenLocalProject()
        {
            System.Windows.Forms.OpenFileDialog openFileDialog = new()
            {
                Title = "请选择要编辑的项目路径",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyComputer),
                Multiselect = false,
                ShowHiddenFiles = true,
                Filter = "解决方案|*.sln;",
                RestoreDirectory = true
            };
            if (openFileDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK && File.Exists(openFileDialog.FileName))
            {
                dataPack.Hide();
                DatapackViewModel context = dataPack.DataContext as DatapackViewModel;
                context.EditPage ??= new EditPageView();
                EditPageViewModel editContext = context.EditPage.DataContext as EditPageViewModel;
                NavigationToEditPage();
                List<TreeViewItem> result = ContentReader.ReadTheContentOfTheSpecifiedPath(openFileDialog.FileName);
                foreach (TreeViewItem item in result)
                {
                    if(File.Exists(item.Uid))
                    {
                        item.MouseDoubleClick += editContext.DoubleClickAnalysisAndOpenAsync;
                    }
                    editContext.DatapackTreeViewItems.Add(item);
                }
                dataPack.Width = 1024;
                dataPack.Height = 700;
                dataPack.Topmost = true;
                dataPack.Show();
                dataPack.Topmost = false;
            }
        }

        [RelayCommand]
        /// <summary>
        ///  创建本地数据包
        /// </summary>
        /// <exception cref="NotImplementedException"></exception>
        private void CreateLocalDataPack()
        {
            DatapackViewModel context = dataPack.DataContext as DatapackViewModel;
            context.TemplateSelectPage ??= new();
            context.Navigation.Navigate(context.TemplateSelectPage);
        }
    }
}
