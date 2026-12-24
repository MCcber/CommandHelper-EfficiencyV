using CBHK.CustomControl.VectorComboBox;
using CBHK.Model.Datapack;
using CBHK.Utility.Data.Datapack;
using CBHK.View.Component.Datapack.TemplateSelectPage;
using CBHK.View.Generator;
using CBHK.ViewModel.Component.Datapack.HomePage;
using CBHK.ViewModel.Generator;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace CBHK.ViewModel.Component.Datapack.DatapackInitializationView
{
    public partial class TemplateSelectPageViewModel : ObservableObject
    {
        private readonly DatapackTemplateService templateService = new();
        private DatapackView dataPack;
        private CancellationTokenSource platformRequest;
        private bool initialized;
        private bool isLoaded;
        private bool isRefreshing;
        private SolutionTemplateItems lastSelectedSolution;

        [ObservableProperty]
        private ObservableCollection<SolutionTemplateItems> solutionTemplateList = [];

        [ObservableProperty]
        private CollectionViewSource solutionTemplateSource;

        [ObservableProperty]
        private ObservableCollection<VectorTextComboBoxItem> versionList = [];

        [ObservableProperty]
        private ObservableCollection<VectorTextComboBoxItem> developerNameList = [];

        [ObservableProperty]
        private ObservableCollection<VectorTextComboBoxItem> functionTypeList = [];

        [ObservableProperty]
        private ObservableCollection<VectorTextComboBoxItem> platformList = [];

        [ObservableProperty]
        private Visibility clearAllParametersVisibility = Visibility.Hidden;

        [ObservableProperty]
        private string updateDate = HomePageDate.GetLocalDate();

        [ObservableProperty]
        private string status = "";

        [ObservableProperty]
        private bool isLoading;

        [ObservableProperty]
        private string searchText = "";

        [ObservableProperty]
        private VectorTextComboBoxItem selectedVersion;

        [ObservableProperty]
        private VectorTextComboBoxItem selectedDeveloperName;

        [ObservableProperty]
        private VectorTextComboBoxItem selectedFunctionType;

        [ObservableProperty]
        private VectorTextComboBoxItem selectedPlatform;

        [ObservableProperty]
        private SolutionTemplateItems selectedSolution;

        public async Task InitializeAsync(DatapackView window)
        {
            dataPack = window;
            if (!initialized)
            {
                initialized = true;
                DatapackViewModel host = window.DataContext as DatapackViewModel;
                SolutionTemplateSource = host?.TemplateSelectPage?.FindResource("SolutionTemplateSource") as CollectionViewSource;
                isRefreshing = true;
                try
                {
                    VersionList.Clear();
                    VersionList.Add(new VectorTextComboBoxItem() { Text = "全部" });
                    foreach ((string version, string packFormat) in DatapackMinecraftVersions.All)
                    {
                        VersionList.Add(new VectorTextComboBoxItem() { Text = version });
                    }

                    PlatformList.Clear();
                    PlatformList.Add(new VectorTextComboBoxItem() { Text = "本地", ItemID = ((int)DatapackTemplatePlatform.Local).ToString() });
                    PlatformList.Add(new VectorTextComboBoxItem() { Text = "Modrinth", ItemID = ((int)DatapackTemplatePlatform.Modrinth).ToString() });
                    PlatformList.Add(new VectorTextComboBoxItem() { Text = "CurseForge", ItemID = ((int)DatapackTemplatePlatform.CurseForge).ToString() });
                    PlatformList.Add(new VectorTextComboBoxItem() { Text = "Smithed", ItemID = ((int)DatapackTemplatePlatform.Smithed).ToString() });
                    PlatformList.Add(new VectorTextComboBoxItem() { Text = "GitHub", ItemID = ((int)DatapackTemplatePlatform.GitHub).ToString() });

                    DeveloperNameList.Clear();
                    DeveloperNameList.Add(new VectorTextComboBoxItem() { Text = "全部" });
                    FunctionTypeList.Clear();
                    FunctionTypeList.Add(new VectorTextComboBoxItem() { Text = "全部" });

                    SelectedVersion = VersionList[0];
                    SelectedPlatform = PlatformList[0];
                    SelectedDeveloperName = DeveloperNameList[0];
                    SelectedFunctionType = FunctionTypeList[0];
                }
                finally
                {
                    isRefreshing = false;
                }
                isLoaded = true;
                await Task.WhenAll(LoadPlatformAsync(), LoadUpdateDateAsync(window));
                return;
            }
            await LoadPlatformAsync();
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
                // 系统代理发现也可能阻塞，和模板加载分开执行。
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

        partial void OnSearchTextChanged(string value)
        {
            UpdateFilterState();
        }

        partial void OnSelectedVersionChanged(VectorTextComboBoxItem value)
        {
            UpdateFilterState();
            if (isLoaded && !isRefreshing && SelectedPlatform != null && ParsePlatform(SelectedPlatform) != DatapackTemplatePlatform.Local)
            {
                _ = LoadPlatformAsync();
            }
        }

        partial void OnSelectedPlatformChanged(VectorTextComboBoxItem value)
        {
            UpdateFilterState();
            if (isLoaded && !isRefreshing && value != null)
            {
                _ = LoadPlatformAsync();
            }
        }

        partial void OnSelectedDeveloperNameChanged(VectorTextComboBoxItem value)
        {
            UpdateFilterState();
        }

        partial void OnSelectedFunctionTypeChanged(VectorTextComboBoxItem value)
        {
            UpdateFilterState();
        }

        partial void OnSelectedSolutionChanged(SolutionTemplateItems value)
        {
            if (value != null)
            {
                lastSelectedSolution = value;
            }
        }

        private static bool IsAll(VectorTextComboBoxItem item)
        {
            return item == null || string.IsNullOrWhiteSpace(item.Text) || item.Text == "全部";
        }

        private static DatapackTemplatePlatform ParsePlatform(VectorTextComboBoxItem item)
        {
            if (item != null && Enum.TryParse(item.ItemID, out DatapackTemplatePlatform platform))
            {
                return platform;
            }
            return DatapackTemplatePlatform.Local;
        }

        private static string PlatformDisplayName(DatapackTemplatePlatform platform)
        {
            return platform switch
            {
                DatapackTemplatePlatform.Modrinth => "Modrinth",
                DatapackTemplatePlatform.CurseForge => "CurseForge",
                DatapackTemplatePlatform.Smithed => "Smithed",
                DatapackTemplatePlatform.GitHub => "GitHub",
                _ => "本地",
            };
        }

        private void UpdateFilterState()
        {
            bool hasFilter = !IsAll(SelectedVersion) || !IsAll(SelectedDeveloperName) || !IsAll(SelectedFunctionType) || !string.IsNullOrWhiteSpace(SearchText);
            ClearAllParametersVisibility = hasFilter ? Visibility.Visible : Visibility.Hidden;
            if (isLoaded && !isRefreshing)
            {
                SolutionTemplateSource?.View?.Refresh();
            }
        }

        private async Task LoadPlatformAsync()
        {
            platformRequest?.Cancel();
            platformRequest?.Dispose();
            CancellationTokenSource current = new();
            platformRequest = current;
            CancellationToken token = current.Token;

            DatapackTemplatePlatform platform = SelectedPlatform == null ? DatapackTemplatePlatform.Local : ParsePlatform(SelectedPlatform);
            string minecraftVersion = IsAll(SelectedVersion) ? "" : SelectedVersion.Text;
            string query = SearchText == null ? "" : SearchText.Trim();
            Status = "正在加载模板…";
            IsLoading = true;
            isRefreshing = true;
            try
            {
                // 切换平台或刷新时先移除上一批模板，加载失败也不会误显示旧平台的结果。
                lastSelectedSolution = null;
                SolutionTemplateList.Clear();
                RebuildFilterLists(new HashSet<string>(StringComparer.OrdinalIgnoreCase), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            }
            finally
            {
                isRefreshing = false;
            }
            SolutionTemplateSource?.View?.Refresh();
            UpdateFilterState();
            try
            {
                List<DatapackTemplateDescriptor> descriptors = await templateService.BrowseAsync(platform, minecraftVersion, query, token);
                if (token.IsCancellationRequested)
                {
                    if (ReferenceEquals(platformRequest, current))
                    {
                        IsLoading = false;
                    }
                    return;
                }
                List<SolutionTemplateItems> remoteItems = [];
                isRefreshing = true;
                try
                {
                    lastSelectedSolution = null;
                    SolutionTemplateList.Clear();
                    HashSet<string> developers = new(StringComparer.OrdinalIgnoreCase);
                    HashSet<string> types = new(StringComparer.OrdinalIgnoreCase);
                    foreach (DatapackTemplateDescriptor descriptor in descriptors)
                    {
                        if (!string.IsNullOrWhiteSpace(descriptor.Developer))
                        {
                            developers.Add(descriptor.Developer.Trim());
                        }
                        foreach (string tag in descriptor.Tags)
                        {
                            if (!string.IsNullOrWhiteSpace(tag))
                            {
                                types.Add(tag.Trim());
                            }
                        }
                        SolutionTemplateItems item = new()
                        {
                            Margin = new Thickness(0, 0, 0, 10),
                            Uid = descriptor.Uid,
                            Descriptor = descriptor,
                            IsRemote = descriptor.IsRemote,
                            SolutionName = string.IsNullOrWhiteSpace(descriptor.Name) ? "未命名模板" : descriptor.Name,
                            Description = descriptor.Description ?? "",
                            Developer = string.IsNullOrWhiteSpace(descriptor.Developer) ? "未知作者" : descriptor.Developer,
                            Version = descriptor.Version ?? "",
                            SolutionVersion = descriptor.SolutionVersion ?? "",
                            Category = ResolvePrimaryCategory(descriptor),
                            Tags = descriptor.Tags ?? [],
                        };
                        if (!descriptor.IsRemote && !string.IsNullOrWhiteSpace(descriptor.IconPath) && File.Exists(descriptor.IconPath))
                        {
                            try
                            {
                                BitmapImage icon = new(new Uri(descriptor.IconPath, UriKind.Absolute));
                                icon.CacheOption = BitmapCacheOption.OnLoad;
                                icon.Freeze();
                                item.IconImageSource = icon;
                            }
                            catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or UriFormatException)
                            {
                                Trace.TraceInformation("读取模板图标失败：{0}", error.Message);
                            }
                        }
                        SolutionTemplateList.Add(item);
                        if (descriptor.IsRemote)
                        {
                            remoteItems.Add(item);
                        }
                    }
                    RebuildFilterLists(developers, types);
                }
                finally
                {
                    isRefreshing = false;
                }
                SolutionTemplateSource?.View?.Refresh();
                UpdateFilterState();
                if (remoteItems.Count > 0)
                {
                    _ = LoadRemoteIconsAsync(remoteItems, token);
                }
                string platformName = PlatformDisplayName(platform);
                if (descriptors.Count == 0)
                {
                    Status = platform == DatapackTemplatePlatform.Local ? "没有找到模板" : $"没有找到 {platformName} 模板";
                }
                else
                {
                    Status = platform == DatapackTemplatePlatform.Local ? $"已加载 {descriptors.Count} 个本地模板" : $"已加载 {descriptors.Count} 个 {platformName} 模板";
                }
                if (ReferenceEquals(platformRequest, current))
                {
                    IsLoading = false;
                }
            }
            catch (OperationCanceledException)
            {
                if (!token.IsCancellationRequested)
                {
                    Status = "加载失败：请求超时";
                }
                if (ReferenceEquals(platformRequest, current))
                {
                    IsLoading = false;
                }
            }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested)
                {
                    Status = "加载失败：" + error.Message;
                }
                if (ReferenceEquals(platformRequest, current))
                {
                    IsLoading = false;
                }
            }
        }

        /// <summary>远程模板的图标由平台接口异步读取，读取失败保留默认图标，不阻塞列表显示。</summary>
        private async Task LoadRemoteIconsAsync(List<SolutionTemplateItems> items, CancellationToken cancellationToken)
        {
            using SemaphoreSlim gate = new(8);
            List<Task> tasks = [];
            foreach (SolutionTemplateItems item in items)
            {
                tasks.Add(LoadRemoteIconAsync(item, gate, cancellationToken));
            }
            await Task.WhenAll(tasks);
        }

        private async Task LoadRemoteIconAsync(SolutionTemplateItems item, SemaphoreSlim gate, CancellationToken cancellationToken)
        {
            bool entered = false;
            try
            {
                await gate.WaitAsync(cancellationToken);
                entered = true;
                cancellationToken.ThrowIfCancellationRequested();
                byte[] data = await templateService.GetIconAsync(item.Descriptor, cancellationToken);
                if (data is null || data.Length == 0 || cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                item.IconImageSource = DecodeTemplateIcon(data);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                Trace.TraceInformation("读取远程模板图标失败：{0}", error.Message);
            }
            finally
            {
                if (entered)
                {
                    gate.Release();
                }
            }
        }

        private static BitmapImage DecodeTemplateIcon(byte[] data)
        {
            using MemoryStream stream = new(data, false);
            BitmapImage icon = new();
            icon.BeginInit();
            icon.CacheOption = BitmapCacheOption.OnLoad;
            icon.StreamSource = stream;
            icon.EndInit();
            icon.Freeze();
            return icon;
        }

        private static string ResolvePrimaryCategory(DatapackTemplateDescriptor descriptor)
        {
            if (descriptor == null)
            {
                return "";
            }
            if (!string.IsNullOrWhiteSpace(descriptor.Type))
            {
                foreach (string part in descriptor.Type.Split([',', '，', ';', '；', '/'], StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!string.IsNullOrWhiteSpace(part))
                    {
                        return part.Trim();
                    }
                }
            }
            if (descriptor.Tags != null)
            {
                foreach (string tag in descriptor.Tags)
                {
                    if (!string.IsNullOrWhiteSpace(tag))
                    {
                        return tag.Trim();
                    }
                }
            }
            return "";
        }

        private void RebuildFilterLists(HashSet<string> developers, HashSet<string> types)
        {
            SelectedDeveloperName = null;
            SelectedFunctionType = null;
            DeveloperNameList.Clear();
            DeveloperNameList.Add(new VectorTextComboBoxItem() { Text = "全部" });
            foreach (string developer in developers.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
            {
                DeveloperNameList.Add(new VectorTextComboBoxItem() { Text = developer });
            }
            FunctionTypeList.Clear();
            FunctionTypeList.Add(new VectorTextComboBoxItem() { Text = "全部" });
            foreach (string type in types.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
            {
                FunctionTypeList.Add(new VectorTextComboBoxItem() { Text = type });
            }
            SelectedDeveloperName = DeveloperNameList[0];
            SelectedFunctionType = FunctionTypeList[0];
        }

        private async Task NavigationToGenerateSetupPage()
        {
            SolutionTemplateItems target = lastSelectedSolution ?? SelectedSolution;
            if (target == null || !SolutionTemplateList.Contains(target))
            {
                Status = "请先选择一个模板";
                return;
            }
            string localPath = target.Uid;
            DatapackViewModel context = dataPack?.DataContext as DatapackViewModel;
            if (context == null)
            {
                return;
            }
            context.DatapackGenerateSetupPage ??= new();
            DatapackGenerateSetupPageViewModel setUpContext = context.DatapackGenerateSetupPage.DataContext as DatapackGenerateSetupPageViewModel;
            if (setUpContext == null)
            {
                return;
            }
            if (target.IsRemote)
            {
                if (target.Descriptor == null)
                {
                    Status = "模板信息不可用";
                    return;
                }
                string minecraftVersion = IsAll(SelectedVersion) ? "" : SelectedVersion.Text;
                // 先进入配置页，再在后台下载模板；下载状态显示在配置页标题右侧。
                setUpContext.StartRemoteTemplateDownload(target.Descriptor, minecraftVersion);
                context.Navigation.Navigate(context.DatapackGenerateSetupPage);
                return;
            }
            if (string.IsNullOrWhiteSpace(localPath))
            {
                Status = "模板文件不可用";
                return;
            }
            await setUpContext.SetLocalTemplateAsync(localPath, target.SolutionName);
            context.Navigation.Navigate(context.DatapackGenerateSetupPage);
        }

        public void ClearFilterParameters(object sender, MouseButtonEventArgs e)
        {
            SearchText = "";
            if (VersionList.Count > 0)
            {
                SelectedVersion = VersionList[0];
            }
            if (DeveloperNameList.Count > 0)
            {
                SelectedDeveloperName = DeveloperNameList[0];
            }
            if (FunctionTypeList.Count > 0)
            {
                SelectedFunctionType = FunctionTypeList[0];
            }
            ClearAllParametersVisibility = Visibility.Hidden;
        }

        [RelayCommand]
        private void TemplateLastStep(Page page)
        {
            DatapackViewModel context = dataPack?.DataContext as DatapackViewModel;
            context?.Navigation?.Navigate(context.HomePage);
        }

        [RelayCommand]
        private async Task TemplateNextStep(Page page)
        {
            await NavigationToGenerateSetupPage();
        }

        public void SolutionTemplateViewSource_Filter(object sender, FilterEventArgs e)
        {
            if (!isLoaded || isRefreshing)
            {
                return;
            }
            if (e.Item is not SolutionTemplateItems item)
            {
                e.Accepted = true;
                return;
            }
            string query = SearchText == null ? "" : SearchText.Trim();
            bool searchOk = query.Length == 0
                || (item.SolutionName ?? "").Contains(query, StringComparison.OrdinalIgnoreCase)
                || (item.Description ?? "").Contains(query, StringComparison.OrdinalIgnoreCase);
            bool versionOk = true;
            if (!item.IsRemote && !IsAll(SelectedVersion))
            {
                string expected = DatapackMinecraftVersions.GetPackFormat(SelectedVersion.Text);
                if (!string.IsNullOrWhiteSpace(expected))
                {
                    versionOk = string.Equals((item.Version ?? "").Trim(), expected, StringComparison.OrdinalIgnoreCase);
                }
            }
            bool developerOk = IsAll(SelectedDeveloperName) || string.Equals((item.Developer ?? "").Trim(), SelectedDeveloperName.Text, StringComparison.OrdinalIgnoreCase);
            bool typeOk = IsAll(SelectedFunctionType) || item.Tags.Any(tag => string.Equals(tag, SelectedFunctionType.Text, StringComparison.OrdinalIgnoreCase));
            e.Accepted = searchOk && versionOk && developerOk && typeOk;
        }

        public async void SolutionViewer_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is ListView listView && e.OriginalSource is DependencyObject source)
            {
                ListViewItem container = ItemsControl.ContainerFromElement(listView, source) as ListViewItem;
                if (container?.DataContext is not SolutionTemplateItems clicked)
                {
                    return;
                }
                listView.SelectedItem = clicked;
                lastSelectedSolution = clicked;
                SelectedSolution = clicked;
            }
            else
            {
                return;
            }
            await NavigationToGenerateSetupPage();
        }
    }
}
