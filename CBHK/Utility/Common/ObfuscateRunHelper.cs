using CBHK.CustomControl;
using CBHK.CustomControl.TextElement;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CBHK.Utility.Common
{
    public class ObfuscateRunHelper
    {
        /// <summary>
        /// 执行混淆文字效果
        /// </summary>
        public static void Run(ref RichTextBox richTextBox)
        {
            RichRun startRun = richTextBox.Selection.Start.Parent as RichRun;
            RichRun endRun = richTextBox.Selection.End.Parent as RichRun;
            RichParagraph startParagraph = richTextBox.Selection.Start.Paragraph as RichParagraph;
            RichParagraph endParagraph = richTextBox.Selection.End.Paragraph as RichParagraph;
            if (startRun is null || endRun is null || startParagraph is null || endParagraph is null)
            {
                return;
            }

            List<RichRun> selectedRuns = CollectSelectedRuns(
                startParagraph,
                endParagraph,
                startRun,
                endRun,
                ReferenceEquals(startParagraph, endParagraph));
            if (selectedRuns.Count == 0)
            {
                return;
            }

            bool needObfuscate = false;
            foreach (RichRun run in selectedRuns)
            {
                if (!run.IsObfuscated)
                {
                    needObfuscate = true;
                    break;
                }
            }

            if (needObfuscate)
            {
                if (ReferenceEquals(startRun, endRun))
                {
                    SplitSingleRunAroundSelection(richTextBox, startRun, startParagraph);
                    startRun.UID = startRun.Text;
                    startRun.IsObfuscated = true;
                    return;
                }

                TrimStartRun(richTextBox, startRun, startParagraph);
                TrimEndRun(richTextBox, endRun, endParagraph);
                startRun.UID = startRun.Text;
                startRun.IsObfuscated = true;
                endRun.UID = endRun.Text;
                endRun.IsObfuscated = true;
                foreach (RichRun run in selectedRuns)
                {
                    if (ReferenceEquals(run, startRun) || ReferenceEquals(run, endRun))
                    {
                        continue;
                    }
                    run.UID = run.Text;
                    run.IsObfuscated = true;
                }
            }
            else
            {
                foreach (RichRun run in selectedRuns)
                {
                    run.Text = run.UID;
                    run.IsObfuscated = false;
                }
            }
        }

        private static List<RichRun> CollectSelectedRuns(
            RichParagraph startParagraph,
            RichParagraph endParagraph,
            RichRun startRun,
            RichRun endRun,
            bool sameParagraph)
        {
            List<RichRun> result = [];
            List<RichRun> startRuns = CollectParagraphRuns(startParagraph);
            int startIndex = startRuns.IndexOf(startRun);
            if (startIndex < 0)
            {
                return result;
            }

            if (sameParagraph)
            {
                int endIndex = startRuns.IndexOf(endRun);
                if (endIndex < startIndex)
                {
                    endIndex = startIndex;
                }
                for (int i = startIndex; i <= endIndex; i++)
                {
                    result.Add(startRuns[i]);
                }
                return result;
            }

            for (int i = startIndex; i < startRuns.Count; i++)
            {
                result.Add(startRuns[i]);
            }
            Block block = startParagraph.NextBlock;
            while (block is not null && !ReferenceEquals(block, endParagraph))
            {
                if (block is RichParagraph paragraph)
                {
                    result.AddRange(CollectParagraphRuns(paragraph));
                }
                block = block.NextBlock;
            }

            List<RichRun> endRuns = CollectParagraphRuns(endParagraph);
            int endRunIndex = endRuns.IndexOf(endRun);
            for (int i = 0; i <= endRunIndex; i++)
            {
                result.Add(endRuns[i]);
            }
            return result;
        }

        private static List<RichRun> CollectParagraphRuns(RichParagraph paragraph)
        {
            List<RichRun> runs = [];
            foreach (Inline inline in paragraph.Inlines)
            {
                if (inline is RichRun run)
                {
                    runs.Add(run);
                }
            }
            return runs;
        }

        private static void TrimStartRun(RichTextBox richTextBox, RichRun startRun, RichParagraph startParagraph)
        {
            if (richTextBox.Selection.Start.Equals(startRun.ContentStart))
            {
                return;
            }
            TextRange left = new(startRun.ContentStart, richTextBox.Selection.Start);
            if (left.Text.Trim().Length == 0)
            {
                return;
            }
            startRun.Text = new TextRange(richTextBox.Selection.Start, startRun.ContentEnd).Text;
            startParagraph.Inlines.InsertBefore(startRun, new RichRun() { Text = left.Text });
        }

        private static void TrimEndRun(RichTextBox richTextBox, RichRun endRun, RichParagraph endParagraph)
        {
            if (richTextBox.Selection.End.Equals(endRun.ContentEnd))
            {
                return;
            }
            TextRange right = new(richTextBox.Selection.End, endRun.ContentEnd);
            if (right.Text.Trim().Length == 0)
            {
                return;
            }
            endRun.Text = new TextRange(endRun.ContentStart, richTextBox.Selection.End).Text;
            endParagraph.Inlines.InsertAfter(endRun, new RichRun() { Text = right.Text });
        }

        private static void SplitSingleRunAroundSelection(RichTextBox richTextBox, RichRun run, RichParagraph paragraph)
        {
            string text = run.Text ?? string.Empty;
            int startOffset = 0;
            int endOffset = text.Length;
            if (!richTextBox.Selection.Start.Equals(run.ContentStart))
            {
                TextRange left = new(run.ContentStart, richTextBox.Selection.Start);
                if (left.Text.Trim().Length > 0)
                {
                    paragraph.Inlines.InsertBefore(run, new RichRun() { Text = left.Text });
                    startOffset = left.Text.Length;
                }
            }
            if (!richTextBox.Selection.End.Equals(run.ContentEnd))
            {
                TextRange right = new(richTextBox.Selection.End, run.ContentEnd);
                if (right.Text.Trim().Length > 0)
                {
                    paragraph.Inlines.InsertAfter(run, new RichRun() { Text = right.Text });
                    endOffset = text.Length - right.Text.Length;
                }
            }
            if (endOffset < startOffset)
            {
                endOffset = startOffset;
            }
            run.Text = text[startOffset..endOffset];
        }
    }
}
