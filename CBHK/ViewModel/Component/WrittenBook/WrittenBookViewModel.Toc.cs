using CBHK.CustomControl.Input;
using CBHK.CustomControl.TextElement;
using CBHK.Model.Generator.WrittenBook;
using CBHK.View.Component.WrittenBook;
using CBHK.View.Generator;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        #region 目录状态
        public ObservableCollection<WrittenBookTocEntry> TocEntries { get; } = [];

        public ObservableCollection<WrittenBookTocGalleryEntry> TocGallery { get; } = [];

        private WrittenBookTocOptions tocOptions = new();

        public WrittenBookTocOptions TocOptions => tocOptions;

        [ObservableProperty]
        private WrittenBookTocEntry selectedTocEntry;

        [ObservableProperty]
        private bool tocBold;

        [ObservableProperty]
        private bool tocItalic;

        [ObservableProperty]
        private bool tocUnderlined;

        [ObservableProperty]
        private bool tocStrikethrough;

        [ObservableProperty]
        private bool tocObfuscated;

        [ObservableProperty]
        private Color tocColor = Color.FromRgb(0, 0, 0);
        #endregion

        #region 目录样式联动
        partial void OnTocBoldChanged(bool value)
        {
            OnTocStyleChanged();
        }

        partial void OnTocItalicChanged(bool value)
        {
            OnTocStyleChanged();
        }

        partial void OnTocUnderlinedChanged(bool value)
        {
            OnTocStyleChanged();
        }

        partial void OnTocStrikethroughChanged(bool value)
        {
            OnTocStyleChanged();
        }

        partial void OnTocObfuscatedChanged(bool value)
        {
            OnTocStyleChanged();
        }

        partial void OnTocColorChanged(Color value)
        {
            OnTocStyleChanged();
        }

        private void OnTocStyleChanged()
        {
            if (isRestoringProject || suppressUndo)
            {
                return;
            }
            RunEdit("修改目录样式", () =>
            {
                RefreshTocPagesIfGenerated();
                return true;
            }, useStableState: true);
        }

        /// <summary>目录色板载入（复用旧颜色选择器控件与回调方式）。</summary>
        public void TocColorPickerLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is VectorColorPicker picker)
            {
                picker.UpdateSelectedColorCallBack = color =>
                {
                    if (TocColor != color)
                    {
                        TocColor = color;
                    }
                };
                picker.SelectedColorChanged -= RefreshTocPagesIfGenerated;
                picker.SelectedColorChanged += RefreshTocPagesIfGenerated;
            }
        }
        #endregion

        private void CommitTocEdit(string label, Func<string> edit)
        {
            string message = null;
            if (RunEdit(label, () =>
            {
                message = edit();
                return true;
            })) Log(message);
        }

        #region 目录条目命令
        [RelayCommand]
        private void AddTocEntry()
        {
            CommitTocEdit("添加目录条目", () =>
            {
                WrittenBookTocEntry entry = new() { Title = "条目 " + (TocEntries.Count + 1).ToString() };
                entry.PropertyChanged += TocEntry_PropertyChanged;
                TocEntries.Add(entry);
                SelectedTocEntry = entry;
                if (hasGeneratedToc)
                {
                    RefreshTocPagesCore(GetActivePage()?.Id);
                }
                UpdatePrecheck();
                return "已添加目录条目：" + entry.Title + (hasGeneratedToc ? "，已刷新目录页" : "（点击生成/刷新目录写入目录页）");
            });
        }

        [RelayCommand]
        private void RemoveTocEntry()
        {
            if (SelectedTocEntry is null)
            {
                return;
            }
            CommitTocEdit("删除目录条目", () =>
            {
                WrittenBookTocEntry removed = SelectedTocEntry;
                int index = TocEntries.IndexOf(removed);
                removed.PropertyChanged -= TocEntry_PropertyChanged;
                TocEntries.Remove(removed);
                SelectedTocEntry = TocEntries.Count > 0 ? TocEntries[Math.Min(index, TocEntries.Count - 1)] : null;
                if (hasGeneratedToc)
                {
                    RefreshTocPagesCore(GetActivePage()?.Id);
                }
                UpdatePrecheck();
                return "已删除目录条目：" + removed.Title;
            });
        }

        /// <summary>按当前目录样式（粗体/斜体/下划线/删除线/混淆/颜色）创建一枚目录文字片段。</summary>
        private WrittenBookRunSnapshot CreateTocRun(string text)
        {
            return new WrittenBookRunSnapshot
            {
                Text = text ?? string.Empty,
                UID = text ?? string.Empty,
                Foreground = new SolidColorBrush(TocColor),
                FontWeight = TocBold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = TocItalic ? FontStyles.Italic : FontStyles.Normal,
                TextDecorations = BuildTocDecorations(),
                IsObfuscated = TocObfuscated
            };
        }

        [RelayCommand]
        private void GenerateToc()
        {
            List<WrittenBookTocEntry> synced = BuildSyncedTocEntries();
            if (synced.Count == 0)
            {
                Log("目录为空，未生成目录页");
                return;
            }
            WrittenBookPage activeBefore = GetActivePage();
            CommitTocEdit("生成目录", () =>
            {
                ReplaceTocEntries(synced);
                int tocPageCount = RegenerateManagedToc(activeBefore?.Id);
                return "已生成目录，共 " + tocPageCount.ToString() + " 页目录";
            });
        }

        [RelayCommand]
        private void CustomizeToc()
        {
            WrittenBookTocOptions options = dialogService.ShowTocOptions(tocOptions);
            if (options is null)
            {
                return;
            }
            ApplyTocOptions(options);
        }

        /// <summary>
        /// 应用自定义目录选项：记录到工程并按新选项重建自动目录（目录为空时只保存选项）。
        /// </summary>
        public void ApplyTocOptions(WrittenBookTocOptions options)
        {
            if (options is null)
            {
                return;
            }
            CommitTocEdit("自定义目录", () =>
            {
                tocOptions = options.Clone();
                if (TocEntries.Count == 0)
                {
                    return "已保存目录选项，但目录为空，未生成目录页";
                }
                WrittenBookPage activeBefore = GetActivePage();
                int tocPageCount = RegenerateManagedToc(activeBefore?.Id);
                return "已按自定义选项生成目录，共 " + tocPageCount.ToString() + " 页目录";
            });
        }

        [RelayCommand]
        private void InsertManualToc()
        {
            List<WrittenBookTocEntry> synced = BuildSyncedTocEntries();
            if (synced.Count == 0)
            {
                Log("目录为空，未生成目录页");
                return;
            }
            List<WrittenBookPage> bodyPages = WrittenBookPages.Where(page => !page.IsManagedToc && !page.IsManualToc).ToList();
            if (bodyPages.Count == 0)
            {
                WrittenBookPage empty = new() { Document = WrittenBookDocumentCodec.CreateEmptyDocument() };
                ApplyDocumentDefaults(empty.Document);
                bodyPages.Add(empty);
            }
            List<List<WrittenBookParagraphSnapshot>> groups = [];
            int assumedTocPageCount = 1;
            bool previousRefreshing = isRefreshingToc;
            isRefreshingToc = true;
            try
            {
                for (int iteration = 0; iteration < 16; iteration++)
                {
                    List<WrittenBookParagraphSnapshot> paragraphs = BuildManualTocParagraphs(bodyPages, assumedTocPageCount, synced);
                    groups = WrittenBookDocumentCodec.BuildPages(paragraphs);
                    if (groups.Count == assumedTocPageCount)
                    {
                        break;
                    }
                    assumedTocPageCount = groups.Count;
                }
            }
            finally
            {
                isRefreshingToc = previousRefreshing;
            }
            if (groups.Count + bodyPages.Count > WrittenBookLimits.MaxPages)
            {
                Log("超过最大页数，未生成手动目录");
                return;
            }
            WrittenBookPage activeBefore = GetActivePage();
            CommitTocEdit("插入手动目录", () =>
            {
                ReplaceTocEntries(synced);
                List<WrittenBookPage> manualPages = [];
                foreach (List<WrittenBookParagraphSnapshot> group in groups)
                {
                    manualPages.Add(new WrittenBookPage
                    {
                        Document = WrittenBookDocumentCodec.BuildDocument(group),
                        Kind = WrittenBookPageKind.Body,
                        IsManualToc = true
                    });
                }
                isRefreshingToc = true;
                try
                {
                    WrittenBookPages.Clear();
                    WrittenBookPages.AddRange(manualPages);
                    WrittenBookPages.AddRange(bodyPages);
                    hasGeneratedToc = false;
                    lastTocPageCount = manualPages.Count;
                }
                finally
                {
                    isRefreshingToc = previousRefreshing;
                }
                RestoreActivePage(activeBefore?.Id);
                RefreshVisiblePages();
                UpdatePrecheck();
                return "已插入手动目录，共 " + manualPages.Count.ToString() + " 页（不随页码更新）";
            });
        }

        private List<WrittenBookParagraphSnapshot> BuildManualTocParagraphs(List<WrittenBookPage> bodyPages, int tocPageCount, IReadOnlyList<WrittenBookTocEntry> entries)
        {
            List<WrittenBookParagraphSnapshot> paragraphs = [];
            foreach (WrittenBookTocEntry entry in entries)
            {
                int number = ResolveManualTocPageNumber(entry, bodyPages, tocPageCount);
                string displayText = entry.BuildDisplayText(number, tocOptions);
                WrittenBookParagraphSnapshot paragraph = new();
                paragraph.Runs.Add(CreateTocRun(displayText));
                paragraphs.Add(paragraph);
            }
            return paragraphs;
        }

        private static int ResolveManualTocPageNumber(WrittenBookTocEntry entry, List<WrittenBookPage> bodyPages, int tocPageCount)
        {
            int bodyIndex = entry.TargetPageId.HasValue
                ? bodyPages.FindIndex(page => page.Id == entry.TargetPageId.Value)
                : -1;
            return bodyIndex >= 0 ? tocPageCount + bodyIndex + 1 : 0;
        }

        [RelayCommand]
        private void SaveSelectionToTocGallery()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null)
            {
                Log("请先选中要保存的内容");
                return;
            }
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null || page.IsManagedToc)
            {
                Log("目录页不能保存到目录库");
                return;
            }
            (int start, int end, string text) = GetActiveSelectionOffsets();
            if (end <= start || string.IsNullOrWhiteSpace(text))
            {
                Log("请先选中要保存的内容");
                return;
            }
            if (TocGallery.Count >= 20)
            {
                Log("目录库已满（最多 20 条）");
                return;
            }
            string defaultName = "自定义目录 " + (TocGallery.Count + 1).ToString();
            string input = dialogService.ShowInput("保存到目录库", "目录库名称", defaultName);
            if (string.IsNullOrWhiteSpace(input))
            {
                return;
            }
            string name = input.Trim();
            string uniqueName = name;
            int suffix = 2;
            while (TocGallery.Any(item => string.Equals(item.Name, uniqueName, StringComparison.Ordinal)))
            {
                uniqueName = name + " (" + suffix.ToString() + ")";
                suffix++;
            }
            List<string> lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();
            while (lines.Count > 0 && string.IsNullOrEmpty(lines[lines.Count - 1]))
            {
                lines.RemoveAt(lines.Count - 1);
            }
            if (lines.Count == 0)
            {
                Log("请先选中要保存的内容");
                return;
            }
            CommitTocEdit("保存到目录库", () =>
            {
                TocGallery.Add(new WrittenBookTocGalleryEntry
                {
                    Name = uniqueName,
                    Lines = lines,
                    CreatedAtUtc = DateTime.UtcNow
                });
                return "已保存到目录库：" + uniqueName;
            });
        }

        [RelayCommand]
        private void InsertTocGalleryEntry(WrittenBookTocGalleryEntry entry)
        {
            if (entry is null || entry.Lines.Count == 0)
            {
                return;
            }
            List<WrittenBookParagraphSnapshot> paragraphs = [];
            foreach (string line in entry.Lines)
            {
                string value = line ?? string.Empty;
                WrittenBookParagraphSnapshot paragraph = new();
                paragraph.Runs.Add(CreateTocRun(value));
                paragraphs.Add(paragraph);
            }
            List<List<WrittenBookParagraphSnapshot>> groups = WrittenBookDocumentCodec.BuildPages(paragraphs);
            if (WrittenBookPages.Count + groups.Count > WrittenBookLimits.MaxPages)
            {
                Log("超过最大页数，未插入目录库条目");
                return;
            }
            WrittenBookPage activeBefore = GetActivePage();
            int insertIndex = activeBefore is null ? 0 : WrittenBookPages.IndexOf(activeBefore) + 1;
            if (insertIndex < 0 || insertIndex > WrittenBookPages.Count)
            {
                insertIndex = WrittenBookPages.Count;
            }
            CommitTocEdit("插入目录库条目", () =>
            {
                List<WrittenBookPage> newPages = [];
                foreach (List<WrittenBookParagraphSnapshot> group in groups)
                {
                    newPages.Add(new WrittenBookPage
                    {
                        Document = WrittenBookDocumentCodec.BuildDocument(group),
                        Kind = WrittenBookPageKind.Body,
                        IsTocGalleryPage = true
                    });
                }
                WrittenBookPages.InsertRange(insertIndex, newPages);
                CurrentPageIndex = Math.Clamp(insertIndex, 0, WrittenBookPages.Count - 1);
                RefreshVisiblePages();
                UpdatePrecheck();
                return "已从目录库插入：" + entry.Name;
            });
        }

        [RelayCommand]
        private void RemoveToc()
        {
            if (!hasGeneratedToc && WrittenBookPages.All(page => !page.IsManagedToc && !page.IsManualToc))
            {
                Log("当前没有目录页");
                return;
            }
            WrittenBookPage activeBefore = GetActivePage();
            CommitTocEdit("移除目录", () =>
            {
                hasGeneratedToc = false;
                isRefreshingToc = true;
                try
                {
                    WrittenBookPages.RemoveAll(page => page.IsManagedToc || page.IsManualToc);
                    lastTocPageCount = 0;
                    SyncEntryTargetsWithoutTocPages();
                }
                finally
                {
                    isRefreshingToc = false;
                }
                if (WrittenBookPages.Count == 0)
                {
                    WrittenBookPages.Add(new WrittenBookPage { Document = WrittenBookDocumentCodec.CreateEmptyDocument() });
                }
                RestoreActivePage(activeBefore?.Id);
                RefreshVisiblePages();
                return "已移除目录页";
            });
        }
        #endregion

        #region 条目变更与目标页解析
        private void TocEntry_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (isRefreshingToc || isRestoringProject || sender is not WrittenBookTocEntry entry)
            {
                return;
            }
            if (e.PropertyName == nameof(WrittenBookTocEntry.TargetPageNumber))
            {
                NotifyTextChangeForUndo();
                ResolveEntryTargetFromNumber(entry);
                RefreshTocPagesIfGenerated();
                UpdatePrecheck();
                RefreshPageEntries();
            }
            else if (e.PropertyName == nameof(WrittenBookTocEntry.Title))
            {
                NotifyTextChangeForUndo();
                RefreshTocPagesIfGenerated();
                UpdatePrecheck();
            }
        }

        private void ResolveEntryTargetFromNumber(WrittenBookTocEntry entry)
        {
            int number = entry.TargetPageNumber;
            int index = number - 1;
            if (index >= 0 && index < WrittenBookPages.Count && WrittenBookPages[index].Kind == WrittenBookPageKind.Body)
            {
                entry.TargetPageId = WrittenBookPages[index].Id;
                entry.HasValidTarget = true;
            }
            else
            {
                entry.TargetPageId = null;
                entry.HasValidTarget = false;
                if (number > 0)
                {
                    Log("目录条目「" + entry.Title + "」的目标页码 " + number.ToString() + " 无效或不是正文页");
                }
            }
        }

        /// <summary>重建书首自动目录页并返回目录页数；保留手动目录之外的所有页面。</summary>
        private int RegenerateManagedToc(Guid? preservePageId)
        {
            hasGeneratedToc = true;
            WrittenBookPages.RemoveAll(page => page.IsManualToc);
            RefreshTocPagesCore(preservePageId);
            return WrittenBookPages.Count(page => page.IsManagedToc);
        }

        private void RefreshTocPagesIfGenerated()
        {
            if (!hasGeneratedToc || isRefreshingToc || isRestoringProject)
            {
                return;
            }
            RefreshTocPagesCore(GetActivePage()?.Id);
        }

        private void RefreshTocPagesCore(Guid? preservePageId)
        {
            if (!hasGeneratedToc)
            {
                return;
            }
            bool previousRefreshing = isRefreshingToc;
            isRefreshingToc = true;
            try
            {
                SyncTocPagesCore(preservePageId);
            }
            finally
            {
                isRefreshingToc = previousRefreshing;
            }
            if (surfacesAttached)
            {
                RestoreActivePage(preservePageId);
                RefreshVisiblePages();
            }
            else
            {
                UpdatePageViewDisplay();
            }
        }

        /// <summary>
        /// 重建书首的只读目录页：用页面 Id 解析目标页码，并用不动点迭代使
        /// “目录页占用的页数 -> 条目显示页码/点击值 -> 目录页字节数”稳定。
        /// </summary>
        private void SyncTocPagesCore(Guid? preservePageId)
        {
            sourceModelDirty = true;
            bool previousRefreshing = isRefreshingToc;
            isRefreshingToc = true;
            try
            {
                List<WrittenBookPage> bodyPages = WrittenBookPages.Where(page => !page.IsManagedToc).ToList();
                int assumedTocPageCount = Math.Max(0, lastTocPageCount);
                List<List<WrittenBookParagraphSnapshot>> pageGroups = [];
                bool converged = false;
                for (int iteration = 0; iteration < 16; iteration++)
                {
                    ResolveAllEntriesForTocCount(bodyPages, assumedTocPageCount);
                    List<WrittenBookParagraphSnapshot> entryParagraphs = BuildTocEntryParagraphs();
                    pageGroups = WrittenBookDocumentCodec.BuildPages(entryParagraphs);
                    if (pageGroups.Count == assumedTocPageCount)
                    {
                        converged = true;
                        break;
                    }
                    assumedTocPageCount = pageGroups.Count;
                }
                if (!converged)
                {
                    Log("目录页码重算未收敛，保留最后一次结果");
                }
                List<WrittenBookPage> tocPages = [];
                foreach (List<WrittenBookParagraphSnapshot> group in pageGroups)
                {
                    tocPages.Add(new WrittenBookPage
                    {
                        Document = WrittenBookDocumentCodec.BuildDocument(group),
                        Kind = WrittenBookPageKind.Toc
                    });
                }
                lastTocPageCount = tocPages.Count;
                WrittenBookPages.Clear();
                WrittenBookPages.AddRange(tocPages);
                WrittenBookPages.AddRange(bodyPages);
                RestoreActivePage(preservePageId);
            }
            finally
            {
                isRefreshingToc = previousRefreshing;
            }
        }

        private void ResolveAllEntriesForTocCount(List<WrittenBookPage> bodyPages, int tocPageCount)
        {
            foreach (WrittenBookTocEntry entry in TocEntries)
            {
                bool valid = false;
                int number = 0;
                if (entry.TargetPageId.HasValue)
                {
                    int bodyIndex = bodyPages.FindIndex(page => page.Id == entry.TargetPageId.Value);
                    if (bodyIndex >= 0)
                    {
                        valid = true;
                        number = tocPageCount + bodyIndex + 1;
                    }
                    else
                    {
                        entry.TargetPageId = null;
                        Log("目录条目「" + entry.Title + "」的目标页已不存在，已清除目标页码");
                    }
                }
                if (entry.HasValidTarget != valid)
                {
                    entry.HasValidTarget = valid;
                }
                if (entry.TargetPageNumber != number)
                {
                    entry.TargetPageNumber = number;
                }
            }
        }

        private void SyncEntryTargetsWithoutTocPages()
        {
            List<WrittenBookPage> bodyPages = WrittenBookPages.Where(page => page.Kind == WrittenBookPageKind.Body).ToList();
            ResolveAllEntriesForTocCount(bodyPages, 0);
        }

        private List<WrittenBookParagraphSnapshot> BuildTocEntryParagraphs()
        {
            List<WrittenBookParagraphSnapshot> paragraphs = [];
            int missingTargets = 0;
            foreach (WrittenBookTocEntry entry in TocEntries)
            {
                string displayText = entry.BuildDisplayText(entry.HasValidTarget ? entry.TargetPageNumber : 0, tocOptions);
                bool hasTarget = entry.HasValidTarget && entry.TargetPageNumber > 0;
                if (!hasTarget)
                {
                    missingTargets++;
                }
                // Q13：目录条目在模型中始终记录换页跳转；目标版本不支持 change_page 时由生成前检查告警、生成写出层跳过。
                bool writeClickEvent = hasTarget;
                WrittenBookRunSnapshot run = CreateTocRun(displayText);
                run.HasClickEvent = writeClickEvent;
                run.ClickEventActionItem = "换页";
                run.ClickEventValue = writeClickEvent ? entry.TargetPageNumber.ToString() : string.Empty;
                run.TocEntryId = entry.Id;
                WrittenBookParagraphSnapshot paragraph = new();
                paragraph.Runs.Add(run);
                paragraphs.Add(paragraph);
            }
            if (missingTargets > 0 && !isSyncingTocWarning)
            {
                isSyncingTocWarning = true;
                Log("有 " + missingTargets.ToString() + " 个目录条目尚未设置有效目标页码，不生成跳转事件");
            }
            else if (missingTargets == 0)
            {
                isSyncingTocWarning = false;
            }
            return paragraphs;
        }

        private bool isSyncingTocWarning;

        private TextDecorationCollection BuildTocDecorations()
        {
            TextDecorationCollection decorations = new();
            if (TocUnderlined)
            {
                decorations.Add(TextDecorations.Baseline[0]);
            }
            if (TocStrikethrough)
            {
                decorations.Add(TextDecorations.Strikethrough[0]);
            }
            return decorations;
        }

        private void RestoreActivePage(Guid? preservePageId)
        {
            if (WrittenBookPages.Count == 0)
            {
                CurrentPageIndex = 0;
                return;
            }
            int index = -1;
            if (preservePageId.HasValue)
            {
                index = WrittenBookPages.FindIndex(page => page.Id == preservePageId.Value);
            }
            if (index < 0)
            {
                index = Math.Clamp(CurrentPageIndex, 0, WrittenBookPages.Count - 1);
            }
            CurrentPageIndex = index;
        }
        #endregion

        #region 目录页点击识别
        private void PageEditor_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not RichTextBox editor)
            {
                return;
            }
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null || !page.IsManagedToc)
            {
                return;
            }
            try
            {
                TextPointer pointer = editor.GetPositionFromPoint(e.GetPosition(editor), true);
                RichRun run = FindTocRunAtPointer(pointer);
                if (run?.TocEntryId is Guid entryId)
                {
                    WrittenBookTocEntry entry = TocEntries.FirstOrDefault(item => item.Id == entryId);
                    if (entry is not null)
                    {
                        SelectedTocEntry = entry;
                    }
                }
            }
            catch (Exception)
            {
                // 命中识别只用于选中目录条目，失败不影响只读页的正常选中。
            }
        }

        private static RichRun FindTocRunAtPointer(TextPointer pointer)
        {
            if (pointer is null)
            {
                return null;
            }
            if (pointer.Parent is RichRun parentRun)
            {
                return parentRun;
            }
            DependencyObject current = pointer.Parent;
            while (current is not null)
            {
                if (current is RichRun run)
                {
                    return run;
                }
                current = LogicalTreeHelper.GetParent(current);
            }
            if (pointer.GetAdjacentElement(LogicalDirection.Backward) is RichRun backwardRun)
            {
                return backwardRun;
            }
            if (pointer.GetAdjacentElement(LogicalDirection.Forward) is RichRun forwardRun)
            {
                return forwardRun;
            }
            return null;
        }
        #endregion
    }
}
