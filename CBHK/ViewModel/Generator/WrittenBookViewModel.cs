using CBHK.CustomControl.Input;
using CBHK.CustomControl.TextElement;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Interface.Visual;
using CBHK.Model.Constant;
using CBHK.Model.Data;
using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Common;
using CBHK.Utility.Data;
using CBHK.Utility.Data.Mcdoc;
using CBHK.Utility.Visual.MessageTip;
using CBHK.View;
using CBHK.View.Component.WrittenBook;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Prism.Ioc;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CBHK.ViewModel.Generator
{
    /// <summary>
    /// 成书生成器：Word 文档式统一工作区。
    /// 页面列表、活动页/活动编辑器、布局模式、目录与行为记录都在这里；
    /// 格式化、自动分页、目录生成按 partial 文件拆分。
    /// </summary>
    public partial class WrittenBookViewModel : McdocGeneratorViewModelBase, IPageViewModel
    {
        #region Field
        private readonly IContainerProvider container;
        private readonly Resource resource;
        private readonly IWrittenBookDialogService dialogService;

        public WrittenBookViewModel(IContainerProvider container, Resource resource, IWrittenBookDialogService dialogService, IWrittenBookTreeLoader treeLoader = null) : base(resource, "written_book")
        {
            this.container = container;
            this.resource = resource;
            this.dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
            this.treeLoader = treeLoader ?? new WrittenBookMcdocTreeLoader();
            InitializeAssist();
        }
        private WrittenBookPageSurface leftSurface;
        private RichTextBox activeEditor;
        private TextPointer selectionStartCache;
        private TextPointer selectionEndCache;
        private bool surfacesAttached;
        private bool versionSelectionReady;
        private readonly WrittenBookEditGuard editGuard = new();

        private bool isReflowing { get => editGuard.IsActive(WrittenBookEditChannel.Reflowing); set => editGuard.Set(WrittenBookEditChannel.Reflowing, value); }
        private bool reflowScheduled;
        private RichTextBox pendingReflowEditor;
        private bool isRefreshingToc { get => editGuard.IsActive(WrittenBookEditChannel.RefreshingToc); set => editGuard.Set(WrittenBookEditChannel.RefreshingToc, value); }
        private bool isSyncingJump { get => editGuard.IsActive(WrittenBookEditChannel.SyncingJump); set => editGuard.Set(WrittenBookEditChannel.SyncingJump, value); }
        private bool hasGeneratedToc;
        private int lastTocPageCount = 1;

        /// <summary>流文档链表，每个成员代表成书中的一页。</summary>
        public List<WrittenBookPage> WrittenBookPages = [];

        /// <summary>内部工具调用结果。</summary>
        public bool AsInternalTool = false;
        public string result = "";
        public string object_result = "";
        public List<EnabledFlowDocument> HistroyFlowDocumentList = [];

        /// <summary>与旧内部工具路径保持一致的消息弹窗引用。</summary>
        public MessagePopup MessagePopup { get; set; }

        private string iconPath = "pack://application:,,,/CBHK;component/Resource/Common/Image/SpawnerIcon/IconWrittenBook.png";
        private readonly ImageSource defaultSuccessIcon = new BitmapImage(new Uri("pack://application:,,,/CBHK;component/Resource/Common/Image/SpawnerIcon/IconWrittenBook.png", UriKind.RelativeOrAbsolute));

        #endregion

        #region Property
        /// <summary>总页数。</summary>
        [ObservableProperty]
        private int maxPage = 1;

        /// <summary>当前页码下标。</summary>
        [ObservableProperty]
        private int currentPageIndex = 0;

        /// <summary>当前页码与总页数数据。</summary>
        [ObservableProperty]
        private string pageData = "页面 ：1/1";

        [ObservableProperty]
        private bool canGoPrevious;

        [ObservableProperty]
        private bool canGoNext;

        /// <summary>被选择文本的字体颜色。</summary>
        [ObservableProperty]
        private Color selectionColor = Color.FromRgb(0, 0, 0);

        /// <summary>显示结果。</summary>
        [ObservableProperty]
        private bool showGeneratorResult = false;

        /// <summary>跳转页面数字。</summary>
        [ObservableProperty]
        private int jumpSpecificPageNumber;

        /// <summary>左下角行为记录器文本。</summary>
        [ObservableProperty]
        private string behaviorLogText = string.Empty;

        /// <summary>当前页段落块统计。</summary>
        [ObservableProperty]
        private string pageParagraphText = "段落 1/7";

        /// <summary>当前页 UTF-8 字节统计。</summary>
        [ObservableProperty]
        private string pageByteText = "字节 2/1024";

        public ObservableCollection<string> BehaviorLogs { get; } = [];

        #region 版本数据源与已选择版本
        [ObservableProperty]
        public ObservableCollection<VectorTextComboBoxItem> versionSource = CreateVersionItems();

        [ObservableProperty]
        private VectorTextComboBoxItem selectedVersion;
        #endregion
        #endregion

        #region 生命周期与页面绑定
        /// <summary>由窗口 Loaded 时调用：接入只读成书预览，左侧为绑定 mcdoc 树的成书 JSON。</summary>
        public void ActivateBookTree(McdocTreeRowView tree)
        {
            if (tree is not null)
            {
                bookTree = tree;
            }
        }

        public void AttachPageSurfaces(WrittenBookPageSurface preview)
        {
            if (preview is null)
            {
                return;
            }
            if (!previewSurfaces.Contains(preview))
            {
                previewSurfaces.Add(preview);
                preview.SetPageSide(true);
                preview.BackgroundMissing += message => Log("成书背景纹理缺失或无法读取：" + message);
                preview.PreviewBuildFailed += message => Log("预览文档生成失败：" + message);
                preview.CommentInvoked += SelectCommentFromPreview;
            }
            if (surfacesAttached)
            {
                preview.AttachPage(GetActivePage());
                UpdatePreviewPageNumbers();
                RefreshCommentVisuals();
                return;
            }
            surfacesAttached = true;
            leftSurface = preview;
            InitializePages();
            if (SelectedVersion is null && VersionSource.Count > 0)
            {
                SelectedVersion = VersionSource[0];
            }
            InitializeThemeTracking();
            AttachBookEngine();
            RefreshVisiblePages();
            InitializeProjectSubsystem();
            versionSelectionReady = true;
            lastSelectedVersionText ??= CurrentVersionText;
        }

        private void InitializePages()
        {
            if (WrittenBookPages.Count == 0)
            {
                if (HistroyFlowDocumentList.Count > 0)
                {
                    foreach (EnabledFlowDocument document in HistroyFlowDocumentList)
                    {
                        document.FontFamily = new FontFamily("Bitstream Vera Sans Mono");
                        WrittenBookPages.Add(new WrittenBookPage { Document = document });
                    }
                }
                else
                {
                    WrittenBookPages.Add(new WrittenBookPage { Document = WrittenBookDocumentCodec.CreateEmptyDocument() });
                }
            }
            if (CurrentPageIndex < 0)
            {
                CurrentPageIndex = 0;
            }
            if (CurrentPageIndex >= WrittenBookPages.Count)
            {
                CurrentPageIndex = Math.Max(0, WrittenBookPages.Count - 1);
            }
        }

        private void RefreshVisiblePages()
        {
            if (!surfacesAttached || WrittenBookPages.Count == 0)
            {
                UpdatePageViewDisplay();
                return;
            }
            CurrentPageIndex = Math.Clamp(CurrentPageIndex, 0, WrittenBookPages.Count - 1);
            WrittenBookPage activePage = WrittenBookPages[CurrentPageIndex];
            bool previousReflow = isReflowing;
            isReflowing = true;
            try
            {
                EnsureModelEditorForActivePage(activePage);
                AttachActivePageToSurfaces(activePage);
            }
            finally
            {
                isReflowing = previousReflow;
            }
            UpdateActiveEditor();
            UpdatePageViewDisplay();
        }

        private void UpdateActiveEditor()
        {
            activeEditor = modelEditor;
        }

        /// <summary>只切换当前页并刷新画布，不创建新页。</summary>
        private void ActivatePage(int index, bool focusEditor)
        {
            if (WrittenBookPages.Count == 0)
            {
                return;
            }
            int target = Math.Clamp(index, 0, WrittenBookPages.Count - 1);
            CurrentPageIndex = target;
            RefreshVisiblePages();
            if (focusEditor)
            {
                FocusBookTreeForActivePage();
            }
        }

        private void FocusBookTreeForActivePage()
        {
            RequestFocus(WrittenBookFocusTarget.BookTree);
        }

        private WrittenBookPageSurface GetSurfaceForPage(WrittenBookPage page)
        {
            if (page is null || leftSurface is null)
            {
                return null;
            }
            return ReferenceEquals(leftSurface.CurrentPage, page) ? leftSurface : null;
        }

        private WrittenBookPage GetActivePage()
        {
            if (CurrentPageIndex < 0 || CurrentPageIndex >= WrittenBookPages.Count)
            {
                return null;
            }
            return WrittenBookPages[CurrentPageIndex];
        }

        private WrittenBookPage FindPageForEditor(RichTextBox editor)
        {
            if (editor is not null && ReferenceEquals(editor, modelEditor))
            {
                return GetActivePage();
            }
            return null;
        }

        private void UpdatePageViewDisplay()
        {
            MaxPage = WrittenBookPages.Count > 0 ? WrittenBookPages.Count : 1;
            CurrentPageIndex = Math.Clamp(CurrentPageIndex, 0, Math.Max(0, WrittenBookPages.Count - 1));
            PageData = "页面 ：" + (CurrentPageIndex + 1).ToString() + "/" + MaxPage.ToString();
            CanGoPrevious = CurrentPageIndex > 0;
            CanGoNext = CurrentPageIndex < WrittenBookPages.Count - 1;
            UpdatePreviewPageNumbers();
            UpdatePageMetrics();
            ResolveBookmarksAndCrossReferences();
            ValidateReviewAnchors();
            RefreshPageEntries();
            UpdatePrecheck();
            SyncSourceFromPages();
            OnPresentationPageChanged();
        }

        private void UpdatePageMetrics()
        {
            WrittenBookPage page = GetActivePage();
            if (page is null)
            {
                PageParagraphText = "段落 0/" + WrittenBookLimits.MaxLines.ToString();
                PageByteText = "字节 0/" + WrittenBookLimits.MaxBytes.ToString();
                return;
            }
            (int bytes, int lines) = WrittenBookDocumentCodec.MeasureDocument(page.Document);
            PageParagraphText = "段落 " + lines.ToString() + "/" + WrittenBookLimits.MaxLines.ToString();
            PageByteText = "字节 " + bytes.ToString() + "/" + WrittenBookLimits.MaxBytes.ToString();
        }

        private void Log(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }
            string entry = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message;
            BehaviorLogs.Clear();
            BehaviorLogs.Add(entry);
            BehaviorLogText = entry;
        }
        #endregion

        #region 翻页命令
        [RelayCommand]
        private void PreviousPage()
        {
            if (CurrentPageIndex > 0)
            {
                ActivatePage(CurrentPageIndex - 1, true);
            }
        }

        [RelayCommand]
        private void NextPage()
        {
            if (CurrentPageIndex < WrittenBookPages.Count - 1)
            {
                ActivatePage(CurrentPageIndex + 1, true);
            }
        }

        /// <summary>按下回车后定位到指定页面。</summary>
        public void JumpToSpecificPage_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                JumpToSpecificPage();
            }
        }

        private void JumpToSpecificPage()
        {
            if (isSyncingJump || !surfacesAttached)
            {
                return;
            }
            if (JumpSpecificPageNumber > 0 && JumpSpecificPageNumber <= WrittenBookPages.Count)
            {
                ActivatePage(JumpSpecificPageNumber - 1, true);
            }
            else if (JumpSpecificPageNumber < 1)
            {
                isSyncingJump = true;
                JumpSpecificPageNumber = 1;
                isSyncingJump = false;
            }
        }

        partial void OnJumpSpecificPageNumberChanged(int value)
        {
            if (!isSyncingJump && surfacesAttached && value >= 1 && value <= WrittenBookPages.Count && value - 1 != CurrentPageIndex)
            {
                ActivatePage(value - 1, true);
            }
        }
        #endregion

        #region 版本与生成
        public void Version_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // 共享功能区在切换工作区子窗口时会重绑 ItemsSource/SelectedItem；旧子窗口的延迟事件不应把干净工程标记为已修改。
            if (sender is ComboBox combo && combo.DataContext is WrittenBookViewModel owner && !ReferenceEquals(owner, this))
            {
                return;
            }
            // 切换目标生成版本会自动迁移 mcdoc schema 并改写工程结构；同 schema 的切换只更新版本状态。
            ApplyVersionForSelection(true);
        }

        partial void OnSelectedVersionChanged(VectorTextComboBoxItem value)
        {
            if (!isRestoringProject && value is not null)
            {
                ApplyVersionForSelection(false);
            }
        }

        public string CurrentVersionText => SelectedVersion?.Text ?? (VersionSource.Count > 0 ? VersionSource[0].Text : "1.21.5");

        [RelayCommand]
        /// <summary>执行生成。</summary>
        private async Task Run()
        {
            if (!AsInternalTool)
            {
                try
                {
                    FlushPendingSourceEdit();
                    FlushEditBurst();
                    UpdatePrecheck();
                    if (PrecheckIssues.Count > 0)
                    {
                        if (!ConfirmPrecheck(PrecheckIssues.ToList()))
                        {
                            Log("生成前检查未通过，已取消生成");
                            await Task.CompletedTask;
                            return;
                        }
                        Log("已跳过生成前检查的 " + PrecheckIssues.Count.ToString() + " 项告警");
                    }
                    JObject bookRoot = parsedBook?.Root;
                    if (bookRoot is null && !string.IsNullOrWhiteSpace(JsonText))
                    {
                        try
                        {
                            bookRoot = JObject.Parse(JsonText);
                        }
                        catch (JsonException exception)
                        {
                            Log("成书 JSON 解析失败：" + exception.Message);
                            return;
                        }
                    }
                    bookRoot ??= WrittenBookBookJsonCodec.CreateSeedRoot(
                        parsedBook?.TitlePlain ?? string.Empty,
                        parsedBook?.AuthorPlain ?? string.Empty);
                    bookRoot = ApplyEntrySpacingForGeneration(bookRoot);
                    string resultText = WrittenBookCommandBuilder.BuildFromBookJson(bookRoot, WrittenBookPages, CurrentVersionText);
                    if (ShowGeneratorResult)
                    {
                        DisplayerView displayer = container?.Resolve<DisplayerView>();
                        if (displayer is not null && displayer.DataContext is DisplayerViewModel displayerViewModel)
                        {
                            displayer.Show();
                            displayerViewModel.GeneratorResult(resultText, "成书", iconPath);
                        }
                    }
                    else
                    {
                        Clipboard.SetText(resultText);
                        if (MessagePopup is not null)
                        {
                            MessagePopup.PushMessage(new GeneratorMessage()
                            {
                                Message = "生成成功",
                                SubMessage = "成书生成器",
                                Icon = defaultSuccessIcon
                            });
                        }
                    }
                    Log("已按版本 " + CurrentVersionText + " 生成成书命令" + (hasGeneratedToc ? "（含目录）" : ""));
                }
                catch (Exception exception)
                {
                    Log("生成失败：" + exception.Message);
                }
                await Task.CompletedTask;
            }
            else
            {
                try
                {
                    FlushPendingSourceEdit();
                    HistroyFlowDocumentList = WrittenBookPages.Select(page => page.Document).ToList();
                    foreach (WrittenBookPage page in WrittenBookPages)
                    {
                        PrepareDisplaySnapshots(page);
                    }
                    (string pageJson, string objectResult) = WrittenBookCommandBuilder.BuildInternalToolPage(WrittenBookPages);
                    result = pageJson;
                    object_result = objectResult;
                    dialogService.SetOwnerDialogResult(true);
                }
                catch (Exception exception)
                {
                    Log("内部工具写出失败：" + exception.Message);
                }
                await Task.CompletedTask;
            }
        }
        #endregion
    }
}
