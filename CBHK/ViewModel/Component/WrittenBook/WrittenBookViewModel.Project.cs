using CBHK.CustomControl.TextElement;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Model.Generator.WrittenBook;
using CBHK.View.Component.WrittenBook;
using CBHK.View.Generator;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        #region 工程与历史字段
        private readonly WrittenBookHistory history = new();
        private readonly WrittenBookProjectSession projectSession = new();
        private string currentProjectPath { get => projectSession.CurrentPath; set => projectSession.CurrentPath = value ?? string.Empty; }
        private bool isProjectDirty { get => projectSession.IsDirty; set => projectSession.IsDirty = value; }
        private bool isRestoringProject { get => editGuard.IsActive(WrittenBookEditChannel.Restoring); set => editGuard.Set(WrittenBookEditChannel.Restoring, value); }
        private bool suppressUndo;
        private WrittenBookProjectState stableProjectState { get => projectSession.StableState; set => projectSession.StableState = value; }
        private string projectName { get => projectSession.ProjectName; set => projectSession.ProjectName = value ?? string.Empty; }
        private bool editBurstActive;
        private DispatcherTimer editUndoTimer;

        [ObservableProperty]
        private bool canUndo;

        [ObservableProperty]
        private bool canRedo;

        [ObservableProperty]
        private string currentProjectDisplay = "未保存";

        [ObservableProperty]
        private string revisionAuthor = string.Empty;

        [ObservableProperty]
        private string precheckSummary = "生成前检查：通过";

        [ObservableProperty]
        private string projectStatusText = "新工程";

        public ObservableCollection<string> PrecheckIssues { get; } = [];

        public ObservableCollection<string> RecentFiles { get; } = [];

        /// <summary>供探针替换生成前确认框；返回 true 表示跳过告警继续生成。</summary>
        public Func<IReadOnlyList<string>, bool> ConfirmPrecheckHandler { get; set; }

        public string CurrentProjectPath => string.IsNullOrEmpty(currentProjectPath) ? null : currentProjectPath;

        public string ProjectName => projectName;

        /// <summary>工程标题栏进入原位改名时的初始文字：自定义名优先，否则显示当前默认名。</summary>
        public string EditableProjectName => string.IsNullOrWhiteSpace(projectName)
            ? (CurrentProjectDisplay ?? string.Empty).TrimStart('●', ' ')
            : projectName;

        public bool IsProjectDirty => isProjectDirty;

        /// <summary>另存为或关闭时选择工程保存路径；为空时弹出“另存为”窗口。探针可替换以验证关闭保存流程。</summary>
        public Func<string> SaveProjectPathPicker { get; set; }
        #endregion

        private static ObservableCollection<VectorTextComboBoxItem> CreateVersionItems()
        {
            ObservableCollection<VectorTextComboBoxItem> items = [];
            foreach (string version in WrittenBookVersionCatalog.CollectAvailableVersions())
            {
                items.Add(new VectorTextComboBoxItem { Text = version });
            }
            return items;
        }

        #region 工程子系统初始化
        private void InitializeProjectSubsystem()
        {
            RevisionAuthor = WrittenBookProjectStore.LoadLastRevisionAuthor();
            if (string.IsNullOrWhiteSpace(RevisionAuthor))
            {
                RevisionAuthor = Environment.UserName;
            }
            if (string.IsNullOrWhiteSpace(CompareMarkAuthor))
            {
                CompareMarkAuthor = RevisionAuthor;
            }
            RefreshRecentFiles();
            stableProjectState = CaptureProjectState();
            UpdateUndoStates();
        }

        internal void DetachProject()
        {
            CancelRuntimeRefresh();
            DetachSourceEditor();
            DetachThemeTracking();
        }

        /// <summary>
        /// 关闭窗体或替换当前工程前调用：先落盘待处理的树编辑，再按脏标志询问保存、不保存或取消。
        /// 返回 true 表示可以继续（已保存或用户选择不保存）；返回 false 表示取消当前操作。
        /// </summary>
        internal bool PromptSavePendingChanges(string title, string message)
        {
            try
            {
                CommitTrackedTreeEditor();
                FlushEditBurst();
            }
            catch (Exception exception)
            {
                Log("无法完成待处理编辑：" + exception.Message);
                return false;
            }
            if (!isProjectDirty || AsInternalTool)
            {
                return true;
            }
            WrittenBookSaveChangesChoice choice = dialogService.ConfirmSaveChanges(title, message);
            if (choice == WrittenBookSaveChangesChoice.DontSave)
            {
                return true;
            }
            if (choice != WrittenBookSaveChangesChoice.Save)
            {
                return false;
            }
            if (!string.IsNullOrEmpty(currentProjectPath))
            {
                return SaveProjectToPath(currentProjectPath);
            }
            string path = PickSaveProjectPath();
            return !string.IsNullOrWhiteSpace(path) && SaveProjectToPath(path);
        }

        private WrittenBookProjectFile BuildProjectFile()
        {
            return new WrittenBookProjectFile
            {
                FormatVersion = 1,
                State = CaptureProjectState(),
                UndoHistory = history.SnapshotUndo().ToList(),
                RedoHistory = history.SnapshotRedo().ToList()
            };
        }

        private void RefreshRecentFiles()
        {
            RecentFiles.Clear();
            foreach (string path in WrittenBookProjectStore.GetRecentFiles())
            {
                RecentFiles.Add(path);
            }
        }

        private void MarkProjectDirty(bool dirty = true)
        {
            isProjectDirty = dirty;
            string name = string.IsNullOrWhiteSpace(projectName)
                ? (string.IsNullOrEmpty(currentProjectPath) ? "未保存工程" : Path.GetFileNameWithoutExtension(currentProjectPath))
                : projectName;
            CurrentProjectDisplay = (dirty ? "● " : "") + name;
            ProjectStatusText = dirty ? "有未保存更改" : "已保存";
        }

        /// <summary>重命名当前工程（仅影响界面显示名并随工程保存，不重命名磁盘文件）；返回 false 表示名字为空白。</summary>
        public bool RenameProject(string name)
        {
            string trimmed = (name ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return false;
            }
            string defaultName = string.IsNullOrEmpty(currentProjectPath) ? "未保存工程" : Path.GetFileNameWithoutExtension(currentProjectPath);
            string currentName = string.IsNullOrWhiteSpace(projectName) ? defaultName : projectName;
            if (string.Equals(trimmed, currentName, StringComparison.Ordinal))
            {
                return true;
            }
            PushUndoPoint("重命名工程");
            projectName = trimmed;
            MarkProjectDirty(true);
            stableProjectState = CaptureProjectState();
            UpdateUndoStates();
            Log("已重命名工程：" + trimmed);
            return true;
        }
        #endregion

        #region 状态捕获与恢复
        public WrittenBookProjectState CaptureProjectState()
        {
            WrittenBookProjectState state = new()
            {
                ProjectName = projectName,
                Title = parsedBook?.TitlePlain ?? string.Empty,
                TitleJson = parsedBook?.Root?["title"]?.ToString(Newtonsoft.Json.Formatting.None) ?? string.Empty,
                Author = parsedBook?.AuthorPlain ?? string.Empty,
                AuthorJson = parsedBook?.Root?["author"]?.ToString(Newtonsoft.Json.Formatting.None) ?? string.Empty,
                TargetVersion = CurrentVersionText,
                HasGeneratedToc = hasGeneratedToc,
                RevisionAuthor = RevisionAuthor,
                CurrentPageIndex = CurrentPageIndex,
                BookJson = JsonText,
                BookVersion = CurrentVersionText,
                SchemaVersion = activeSchemaVersion,
                TocStyle = new WrittenBookTocStyleDto
                {
                    Bold = TocBold,
                    Italic = TocItalic,
                    Underlined = TocUnderlined,
                    Strikethrough = TocStrikethrough,
                    Obfuscated = TocObfuscated,
                    Color = WrittenBookRunDto.ToColorText(new SolidColorBrush(TocColor))
                },
                TocOptions = new WrittenBookTocOptionsDto
                {
                    ShowPageNumbers = tocOptions.ShowPageNumbers,
                    RightAlignPageNumbers = tocOptions.RightAlignPageNumbers,
                    Leader = tocOptions.Leader.ToString()
                }
            };
            foreach (WrittenBookTocGalleryEntry galleryEntry in TocGallery)
            {
                state.TocGallery.Add(new WrittenBookTocGalleryEntryDto
                {
                    Id = galleryEntry.Id,
                    Name = galleryEntry.Name,
                    Lines = galleryEntry.Lines.ToList(),
                    CreatedAtUtc = galleryEntry.CreatedAtUtc
                });
            }
            foreach (WrittenBookPage page in WrittenBookPages)
            {
                state.Pages.Add(WrittenBookPageDto.FromPage(page));
            }
            foreach (WrittenBookTocEntry entry in TocEntries)
            {
                state.TocEntries.Add(entry.ToDto());
            }
            foreach (WrittenBookTextStyle style in TextStyles)
            {
                state.TextStyles.Add(new WrittenBookTextStyleDto
                {
                    Id = style.Id,
                    Name = style.Name,
                    IsTitle = style.IsTitle,
                    IsBody = style.IsBody,
                    Bold = style.Bold,
                    Italic = style.Italic,
                    Underlined = style.Underlined,
                    Strikethrough = style.Strikethrough,
                    Obfuscated = style.Obfuscated,
                    Color = WrittenBookRunDto.ToColorText(new SolidColorBrush(style.Color))
                });
            }
            metadata.WriteTo(state);
            foreach (WrittenBookBookmark bookmark in Bookmarks)
            {
                state.Bookmarks.Add(new WrittenBookBookmarkDto
                {
                    Id = bookmark.Id,
                    Name = bookmark.Name,
                    PageId = bookmark.PageId,
                    PageNumber = bookmark.PageNumber,
                    IsValid = bookmark.IsValid
                });
            }
            foreach (WrittenBookComment comment in Comments)
            {
                state.Comments.Add(new WrittenBookCommentDto
                {
                    Id = comment.Id,
                    Author = comment.Author,
                    Text = comment.Text,
                    PageId = comment.PageId,
                    Start = comment.Start,
                    Length = comment.Length,
                    AnchorText = comment.AnchorText,
                    CreatedAtUtc = comment.CreatedAtUtc,
                    IsOrphaned = comment.IsOrphaned
                });
            }
            foreach (WrittenBookRevision revision in Revisions)
            {
                state.Revisions.Add(new WrittenBookRevisionDto
                {
                    Id = revision.Id,
                    Kind = revision.Kind.ToString(),
                    Author = revision.Author,
                    PageId = revision.PageId,
                    Start = revision.Start,
                    Length = revision.Length,
                    OriginalText = revision.OriginalText,
                    NewText = revision.NewText,
                    CreatedAtUtc = revision.CreatedAtUtc,
                    IsOrphaned = revision.IsOrphaned,
                    IsConflicting = revision.IsConflicting,
                    NewBold = revision.NewBold,
                    NewItalic = revision.NewItalic,
                    NewUnderlined = revision.NewUnderlined,
                    NewStrikethrough = revision.NewStrikethrough,
                    NewObfuscated = revision.NewObfuscated,
                    NewColor = revision.NewColor,
                    NewHasClickEvent = revision.NewHasClickEvent,
                    NewClickEventActionItem = revision.NewClickEventActionItem,
                    NewClickEventValue = revision.NewClickEventValue,
                    NewHasHoverEvent = revision.NewHasHoverEvent,
                    NewHoverEventActionItem = revision.NewHoverEventActionItem,
                    NewHoverEventValue = revision.NewHoverEventValue,
                    NewHasInsertion = revision.NewHasInsertion,
                    NewInsertionValue = revision.NewInsertionValue
                });
            }
            return state;
        }

        public void RestoreProjectState(WrittenBookProjectState state)
        {
            if (state is null)
            {
                return;
            }
            bool previousRestoring = isRestoringProject;
            bool previousSuppress = suppressUndo;
            bool previousReflowing = isReflowing;
            isRestoringProject = true;
            suppressUndo = true;
            isReflowing = true;
            sourceModelDirty = true;
            projectName = (state.ProjectName ?? string.Empty).Trim();
            activeSchemaVersion = WrittenBookVersionProfile.ParseSchemaVersion(state.SchemaVersion).VersionText;
            try
            {
                WrittenBookPages.Clear();
                foreach (WrittenBookPageDto pageDto in state.Pages ?? [])
                {
                    WrittenBookPage page = pageDto.ToPage();
                    ApplyDocumentDefaults(page.Document);
                    WrittenBookPages.Add(page);
                }
                if (WrittenBookPages.Count == 0)
                {
                    WrittenBookPage empty = new() { Document = WrittenBookDocumentCodec.CreateEmptyDocument() };
                    ApplyDocumentDefaults(empty.Document);
                    WrittenBookPages.Add(empty);
                }

                foreach (WrittenBookTocEntry entry in TocEntries)
                {
                    entry.PropertyChanged -= TocEntry_PropertyChanged;
                }
                TocEntries.Clear();
                foreach (WrittenBookTocEntryDto entryDto in state.TocEntries ?? [])
                {
                    WrittenBookTocEntry entry = WrittenBookTocEntry.FromDto(entryDto);
                    entry.PropertyChanged += TocEntry_PropertyChanged;
                    TocEntries.Add(entry);
                }
                SelectedTocEntry = TocEntries.FirstOrDefault();
                TextStyles.Clear();
                foreach (WrittenBookTextStyleDto styleDto in state.TextStyles ?? [])
                {
                    if (styleDto is null) continue;
                    TextStyles.Add(new WrittenBookTextStyle
                    {
                        Id = styleDto.Id == Guid.Empty ? Guid.NewGuid() : styleDto.Id,
                        Name = styleDto.Name ?? string.Empty,
                        IsTitle = styleDto.IsTitle,
                        IsBody = styleDto.IsBody,
                        Bold = styleDto.Bold,
                        Italic = styleDto.Italic,
                        Underlined = styleDto.Underlined,
                        Strikethrough = styleDto.Strikethrough,
                        Obfuscated = styleDto.Obfuscated,
                        Color = WrittenBookRunDto.FromColorText(styleDto.Color ?? "#FF000000") is SolidColorBrush styleBrush ? styleBrush.Color : Colors.Black
                    });
                }
                if (TextStyles.Count == 0)
                {
                    foreach (WrittenBookTextStyle preset in WrittenBookTextStylePresets.CreateDefaults())
                    {
                        TextStyles.Add(preset);
                    }
                }
                metadata.Restore(state);
                WrittenBookTocStyleDto tocStyle = state.TocStyle ?? new WrittenBookTocStyleDto();
                TocBold = tocStyle.Bold;
                TocItalic = tocStyle.Italic;
                TocUnderlined = tocStyle.Underlined;
                TocStrikethrough = tocStyle.Strikethrough;
                TocObfuscated = tocStyle.Obfuscated;
                Color tocColor = WrittenBookRunDto.FromColorText(tocStyle.Color) is SolidColorBrush tocBrush ? tocBrush.Color : Colors.Black;
                TocColor = tocColor;
                hasGeneratedToc = state.HasGeneratedToc;
                WrittenBookTocOptionsDto tocOptionsDto = state.TocOptions ?? new WrittenBookTocOptionsDto();
                tocOptions = new WrittenBookTocOptions
                {
                    ShowPageNumbers = tocOptionsDto.ShowPageNumbers,
                    RightAlignPageNumbers = tocOptionsDto.RightAlignPageNumbers,
                    Leader = Enum.TryParse(tocOptionsDto.Leader, true, out WrittenBookTocLeader leader) ? leader : WrittenBookTocLeader.Dot
                };
                TocGallery.Clear();
                foreach (WrittenBookTocGalleryEntryDto galleryDto in state.TocGallery ?? [])
                {
                    TocGallery.Add(new WrittenBookTocGalleryEntry
                    {
                        Id = galleryDto.Id == Guid.Empty ? Guid.NewGuid() : galleryDto.Id,
                        Name = string.IsNullOrWhiteSpace(galleryDto.Name) ? "自定义目录" : galleryDto.Name,
                        Lines = galleryDto.Lines?.Where(line => line is not null).ToList() ?? [],
                        CreatedAtUtc = galleryDto.CreatedAtUtc == default ? DateTime.UtcNow : galleryDto.CreatedAtUtc
                    });
                }
                lastTocPageCount = WrittenBookPages.Count(page => page.IsManagedToc);

                RestoreBookmarksAndReviewState(state);
                RevisionAuthor = string.IsNullOrWhiteSpace(state.RevisionAuthor) ? RevisionAuthor : state.RevisionAuthor;

                SelectVersionWithoutUndo(state.TargetVersion);
                CurrentPageIndex = Math.Clamp(state.CurrentPageIndex, 0, Math.Max(0, WrittenBookPages.Count - 1));
                JumpSpecificPageNumber = CurrentPageIndex + 1;
            }
            finally
            {
                isReflowing = previousReflowing;
                suppressUndo = previousSuppress;
                isRestoringProject = previousRestoring;
            }
            if (surfacesAttached)
            {
                RestoreBookBridge(state);
                PruneEntryMetadata();
            }
            else RefreshStyleInstanceCounts();
            ApplyVersionToProject(false);
            ResolveBookmarksAndCrossReferences();
            ValidateReviewAnchors();
            if (surfacesAttached)
            {
                RefreshVisiblePages();
            }
            else
            {
                UpdatePageViewDisplay();
            }
            UpdatePrecheck();
            stableProjectState = CaptureProjectState();
            UpdateUndoStates();
        }

        private static void ApplyDocumentDefaults(FlowDocument document)
        {
            if (document is null)
            {
                return;
            }
            document.FontFamily = new FontFamily("Bitstream Vera Sans Mono");
        }

        private void RestoreBookmarksAndReviewState(WrittenBookProjectState state)
        {
            Bookmarks.Clear();
            foreach (WrittenBookBookmarkDto dto in state.Bookmarks ?? [])
            {
                Bookmarks.Add(new WrittenBookBookmark
                {
                    Id = dto.Id == Guid.Empty ? Guid.NewGuid() : dto.Id,
                    Name = dto.Name ?? "书签",
                    PageId = dto.PageId,
                    PageNumber = dto.PageNumber,
                    IsValid = dto.IsValid
                });
            }
            SelectedBookmark = Bookmarks.FirstOrDefault();

            Comments.Clear();
            foreach (WrittenBookCommentDto dto in state.Comments ?? [])
            {
                Comments.Add(new WrittenBookComment
                {
                    Id = dto.Id == Guid.Empty ? Guid.NewGuid() : dto.Id,
                    Author = dto.Author ?? string.Empty,
                    Text = dto.Text ?? string.Empty,
                    PageId = dto.PageId,
                    Start = dto.Start,
                    Length = dto.Length,
                    AnchorText = dto.AnchorText ?? string.Empty,
                    CreatedAtUtc = dto.CreatedAtUtc,
                    IsOrphaned = dto.IsOrphaned
                });
            }
            SelectedComment = Comments.FirstOrDefault();

            Revisions.Clear();
            foreach (WrittenBookRevisionDto dto in state.Revisions ?? [])
            {
                Enum.TryParse(dto.Kind, true, out WrittenBookRevisionKind kind);
                Revisions.Add(new WrittenBookRevision
                {
                    Id = dto.Id == Guid.Empty ? Guid.NewGuid() : dto.Id,
                    Kind = kind,
                    Author = dto.Author ?? string.Empty,
                    PageId = dto.PageId,
                    Start = dto.Start,
                    Length = dto.Length,
                    OriginalText = dto.OriginalText ?? string.Empty,
                    NewText = dto.NewText ?? string.Empty,
                    CreatedAtUtc = dto.CreatedAtUtc,
                    IsOrphaned = dto.IsOrphaned,
                    IsConflicting = dto.IsConflicting,
                    NewBold = dto.NewBold,
                    NewItalic = dto.NewItalic,
                    NewUnderlined = dto.NewUnderlined,
                    NewStrikethrough = dto.NewStrikethrough,
                    NewObfuscated = dto.NewObfuscated,
                    NewColor = dto.NewColor ?? "#FF000000",
                    NewHasClickEvent = dto.NewHasClickEvent,
                    NewClickEventActionItem = dto.NewClickEventActionItem ?? "运行命令",
                    NewClickEventValue = dto.NewClickEventValue ?? string.Empty,
                    NewHasHoverEvent = dto.NewHasHoverEvent,
                    NewHoverEventActionItem = dto.NewHoverEventActionItem ?? "显示文本",
                    NewHoverEventValue = dto.NewHoverEventValue ?? string.Empty,
                    NewHasInsertion = dto.NewHasInsertion,
                    NewInsertionValue = dto.NewInsertionValue ?? string.Empty
                });
            }
            SelectedRevision = Revisions.FirstOrDefault();
        }

        private void SelectVersionWithoutUndo(string versionText)
        {
            string normalized = WrittenBookVersionProfile.NormalizeVersionText(versionText);
            VectorTextComboBoxItem match = VersionSource.FirstOrDefault(item =>
                string.Equals(WrittenBookVersionProfile.NormalizeVersionText(item.Text), normalized, StringComparison.OrdinalIgnoreCase));
            if (match is null && !string.IsNullOrEmpty(normalized))
            {
                match = new VectorTextComboBoxItem { Text = normalized };
                VersionSource.Insert(0, match);
            }
            bool previousSuppress = suppressUndo;
            suppressUndo = true;
            try
            {
                SelectedVersion = match ?? VersionSource.FirstOrDefault();
            }
            finally
            {
                suppressUndo = previousSuppress;
            }
            ApplyVersionToProject(false);
        }
        #endregion

        #region 统一撤销/重做
        public void PushUndoPoint(string label)
        {
            if (suppressUndo || isRestoringProject)
            {
                return;
            }
            FlushEditBurst();
            WrittenBookProjectState current = stableProjectState ?? CaptureProjectState();
            history.PushUndo(current);
            stableProjectState = CaptureProjectState();
            UpdateUndoStates();
            MarkProjectDirty();
        }

        public void NotifyTextChangeForUndo()
        {
            if (suppressUndo || isRestoringProject)
            {
                return;
            }
            if (stableProjectState is null)
            {
                stableProjectState = CaptureProjectState();
            }
            if (!editBurstActive)
            {
                editBurstActive = true;
                history.PushUndo(stableProjectState);
                UpdateUndoStates();
                editUndoTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                editUndoTimer.Tick -= EditUndoTimer_Tick;
                editUndoTimer.Tick += EditUndoTimer_Tick;
            }
            editUndoTimer?.Stop();
            editUndoTimer?.Start();
            MarkProjectDirty();
        }

        private void EditUndoTimer_Tick(object sender, EventArgs e)
        {
            editUndoTimer?.Stop();
            if (!editBurstActive)
            {
                return;
            }
            editBurstActive = false;
            stableProjectState = CaptureProjectState();
            UpdateUndoStates();
        }

        public void FlushEditBurst()
        {
            FlushPendingSourceEdit();
            if (editBurstActive)
            {
                editUndoTimer?.Stop();
                editBurstActive = false;
                stableProjectState = CaptureProjectState();
                UpdateUndoStates();
            }
            else if (stableProjectState is null)
            {
                stableProjectState = CaptureProjectState();
            }
        }

        public void RefreshStableState()
        {
            if (isRestoringProject)
            {
                return;
            }
            sourceModelDirty = true;
            if (!isReflowing)
            {
                RefreshPreviewFromActivePage();
            }
            SyncSourceFromPages();
            if (editBurstActive)
            {
                return;
            }
            PruneEntryMetadata();
            stableProjectState = CaptureProjectState();
            UpdateUndoStates();
        }

        private void UpdateUndoStates()
        {
            CanUndo = history.UndoCount > 0 || editBurstActive;
            CanRedo = history.RedoCount > 0;
        }

        [RelayCommand]
        private void Undo()
        {
            if (history.UndoCount == 0 && !editBurstActive)
            {
                return;
            }
            FlushEditBurst();
            if (!history.TryPopUndo(CaptureProjectState(), out WrittenBookProjectState previous))
            {
                return;
            }
            RestoreProjectState(previous);
            MarkProjectDirty();
            Log("已撤销");
        }

        [RelayCommand]
        private void Redo()
        {
            if (history.RedoCount == 0)
            {
                return;
            }
            FlushEditBurst();
            if (!history.TryPopRedo(CaptureProjectState(), out WrittenBookProjectState next))
            {
                return;
            }
            RestoreProjectState(next);
            MarkProjectDirty();
            Log("已重做");
        }
        #endregion

        #region 版本应用与生成前检查
        private int lastAppliedVersionHash = -1;

        public void ApplyVersionToProject(bool allowUndo = true)
        {
            string version = CurrentVersionText;
            int hash = StringComparer.OrdinalIgnoreCase.GetHashCode(version);
            if (hash == lastAppliedVersionHash && suppressUndo)
            {
                return;
            }
            lastAppliedVersionHash = hash;
            // 目标版本已由入口与 mcdoc schema 保持一致（切换时自动迁移）；这里只更新记忆选择与生成前检查。
            lastSelectedVersionText = version;
            UpdatePrecheck();
        }

        /// <summary>版本切换后的轻量稳定态捕获：不触发 SyncSourceFromPages，避免用旧模型覆盖还在防抖中的树编辑。</summary>
        private void CaptureStableStateWithoutSync()
        {
            if (isRestoringProject)
            {
                return;
            }
            stableProjectState = CaptureProjectState();
            UpdateUndoStates();
        }

        public void UpdatePrecheck()
        {
            JObject precheckRoot = parsedBook?.Root;
            if (!string.IsNullOrWhiteSpace(JsonText))
            {
                try
                {
                    precheckRoot = JObject.Parse(JsonText);
                }
                catch (Newtonsoft.Json.JsonException)
                {
                }
            }
            Dictionary<Guid, List<WrittenBookParagraphSnapshot>> precheckSnapshots = BuildPrecheckSnapshots(precheckRoot);
            List<WrittenBookPrecheckIssue> issues = WrittenBookPrecheckService.Check(
                WrittenBookPages,
                CurrentVersionText,
                TocEntries,
                Bookmarks,
                parsedBook?.TitlePlain ?? string.Empty,
                parsedBook?.AuthorPlain ?? string.Empty,
                precheckRoot,
                precheckSnapshots);
            PrecheckIssues.Clear();
            foreach (WrittenBookPrecheckIssue issue in issues)
            {
                PrecheckIssues.Add(issue.ToString());
            }
            PrecheckSummary = PrecheckIssues.Count == 0
                ? "生成前检查：通过"
                : "生成前检查：" + PrecheckIssues.Count.ToString() + " 项待确认";
        }

        [RelayCommand]
        private void RunPrecheck()
        {
            UpdatePrecheck();
            if (PrecheckIssues.Count == 0)
            {
                Log("生成前检查通过");
                return;
            }
            Log("生成前检查发现 " + PrecheckIssues.Count.ToString() + " 项：" + string.Join("；", PrecheckIssues.Take(3)));
        }

        private bool ConfirmPrecheck(IReadOnlyList<string> issues)
        {
            if (ConfirmPrecheckHandler is not null)
            {
                return ConfirmPrecheckHandler(issues);
            }
            string message = "目标版本 " + CurrentVersionText + " 的生成前检查发现 " + issues.Count.ToString() + " 项问题："
                + Environment.NewLine + string.Join(Environment.NewLine, issues.Take(12))
                + (issues.Count > 12 ? Environment.NewLine + "……其余 " + (issues.Count - 12).ToString() + " 项见审查列表" : "")
                + Environment.NewLine + Environment.NewLine + "是否跳过告警继续生成？";
            return dialogService.Confirm("生成前检查", message, "跳过告警继续");
        }
        #endregion

        #region 工程命令
        [RelayCommand]
        private void NewProject()
        {
            if (!PromptSavePendingChanges("新建工程", "当前工程的左侧树视图数据已更改，是否保存工程文件？")) return;
            WrittenBookProjectState fresh = CreateEmptyProjectState();
            RestoreProjectState(fresh);
            formatBrush.Clear();
            history.Clear();
            UpdateUndoStates();
            currentProjectPath = null;
            projectName = string.Empty;
            MarkProjectDirty(false);
            CurrentProjectDisplay = "未保存工程";
            ProjectStatusText = "新工程";
            Log("已新建成书工程");
        }

        private WrittenBookProjectState CreateEmptyProjectState()
        {
            string latestVersion = VersionSource.FirstOrDefault()?.Text ?? "1.21.5";
            WrittenBookProjectState state = new()
            {
                TargetVersion = latestVersion,
                RevisionAuthor = RevisionAuthor,
                HasGeneratedToc = false
            };
            WrittenBookPageDto emptyPage = new();
            WrittenBookParagraphDto paragraph = new();
            paragraph.Runs.Add(new WrittenBookRunDto());
            emptyPage.Paragraphs.Add(paragraph);
            state.Pages.Add(emptyPage);
            return state;
        }

        [RelayCommand]
        private void OpenProject()
        {
            OpenFileDialog dialog = new()
            {
                Title = "打开成书工程",
                Filter = "成书工程 (*" + WrittenBookProjectStore.ProjectExtension + ")|*" + WrittenBookProjectStore.ProjectExtension + "|所有文件 (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog() == true)
            {
                LoadProjectFromPath(dialog.FileName);
            }
        }

        public bool LoadProjectFromPath(string path)
        {
            WrittenBookProjectFile file = WrittenBookProjectStore.LoadProject(path, out string error);
            if (file is null)
            {
                Log("打开工程失败：" + error);
                return false;
            }
            if (!PromptSavePendingChanges("打开工程", "当前工程的左侧树视图数据已更改，是否保存工程文件？")) return false;
            LoadDocument(file);
            currentProjectPath = Path.GetFullPath(path);
            MarkProjectDirty(false);
            RefreshRecentFiles();
            Log("已打开工程：" + path);
            return true;
        }

        private void LoadDocument(WrittenBookProjectFile file)
        {
            ResetStyleLibraryForLoadedProject(file.State);
            foreach (WrittenBookProjectState historyState in file.UndoHistory ?? [])
            {
                ResetStyleLibraryForLoadedProject(historyState);
            }
            foreach (WrittenBookProjectState historyState in file.RedoHistory ?? [])
            {
                ResetStyleLibraryForLoadedProject(historyState);
            }
            RestoreProjectState(file.State);
            formatBrush.Clear();
            history.Load(file.UndoHistory, file.RedoHistory);
            UpdateUndoStates();
        }

        [RelayCommand]
        private void SaveProject()
        {
            if (string.IsNullOrEmpty(currentProjectPath))
            {
                SaveProjectAs();
                return;
            }
            SaveProjectToPath(currentProjectPath);
        }

        [RelayCommand]
        private void SaveProjectAs()
        {
            string path = PickSaveProjectPath();
            if (!string.IsNullOrWhiteSpace(path))
            {
                SaveProjectToPath(path);
            }
        }

        private string PickSaveProjectPath()
        {
            if (SaveProjectPathPicker is not null)
            {
                return SaveProjectPathPicker();
            }
            SaveFileDialog dialog = new()
            {
                Title = "保存成书工程",
                Filter = "成书工程 (*" + WrittenBookProjectStore.ProjectExtension + ")|*" + WrittenBookProjectStore.ProjectExtension,
                DefaultExt = WrittenBookProjectStore.ProjectExtension,
                AddExtension = true,
                FileName = string.IsNullOrEmpty(currentProjectPath) ? "未命名成书" + WrittenBookProjectStore.ProjectExtension : Path.GetFileName(currentProjectPath)
            };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        public bool SaveProjectToPath(string path)
        {
            try
            {
                FlushEditBurst();
                if (!WrittenBookProjectStore.SaveProject(path, BuildProjectFile(), out string error))
                {
                    Log("保存工程失败：" + error);
                    return false;
                }
            }
            catch (Exception exception)
            {
                Log("保存工程失败：" + exception.Message);
                return false;
            }
            currentProjectPath = Path.GetFullPath(path);
            MarkProjectDirty(false);
            RefreshRecentFiles();
            WrittenBookProjectStore.SaveLastRevisionAuthor(RevisionAuthor);
            Log("已保存工程：" + path);
            return true;
        }

        [ObservableProperty]
        private string selectedRecentFile;

        [RelayCommand]
        private void OpenRecentProject(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }
            LoadProjectFromPath(path);
        }

        [RelayCommand]
        private void OpenSelectedRecentFile()
        {
            if (string.IsNullOrWhiteSpace(SelectedRecentFile))
            {
                Log("请先在最近文件列表中选择一个工程");
                return;
            }
            LoadProjectFromPath(SelectedRecentFile);
        }

        #endregion
    }
}
