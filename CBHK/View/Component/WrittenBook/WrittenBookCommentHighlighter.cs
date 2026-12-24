using CBHK.CustomControl.TextElement;
using CBHK.Model.Generator.WrittenBook;
using System;
using System.Collections.Generic;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>批注在只读预览文档上的高亮：与快照平面偏移一致（段落之间占一个 '\n'）。</summary>
    public static class WrittenBookCommentHighlighter
    {
        private static readonly Brush HighlightBrush = CreateBrush();

        private static Brush CreateBrush()
        {
            SolidColorBrush brush = new(Color.FromArgb(120, 255, 224, 102));
            brush.Freeze();
            return brush;
        }

        public static void Apply(FlowDocument document, IReadOnlyList<WrittenBookComment> comments, bool visible)
        {
            ApplyCore(document, comments, visible, null);
        }

        /// <summary>显式焦点为空时只清除旧高亮，角标仍由独立层显示。</summary>
        public static void Apply(FlowDocument document, IReadOnlyList<WrittenBookComment> comments, bool visible, WrittenBookComment focusedComment)
        {
            ApplyCore(document, comments, visible && focusedComment != null, focusedComment);
        }

        private static void ApplyCore(FlowDocument document, IReadOnlyList<WrittenBookComment> comments, bool visible, WrittenBookComment focusedComment)
        {
            if (document is null)
            {
                return;
            }
            List<RichRun> runs = [];
            foreach (Block block in document.Blocks)
            {
                if (block is Paragraph paragraph)
                {
                    Collect(paragraph.Inlines, runs);
                }
            }
            foreach (RichRun run in runs)
            {
                run.Background = null;
            }
            if (!visible || comments is null || comments.Count == 0)
            {
                return;
            }
            List<WrittenBookComment> active = [];
            foreach (WrittenBookComment comment in comments)
            {
                if (comment is not null && !comment.IsOrphaned && comment.Length > 0
                    && (focusedComment is null || ReferenceEquals(comment, focusedComment) || comment.Id == focusedComment.Id))
                {
                    active.Add(comment);
                }
            }
            if (active.Count == 0)
            {
                return;
            }
            active.Sort((left, right) => left.DisplayStart.CompareTo(right.DisplayStart));
            // runs 的平面偏移与 RichRun.Text 一致：逐 run 推进批注指针，整体 O(runs + comments)。
            int commentIndex = 0;
            int paragraphOffset = 0;
            int paragraphIndex = 0;
            int paragraphCount = 0;
            foreach (Block block in document.Blocks)
            {
                if (block is Paragraph) paragraphCount++;
            }
            foreach (Block block in document.Blocks)
            {
                if (block is not Paragraph paragraph)
                {
                    continue;
                }
                List<RichRun> paragraphRuns = [];
                Collect(paragraph.Inlines, paragraphRuns);
                foreach (RichRun run in paragraphRuns)
                {
                    string text = run.Text ?? string.Empty;
                    int start = paragraphOffset;
                    int end = start + text.Length;
                    while (commentIndex < active.Count && active[commentIndex].DisplayEnd <= start)
                    {
                        commentIndex++;
                    }
                    for (int probe = commentIndex; probe < active.Count; probe++)
                    {
                        WrittenBookComment comment = active[probe];
                        if (comment.DisplayStart >= end)
                        {
                            break;
                        }
                        if (end > comment.DisplayStart && start < comment.DisplayEnd)
                        {
                            run.Background = HighlightBrush;
                            break;
                        }
                    }
                    paragraphOffset = end;
                }
                paragraphIndex++;
                if (paragraphIndex < paragraphCount)
                {
                    paragraphOffset++;
                }
            }
        }

        private static void Collect(InlineCollection inlines, List<RichRun> runs)
        {
            foreach (Inline inline in inlines)
            {
                if (inline is RichRun run)
                {
                    runs.Add(run);
                }
                else if (inline is Span span)
                {
                    Collect(span.Inlines, runs);
                }
            }
        }
    }
}
