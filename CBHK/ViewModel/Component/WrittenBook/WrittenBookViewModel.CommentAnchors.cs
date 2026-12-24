using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using System;
using System.Collections.Generic;
using System.Windows.Controls;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        /// <summary>
        /// 由左侧成书数据树的选中节点解析批注锚点：节点归到所属页面 Entry，再按节点在 Entry 内的文本偏移定位。
        /// 左侧树文本编辑框里有选区时只批注选中的那一段，否则批注整个文本节点。
        /// </summary>
        private bool TryResolveTreeCommentAnchor(McdocRow row, out WrittenBookPage page, out int start, out int end, out string selectedText, out string error)
        {
            page = null;
            start = 0;
            end = 0;
            selectedText = null;
            error = null;
            McdocTreeNode node = row?.Node;
            if (node is null)
            {
                error = "请先在左侧成书数据树中选中正文文本节点或其 Entry 节点";
                return false;
            }
            int pageIndex = -1;
            int entryIndex = -1;
            McdocTreeNode entryNode = null;
            for (McdocTreeNode current = node; current is not null; current = current.Parent)
            {
                string currentPath = current.JsonPath ?? string.Empty;
                if (!WrittenBookNodePath.TryParsePage(currentPath, out int parsedPage, out int parsedEntry))
                {
                    continue;
                }
                pageIndex = parsedPage;
                entryIndex = parsedEntry;
                entryNode = current;
                break;
            }
            if (pageIndex < 0 || entryNode is null)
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
                error = "目录页不能新建批注";
                return false;
            }
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
            string pageText = WrittenBookSnapshotText.GetFlatText(snapshots);
            if (string.IsNullOrEmpty(pageText))
            {
                error = "所选节点没有可添加批注的文字";
                return false;
            }
            if (entryIndex < 0)
            {
                // 直接选中整页时批注整页文字。
                start = 0;
                end = pageText.Length;
                selectedText = pageText;
                return true;
            }
            WrittenBookTreeAnchorResult resolved = WrittenBookTreeAnchorResolver.Resolve(
                JsonText, pageText, pageIndex, entryIndex, entryNode.JsonPath ?? string.Empty, node.JsonPath ?? string.Empty,
                nodeText =>
                {
                    TextBox liveEditor = trackedTreeTextBox;
                    if (liveEditor is not null && liveEditor.SelectionLength > 0
                        && (ReferenceEquals(liveEditor.DataContext, row) || ReferenceEquals(liveEditor.DataContext, row?.Node))
                        && string.Equals(liveEditor.Text, nodeText, StringComparison.Ordinal))
                    {
                        return (liveEditor.SelectionStart, liveEditor.SelectionLength);
                    }
                    return (0, 0);
                });
            if (!resolved.Success)
            {
                error = resolved.Error;
                return false;
            }
            start = resolved.Start;
            end = resolved.End;
            selectedText = resolved.SelectedText;
            return true;
        }
    }
}