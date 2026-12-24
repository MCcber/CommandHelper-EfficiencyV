using CBHK.CustomControl.TextElement;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
        public void PageEditor_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (!IsTrackChangesEnabled || isReflowing || sender is not RichTextBox editor || editor.IsReadOnly)
            {
                return;
            }
            if (string.IsNullOrEmpty(e.Text))
            {
                return;
            }
            if (TryCreateTrackedTextRevision(editor, e.Text))
            {
                e.Handled = true;
            }
        }

        public bool TryHandleTrackedKey(RichTextBox editor, KeyEventArgs e)
        {
            if (!IsTrackChangesEnabled || editor is null || editor.IsReadOnly)
            {
                return false;
            }
            if (e.KeyboardDevice.Modifiers == ModifierKeys.Control && e.Key == Key.V)
            {
                string clipboardText = string.Empty;
                try
                {
                    clipboardText = Clipboard.GetText();
                }
                catch (Exception)
                {
                    return false;
                }
                if (string.IsNullOrEmpty(clipboardText))
                {
                    return true;
                }
                return TryCreateTrackedTextRevision(editor, clipboardText);
            }
            if (e.Key == Key.Back || e.Key == Key.Delete)
            {
                return TryCreateTrackedDeleteRevision(editor, e.Key == Key.Back);
            }
            if (e.Key == Key.Enter)
            {
                return TryCreateTrackedTextRevision(editor, "\n");
            }
            return false;
        }

        private string ResolveRevisionAuthor()
        {
            return string.IsNullOrWhiteSpace(RevisionAuthor) ? Environment.UserName : RevisionAuthor.Trim();
        }

        /// <summary>统一登记并选中一条新修订：清空批注选中、重置导航游标并刷新稳定状态。</summary>
        private void CommitRevision(WrittenBookRevision revision)
        {
            Revisions.Add(revision);
            SelectedRevision = revision;
            SelectedComment = null;
            RefreshStableState();
        }

        private bool TryCreateTrackedTextRevision(RichTextBox editor, string newText)
        {
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null || page.IsManagedToc)
            {
                return false;
            }
            (int start, int end, string selectedText) = GetActiveSelectionOffsets();
            WrittenBookRevision revision = new()
            {
                Kind = end > start ? WrittenBookRevisionKind.Replace : WrittenBookRevisionKind.Insert,
                Author = ResolveRevisionAuthor(),
                PageId = page.Id,
                Start = start,
                Length = end > start ? end - start : 0,
                OriginalText = end > start ? selectedText : string.Empty,
                NewText = newText ?? string.Empty,
                CreatedAtUtc = DateTime.UtcNow
            };
            PushUndoPoint("记录文字修订");
            CommitRevision(revision);
            Log("已记录" + revision.KindDisplay + "修订（" + revision.Author + "），接受后才会写入正文");
            return true;
        }

        private bool TryCreateTrackedDeleteRevision(RichTextBox editor, bool isBackspace)
        {
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null || page.IsManagedToc)
            {
                return false;
            }
            (int start, int end, string selectedText) = GetActiveSelectionOffsets();
            if (end <= start)
            {
                List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
                string flat = WrittenBookSnapshotText.GetFlatText(snapshots);
                int caret = start;
                if (isBackspace)
                {
                    if (caret <= 0)
                    {
                        return false;
                    }
                    start = caret - 1;
                    end = caret;
                }
                else
                {
                    if (caret >= flat.Length)
                    {
                        return false;
                    }
                    start = caret;
                    end = caret + 1;
                }
                selectedText = WrittenBookSnapshotText.GetRangeText(snapshots, start, end - start);
            }
            WrittenBookRevision revision = new()
            {
                Kind = WrittenBookRevisionKind.Delete,
                Author = ResolveRevisionAuthor(),
                PageId = page.Id,
                Start = start,
                Length = end - start,
                OriginalText = selectedText ?? string.Empty,
                NewText = string.Empty,
                CreatedAtUtc = DateTime.UtcNow
            };
            PushUndoPoint("记录删除修订");
            CommitRevision(revision);
            Log("已记录删除修订（" + revision.Author + "），拒绝后文字保持原样");
            return true;
        }

        [RelayCommand]
        private void AddInsertRevision()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null || string.IsNullOrEmpty(NewRevisionText))
            {
                Log("请先输入修订内容");
                return;
            }
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null || page.IsManagedToc)
            {
                return;
            }
            int start = WrittenBookDocumentCodec.GetFlatOffset(page.Document, editor.Selection.Start);
            WrittenBookRevision revision = new()
            {
                Kind = WrittenBookRevisionKind.Insert,
                Author = ResolveRevisionAuthor(),
                PageId = page.Id,
                Start = start,
                Length = 0,
                OriginalText = string.Empty,
                NewText = NewRevisionText,
                CreatedAtUtc = DateTime.UtcNow
            };
            PushUndoPoint("新建插入修订");
            CommitRevision(revision);
            Log("已新建插入修订（待接受）");
        }

        [RelayCommand]
        private void AddDeleteRevision()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null)
            {
                return;
            }
            TryCreateTrackedDeleteRevision(editor, true);
        }

        [RelayCommand]
        private void AddReplaceRevision()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null)
            {
                return;
            }
            if (string.IsNullOrEmpty(NewRevisionText))
            {
                Log("请先输入替换后的文本");
                return;
            }
            TryCreateTrackedTextRevision(editor, NewRevisionText);
        }

        public void AddStyleRevisionFromSelection(Action<WrittenBookRunSnapshot> mutateStyle)
        {
            if (!TryGetSelectionRunPrototype(out WrittenBookPage page, out int start, out int end, out WrittenBookRunSnapshot prototype))
            {
                return;
            }
            WrittenBookRunSnapshot target = prototype.Clone();
            mutateStyle(target);
            WrittenBookRevision revision = new()
            {
                Kind = WrittenBookRevisionKind.Style,
                Author = ResolveRevisionAuthor(),
                PageId = page.Id,
                Start = start,
                Length = end - start,
                OriginalText = WrittenBookSnapshotText.GetRangeText(WrittenBookDocumentCodec.Flatten(page.Document), start, end - start),
                NewText = string.Empty,
                CreatedAtUtc = DateTime.UtcNow,
                NewBold = target.FontWeight == FontWeights.Bold,
                NewItalic = target.FontStyle == FontStyles.Italic,
                NewUnderlined = WrittenBookRunDto.ContainsDecoration(target.TextDecorations, TextDecorationLocation.Underline),
                NewStrikethrough = WrittenBookRunDto.ContainsDecoration(target.TextDecorations, TextDecorationLocation.Strikethrough),
                NewObfuscated = target.IsObfuscated,
                NewColor = WrittenBookRunDto.ToColorText(target.Foreground)
            };
            PushUndoPoint("记录格式修订");
            CommitRevision(revision);
            Log("已记录格式修订（待接受）");
        }

        public void AddEventRevisionFromSelection(Action<WrittenBookRunSnapshot> mutateEvent)
        {
            if (!TryGetSelectionRunPrototype(out WrittenBookPage page, out int start, out int end, out WrittenBookRunSnapshot prototype))
            {
                return;
            }
            WrittenBookRunSnapshot target = prototype.Clone();
            mutateEvent(target);
            WrittenBookRevision revision = new()
            {
                Kind = WrittenBookRevisionKind.Event,
                Author = ResolveRevisionAuthor(),
                PageId = page.Id,
                Start = start,
                Length = end - start,
                OriginalText = WrittenBookSnapshotText.GetRangeText(WrittenBookDocumentCodec.Flatten(page.Document), start, end - start),
                NewText = string.Empty,
                CreatedAtUtc = DateTime.UtcNow,
                NewHasClickEvent = target.HasClickEvent,
                NewClickEventActionItem = target.ClickEventActionItem,
                NewClickEventValue = target.ClickEventValue,
                NewHasHoverEvent = target.HasHoverEvent,
                NewHoverEventActionItem = target.HoverEventActionItem,
                NewHoverEventValue = target.HoverEventValue,
                NewHasInsertion = target.HasInsertion,
                NewInsertionValue = target.InsertionValue
            };
            PushUndoPoint("记录事件修订");
            CommitRevision(revision);
            Log("已记录事件修订（待接受）");
        }

        private bool TryGetSelectionRunPrototype(out WrittenBookPage page, out int start, out int end, out WrittenBookRunSnapshot prototype)
        {
            page = null;
            start = 0;
            end = 0;
            prototype = null;
            RichTextBox editor = GetEditableEditor();
            if (editor is null)
            {
                return false;
            }
            page = FindPageForEditor(editor);
            if (page is null || page.IsManagedToc)
            {
                return false;
            }
            (start, end, string text) = GetActiveSelectionOffsets();
            if (end <= start || string.IsNullOrEmpty(text))
            {
                Log("请先选中文字");
                return false;
            }
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
            prototype = GetRunStyleAtOffset(snapshots, start);
            if (prototype is null)
            {
                return false;
            }
            prototype = prototype.Clone();
            return true;
        }
    }
}
