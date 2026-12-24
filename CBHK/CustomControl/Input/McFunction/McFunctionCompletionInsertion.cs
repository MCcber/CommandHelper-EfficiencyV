using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using System;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>一次补全插入的不可变编辑指令：由候选与光标位置计算，最终只产生一次文档替换。</summary>
    public sealed class McFunctionCompletionEdit
    {
        public int StartOffset { get; init; }

        public int Length { get; init; }

        public string Text { get; init; } = "";

        public int CaretOffset { get; init; }
    }

    /// <summary>补全插入命令：先纯计算编辑内容，再由薄适配层应用到一个撤销单元。</summary>
    public static class McFunctionCompletionInsertion
    {
        public static McFunctionCompletionEdit Create(
            McFunctionCompletionCandidate candidate,
            int startOffset,
            int caretOffset,
            int documentLength,
            Func<int, char> characterAt)
        {
            candidate ??= new McFunctionCompletionCandidate();
            int length = Math.Max(0, documentLength);
            int start = Math.Clamp(startOffset, 0, length);
            int end = Math.Clamp(caretOffset, start, length);
            string insertText = candidate.InsertText ?? string.Empty;
            bool needsLeadingSpace = false;
            if (candidate.IsCoordinate && start > 0 && characterAt != null)
            {
                char previous = characterAt(start - 1);
                needsLeadingSpace = !char.IsWhiteSpace(previous);
            }
            string replacement = needsLeadingSpace ? " " + insertText : insertText;
            int newLength = length - (end - start) + replacement.Length;
            int caret = start + replacement.Length - (candidate.MoveCaretBackOne ? 1 : 0);
            return new McFunctionCompletionEdit
            {
                StartOffset = start,
                Length = end - start,
                Text = replacement,
                CaretOffset = Math.Clamp(caret, 0, Math.Max(0, newLength))
            };
        }

        public static void Apply(TextDocument document, TextArea textArea, McFunctionCompletionEdit edit)
        {
            if (document == null || edit == null)
            {
                return;
            }
            int start = Math.Clamp(edit.StartOffset, 0, document.TextLength);
            int replaceLength = Math.Clamp(edit.Length, 0, document.TextLength - start);
            string text = edit.Text ?? string.Empty;
            document.BeginUpdate();
            try
            {
                document.Replace(start, replaceLength, text);
            }
            finally
            {
                document.EndUpdate();
            }
            if (textArea != null)
            {
                textArea.Caret.Offset = Math.Clamp(edit.CaretOffset, 0, document.TextLength);
            }
        }
    }
}

