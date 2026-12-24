using ICSharpCode.AvalonEdit.Document;
using System;
using System.Text;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>
    /// 从 AvalonEdit 文档中提取光标前当前逻辑行、当前正在键入的尾片段以及注释/宏行状态。
    /// 逻辑续行遵循 Minecraft 函数命令行的反斜杠拼接规则。
    /// </summary>
    public static class McFunctionDocumentScanner
    {
        private const string TokenDelimiters = ",[]{}()=";

        public static McFunctionDocumentSnapshot Scan(TextDocument document, int caretOffset)
        {
            string text = document.Text ?? string.Empty;
            int caret = Math.Clamp(caretOffset, 0, text.Length);
            int lineStart = FindLineStart(text, caret);
            int logicalStart = FindLogicalStart(text, lineStart);
            string logicalText = JoinLogicalText(text, logicalStart, caret);
            string prefix = logicalText.TrimStart();
            string typingContent = ExtractTypingContent(prefix);
            int typingStartOffset = Math.Max(logicalStart, caret - typingContent.Length);
            string trimmedPrefix = prefix.TrimStart();
            bool isCommentLine = trimmedPrefix.StartsWith("#", StringComparison.Ordinal);
            bool isMacroLine = trimmedPrefix.StartsWith("$", StringComparison.Ordinal);
            bool isEmpty = string.IsNullOrWhiteSpace(prefix);

            return new McFunctionDocumentSnapshot
            {
                Text = text,
                Prefix = prefix,
                TypingContent = typingContent,
                TypingStartOffset = typingStartOffset,
                CaretOffset = caret,
                IsCommentLine = isCommentLine,
                IsMacroLine = isMacroLine,
                IsEmpty = isEmpty
            };
        }

        private static int FindLineStart(string text, int offset)
        {
            int index = Math.Min(offset, text.Length);
            while (index > 0 && text[index - 1] != '\n')
            {
                index--;
            }
            return index;
        }

        private static int FindLogicalStart(string text, int lineStart)
        {
            int start = lineStart;
            while (start > 0)
            {
                int previousLineEnd = start - 1;
                if (previousLineEnd >= 0 && text[previousLineEnd] == '\n')
                {
                    if (previousLineEnd > 0 && text[previousLineEnd - 1] == '\r')
                    {
                        previousLineEnd--;
                    }
                }
                int previousLineStart = FindLineStart(text, previousLineEnd);
                string previousLine = text.Substring(previousLineStart, previousLineEnd - previousLineStart).TrimEnd();
                if (!previousLine.EndsWith("\\", StringComparison.Ordinal))
                {
                    break;
                }
                start = previousLineStart;
            }
            return start;
        }

        private static string JoinLogicalText(string text, int start, int end)
        {
            StringBuilder builder = new();
            for (int index = start; index < end; index++)
            {
                char current = text[index];
                if (current == '\r')
                {
                    continue;
                }
                if (current == '\n')
                {
                    int lastNonWhitespace = builder.Length - 1;
                    while (lastNonWhitespace >= 0 && (builder[lastNonWhitespace] == ' ' || builder[lastNonWhitespace] == '\t'))
                    {
                        lastNonWhitespace--;
                    }
                    if (lastNonWhitespace >= 0 && builder[lastNonWhitespace] == '\\')
                    {
                        builder.Length = lastNonWhitespace;
                    }
                    while (index + 1 < end && (text[index + 1] == ' ' || text[index + 1] == '\t'))
                    {
                        index++;
                    }
                    continue;
                }
                builder.Append(current);
            }
            return builder.ToString();
        }

        private static string ExtractTypingContent(string prefix)
        {
            int index = prefix.Length;
            while (index > 0)
            {
                char current = prefix[index - 1];
                if (char.IsWhiteSpace(current) || TokenDelimiters.IndexOf(current) >= 0)
                {
                    break;
                }
                index--;
            }
            return prefix.Substring(index);
        }
    }
}
