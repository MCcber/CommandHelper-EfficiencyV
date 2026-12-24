using CBHK.CustomControl.TextElement;
using CBHK.Model.Generator.WrittenBook;
using CBHK.View.Component.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Newtonsoft.Json.Linq;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        public ObservableCollection<WrittenBookBookmark> Bookmarks { get; } = [];

        [ObservableProperty]
        private WrittenBookBookmark selectedBookmark;

        [ObservableProperty]
        private string newBookmarkName = string.Empty;

        [ObservableProperty]
        private bool isBookmarkPanelOpen;

        [RelayCommand]
        private void ToggleBookmarkPanel() => IsBookmarkPanelOpen = !IsBookmarkPanelOpen;

        [RelayCommand]
        private void AddBookmarkFromSelection()
        {
            McdocRow selectedBeforeFlush = ResolveBookmarkTreeRow();
            FlushPendingSourceEdit();
            McdocRow treeRow = ResolveBookmarkTreeRowAfterFlush(selectedBeforeFlush);
            WrittenBookPage page;
            int start;
            int end;
            if (treeRow is not null)
            {
                if (!TryResolveTreeBookmarkAnchor(treeRow, out page, out start, out end, out string error))
                {
                    Log(error);
                    return;
                }
            }
            else
            {
                // 兼容未挂接左侧成书数据树的宿主：没有树节点可选时才回退到编辑区选区。
                RichTextBox editor = GetEditableEditor();
                if (editor is null)
                {
                    return;
                }
                page = FindPageForEditor(editor);
                if (page is null || page.IsManagedToc)
                {
                    Log("目录页不能添加书签");
                    return;
                }
                (start, end, string selectedText) = GetActiveSelectionOffsets();
                if (end <= start || string.IsNullOrEmpty(selectedText))
                {
                    Log("请先选中要作为书签的文字");
                    return;
                }
            }
            if (page is null || page.IsManagedToc)
            {
                Log("目录页不能添加书签");
                return;
            }
            PushUndoPoint("添加书签");
            Guid bookmarkId = Guid.NewGuid();
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
            int flatLength = WrittenBookSnapshotText.GetFlatText(snapshots).Length;
            start = Math.Max(0, Math.Min(start, flatLength));
            end = Math.Max(start, Math.Min(end, flatLength));
            if (end <= start)
            {
                Log("请先选中要作为书签的文字");
                return;
            }
            List<WrittenBookParagraphSnapshot> transformed = WrittenBookSnapshotText.TransformRange(snapshots, start, end, run =>
            {
                run.BookmarkId = bookmarkId;
            });
            string name = string.IsNullOrWhiteSpace(NewBookmarkName)
                ? "书签 " + (Bookmarks.Count + 1).ToString()
                : NewBookmarkName.Trim();
            WrittenBookBookmark bookmark = new() { Id = bookmarkId, Name = name };
            Bookmarks.Add(bookmark);
            SelectedBookmark = bookmark;
            ReplacePageDocument(page, transformed, end);
            ResolveBookmarksAndCrossReferences();
            if (!bookmark.IsValid)
            {
                // 选区被重建后在解析阶段应能找到锚点
                bookmark.IsValid = true;
            }
            RefreshStableState();
            Log("已添加书签「" + name + "」");
        }

        private McdocRow ResolveBookmarkTreeRow()
        {
            McdocRow selected = bookTree?.SelectedItem as McdocRow;
            if (selected?.Node is not null && Rows.Any(row => ReferenceEquals(row, selected)))
            {
                return selected;
            }
            McdocRow tracked = trackedTreeRow;
            if (tracked?.Node is not null)
            {
                McdocRow refreshed = Rows.FirstOrDefault(row => ReferenceEquals(row, tracked))
                    ?? Rows.FirstOrDefault(row => ReferenceEquals(row.Node, tracked.Node))
                    ?? Rows.FirstOrDefault(row => !string.IsNullOrEmpty(tracked.Node.JsonPath) && string.Equals(row.Node?.JsonPath, tracked.Node.JsonPath, StringComparison.Ordinal));
                if (refreshed is not null)
                {
                    return refreshed;
                }
            }
            return selected;
        }

        private McdocRow ResolveBookmarkTreeRowAfterFlush(McdocRow before)
        {
            McdocRow current = ResolveBookmarkTreeRow();
            if (current is not null)
            {
                return current;
            }
            if (before?.Node is null)
            {
                return null;
            }
            string path = before.Node.JsonPath;
            if (!string.IsNullOrEmpty(path))
            {
                McdocRow exact = Rows.FirstOrDefault(row => string.Equals(row.Node?.JsonPath, path, StringComparison.Ordinal));
                if (exact is not null)
                {
                    SelectBookmarkTreeRow(exact);
                    return exact;
                }
                McdocRow descendant = Rows.FirstOrDefault(row => row.Node?.JsonPath is string candidate && candidate.StartsWith(path + ".", StringComparison.Ordinal));
                if (descendant is not null)
                {
                    SelectBookmarkTreeRow(descendant);
                    return descendant;
                }
            }
            string value = Convert.ToString(before.Node.Value);
            if (!string.IsNullOrEmpty(value))
            {
                McdocRow valueMatch = Rows.FirstOrDefault(row => IsTextNodeRow(row) && string.Equals(Convert.ToString(row.Node?.Value), value, StringComparison.Ordinal));
                if (valueMatch is not null)
                {
                    SelectBookmarkTreeRow(valueMatch);
                    return valueMatch;
                }
            }
            return null;
        }

        private void SelectBookmarkTreeRow(McdocRow row)
        {
            if (bookTree is not null && row is not null && !ReferenceEquals(bookTree.SelectedItem, row))
            {
                bookTree.SelectedItem = row;
            }
        }

        /// <summary>
        /// 把选中的树节点向上归到页面 Entry：普通文本项自身就是 Entry；结构化文本里的字段/extra 子节点向上找到所属的页内 Entry。
        /// 直接选中整页 Entry 时以整页文字作为书签锚点。
        /// </summary>
        private bool TryResolveTreeBookmarkAnchor(McdocRow row, out WrittenBookPage page, out int start, out int end, out string error)
        {
            page = null;
            start = 0;
            end = 0;
            error = null;
            McdocTreeNode node = row?.Node;
            if (node is null)
            {
                error = "请先选中要作为书签的节点";
                return false;
            }
            int pageIndex = -1;
            int entryIndex = -1;
            for (McdocTreeNode current = node; current is not null; current = current.Parent)
            {
                if (!WrittenBookNodePath.TryParsePage(current.JsonPath, out int parsedPage, out int parsedEntry))
                {
                    continue;
                }
                pageIndex = parsedPage;
                entryIndex = parsedEntry;
                break;
            }
            if (pageIndex < 0)
            {
                error = "请先在左侧成书数据树中选中正文文本节点或其 Entry 节点";
                return false;
            }
            List<WrittenBookPage> bodyPages = GetBodyPages();
            if (pageIndex >= bodyPages.Count)
            {
                error = "所选节点没有对应的正文页";
                return false;
            }
            page = bodyPages[pageIndex];
            if (page is null || page.IsManagedToc)
            {
                error = "目录页不能添加书签";
                return false;
            }
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
            string pageText = WrittenBookSnapshotText.GetFlatText(snapshots);
            if (entryIndex < 0)
            {
                if (string.IsNullOrEmpty(pageText))
                {
                    error = "所选节点没有可添加书签的文字";
                    return false;
                }
                start = 0;
                end = pageText.Length;
                return true;
            }
            JArray pageArray;
            try
            {
                pageArray = JToken.Parse(JsonText ?? string.Empty) is JObject root
                    ? root.GetValue("pages", StringComparison.OrdinalIgnoreCase) as JArray
                    : null;
            }
            catch (Newtonsoft.Json.JsonException)
            {
                error = "成书 JSON 解析失败，无法添加书签";
                return false;
            }
            if (pageArray is null || pageIndex >= pageArray.Count)
            {
                error = "所选节点没有对应的成书页面数据";
                return false;
            }
            JToken rawPage = pageArray[pageIndex];
            if (rawPage is JObject filtered && filtered.GetValue("raw", StringComparison.OrdinalIgnoreCase) is JToken rawToken)
            {
                rawPage = rawToken;
            }
            if (rawPage is not JArray entries || entryIndex >= entries.Count)
            {
                error = "所选节点没有对应的 Entry 文本";
                return false;
            }
            int offset = 0;
            for (int i = 0; i < entryIndex; i++)
            {
                offset += WrittenBookBookJsonCodec.GetEntryPlainText(entries[i]).Length;
            }
            string entryText = WrittenBookBookJsonCodec.GetEntryPlainText(entries[entryIndex]);
            if (string.IsNullOrEmpty(entryText))
            {
                error = "所选节点没有可添加书签的文字";
                return false;
            }
            if (offset + entryText.Length > pageText.Length || !string.Equals(pageText.Substring(offset, entryText.Length), entryText, StringComparison.Ordinal))
            {
                int found = pageText.IndexOf(entryText, StringComparison.Ordinal);
                if (found < 0)
                {
                    error = "所选节点文字与当前页面模型不一致，无法添加书签";
                    return false;
                }
                offset = found;
            }
            start = offset;
            end = offset + entryText.Length;
            return true;
        }

        [RelayCommand]
        private void RemoveSelectedBookmark()
        {
            if (SelectedBookmark is null)
            {
                return;
            }
            PushUndoPoint("删除书签");
            WrittenBookBookmark removed = SelectedBookmark;
            Bookmarks.Remove(removed);
            SelectedBookmark = Bookmarks.FirstOrDefault();
            ResolveBookmarksAndCrossReferences();
            RefreshStableState();
            Log("已删除书签「" + removed.Name + "」");
        }

        [RelayCommand]
        private void InsertCrossReference()
        {
            if (SelectedBookmark is null)
            {
                Log("请先选择目标书签");
                return;
            }
            if (!SelectedBookmark.IsValid)
            {
                Log("所选书签已失效，不能插入交叉引用");
                return;
            }
            RichTextBox editor = GetEditableEditor();
            if (editor is null)
            {
                return;
            }
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null || page.IsManagedToc)
            {
                Log("目录页不能插入交叉引用");
                return;
            }
            PushUndoPoint("插入交叉引用");
            int caret = WrittenBookDocumentCodec.GetFlatOffset(page.Document, editor.CaretPosition);
            Guid crossReferenceId = Guid.NewGuid();
            Guid targetBookmarkId = SelectedBookmark.Id;
            // Q13：交叉引用是否可跳转只由书签有效性决定；目标版本兼容性交给生成前检查与生成写出层。
            bool supported = SelectedBookmark.IsValid;
            string displayText = supported
                ? "见第 " + SelectedBookmark.PageNumber.ToString() + " 页"
                : "【引用失效：" + SelectedBookmark.Name + "】";
            WrittenBookRunSnapshot prototype = new()
            {
                Foreground = new SolidColorBrush(Colors.Black)
            };
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
            List<WrittenBookParagraphSnapshot> inserted = WrittenBookSnapshotText.ReplaceRange(
                snapshots, caret, 0, displayText, prototype);
            int insertedLength = displayText.Length;
            List<WrittenBookParagraphSnapshot> transformed = WrittenBookSnapshotText.TransformRange(
                inserted, caret, caret + insertedLength, run =>
                {
                    run.CrossReferenceId = crossReferenceId;
                    run.CrossReferenceBookmarkId = targetBookmarkId;
                    run.HasClickEvent = supported;
                    run.ClickEventActionItem = "换页";
                    run.ClickEventValue = supported ? SelectedBookmark.PageNumber.ToString() : string.Empty;
                });
            ReplacePageDocument(page, transformed, caret + insertedLength);
            ResolveBookmarksAndCrossReferences();
            RefreshStableState();
            Log("已插入指向书签「" + SelectedBookmark.Name + "」的交叉引用");
        }

        /// <summary>
        /// 按当前页面布局重算书签所在页与交叉引用显示文字/点击事件。
        /// 仅更新 RichRun 展示与事件字段，不重建文档，避免打断输入。
        /// </summary>
        public void ResolveBookmarksAndCrossReferences()
        {
            Dictionary<Guid, int> bookmarkPages = [];
            Dictionary<Guid, WrittenBookPage> bookmarkPageRefs = [];
            Dictionary<(Guid PageId, Guid CrossReferenceId), List<RichRun>> crossReferenceGroups = [];
            List<(Guid PageId, Guid CrossReferenceId)> crossReferenceOrder = [];
            for (int pageIndex = 0; pageIndex < WrittenBookPages.Count; pageIndex++)
            {
                WrittenBookPage page = WrittenBookPages[pageIndex];
                if (page?.Document is null)
                {
                    continue;
                }
                foreach (Block block in page.Document.Blocks)
                {
                    if (block is not Paragraph paragraph)
                    {
                        continue;
                    }
                    foreach (Inline inline in paragraph.Inlines)
                    {
                        if (inline is not RichRun run)
                        {
                            continue;
                        }
                        if (run.BookmarkId is Guid bookmarkId && !string.IsNullOrEmpty(run.Text) && !bookmarkPages.ContainsKey(bookmarkId))
                        {
                            bookmarkPages[bookmarkId] = pageIndex;
                            bookmarkPageRefs[bookmarkId] = page;
                        }
                        if (run.CrossReferenceId is Guid crossReferenceId)
                        {
                            (Guid PageId, Guid CrossReferenceId) key = (page.Id, crossReferenceId);
                            if (!crossReferenceGroups.TryGetValue(key, out List<RichRun> group))
                            {
                                group = [];
                                crossReferenceGroups[key] = group;
                                crossReferenceOrder.Add(key);
                            }
                            group.Add(run);
                        }
                    }
                }
            }

            HashSet<Guid> knownBookmarkIds = [];
            foreach (WrittenBookBookmark bookmark in Bookmarks)
            {
                knownBookmarkIds.Add(bookmark.Id);
                if (bookmarkPages.TryGetValue(bookmark.Id, out int pageIndex))
                {
                    bookmark.PageId = bookmarkPageRefs[bookmark.Id].Id;
                    bookmark.PageNumber = pageIndex + 1;
                    bookmark.IsValid = true;
                }
                else
                {
                    bookmark.PageId = null;
                    bookmark.PageNumber = 0;
                    bookmark.IsValid = false;
                }
            }
            foreach ((Guid PageId, Guid CrossReferenceId) key in crossReferenceOrder)
            {
                List<RichRun> runs = crossReferenceGroups[key];
                RichRun run = runs.FirstOrDefault(item => !string.IsNullOrEmpty(item.Text)) ?? runs[0];
                Guid? targetBookmarkId = runs.Select(item => item.CrossReferenceBookmarkId).FirstOrDefault(id => id.HasValue);
                WrittenBookBookmark target = targetBookmarkId is Guid targetId
                    ? Bookmarks.FirstOrDefault(item => item.Id == targetId)
                    : null;
                bool valid = target is not null && target.IsValid && target.PageNumber > 0;
                string displayText = valid
                    ? "见第 " + target.PageNumber.ToString() + " 页"
                    : "【引用失效：" + (target?.Name ?? "书签") + "】";
                if (run.Text != displayText)
                {
                    run.Text = displayText;
                    run.UID = displayText;
                }
                run.HasClickEvent = valid;
                run.ClickEventActionItem = "换页";
                run.ClickEventValue = valid ? target.PageNumber.ToString() : string.Empty;
                foreach (RichRun duplicate in runs)
                {
                    if (ReferenceEquals(duplicate, run))
                    {
                        continue;
                    }
                    duplicate.Text = string.Empty;
                    duplicate.UID = string.Empty;
                    duplicate.HasClickEvent = false;
                    duplicate.ClickEventActionItem = "换页";
                    duplicate.ClickEventValue = string.Empty;
                    duplicate.CrossReferenceId = null;
                    duplicate.CrossReferenceBookmarkId = null;
                }
            }
        }
    }
}
