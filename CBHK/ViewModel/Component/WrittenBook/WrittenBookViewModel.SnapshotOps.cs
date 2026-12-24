using CBHK.CustomControl.TextElement;
using CBHK.Model.Generator.WrittenBook;
using CBHK.View.Component.WrittenBook;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        private int GetAttachedCaretOffset(WrittenBookPage page)
        {
            if (page is null || modelEditor is null || !ReferenceEquals(page, GetActivePage()) || page.Document is null)
            {
                return 0;
            }
            return WrittenBookDocumentCodec.GetFlatOffset(page.Document, modelEditor.CaretPosition);
        }

        private WrittenBookSelectionCheckpoint CaptureSelectionCheckpoint()
        {
            WrittenBookPage page = GetActivePage();
            if (page?.Document is null || modelEditor is null)
            {
                return default;
            }
            int start = WrittenBookDocumentCodec.GetFlatOffset(page.Document, modelEditor.Selection.Start);
            int end = WrittenBookDocumentCodec.GetFlatOffset(page.Document, modelEditor.Selection.End);
            int caret = WrittenBookDocumentCodec.GetFlatOffset(page.Document, modelEditor.CaretPosition);
            bool backward = start < end && modelEditor.CaretPosition.CompareTo(modelEditor.Selection.End) < 0;
            return new WrittenBookSelectionCheckpoint(page.Id, start, end, caret, backward);
        }

        private void RestoreSelectionCheckpoint(WrittenBookSelectionCheckpoint selection)
        {
            if (selection.PageId == Guid.Empty || modelEditor is null)
            {
                return;
            }
            WrittenBookPage page = WrittenBookPages.FirstOrDefault(item => item?.Id == selection.PageId);
            if (page?.Document is null || !ReferenceEquals(page, GetActivePage()))
            {
                return;
            }
            EnsureModelEditorForActivePage(page);
            int total = WrittenBookDocumentCodec.GetFlatLength(WrittenBookDocumentCodec.Flatten(page.Document));
            int start = Math.Clamp(selection.Start, 0, total);
            int end = Math.Clamp(selection.End, start, total);
            int caret = Math.Clamp(selection.CaretOffset, 0, total);
            TextPointer startPointer = WrittenBookDocumentCodec.FindPointer(page.Document, start);
            TextPointer endPointer = WrittenBookDocumentCodec.FindPointer(page.Document, end);
            if (start == end)
            {
                modelEditor.CaretPosition = WrittenBookDocumentCodec.FindPointer(page.Document, caret);
                return;
            }
            // TextSelection.Select(anchor, moving) 把第二参数作为活动端点；反向选择需把光标端放在第二位。
            if (selection.Backward)
            {
                modelEditor.Selection.Select(endPointer, startPointer);
            }
            else
            {
                modelEditor.Selection.Select(startPointer, endPointer);
            }
        }

        private (int Start, int End, string Text) GetActiveSelectionOffsets()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null)
            {
                return (0, 0, string.Empty);
            }
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null)
            {
                return (0, 0, string.Empty);
            }
            int start = WrittenBookDocumentCodec.GetFlatOffset(page.Document, editor.Selection.Start);
            int end = WrittenBookDocumentCodec.GetFlatOffset(page.Document, editor.Selection.End);
            if (start > end)
            {
                (start, end) = (end, start);
            }
            string text = new TextRange(editor.Selection.Start, editor.Selection.End).Text ?? string.Empty;
            return (start, end, text);
        }

        private void ReplacePageDocument(WrittenBookPage page, List<WrittenBookParagraphSnapshot> paragraphs, int caretOffset, int selectionLength = 0)
        {
            if (page is null)
            {
                return;
            }
            sourceModelDirty = true;
            EnabledFlowDocument rebuilt = WrittenBookDocumentCodec.BuildDocument(paragraphs);
            ApplyDocumentDefaults(rebuilt);
            bool previousReflowing = isReflowing;
            isReflowing = true;
            try
            {
                page.Document = rebuilt;
                if (modelEditor is not null && ReferenceEquals(page, GetActivePage()))
                {
                    modelEditor.Document = rebuilt;
                    int total = WrittenBookSnapshotText.GetFlatText(paragraphs).Length;
                    int caret = Math.Clamp(caretOffset, 0, total);
                    modelEditor.CaretPosition = WrittenBookDocumentCodec.FindPointer(rebuilt, caret);
                    if (selectionLength > 0)
                    {
                        int end = Math.Clamp(caret + selectionLength, 0, total);
                        TextPointer endPointer = WrittenBookDocumentCodec.FindPointer(rebuilt, end);
                        modelEditor.Selection.Select(modelEditor.CaretPosition, endPointer);
                    }
                }
            }
            finally
            {
                isReflowing = previousReflowing;
            }
            // UpdatePageViewDisplay 已统一执行锚点/引用解析、预检、源同步与呈现刷新；
            // 活动页有可见表面时仍需先刷新这些派生状态再刷新预览，非活动路径不再重复调用两次。
            if (surfacesAttached && ReferenceEquals(page, GetActivePage()))
            {
                ResolveBookmarksAndCrossReferences();
                ValidateReviewAnchors();
                UpdatePrecheck();
                RefreshVisiblePages();
            }
            else
            {
                UpdatePageViewDisplay();
            }
        }

        private void SelectRangeOnPage(WrittenBookPage page, int start, int length)
        {
            if (page is null)
            {
                return;
            }
            int index = WrittenBookPages.IndexOf(page);
            if (index >= 0)
            {
                ActivatePage(index, false);
            }
            if (modelEditor is null)
            {
                return;
            }
            EnsureModelEditorForActivePage(page);
            int total = WrittenBookDocumentCodec.GetFlatLength(WrittenBookDocumentCodec.Flatten(page.Document));
            int safeStart = Math.Clamp(start, 0, total);
            int safeEnd = Math.Clamp(start + length, safeStart, total);
            TextPointer startPointer = WrittenBookDocumentCodec.FindPointer(page.Document, safeStart);
            TextPointer endPointer = WrittenBookDocumentCodec.FindPointer(page.Document, safeEnd);
            modelEditor.CaretPosition = endPointer;
            modelEditor.Selection.Select(startPointer, endPointer);
            SyncSourceFromPages();
            RequestFocus(WrittenBookFocusTarget.BookTree);
        }

        private static List<WrittenBookParagraphSnapshot> CloneSnapshots(FlowDocument document)
        {
            return WrittenBookDocumentCodec.Flatten(document);
        }
    }
}
