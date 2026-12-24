using CBHK.CustomControl.TextElement;
using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    internal static class WrittenBookPagePaginator
    {
        internal static (int Bytes, int Lines) MeasureDocument(FlowDocument document)
        {
            string text = new TextRange(document.ContentStart, document.ContentEnd).Text;
            return (WrittenBookLimits.CountBytes(text), document.Blocks.Count);
        }

        internal static (int Bytes, int Lines) MeasureParagraphs(List<WrittenBookParagraphSnapshot> paragraphs)
        {
            int bytes = 0;
            foreach (WrittenBookParagraphSnapshot paragraph in paragraphs)
            {
                bytes += MeasureParagraph(paragraph);
            }
            return (bytes, paragraphs.Count);
        }

        private static int MeasureParagraph(WrittenBookParagraphSnapshot paragraph)
        {
            return Encoding.UTF8.GetByteCount(paragraph.GetText()) + 2;
        }

        /// <summary>
        /// 把段落快照拆成两个都符合单页上限（或至少让前缀尽量满）的部分；无法拆出非空前缀时返回 false。
        /// </summary>
        internal static bool TrySplitByLimits(List<WrittenBookParagraphSnapshot> paragraphs, out List<WrittenBookParagraphSnapshot> prefix, out List<WrittenBookParagraphSnapshot> remainder)
        {
            prefix = [];
            remainder = [];
            if (paragraphs is null || paragraphs.Count == 0)
            {
                return false;
            }
            int bytes = 0;
            int lines = 0;
            for (int i = 0; i < paragraphs.Count; i++)
            {
                WrittenBookParagraphSnapshot paragraph = paragraphs[i];
                if (lines >= WrittenBookLimits.MaxLines)
                {
                    AddRest(paragraphs, i, remainder);
                    break;
                }
                int paragraphBytes = MeasureParagraph(paragraph);
                if (bytes + paragraphBytes <= WrittenBookLimits.MaxBytes)
                {
                    prefix.Add(paragraph);
                    bytes += paragraphBytes;
                    lines++;
                    continue;
                }
                int allowedTextBytes = WrittenBookLimits.MaxBytes - bytes - 2;
                if (allowedTextBytes >= 1 && TrySplitParagraph(paragraph, allowedTextBytes, out WrittenBookParagraphSnapshot prefixParagraph, out WrittenBookParagraphSnapshot suffixParagraph))
                {
                    prefix.Add(prefixParagraph);
                    bytes += MeasureParagraph(prefixParagraph);
                    lines++;
                    remainder.Add(suffixParagraph);
                    AddRest(paragraphs, i + 1, remainder);
                    break;
                }
                AddRest(paragraphs, i, remainder);
                break;
            }
            if (prefix.Count == 0 || remainder.Count == 0)
            {
                return false;
            }
            return true;
        }

        private static void AddRest(List<WrittenBookParagraphSnapshot> source, int startIndex, List<WrittenBookParagraphSnapshot> target)
        {
            for (int i = startIndex; i < source.Count; i++)
            {
                target.Add(source[i]);
            }
        }

        private static bool TrySplitParagraph(WrittenBookParagraphSnapshot paragraph, int maxTextBytes, out WrittenBookParagraphSnapshot prefix, out WrittenBookParagraphSnapshot suffix)
        {
            prefix = new WrittenBookParagraphSnapshot();
            suffix = new WrittenBookParagraphSnapshot();
            int usedBytes = 0;
            bool splitDone = false;
            for (int runIndex = 0; runIndex < paragraph.Runs.Count; runIndex++)
            {
                WrittenBookRunSnapshot run = paragraph.Runs[runIndex];
                string text = run.Text ?? string.Empty;
                int charIndex = 0;
                while (charIndex < text.Length)
                {
                    int step = 1;
                    if (char.IsHighSurrogate(text[charIndex]) && charIndex + 1 < text.Length && char.IsLowSurrogate(text[charIndex + 1]))
                    {
                        step = 2;
                    }
                    int charBytes = Encoding.UTF8.GetByteCount(text.Substring(charIndex, step));
                    if (usedBytes + charBytes > maxTextBytes)
                    {
                        break;
                    }
                    usedBytes += charBytes;
                    charIndex += step;
                }
                if (charIndex >= text.Length)
                {
                    prefix.Runs.Add(run.Clone());
                    continue;
                }
                if (charIndex > 0)
                {
                    prefix.Runs.Add(run.CloneWithText(text.Substring(0, charIndex), SliceUid(run, 0, charIndex)));
                }
                string suffixText = text.Substring(charIndex);
                suffix.Runs.Add(run.CloneWithText(suffixText, SliceUid(run, charIndex, suffixText.Length)));
                for (int rest = runIndex + 1; rest < paragraph.Runs.Count; rest++)
                {
                    suffix.Runs.Add(paragraph.Runs[rest].Clone());
                }
                splitDone = true;
                break;
            }
            if (!splitDone)
            {
                return false;
            }
            if (prefix.Runs.Count == 0 || suffix.Runs.Count == 0)
            {
                return false;
            }
            return true;
        }

        private static string SliceUid(WrittenBookRunSnapshot run, int start, int length)
        {
            string text = run.Text ?? string.Empty;
            string uid = string.IsNullOrEmpty(run.UID) ? text : run.UID;
            if (uid.Length == text.Length)
            {
                return uid.Substring(start, length);
            }
            int safeStart = Math.Min(start, uid.Length);
            int safeLength = Math.Min(length, uid.Length - safeStart);
            return uid.Substring(safeStart, safeLength);
        }

        /// <summary>
        /// 把条目/页面快照序列按单页上限切成若干页快照。
        /// </summary>
        internal static List<List<WrittenBookParagraphSnapshot>> BuildPages(List<WrittenBookParagraphSnapshot> source)
        {
            List<List<WrittenBookParagraphSnapshot>> pages = [];
            List<WrittenBookParagraphSnapshot> remaining = [];
            if (source is not null)
            {
                foreach (WrittenBookParagraphSnapshot paragraph in source)
                {
                    remaining.Add(paragraph);
                }
            }
            int guard = 0;
            while (remaining.Count > 0 && guard < 256)
            {
                guard++;
                (int bytes, int lines) = MeasureParagraphs(remaining);
                if (!WrittenBookLimits.IsOverLimit(bytes, lines))
                {
                    pages.Add(remaining);
                    break;
                }
                if (!TrySplitByLimits(remaining, out List<WrittenBookParagraphSnapshot> prefix, out List<WrittenBookParagraphSnapshot> remainder))
                {
                    pages.Add(remaining);
                    break;
                }
                pages.Add(prefix);
                remaining = remainder;
            }
            return pages;
        }
    }
}
