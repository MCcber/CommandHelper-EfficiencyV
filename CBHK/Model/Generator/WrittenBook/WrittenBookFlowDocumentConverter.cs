using CBHK.CustomControl.TextElement;
using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    internal static class WrittenBookFlowDocumentConverter
    {
        internal static List<WrittenBookParagraphSnapshot> Flatten(FlowDocument document)
        {
            List<WrittenBookParagraphSnapshot> result = [];
            foreach (Block block in document.Blocks)
            {
                if (block is Paragraph paragraph)
                {
                    WrittenBookParagraphSnapshot snapshot = new();
                    AppendInlines(paragraph.Inlines, snapshot.Runs);
                    if (snapshot.Runs.Count == 0)
                    {
                        snapshot.Runs.Add(new WrittenBookRunSnapshot());
                    }
                    result.Add(snapshot);
                }
                else
                {
                    string text = new TextRange(block.ContentStart, block.ContentEnd).Text.TrimEnd('\r', '\n');
                    WrittenBookParagraphSnapshot snapshot = new();
                    snapshot.Runs.Add(new WrittenBookRunSnapshot { Text = text, UID = text });
                    result.Add(snapshot);
                }
            }
            if (result.Count == 0)
            {
                WrittenBookParagraphSnapshot empty = new();
                empty.Runs.Add(new WrittenBookRunSnapshot());
                result.Add(empty);
            }
            return result;
        }

        private static void AppendInlines(InlineCollection inlines, List<WrittenBookRunSnapshot> target)
        {
            foreach (Inline inline in inlines)
            {
                if (inline is Run run)
                {
                    target.Add(SnapshotRun(run));
                }
                else if (inline is Span span)
                {
                    AppendInlines(span.Inlines, target);
                }
                else
                {
                    string text = new TextRange(inline.ContentStart, inline.ContentEnd).Text;
                    WrittenBookRunSnapshot snapshot = new() { Text = text, UID = text };
                    target.Add(snapshot);
                }
            }
        }

        private static WrittenBookRunSnapshot SnapshotRun(Run run)
        {
            RichRun rich = run as RichRun;
            bool isObfuscated = rich is not null && rich.IsObfuscated;
            string originalText = rich is not null && !string.IsNullOrEmpty(rich.UID) ? rich.UID : (run.Text ?? string.Empty);
            WrittenBookRunSnapshot snapshot = new()
            {
                // 混淆片段在播放时 Text 是随机字符，原文始终以 UID 为准；快照/签名/JSON 不得携带随机字符。
                Text = isObfuscated ? originalText : (run.Text ?? string.Empty),
                UID = originalText,
                Foreground = CloneBrush(run.Foreground),
                FontWeight = run.FontWeight,
                FontStyle = run.FontStyle,
                TextDecorations = CopyDecorations(run.TextDecorations),
                CurrentVersion = rich is not null ? rich.CurrentVersion : 1202,
                IsObfuscated = isObfuscated
            };
            if (rich is not null)
            {
                snapshot.HasClickEvent = rich.HasClickEvent;
                snapshot.ClickEventActionItem = rich.ClickEventActionItem;
                snapshot.ClickEventValue = rich.ClickEventValue;
                snapshot.HasHoverEvent = rich.HasHoverEvent;
                snapshot.HoverEventActionItem = rich.HoverEventActionItem;
                snapshot.HoverEventValue = rich.HoverEventValue;
                snapshot.HasInsertion = rich.HasInsertion;
                snapshot.InsertionValue = rich.InsertionValue;
                snapshot.TocEntryId = rich.TocEntryId;
                snapshot.BookmarkId = rich.BookmarkId;
                snapshot.CrossReferenceId = rich.CrossReferenceId;
                snapshot.CrossReferenceBookmarkId = rich.CrossReferenceBookmarkId;
            }
            return snapshot;
        }

        private static Brush CloneBrush(Brush brush)
        {
            if (brush is SolidColorBrush solidColorBrush)
            {
                return new SolidColorBrush(solidColorBrush.Color);
            }
            return brush ?? Brushes.Black;
        }

        private static TextDecorationCollection CopyDecorations(TextDecorationCollection source)
        {
            TextDecorationCollection copy = new();
            if (source is not null)
            {
                foreach (TextDecoration decoration in source)
                {
                    copy.Add(decoration);
                }
            }
            return copy;
        }

        internal static EnabledFlowDocument BuildDocument(List<WrittenBookParagraphSnapshot> paragraphs, bool animateObfuscation = false, FontFamily fontFamily = null)
        {
            EnabledFlowDocument document = new();
            List<WrittenBookParagraphSnapshot> source = paragraphs;
            if (source is null || source.Count == 0)
            {
                WrittenBookParagraphSnapshot empty = new();
                empty.Runs.Add(new WrittenBookRunSnapshot());
                source = [empty];
            }
            foreach (WrittenBookParagraphSnapshot paragraphSnapshot in source)
            {
                RichParagraph paragraph = new();
                paragraph.Inlines.Clear();
                if (paragraphSnapshot.Runs.Count == 0)
                {
                    paragraphSnapshot.Runs.Add(new WrittenBookRunSnapshot());
                }
                foreach (WrittenBookRunSnapshot runSnapshot in paragraphSnapshot.Runs)
                {
                    paragraph.Inlines.Add(runSnapshot.ToRichRun(animateObfuscation, fontFamily));
                }
                document.Blocks.Add(paragraph);
            }
            return document;
        }

        internal static EnabledFlowDocument CreateEmptyDocument()
        {
            List<WrittenBookParagraphSnapshot> empty = [];
            WrittenBookParagraphSnapshot paragraph = new();
            paragraph.Runs.Add(new WrittenBookRunSnapshot { Foreground = Brushes.Black });
            empty.Add(paragraph);
            return BuildDocument(empty);
        }
    }
}
