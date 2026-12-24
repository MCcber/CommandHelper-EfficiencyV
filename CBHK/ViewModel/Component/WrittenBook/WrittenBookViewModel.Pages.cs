using CBHK.CustomControl.TextElement;
using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CBHK.View.Component.WrittenBook;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        public ObservableCollection<WrittenBookPageEntry> PageEntries { get; } = [];

        [ObservableProperty]
        private WrittenBookPageEntry selectedPageEntry;

        private bool isRefreshingPageEntries { get => editGuard.IsActive(WrittenBookEditChannel.RefreshingPageEntries); set => editGuard.Set(WrittenBookEditChannel.RefreshingPageEntries, value); }

        private void RefreshPageEntries()
        {
            isRefreshingPageEntries = true;
            try
            {
                PageEntries.Clear();
                for (int index = 0; index < WrittenBookPages.Count; index++)
                {
                    WrittenBookPage page = WrittenBookPages[index];
                    string plain = GetPagePlainText(page.Document).Replace("\r", string.Empty).Replace("\n", " ");
                    if (plain.Length > 26)
                    {
                        plain = plain[..26] + "…";
                    }
                    WrittenBookPageEntry entry = new()
                    {
                        Index = index,
                        PageId = page.Id,
                        Kind = page.Kind,
                        Title = "第 " + (index + 1).ToString() + " 页",
                        Preview = string.IsNullOrEmpty(plain) ? "（空白）" : plain,
                        IsActive = index == CurrentPageIndex
                    };
                    PageEntries.Add(entry);
                }
                SelectedPageEntry = PageEntries.FirstOrDefault(item => item.IsActive);
            }
            finally
            {
                isRefreshingPageEntries = false;
            }
        }

        public void PageEntry_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isRefreshingPageEntries || SelectedPageEntry is null)
            {
                return;
            }
            int index = WrittenBookPages.FindIndex(page => page.Id == SelectedPageEntry.PageId);
            if (index >= 0 && index != CurrentPageIndex)
            {
                ActivatePage(index, true);
            }
        }

        partial void OnSelectedPageEntryChanged(WrittenBookPageEntry value)
        {
            if (isRefreshingPageEntries || value is null)
            {
                return;
            }
            int index = WrittenBookPages.FindIndex(page => page.Id == value.PageId);
            if (index >= 0 && index != CurrentPageIndex)
            {
                ActivatePage(index, true);
            }
        }

        [RelayCommand]
        private void AddBlankPage()
        {
            if (WrittenBookPages.Count >= WrittenBookLimits.MaxPages)
            {
                Log("已达到成书页数上限 " + WrittenBookLimits.MaxPages.ToString() + "，无法新建空白页");
                return;
            }
            int insertIndex = 0;
            CommitPageMutation("新建空白页", () =>
            {
                int tocCount = WrittenBookPages.Count(page => page.IsManagedToc);
                WrittenBookPage active = GetActivePage();
                if (active is null)
                {
                    insertIndex = WrittenBookPages.Count;
                }
                else if (active.IsManagedToc)
                {
                    insertIndex = tocCount;
                }
                else
                {
                    insertIndex = WrittenBookPages.IndexOf(active) + 1;
                }
                WrittenBookPage newPage = new() { Document = WrittenBookDocumentCodec.CreateEmptyDocument() };
                ApplyDocumentDefaults(newPage.Document);
                WrittenBookPages.Insert(insertIndex, newPage);
                CurrentPageIndex = insertIndex;
                return newPage.Id;
            }, () => "已在第 " + (insertIndex + 1).ToString() + " 页新建空白页");
        }

        [RelayCommand]
        private void DuplicateCurrentPage()
        {
            WrittenBookPage page = GetActivePage();
            if (page is null)
            {
                return;
            }
            if (page.IsManagedToc)
            {
                Log("目录页由目录功能生成，不能直接复制");
                return;
            }
            if (WrittenBookPages.Count >= WrittenBookLimits.MaxPages)
            {
                Log("已达到成书页数上限 " + WrittenBookLimits.MaxPages.ToString() + "，无法复制页");
                return;
            }
            int index = WrittenBookPages.IndexOf(page);
            CommitPageMutation("复制当前页", () =>
            {
                List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
                Dictionary<Guid, Guid> crossReferenceRemap = [];
                foreach (WrittenBookParagraphSnapshot paragraph in snapshots)
                {
                    foreach (WrittenBookRunSnapshot run in paragraph.Runs)
                    {
                        run.BookmarkId = null;
                        run.TocEntryId = null;
                        if (run.CrossReferenceId is Guid oldCrossReferenceId)
                        {
                            if (!crossReferenceRemap.TryGetValue(oldCrossReferenceId, out Guid newCrossReferenceId))
                            {
                                newCrossReferenceId = Guid.NewGuid();
                                crossReferenceRemap[oldCrossReferenceId] = newCrossReferenceId;
                            }
                            run.CrossReferenceId = newCrossReferenceId;
                        }
                    }
                }
                WrittenBookPage copy = new() { Document = WrittenBookDocumentCodec.BuildDocument(snapshots) };
                ApplyDocumentDefaults(copy.Document);
                ReadPageEntries(page)?.Write(parsedBook, copy, metadata);
                WrittenBookPages.Insert(index + 1, copy);
                CurrentPageIndex = index + 1;
                return copy.Id;
            }, () => "已复制第 " + (index + 1).ToString() + " 页");
        }

        [RelayCommand]
        private void MoveCurrentPageUp()
        {
            WrittenBookPage page = GetActivePage();
            if (page is null)
            {
                return;
            }
            MovePage(WrittenBookPages.IndexOf(page), WrittenBookPages.IndexOf(page) - 1);
        }

        [RelayCommand]
        private void MoveCurrentPageDown()
        {
            WrittenBookPage page = GetActivePage();
            if (page is null)
            {
                return;
            }
            MovePage(WrittenBookPages.IndexOf(page), WrittenBookPages.IndexOf(page) + 1);
        }

        /// <summary>拖拽与上移/下移共用的页序调整；只允许在正文页区间移动。</summary>
        public bool MovePage(int fromIndex, int toIndex)
        {
            if (fromIndex < 0 || fromIndex >= WrittenBookPages.Count)
            {
                return false;
            }
            if (toIndex < 0 || toIndex >= WrittenBookPages.Count || fromIndex == toIndex)
            {
                return false;
            }
            int tocCount = WrittenBookPages.Count(page => page.IsManagedToc);
            if (WrittenBookPages[fromIndex].IsManagedToc || toIndex < tocCount || ScriptBodyStartIndex() > Math.Min(fromIndex, toIndex))
            {
                Log("目录页固定在书首由目录功能管理；只能在正文页之间调整顺序");
                return false;
            }
            if (fromIndex < tocCount)
            {
                return false;
            }
            return CommitPageMutation("调整页序", () =>
            {
                WrittenBookPage moving = WrittenBookPages[fromIndex];
                WrittenBookPages.RemoveAt(fromIndex);
                WrittenBookPages.Insert(toIndex, moving);
                CurrentPageIndex = toIndex;
                return moving.Id;
            }, () => "已将第 " + (fromIndex + 1).ToString() + " 页移动到第 " + (toIndex + 1).ToString() + " 页");
        }

        private int ScriptBodyStartIndex()
        {
            int index = 0;
            while (index < WrittenBookPages.Count && WrittenBookPages[index].IsManagedToc)
            {
                index++;
            }
            return index;
        }

        [RelayCommand]
        private void DeleteCurrentPage()
        {
            WrittenBookPage page = GetActivePage();
            if (page is null)
            {
                return;
            }
            DeletePageAt(WrittenBookPages.IndexOf(page));
        }

        public void DeletePageAt(int index)
        {
            if (index < 0 || index >= WrittenBookPages.Count)
            {
                return;
            }
            if (WrittenBookPages.Count <= 1)
            {
                Log("成书至少保留 1 页，无法删除");
                return;
            }
            bool removedToc = false;
            CommitPageMutation("删除页面", () =>
            {
                WrittenBookPage removed = WrittenBookPages[index];
                removedToc = removed.IsManagedToc;
                if (removedToc)
                {
                    WrittenBookPages.RemoveAll(page => page.IsManagedToc);
                    hasGeneratedToc = false;
                    lastTocPageCount = 0;
                }
                else
                {
                    WrittenBookPages.RemoveAt(index);
                }
                if (WrittenBookPages.Count == 0)
                {
                    WrittenBookPage fallback = new() { Document = WrittenBookDocumentCodec.CreateEmptyDocument() };
                    ApplyDocumentDefaults(fallback.Document);
                    WrittenBookPages.Add(fallback);
                }
                CurrentPageIndex = Math.Clamp(index, 0, WrittenBookPages.Count - 1);
                return GetActivePage()?.Id;
            }, () => removedToc ? "已删除目录页并移除目录" : "已删除原第 " + (index + 1).ToString() + " 页");
        }

        [RelayCommand]
        private void MergeCurrentWithNext()
        {
            FlushPendingSourceEdit();
            FlushEditBurst();
            WrittenBookPage page = GetActivePage();
            if (page is null || page.IsManagedToc)
            {
                Log("请选择正文页后再合并");
                return;
            }
            int index = WrittenBookPages.IndexOf(page);
            if (index + 1 >= WrittenBookPages.Count || WrittenBookPages[index + 1].IsManagedToc)
            {
                Log("没有可合并的下一页");
                return;
            }
            WrittenBookPage next = WrittenBookPages[index + 1];
            List<WrittenBookParagraphSnapshot> merged = WrittenBookDocumentCodec.Flatten(page.Document);
            merged.AddRange(WrittenBookDocumentCodec.Flatten(next.Document));
            // 合并后的有效输出包含两侧 Entry 间距（生成预检与应用同一算法）；仅测量该副本，不写回原始文档/元数据。
            Dictionary<Guid, List<WrittenBookParagraphSnapshot>> effectiveSnapshots = BuildPrecheckSnapshots(parsedBook?.Root);
            List<WrittenBookParagraphSnapshot> measured = effectiveSnapshots.TryGetValue(page.Id, out List<WrittenBookParagraphSnapshot> spacedFirst)
                ? new List<WrittenBookParagraphSnapshot>(spacedFirst)
                : WrittenBookDocumentCodec.Flatten(page.Document);
            measured.AddRange(effectiveSnapshots.TryGetValue(next.Id, out List<WrittenBookParagraphSnapshot> spacedNext)
                ? spacedNext
                : WrittenBookDocumentCodec.Flatten(next.Document));
            (int bytes, int lines) = WrittenBookDocumentCodec.MeasureParagraphs(measured);
            if (WrittenBookLimits.IsOverLimit(bytes, lines))
            {
                Log("合并后超过单页上限（段落 " + lines.ToString() + "/" + WrittenBookLimits.MaxLines.ToString()
                    + "，字节 " + bytes.ToString() + "/" + WrittenBookLimits.MaxBytes.ToString() + "），未合并");
                return;
            }
            CommitPageMutation("合并页面", () =>
            {
                WrittenBookPageEntries firstEntries = ReadPageEntries(page);
                WrittenBookPageEntries nextEntries = ReadPageEntries(next);
                int mergedNextStart = WrittenBookSnapshotText.GetFlatText(WrittenBookDocumentCodec.Flatten(page.Document)).Length + 1;
                WrittenBookPages.RemoveAt(index + 1);
                CurrentPageIndex = index;
                MigrateReviewAnchors(next, page, 0, mergedNextStart);
                ReplacePageDocument(page, merged, WrittenBookSnapshotText.GetFlatText(merged).Length);
                if (firstEntries != null && nextEntries != null)
                {
                    firstEntries.Append(nextEntries);
                    firstEntries.Write(parsedBook, page, metadata);
                }
                return page.Id;
            }, () => "已合并第 " + (index + 2).ToString() + " 页到第 " + (index + 1).ToString() + " 页");
        }

        [RelayCommand]
        private void SplitCurrentPageAtCaret()
        {
            WrittenBookTreeSplitSelection treeSelection = CaptureTreeSplitSelection();
            FlushPendingSourceEdit();
            FlushEditBurst();
            WrittenBookPage page = GetActivePage();
            if (page is null || page.IsManagedToc)
            {
                Log("请选择正文页后再拆分");
                return;
            }
            if (WrittenBookPages.Count >= WrittenBookLimits.MaxPages)
            {
                Log("已达到成书页数上限 " + WrittenBookLimits.MaxPages.ToString() + "，无法拆分");
                return;
            }
            int offset;
            if (treeSelection.IsValid && TryResolveTreeSplitOffset(page, treeSelection, out int treeOffset))
            {
                offset = treeOffset;
            }
            else
            {
                RichTextBox editor = GetEditableEditor();
                if (editor is null)
                {
                    return;
                }
                TextPointer splitPointer = editor.Selection.IsEmpty ? editor.CaretPosition : editor.Selection.Start;
                offset = WrittenBookDocumentCodec.GetFlatOffset(page.Document, splitPointer);
            }
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
            string originalFlatText = WrittenBookSnapshotText.GetFlatText(snapshots);
            if (!WrittenBookSnapshotText.SplitAt(snapshots, offset, out List<WrittenBookParagraphSnapshot> left, out List<WrittenBookParagraphSnapshot> right))
            {
                Log("光标位于页面边界，无法拆分");
                return;
            }
            (int leftBytes, int leftLines) = WrittenBookDocumentCodec.MeasureParagraphs(left);
            (int rightBytes, int rightLines) = WrittenBookDocumentCodec.MeasureParagraphs(right);
            if (WrittenBookLimits.IsOverLimit(leftBytes, leftLines) || WrittenBookLimits.IsOverLimit(rightBytes, rightLines))
            {
                Log("拆分后的页面超过单页上限，未拆分");
                return;
            }
            int index = WrittenBookPages.IndexOf(page);
            CommitPageMutation("拆分页面", () =>
            {
                EnabledFlowDocument leftDocument = WrittenBookDocumentCodec.BuildDocument(left);
                EnabledFlowDocument rightDocument = WrittenBookDocumentCodec.BuildDocument(right);
                ApplyDocumentDefaults(leftDocument);
                ApplyDocumentDefaults(rightDocument);
                int rightStart = Math.Max(0, originalFlatText.Length - WrittenBookSnapshotText.GetFlatText(right).Length);
                WrittenBookPageEntries entries = ReadPageEntries(page);
                page.Document = leftDocument;
                WrittenBookPage rightPage = new() { Document = rightDocument };
                WriteSplitEntries(entries, page, rightPage, WrittenBookDocumentCodec.GetFlatLength(left), rightStart);
                MigrateReviewAnchors(page, rightPage, rightStart, 0);
                WrittenBookPages.Insert(index + 1, rightPage);
                CurrentPageIndex = index;
                return rightPage.Id;
            }, () => "已在第 " + (index + 1).ToString() + " 页后拆出新页", preferCurrentPage: true);
        }

        private WrittenBookPageEntries ReadPageEntries(WrittenBookPage page)
        {
            return WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion).UsesStructuredTextPages
                ? WrittenBookPageEntries.Read(parsedBook, page, metadata) : null;
        }

        private readonly record struct WrittenBookTreeSplitSelection(bool IsValid, string NodePath, int NodeStart);

        /// <summary>读取活动窗格可见树文本编辑框的当前光标/选区起点（相对节点文本），用于按可见输入位置拆分。</summary>
        private WrittenBookTreeSplitSelection CaptureTreeSplitSelection()
        {
            TextBox textBox = trackedTreeTextBox;
            McdocRow row = trackedTreeRow;
            if (textBox is null || row?.Node is null || trackedTreeOwner is null || bookTree is null
                || !ReferenceEquals(trackedTreeOwner, bookTree)
                || !textBox.IsLoaded || !textBox.IsVisible
                || !(ReferenceEquals(textBox.DataContext, row) || ReferenceEquals(textBox.DataContext, row.Node))
                || !IsTextNodeRow(row))
            {
                return default;
            }
            try
            {
                textBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            }
            catch (InvalidOperationException)
            {
            }
            string path = row.Node.JsonPath;
            if (string.IsNullOrEmpty(path)) return default;
            int nodeStart = textBox.SelectionLength > 0 ? textBox.SelectionStart : textBox.CaretIndex;
            return new WrittenBookTreeSplitSelection(true, path, Math.Max(0, nodeStart));
        }

        private bool TryResolveTreeSplitOffset(WrittenBookPage page, WrittenBookTreeSplitSelection selection, out int offset)
        {
            offset = 0;
            if (page?.Document is null || parsedBook?.Root is not JObject root) return false;
            int bodyIndex = GetBodyPages().IndexOf(page);
            if (bodyIndex < 0) return false;
            if (!TryParseTreeSplitPath(selection.NodePath, out int pageIndex, out int entryIndex, out string relativePath) || pageIndex != bodyIndex) return false;
            JArray pageArray = root.GetValue("pages", StringComparison.OrdinalIgnoreCase) as JArray;
            if (pageArray is null || bodyIndex >= pageArray.Count) return false;
            JToken pageToken = pageArray[bodyIndex];
            if (pageToken is JObject wrapper && wrapper.GetValue("raw", StringComparison.OrdinalIgnoreCase) is JToken rawToken) pageToken = rawToken;
            int entryOffset = 0;
            JToken entryToken;
            if (pageToken is JArray entries)
            {
                if (entryIndex < 0 || entryIndex >= entries.Count) return false;
                for (int i = 0; i < entryIndex; i++) entryOffset += (WrittenBookBookJsonCodec.GetEntryPlainText(entries[i]) ?? string.Empty).Length;
                entryToken = entries[entryIndex];
            }
            else if (entryIndex == 0 && WrittenBookEntryMirror.IsSingleEntryToken(pageToken))
            {
                entryToken = pageToken;
            }
            else
            {
                return false;
            }
            if (!WrittenBookTreeAnchorResolver.TryResolveComponentTextOffset(entryToken, relativePath, out int componentOffset, out string nodeText) || nodeText is null) return false;
            int nodeStart = Math.Clamp(selection.NodeStart, 0, nodeText.Length);
            offset = entryOffset + componentOffset + nodeStart;
            int flatLength = WrittenBookDocumentCodec.GetFlatLength(WrittenBookDocumentCodec.Flatten(page.Document));
            return offset >= 0 && offset <= flatLength;
        }

        private static bool TryParseTreeSplitPath(string path, out int pageIndex, out int entryIndex, out string relativePath)
        {
            pageIndex = -1;
            entryIndex = -1;
            relativePath = string.Empty;
            const string pagePrefix = "$.pages[";
            if (string.IsNullOrEmpty(path) || !path.StartsWith(pagePrefix, StringComparison.Ordinal)) return false;
            int pageEnd = path.IndexOf(']', pagePrefix.Length);
            if (pageEnd <= pagePrefix.Length || !int.TryParse(path.Substring(pagePrefix.Length, pageEnd - pagePrefix.Length), out pageIndex) || pageIndex < 0) return false;
            string rest = path.Substring(pageEnd + 1);
            if (rest.StartsWith(".raw", StringComparison.OrdinalIgnoreCase) && (rest.Length == 4 || rest[4] == '[' || rest[4] == '.'))
            {
                rest = rest.Substring(4);
            }
            if (rest.StartsWith("[", StringComparison.Ordinal))
            {
                int entryEnd = rest.IndexOf(']');
                if (entryEnd <= 1 || !int.TryParse(rest.Substring(1, entryEnd - 1), out entryIndex) || entryIndex < 0) return false;
                relativePath = rest.Substring(entryEnd + 1);
                return true;
            }
            entryIndex = 0;
            relativePath = rest;
            return true;
        }

        private void WriteSplitEntries(WrittenBookPageEntries entries, WrittenBookPage page, WrittenBookPage next,
            int leftEnd, int rightStart)
        {
            if (entries == null) return;
            WrittenBookPageEntries remainder = entries.Split(leftEnd, rightStart);
            entries.Write(parsedBook, page, metadata);
            remainder.Write(parsedBook, next, metadata);
        }

        /// <summary>页面结构和派生状态作为一次编辑提交。</summary>
        private bool CommitPageMutation(string undoLabel, Func<Guid?> mutate, Func<string> log = null, bool preferCurrentPage = false)
        {
            if (!RunEdit(undoLabel, () =>
            {
                Guid? preservePageId;
                using (editGuard.Suppress(WrittenBookEditChannel.Reflowing))
                {
                    preservePageId = mutate();
                }
                FinishPageStructureChange(preservePageId, preferCurrentPage);
                return true;
            })) return false;
            string message = log?.Invoke();
            if (!string.IsNullOrEmpty(message))
            {
                Log(message);
            }
            return true;
        }

        private void FinishPageStructureChange(Guid? preservePageId, bool preferCurrentPage = false)
        {
            sourceModelDirty = true;
            if (hasGeneratedToc)
            {
                if (preferCurrentPage)
                {
                    WrittenBookPage active = GetActivePage();
                    RefreshTocPagesCore(active?.Id ?? preservePageId);
                }
                else
                {
                    RefreshTocPagesCore(preservePageId);
                }
            }
            else if (surfacesAttached)
            {
                RestoreActivePage(preferCurrentPage ? GetActivePage()?.Id : preservePageId);
                RefreshVisiblePages();
            }
            ResolveBookmarksAndCrossReferences();
            UpdatePrecheck();
            RefreshPageEntries();
        }
    }
}
