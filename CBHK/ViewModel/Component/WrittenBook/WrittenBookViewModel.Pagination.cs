using CBHK.CustomControl.TextElement;
using CBHK.Model.Generator.WrittenBook;
using CBHK.View.Component.WrittenBook;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        private void PageEditor_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is not RichTextBox editor)
            {
                return;
            }
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null)
            {
                return;
            }
            int index = WrittenBookPages.IndexOf(page);
            if (index < 0)
            {
                return;
            }
            if (!ReferenceEquals(activeEditor, editor))
            {
                activeEditor = editor;
                if (index != CurrentPageIndex)
                {
                    CurrentPageIndex = index;
                    UpdatePageViewDisplay();
                }
                selectionStartCache = editor.Selection.Start;
                selectionEndCache = editor.Selection.End;
            }
        }

        private void PageEditor_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (isReflowing || !surfacesAttached || isAdoptingSource || isSyncingSource || isRestoringProject)
            {
                return;
            }
            if (sender is not RichTextBox editor || editor.IsReadOnly)
            {
                return;
            }
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null || page.IsManagedToc)
            {
                return;
            }
            if (!ReferenceEquals(activeEditor, editor))
            {
                activeEditor = editor;
            }
            NotifyTextChangeForUndo();
            ScheduleReflow(editor);
        }

        /// <summary>
        /// 自动分页不能在 TextChanged 回调里同步重建 RichTextBox.Document：
        /// 富文本层此时仍处于文本变更通知中，直接替换文档会触发 PresentationFramework 致命错误。
        /// 这里合并到 Dispatcher 队列，在文本变更结束后再执行分页。
        /// </summary>
        private void ScheduleReflow(RichTextBox editor)
        {
            if (editor is null || isReflowing)
            {
                return;
            }
            pendingReflowEditor = editor;
            if (reflowScheduled)
            {
                return;
            }
            reflowScheduled = true;
            editor.Dispatcher.BeginInvoke(new Action(() =>
            {
                reflowScheduled = false;
                RichTextBox target = pendingReflowEditor;
                pendingReflowEditor = null;
                if (target is null || isReflowing || !surfacesAttached)
                {
                    return;
                }
                WrittenBookPage page = FindPageForEditor(target);
                if (page is null || page.IsManagedToc || target.IsReadOnly)
                {
                    return;
                }
                ReflowFromEditor(target);
            }), DispatcherPriority.Background);
        }

        #region 自动分页
        /// <summary>
        /// 当前页超出上限（1024 UTF-8 字节 / 7 段）时，在当前页之后插入新页并把溢出后缀移过去；
        /// 大段内容会继续拆分直到每页合规或达到页数上限。
        /// </summary>
        private void ReflowFromEditor(RichTextBox editor)
        {
            if (!surfacesAttached || isReflowing || editor is null || editor.IsReadOnly)
            {
                return;
            }
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null || page.IsManagedToc)
            {
                return;
            }
            int pageIndex = WrittenBookPages.IndexOf(page);
            if (pageIndex < 0)
            {
                return;
            }
            EnsureDocumentNotEmpty(page.Document);
            (int bytes, int lines) = WrittenBookDocumentCodec.MeasureDocument(page.Document);
            if (!WrittenBookLimits.IsOverLimit(bytes, lines))
            {
                sourceModelDirty = true;
                UpdatePageViewDisplay();
                return;
            }
            RunEdit("自动分页", () => ReflowOverflow(page, pageIndex, editor, bytes, lines), recordUndo: !editBurstActive);
        }

        private bool ReflowOverflow(WrittenBookPage page, int pageIndex, RichTextBox editor, int bytes, int lines)
        {
            int overflowBytes = Math.Max(0, bytes - WrittenBookLimits.MaxBytes);
            int overflowLines = Math.Max(0, lines - WrittenBookLimits.MaxLines);
            int initialCaretOffset = WrittenBookDocumentCodec.GetFlatOffset(page.Document, editor.CaretPosition);
            WrittenBookPage splitTarget = page;
            int splitIndex = pageIndex;
            int splitCaretOffset = initialCaretOffset;
            bool caretOnSplitPage = true;
            WrittenBookPage caretPage = page;
            int caretPageOffset = initialCaretOffset;
            int newPagesCreated = 0;
            string limitMessage = null;
            isReflowing = true;
            try
            {
                int guard = 0;
                while (guard < 256)
                {
                    guard++;
                    (int currentBytes, int currentLines) = WrittenBookDocumentCodec.MeasureDocument(splitTarget.Document);
                    if (!WrittenBookLimits.IsOverLimit(currentBytes, currentLines))
                    {
                        break;
                    }
                    if (WrittenBookPages.Count >= WrittenBookLimits.MaxPages)
                    {
                        limitMessage = "已达到成书页数上限 " + WrittenBookLimits.MaxPages + " 页，当前页仍超出 " + Math.Max(0, currentBytes - WrittenBookLimits.MaxBytes).ToString() + " 字节 / " + Math.Max(0, currentLines - WrittenBookLimits.MaxLines).ToString() + " 行";
                        break;
                    }
                    List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(splitTarget.Document);
                    if (!WrittenBookDocumentCodec.TrySplitByLimits(snapshots, out List<WrittenBookParagraphSnapshot> prefix, out List<WrittenBookParagraphSnapshot> remainder))
                    {
                        limitMessage = "当前页内容无法继续拆分，仍超出 " + Math.Max(0, currentBytes - WrittenBookLimits.MaxBytes).ToString() + " 字节 / " + Math.Max(0, currentLines - WrittenBookLimits.MaxLines).ToString() + " 行";
                        break;
                    }
                    int prefixFlatLength = WrittenBookDocumentCodec.GetFlatLength(prefix);
                    int remainderStart = WrittenBookDocumentCodec.GetFlatLength(snapshots) - WrittenBookDocumentCodec.GetFlatLength(remainder);
                    int nextCaretOffset = 0;
                    bool caretGoesNext = false;
                    if (caretOnSplitPage)
                    {
                        if (splitCaretOffset > prefixFlatLength)
                        {
                            caretGoesNext = true;
                            nextCaretOffset = Math.Max(0, splitCaretOffset - remainderStart);
                        }
                        else
                        {
                            caretPage = splitTarget;
                            caretPageOffset = splitCaretOffset;
                            caretOnSplitPage = false;
                        }
                    }
                    EnabledFlowDocument prefixDocument = WrittenBookDocumentCodec.BuildDocument(prefix);
                    EnabledFlowDocument remainderDocument = WrittenBookDocumentCodec.BuildDocument(remainder);
                    WrittenBookPageEntries entries = ReadPageEntries(splitTarget);
                    WrittenBookPage newPage = new() { Document = remainderDocument, Kind = WrittenBookPageKind.Body };
                    MigrateReviewAnchors(splitTarget, newPage, remainderStart, 0);
                    splitTarget.Document = prefixDocument;
                    WriteSplitEntries(entries, splitTarget, newPage, prefixFlatLength, remainderStart);
                    WrittenBookPages.Insert(splitIndex + 1, newPage);
                    newPagesCreated++;
                    splitTarget = newPage;
                    splitIndex++;
                    if (caretGoesNext)
                    {
                        caretPage = newPage;
                        caretPageOffset = nextCaretOffset;
                        splitCaretOffset = nextCaretOffset;
                        caretOnSplitPage = true;
                    }
                    else
                    {
                        caretOnSplitPage = false;
                    }
                }
            }
            finally
            {
                isReflowing = false;
            }

            if (caretPage is null || !WrittenBookPages.Contains(caretPage))
            {
                caretPage = WrittenBookPages.Count > 0 ? WrittenBookPages[Math.Clamp(pageIndex, 0, WrittenBookPages.Count - 1)] : null;
                caretPageOffset = 0;
            }
            if (hasGeneratedToc)
            {
                isReflowing = true;
                try
                {
                    SyncTocPagesCore(caretPage?.Id);
                }
                finally
                {
                    isReflowing = false;
                }
            }
            int caretPageIndex = caretPage is not null ? WrittenBookPages.IndexOf(caretPage) : 0;
            if (caretPageIndex < 0)
            {
                caretPageIndex = 0;
            }
            CurrentPageIndex = caretPageIndex;
            RefreshVisiblePages();
            if (caretPage is not null && !caretPage.IsManagedToc && modelEditor is not null)
            {
                EnsureModelEditorForActivePage(caretPage);
                modelEditor.CaretPosition = WrittenBookDocumentCodec.FindPointer(caretPage.Document, caretPageOffset);
                selectionStartCache = modelEditor.Selection.Start;
                selectionEndCache = modelEditor.Selection.End;
            }
            if (newPagesCreated > 0)
            {
                Log("当前页超出 " + overflowBytes.ToString() + " 字节 / " + overflowLines.ToString() + " 行，已新建 " + newPagesCreated.ToString() + " 页并移入超出内容");
            }
            if (!string.IsNullOrEmpty(limitMessage))
            {
                Log(limitMessage);
            }
            UpdatePageViewDisplay();
            return newPagesCreated > 0;
        }

        private void NormalizePageRuns(RichTextBox editor)
        {
            if (editor is null || isReflowing)
            {
                return;
            }
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null || page.IsManagedToc)
            {
                return;
            }
            if (!NeedsRunNormalization(page.Document))
            {
                return;
            }
            int caretOffset = WrittenBookDocumentCodec.GetFlatOffset(page.Document, editor.CaretPosition);
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
            EnabledFlowDocument rebuilt = WrittenBookDocumentCodec.BuildDocument(snapshots);
            isReflowing = true;
            try
            {
                page.Document = rebuilt;
                editor.Document = rebuilt;
            }
            finally
            {
                isReflowing = false;
            }
            editor.CaretPosition = WrittenBookDocumentCodec.FindPointer(rebuilt, caretOffset);
            selectionStartCache = editor.Selection.Start;
            selectionEndCache = editor.Selection.End;
        }

        private static bool NeedsRunNormalization(FlowDocument document)
        {
            foreach (Block block in document.Blocks)
            {
                if (block is not Paragraph paragraph)
                {
                    return true;
                }
                foreach (Inline inline in paragraph.Inlines)
                {
                    if (inline is not CustomControl.TextElement.RichRun)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
        #endregion

        #region 空页退格删除
        /// <summary>
        /// 当前页为空且光标在页首时按 Backspace：删除当前页并退回上一页。
        /// </summary>
        private bool TryDeleteEmptyPageOnBackspace(RichTextBox editor)
        {
            if (editor is null || !surfacesAttached || editor.IsReadOnly)
            {
                return false;
            }
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null || page.IsManagedToc)
            {
                return false;
            }
            int index = WrittenBookPages.IndexOf(page);
            if (index <= 0)
            {
                return false;
            }
            if (!editor.Selection.IsEmpty)
            {
                return false;
            }
            int caretOffset = WrittenBookDocumentCodec.GetFlatOffset(page.Document, editor.CaretPosition);
            if (caretOffset != 0)
            {
                return false;
            }
            if (!string.IsNullOrEmpty(GetPagePlainText(page.Document)))
            {
                return false;
            }
            DeleteEmptyPageAt(index);
            return true;
        }

        /// <summary>删除指定空白页并回到上一页（退格键与“删空页”按钮共用）。</summary>
        private void DeleteEmptyPageAt(int index)
        {
            WrittenBookPage previousPage = WrittenBookPages[index - 1];
            int deletedPageNumber = index + 1;
            if (!CommitPageMutation("删除空白页", () =>
            {
                WrittenBookPages.RemoveAt(index);
                CurrentPageIndex = index - 1;
                return previousPage.Id;
            })) return;
            if (modelEditor is not null && !previousPage.IsManagedToc)
            {
                EnsureModelEditorForActivePage(previousPage);
                modelEditor.CaretPosition = WrittenBookDocumentCodec.GetEndPointer(previousPage.Document);
                selectionStartCache = modelEditor.Selection.Start;
                selectionEndCache = modelEditor.Selection.End;
            }
            UpdatePageViewDisplay();
            Log("已删除空白页 " + deletedPageNumber.ToString() + "，返回第 " + (CurrentPageIndex + 1).ToString() + " 页");
        }

        private static string GetPagePlainText(FlowDocument document)
        {
            System.Text.StringBuilder builder = new();
            foreach (Block block in document.Blocks)
            {
                if (block is Paragraph paragraph)
                {
                    builder.Append(WrittenBookDocumentCodec.GetParagraphText(paragraph));
                }
            }
            return builder.ToString();
        }
        #endregion
    }
}
