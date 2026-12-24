using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>
    /// 在页面快照上做选区/范围操作的工具：
    /// 平面偏移口径与 WrittenBookDocumentCodec.GetFlatOffset 一致，段落之间占一个 '\n' 单元。
    /// </summary>
    public readonly record struct WrittenBookRunSpan(int Start, int Length, int ParagraphIndex, WrittenBookRunSnapshot Run);

    public static class WrittenBookSnapshotText
    {
        private sealed class Cell
        {
            public char Character;
            public bool IsNewline;
            public WrittenBookRunSnapshot Style;
        }

        public static string GetFlatText(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs)
        {
            if (paragraphs is null || paragraphs.Count == 0)
            {
                return string.Empty;
            }
            StringBuilder builder = new();
            for (int index = 0; index < paragraphs.Count; index++)
            {
                builder.Append(paragraphs[index].GetText());
                if (index < paragraphs.Count - 1)
                {
                    builder.Append('\n');
                }
            }
            return builder.ToString();
        }

        /// <summary>与 GetFlatText 同口径的平面长度：段内字符数之和 + 段落间 1 个换行。</summary>
        public static int GetFlatLength(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs)
        {
            if (paragraphs is null || paragraphs.Count == 0)
            {
                return 0;
            }
            int length = Math.Max(0, paragraphs.Count - 1);
            for (int index = 0; index < paragraphs.Count; index++)
            {
                WrittenBookParagraphSnapshot paragraph = paragraphs[index];
                if (paragraph?.Runs is null) continue;
                foreach (WrittenBookRunSnapshot run in paragraph.Runs)
                {
                    length += (run?.Text ?? string.Empty).Length;
                }
            }
            return length;
        }

        /// <summary>按平面偏移顺序列出每个 run 的跨度（Start 与 GetFlatText 一致）；空 run 也保留 Length=0 的跨度。</summary>
        public static List<WrittenBookRunSpan> GetRunSpans(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs)
        {
            List<WrittenBookRunSpan> spans = [];
            if (paragraphs is null || paragraphs.Count == 0)
            {
                return spans;
            }
            int offset = 0;
            for (int paragraphIndex = 0; paragraphIndex < paragraphs.Count; paragraphIndex++)
            {
                WrittenBookParagraphSnapshot paragraph = paragraphs[paragraphIndex];
                if (paragraph?.Runs is not null)
                {
                    foreach (WrittenBookRunSnapshot run in paragraph.Runs)
                    {
                        int length = (run?.Text ?? string.Empty).Length;
                        spans.Add(new WrittenBookRunSpan(offset, length, paragraphIndex, run));
                        offset += length;
                    }
                }
                if (paragraphIndex < paragraphs.Count - 1)
                {
                    offset++;
                }
            }
            return spans;
        }

        public static string GetRangeText(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs, int start, int length)
        {
            string flat = GetFlatText(paragraphs);
            if (start < 0)
            {
                start = 0;
            }
            if (start >= flat.Length || length <= 0)
            {
                return string.Empty;
            }
            int safeLength = Math.Min(length, flat.Length - start);
            return flat.Substring(start, safeLength);
        }

        public static List<WrittenBookParagraphSnapshot> TransformRange(
            IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs,
            int start,
            int end,
            Action<WrittenBookRunSnapshot> mutate)
        {
            List<Cell> cells = FlattenToCells(paragraphs);
            if (cells.Count == 0)
            {
                return CloneParagraphs(paragraphs);
            }
            start = Math.Clamp(start, 0, cells.Count);
            end = Math.Clamp(end, start, cells.Count);
            for (int index = start; index < end; index++)
            {
                Cell cell = cells[index];
                if (cell.IsNewline || cell.Style is null)
                {
                    continue;
                }
                WrittenBookRunSnapshot mutated = cell.Style.Clone();
                mutate(mutated);
                cell.Style = mutated;
            }
            return BuildParagraphsFromCells(cells);
        }

        public static List<WrittenBookParagraphSnapshot> ReplaceRange(
            IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs,
            int start,
            int length,
            string replacement,
            WrittenBookRunSnapshot stylePrototype = null)
        {
            List<Cell> cells = FlattenToCells(paragraphs);
            int total = cells.Count;
            start = Math.Clamp(start, 0, total);
            int removeLength = Math.Clamp(length, 0, total - start);
            WrittenBookRunSnapshot prototype = stylePrototype?.Clone();
            if (prototype is null)
            {
                prototype = start > 0 && !cells[start - 1].IsNewline
                    ? cells[start - 1].Style?.Clone()
                    : (start < cells.Count && !cells[start].IsNewline ? cells[start].Style?.Clone() : null);
            }
            prototype ??= CreateDefaultRun();
            prototype.Text = string.Empty;
            prototype.UID = string.Empty;
            prototype.BookmarkId = null;
            prototype.CrossReferenceId = null;
            prototype.CrossReferenceBookmarkId = null;
            prototype.TocEntryId = null;

            List<Cell> replacementCells = [];
            string text = replacement ?? string.Empty;
            foreach (char character in text)
            {
                if (character == '\n')
                {
                    replacementCells.Add(new Cell { Character = '\n', IsNewline = true, Style = CreateDefaultRun() });
                }
                else
                {
                    WrittenBookRunSnapshot style = prototype.Clone();
                    style.Text = character.ToString();
                    style.UID = style.Text;
                    replacementCells.Add(new Cell { Character = character, IsNewline = false, Style = style });
                }
            }
            List<Cell> merged = [];
            merged.AddRange(cells.Take(start));
            merged.AddRange(replacementCells);
            merged.AddRange(cells.Skip(start + removeLength));
            return BuildParagraphsFromCells(merged);
        }

        public static bool SplitAt(
            IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs,
            int offset,
            out List<WrittenBookParagraphSnapshot> left,
            out List<WrittenBookParagraphSnapshot> right)
        {
            left = [];
            right = [];
            List<Cell> cells = FlattenToCells(paragraphs);
            if (cells.Count == 0)
            {
                return false;
            }
            offset = Math.Clamp(offset, 0, cells.Count);
            List<Cell> leftCells = cells.Take(offset).ToList();
            while (leftCells.Count > 0 && leftCells[^1].IsNewline)
            {
                leftCells.RemoveAt(leftCells.Count - 1);
            }
            List<Cell> rightCells = cells.Skip(offset).ToList();
            while (rightCells.Count > 0 && rightCells[0].IsNewline)
            {
                rightCells.RemoveAt(0);
            }
            if (leftCells.Count == 0 || rightCells.Count == 0)
            {
                return false;
            }
            left = BuildParagraphsFromCells(leftCells);
            right = BuildParagraphsFromCells(rightCells);
            return true;
        }

        public static int FindParagraphStartOffset(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs, int offset)
        {
            int baseOffset = 0;
            for (int index = 0; index < paragraphs.Count; index++)
            {
                int length = paragraphs[index].GetText().Length;
                if (offset <= baseOffset + length)
                {
                    return baseOffset;
                }
                baseOffset += length + 1;
            }
            return Math.Max(0, baseOffset - 1);
        }

        public static WrittenBookRunSnapshot CreateDefaultRun()
        {
            return new WrittenBookRunSnapshot
            {
                Text = string.Empty,
                UID = string.Empty,
                Foreground = new SolidColorBrush(Colors.Black),
                FontWeight = FontWeights.Normal,
                FontStyle = FontStyles.Normal,
                TextDecorations = new TextDecorationCollection(),
                CurrentVersion = 1202
            };
        }

        public static WrittenBookRunSnapshot CreateStyleSnapshot(WrittenBookRunSnapshot source)
        {
            WrittenBookRunSnapshot copy = source?.Clone() ?? CreateDefaultRun();
            copy.Text = string.Empty;
            copy.UID = string.Empty;
            copy.TocEntryId = null;
            copy.BookmarkId = null;
            copy.CrossReferenceId = null;
            copy.CrossReferenceBookmarkId = null;
            return copy;
        }

        public static List<WrittenBookParagraphSnapshot> CloneParagraphs(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs)
        {
            List<WrittenBookParagraphSnapshot> copy = [];
            if (paragraphs is null)
            {
                return copy;
            }
            foreach (WrittenBookParagraphSnapshot paragraph in paragraphs)
            {
                copy.Add(paragraph.Clone());
            }
            return copy;
        }

        private static List<Cell> FlattenToCells(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs)
        {
            List<Cell> cells = [];
            if (paragraphs is null)
            {
                return cells;
            }
            for (int paragraphIndex = 0; paragraphIndex < paragraphs.Count; paragraphIndex++)
            {
                WrittenBookParagraphSnapshot paragraph = paragraphs[paragraphIndex];
                foreach (WrittenBookRunSnapshot run in paragraph.Runs ?? [])
                {
                    string text = run.Text ?? string.Empty;
                    foreach (char character in text)
                    {
                        cells.Add(new Cell { Character = character, IsNewline = false, Style = run });
                    }
                }
                if (paragraphIndex < paragraphs.Count - 1)
                {
                    cells.Add(new Cell { Character = '\n', IsNewline = true, Style = CreateDefaultRun() });
                }
            }
            return cells;
        }

        private static List<WrittenBookParagraphSnapshot> BuildParagraphsFromCells(List<Cell> cells)
        {
            List<WrittenBookParagraphSnapshot> paragraphs = [];
            List<Cell> current = [];
            if (cells.Count == 0)
            {
                paragraphs.Add(BuildParagraph(current));
                return paragraphs;
            }
            foreach (Cell cell in cells)
            {
                if (cell.IsNewline)
                {
                    paragraphs.Add(BuildParagraph(current));
                    current = [];
                }
                else
                {
                    current.Add(cell);
                }
            }
            paragraphs.Add(BuildParagraph(current));
            if (paragraphs.Count == 0)
            {
                paragraphs.Add(new WrittenBookParagraphSnapshot());
            }
            return paragraphs;
        }

        private static WrittenBookParagraphSnapshot BuildParagraph(List<Cell> cells)
        {
            WrittenBookParagraphSnapshot paragraph = new();
            if (cells.Count == 0)
            {
                paragraph.Runs.Add(CreateDefaultRun());
                return paragraph;
            }
            List<Cell> group = [];
            foreach (Cell cell in cells)
            {
                if (group.Count == 0 || SameRunMetadata(group[0].Style, cell.Style))
                {
                    group.Add(cell);
                }
                else
                {
                    paragraph.Runs.Add(BuildRun(group));
                    group = [cell];
                }
            }
            if (group.Count > 0)
            {
                paragraph.Runs.Add(BuildRun(group));
            }
            return paragraph;
        }

        private static WrittenBookRunSnapshot BuildRun(List<Cell> cells)
        {
            string text = new(cells.Select(cell => cell.Character).ToArray());
            WrittenBookRunSnapshot run = (cells[0].Style ?? CreateDefaultRun()).Clone();
            run.Text = text;
            run.UID = text;
            return run;
        }

        public static bool SameRunMetadata(WrittenBookRunSnapshot left, WrittenBookRunSnapshot right)
        {
            if (left is null || right is null)
            {
                return ReferenceEquals(left, right);
            }
            Color leftColor = left.Foreground is SolidColorBrush leftSolid ? leftSolid.Color : Colors.Black;
            Color rightColor = right.Foreground is SolidColorBrush rightSolid ? rightSolid.Color : Colors.Black;
            return leftColor == rightColor
                && left.FontWeight == right.FontWeight
                && left.FontStyle == right.FontStyle
                && ContainsDecoration(left.TextDecorations, TextDecorationLocation.Underline) == ContainsDecoration(right.TextDecorations, TextDecorationLocation.Underline)
                && ContainsDecoration(left.TextDecorations, TextDecorationLocation.Strikethrough) == ContainsDecoration(right.TextDecorations, TextDecorationLocation.Strikethrough)
                && left.IsObfuscated == right.IsObfuscated
                && left.CurrentVersion == right.CurrentVersion
                && left.HasClickEvent == right.HasClickEvent
                && left.ClickEventActionItem == right.ClickEventActionItem
                && left.ClickEventValue == right.ClickEventValue
                && left.HasHoverEvent == right.HasHoverEvent
                && left.HoverEventActionItem == right.HoverEventActionItem
                && left.HoverEventValue == right.HoverEventValue
                && left.HasInsertion == right.HasInsertion
                && left.InsertionValue == right.InsertionValue
                && left.TocEntryId == right.TocEntryId
                && left.BookmarkId == right.BookmarkId
                && left.CrossReferenceId == right.CrossReferenceId
                && left.CrossReferenceBookmarkId == right.CrossReferenceBookmarkId;
        }

        private static bool ContainsDecoration(TextDecorationCollection decorations, TextDecorationLocation location)
        {
            if (decorations is null)
            {
                return false;
            }
            foreach (TextDecoration decoration in decorations)
            {
                if (decoration.Location == location)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
