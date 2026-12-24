using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CBHK.View.Component.WrittenBook;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;


namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        #region 左侧树文本节点插入/定位
        public static bool IsTextNodeRow(McdocRow row)
        {
            if (row?.Node is null) return false;
            McdocNodeHead head = row.Head;
            if (head is null) return false;
            return head.EditorKind == McdocEditorKind.Text && !head.IsSelect && !head.IsColorPicker && !head.IsColorEnum && !head.IsIconSelect && !head.IsInlineTuple
                && (row.Node.Type?.Kind != McdocTypeKind.Union || row.Node.Value is string);
        }

        private McdocRow ResolveTextTargetRow()
        {
            McdocRow selected = bookTree?.SelectedItem as McdocRow;
            return IsTextNodeRow(selected) ? selected : null;
        }

        /// <summary>刷新回写后重新定位并选中同一文本节点；规范化 JSON 可能把旧路径改为 .text 路径。</summary>
        private McdocRow ReselectTextRowAfterFlush(string previousPath, string newValue)
        {
            if (bookTree is null) return null;
            McdocRow refreshed = string.IsNullOrEmpty(previousPath)
                ? null
                : Rows.FirstOrDefault(item => string.Equals(item.Node?.JsonPath, previousPath, StringComparison.Ordinal));
            if (refreshed is null && newValue is not null)
            {
                string pagePrefix = GetPagePathPrefix(previousPath);
                refreshed = Rows.FirstOrDefault(item => IsTextNodeRow(item)
                        && string.Equals(item.Node.Value as string, newValue, StringComparison.Ordinal)
                        && (string.IsNullOrEmpty(pagePrefix) || (item.Node.JsonPath ?? string.Empty).StartsWith(pagePrefix, StringComparison.Ordinal)))
                    ?? Rows.FirstOrDefault(item => IsTextNodeRow(item)
                        && string.Equals(item.Node.Value as string, newValue, StringComparison.Ordinal));
            }
            if (refreshed is not null)
            {
                bookTree.SelectedItem = refreshed;
                trackedTreeRow = refreshed;
            }
            return refreshed;
        }

        private static string GetPagePathPrefix(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            int start = path.IndexOf("$.pages[", StringComparison.Ordinal);
            if (start < 0) return string.Empty;
            int end = path.IndexOf(']', start);
            return end > start ? path.Substring(0, end + 1) : string.Empty;
        }

        public void TrackTreeTextEditor(TextBox textBox, McdocRow row)
        {
            if (textBox is null || row?.Node is null) return;
            trackedTreeTextBox = textBox;
            trackedTreeRow = row;
            trackedTreeCaretIndex = textBox.CaretIndex;
            trackedTreeOwner = bookTree;
            if (bookTree is not null && !ReferenceEquals(bookTree.SelectedItem, row))
            {
                bookTree.SelectedItem = row;
            }
        }

        /// <summary>把左侧树内联文本编辑框里尚未回写到绑定源的文字提交到节点。</summary>
        internal void CommitTrackedTreeEditor()
        {
            if (trackedTreeTextBox is null) return;
            try
            {
                trackedTreeTextBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                if (trackedTreeRow?.Node is not null)
                {
                    trackedTreeCaretIndex = trackedTreeTextBox.CaretIndex;
                }
            }
            catch (InvalidOperationException)
            {
            }
        }

        /// <summary>在当前左侧树文本编辑框光标处插入；焦点不在编辑框时追加到选中的文本节点。</summary>
        public bool InsertTextAtCaretOrSelected(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            FlushPendingSourceEdit();
            FlushEditBurst();
            McdocRow selected = bookTree?.SelectedItem as McdocRow;
            McdocRow row = null;
            bool atCaret = false;
            int caret = -1;
            int selectionLength = 0;
            bool liveEditor = trackedTreeTextBox is not null && trackedTreeRow is not null
                && (ReferenceEquals(trackedTreeTextBox.DataContext, trackedTreeRow) || ReferenceEquals(trackedTreeTextBox.DataContext, trackedTreeRow.Node));
            if (IsTextNodeRow(trackedTreeRow) && ReferenceEquals(selected, trackedTreeRow) && (liveEditor || trackedTreeTextBox is null))
            {
                row = trackedTreeRow;
                atCaret = true;
                caret = liveEditor ? trackedTreeTextBox.CaretIndex : trackedTreeCaretIndex;
                selectionLength = liveEditor ? trackedTreeTextBox.SelectionLength : 0;
            }
            else if (IsTextNodeRow(selected))
            {
                row = selected;
            }
            if (row is null)
            {
                Log("请先在左侧树中选中一个文本节点再插入。");
                return false;
            }
            string value = row.Node.Value as string ?? Convert.ToString(row.Node.Value) ?? string.Empty;
            int newCaret;
            if (atCaret)
            {
                caret = Math.Clamp(caret < 0 ? value.Length : caret, 0, value.Length);
                selectionLength = Math.Clamp(selectionLength, 0, value.Length - caret);
                value = value.Substring(0, caret) + text + value.Substring(caret + selectionLength);
                newCaret = caret + text.Length;
            }
            else
            {
                value += text;
                newCaret = value.Length;
            }
            string path = row.Node.JsonPath;
            row.Node.Value = value;
            FlushPendingBookJson();
            FlushEditBurst();
            trackedTreeTextBox = null;
            trackedTreeCaretIndex = newCaret;
            trackedTreeRow = null;
            trackedTreeOwner = null;
            ReselectTextRowAfterFlush(path, value);
            return true;
        }

        /// <summary>从大纲/导航跳转：切页并展开、滚动、选中左侧树中对应的文本节点。</summary>
        public bool NavigateToOutlineItem(WrittenBookOutlineItem item)
        {
            if (item is null || item.PageIndex < 0) return false;
            return NavigateToPresentationLocation(item.PageIndex, item.ParagraphIndex);
        }

        public bool NavigateToNavigationItem(WrittenBookNavigationItem item)
        {
            if (item is null || item.PageIndex < 0) return false;
            return NavigateToPresentationLocation(item.PageIndex, item.ParagraphIndex);
        }

        [RelayCommand]
        private void ActivateOutlineItem(WrittenBookOutlineItem item) => NavigateToOutlineItem(item);

        [RelayCommand]
        private void ActivateNavigationItem(WrittenBookNavigationItem item) => NavigateToNavigationItem(item);

        public bool NavigateToPresentationLocation(int pageIndex, int paragraphIndex = -1)
        {
            if (pageIndex < 0 || pageIndex >= WrittenBookPages.Count) return false;
            ActivatePage(pageIndex, false);
            return SelectTreeTextNodeForParagraph(pageIndex, paragraphIndex);
        }

        private bool SelectTreeTextNodeForParagraph(int pageIndex, int paragraphIndex)
        {
            if (bookTree is null) return false;
            int bodyIndex = -1;
            for (int index = 0; index <= pageIndex && index < WrittenBookPages.Count; index++)
            {
                if (!WrittenBookPages[index].IsManagedToc) bodyIndex++;
            }
            if (bodyIndex < 0) return false;
            string prefix = "$.pages[" + bodyIndex + "]";
            for (int pass = 0; pass < 12; pass++)
            {
                List<McdocRow> expandable = Rows.Where(row => row.HasChildren && !row.IsExpanded && !string.IsNullOrEmpty(row.Node?.JsonPath)
                    && (row.Node.JsonPath == prefix || row.Node.JsonPath.StartsWith(prefix + ".", StringComparison.Ordinal) || row.Node.JsonPath.StartsWith(prefix + "[", StringComparison.Ordinal))).ToList();
                if (expandable.Count == 0) break;
                foreach (McdocRow row in expandable) row.IsExpanded = true;
            }
            List<McdocRow> candidates = Rows.Where(row => row.Node is not null && !string.IsNullOrEmpty(row.Node.JsonPath)
                && (row.Node.JsonPath == prefix || row.Node.JsonPath.StartsWith(prefix + ".", StringComparison.Ordinal) || row.Node.JsonPath.StartsWith(prefix + "[", StringComparison.Ordinal))
                && row.Head?.EditorKind == McdocEditorKind.Text && row.Node.Value is string).ToList();
            McdocRow target = null;
            string paragraphText = string.Empty;
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(WrittenBookPages[pageIndex].Document);
            if (paragraphIndex >= 0 && paragraphIndex < snapshots.Count) paragraphText = (snapshots[paragraphIndex].GetText() ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(paragraphText))
            {
                target = candidates.FirstOrDefault(row => string.Equals(((string)row.Node.Value).Trim(), paragraphText, StringComparison.Ordinal));
                if (target is null)
                {
                    target = candidates.FirstOrDefault(row => { string value = ((string)row.Node.Value).Trim(); return value.Length > 0 && (paragraphText.Contains(value) || value.Contains(paragraphText)); });
                }
            }
            if (target is null)
            {
                List<McdocRow> nonEmpty = candidates.Where(row => !string.IsNullOrWhiteSpace((string)row.Node.Value)).ToList();
                if (nonEmpty.Count > 0) target = nonEmpty[Math.Clamp(paragraphIndex < 0 ? 0 : paragraphIndex, 0, nonEmpty.Count - 1)];
            }
            target ??= candidates.FirstOrDefault();
            if (target is null) return false;
            bookTree.SelectedItem = target;
            bookTree.ScrollIntoView(target);
            return true;
        }
        #endregion
    }
}
