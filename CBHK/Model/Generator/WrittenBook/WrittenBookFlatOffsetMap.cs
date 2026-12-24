using CBHK.CustomControl.TextElement;
using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    internal static class WrittenBookFlatOffsetMap
    {
        internal static int GetFlatLength(List<WrittenBookParagraphSnapshot> paragraphs)
            => WrittenBookSnapshotText.GetFlatLength(paragraphs);

        /// <summary>每段文本后接一个虚拟 '\n'（最后一段也计分隔）时的光标总长，仅用于拆分时传递光标位置。</summary>
        internal static int GetFlatLengthWithTrailingNewline(List<WrittenBookParagraphSnapshot> paragraphs)
        {
            int length = GetFlatLength(paragraphs);
            if (paragraphs is not null && paragraphs.Count > 0)
            {
                length++;
            }
            return length;
        }

        internal static string GetInlineText(Inline inline)
        {
            if (inline is Run run)
            {
                return run.Text ?? string.Empty;
            }
            return new TextRange(inline.ContentStart, inline.ContentEnd).Text;
        }

        internal static string GetParagraphText(Paragraph paragraph)
        {
            StringBuilder builder = new();
            foreach (Inline inline in paragraph.Inlines)
            {
                builder.Append(GetInlineText(inline));
            }
            return builder.ToString();
        }

        internal static int GetFlatOffset(FlowDocument document, TextPointer pointer)
        {
            int offset = 0;
            int paragraphCount = document.Blocks.Count;
            bool hasNext = false;
            foreach (Block block in document.Blocks)
            {
                if (block is not Paragraph paragraph)
                {
                    continue;
                }
                if (pointer is not null && pointer.CompareTo(paragraph.ContentEnd) <= 0)
                {
                    int within = 0;
                    foreach (Inline inline in paragraph.Inlines)
                    {
                        string inlineText = GetInlineText(inline);
                        if (pointer is not null && pointer.CompareTo(inline.ContentStart) <= 0)
                        {
                            return offset + within;
                        }
                        if (pointer is not null && pointer.CompareTo(inline.ContentEnd) <= 0)
                        {
                            string prefix = new TextRange(inline.ContentStart, pointer).Text;
                            return offset + within + prefix.Length;
                        }
                        within += inlineText.Length;
                    }
                    return offset + within;
                }
                offset += GetParagraphText(paragraph).Length + 1;
                hasNext = true;
            }
            if (!hasNext && paragraphCount == 0)
            {
                return 0;
            }
            return offset > 0 ? offset - 1 : 0;
        }

        internal static TextPointer FindPointer(FlowDocument document, int flatOffset)
        {
            if (flatOffset < 0)
            {
                flatOffset = 0;
            }
            int baseOffset = 0;
            Block lastBlock = null;
            foreach (Block block in document.Blocks)
            {
                if (block is not Paragraph paragraph)
                {
                    continue;
                }
                lastBlock = block;
                string paragraphText = GetParagraphText(paragraph);
                if (flatOffset <= baseOffset + paragraphText.Length)
                {
                    int within = flatOffset - baseOffset;
                    return FindPointerInParagraph(paragraph, within);
                }
                baseOffset += paragraphText.Length + 1;
            }
            if (lastBlock is not null)
            {
                return lastBlock.ContentEnd.GetInsertionPosition(LogicalDirection.Backward) ?? lastBlock.ContentEnd;
            }
            return document.ContentEnd;
        }

        private static TextPointer FindPointerInParagraph(Paragraph paragraph, int within)
        {
            if (within < 0)
            {
                within = 0;
            }
            foreach (Inline inline in paragraph.Inlines)
            {
                string text = GetInlineText(inline);
                if (within <= text.Length)
                {
                    TextPointer position = inline.ContentStart.GetPositionAtOffset(within, LogicalDirection.Forward);
                    return position ?? inline.ContentEnd;
                }
                within -= text.Length;
            }
            return paragraph.ContentEnd.GetInsertionPosition(LogicalDirection.Backward) ?? paragraph.ContentEnd;
        }

        internal static TextPointer GetEndPointer(FlowDocument document)
        {
            return document.ContentEnd.GetInsertionPosition(LogicalDirection.Backward) ?? document.ContentEnd;
        }
    }
}
