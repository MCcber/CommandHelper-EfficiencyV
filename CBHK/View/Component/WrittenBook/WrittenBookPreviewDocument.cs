using CBHK.CustomControl.TextElement;
using CBHK.Model.Generator.WrittenBook;
using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>成书预览文档的统一构建、批注高亮与混淆动画控制。</summary>
    public static class WrittenBookPreviewDocument
    {
        public static FlowDocument Build(List<WrittenBookParagraphSnapshot> snapshots, IReadOnlyList<WrittenBookComment> comments, bool showComments, bool animateObfuscation, WrittenBookComment focusedComment = null, double fontSize = WrittenBookFonts.PreviewBaseFontSize)
        {
            FlowDocument document = WrittenBookDocumentCodec.BuildDocument(snapshots, animateObfuscation, WrittenBookFonts.Preview);
            ApplyPreviewTypography(document, fontSize);
            WrittenBookCommentHighlighter.Apply(document, comments, showComments && comments is { Count: > 0 }, focusedComment);
            return document;
        }

        // 按游戏内书页截图校准预览排版：FlowDocument 默认样式字号 16 不受 RichTextBox.FontSize 影响，需显式写入；
        // 像素字体独占片段（拉丁字形）按 1.375×基准字号放大，含回退字形（中文等）的片段用基准字号；
        // 像素字体不含的字符（中文等）改用内嵌 Minecraft AE，数字/字母保持像素字体；
        // 所有段落统一用游戏行距的块行高并取消自动段间距，避免大字号下自动行距/段距改变版面；
        // 文档只保留上下高字形留白（左右 0 对齐文本区），留白由 ApplyPreviewPagePadding 统一设置。
        private static void ApplyPreviewTypography(FlowDocument document, double fontSize)
        {
            if (document is null) return;
            if (double.IsNaN(fontSize) || fontSize <= 0) fontSize = WrittenBookFonts.PreviewBaseFontSize;
            document.FontSize = fontSize;
            ApplyPreviewPagePadding(document);
            double lineHeight = WrittenBookFonts.GetPreviewLineHeight(fontSize);
            double pixelFontSize = fontSize * WrittenBookFonts.PreviewPixelFontScale;
            // 拆分混排 RichRun 会修改 FlowDocument 元素树，先拷贝块列表再遍历，避免枚举器失效。
            List<Block> blocks = [];
            foreach (Block block in document.Blocks)
            {
                blocks.Add(block);
            }
            foreach (Block block in blocks)
            {
                if (block is not Paragraph paragraph) continue;
                paragraph.Margin = new Thickness(0);
                paragraph.LineHeight = lineHeight;
                paragraph.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                ApplyRunFontSizes(paragraph.Inlines, fontSize, pixelFontSize);
            }
        }

        /// <summary>预览文档四边内边距：左右 0 对齐文本区，上下为块行高之外的高字形/深降部留白。RichTextBox 赋 Document 时会重置 PagePadding 为默认 5,0,5,0，故绑定器在赋值后再次调用。</summary>
        public static void ApplyPreviewPagePadding(FlowDocument document)
        {
            if (document is null) return;
            document.PagePadding = new Thickness(0, WrittenBookFonts.PreviewTopLeading, 0, WrittenBookFonts.PreviewBottomLeading);
        }

        private static void ApplyRunFontSizes(InlineCollection inlines, double baseFontSize, double pixelFontSize)
        {
            List<Inline> snapshot = [];
            foreach (Inline inline in inlines)
            {
                snapshot.Add(inline);
            }
            foreach (Inline inline in snapshot)
            {
                if (inline is RichRun run)
                {
                    ApplyPreviewRunFont(run, inlines, baseFontSize, pixelFontSize);
                }
                else if (inline is Span span)
                {
                    ApplyRunFontSizes(span.Inlines, baseFontSize, pixelFontSize);
                }
            }
        }

        // 预览按字符覆盖的字形选择字体：像素字体（Minecraft Default）不含的字符（中文等）用内嵌 Minecraft AE，
        // 数字/字母继续用像素字体并保持原有片段级字号规则（片段含中文时按基准字号，否则像素字体放大）。
        // 同一 RichRun 内混排两种字形时按字符拆分为相邻 RichRun，事件/批注/书签等片段属性原样复制，平面文本偏移不变。
        private static void ApplyPreviewRunFont(RichRun run, InlineCollection inlines, double baseFontSize, double pixelFontSize)
        {
            string text = run.Text ?? string.Empty;
            bool usesFallback = WrittenBookFonts.PreviewUsesFallbackGlyphs(text, run.FontWeight, run.FontStyle);
            double fontSize = usesFallback ? baseFontSize : pixelFontSize;
            run.FontSize = fontSize;
            if (run.IsObfuscated)
            {
                return;
            }
            if (!usesFallback)
            {
                run.FontFamily = WrittenBookFonts.Preview;
                return;
            }
            List<(string Text, bool Chinese)> segments = SplitPreviewFontSegments(text, run.FontWeight, run.FontStyle);
            if (segments.Count == 0)
            {
                run.FontFamily = WrittenBookFonts.PreviewChinese;
                return;
            }
            if (segments.Count == 1)
            {
                run.FontFamily = segments[0].Chinese ? WrittenBookFonts.PreviewChinese : WrittenBookFonts.Preview;
                return;
            }
            Inline anchor = run;
            for (int index = 0; index < segments.Count; index++)
            {
                (string segmentText, bool chinese) = segments[index];
                FontFamily family = chinese ? WrittenBookFonts.PreviewChinese : WrittenBookFonts.Preview;
                if (index == 0)
                {
                    run.Text = segmentText;
                    run.UID = segmentText;
                    run.FontFamily = family;
                    continue;
                }
                RichRun clone = ClonePreviewRun(run, segmentText, family);
                clone.FontSize = fontSize;
                inlines.InsertAfter(anchor, clone);
                anchor = clone;
            }
        }

        private static List<(string Text, bool Chinese)> SplitPreviewFontSegments(string text, FontWeight weight, FontStyle style)
        {
            List<(string Text, bool Chinese)> segments = [];
            if (string.IsNullOrEmpty(text))
            {
                return segments;
            }
            StringBuilder builder = new();
            bool currentChinese = false;
            foreach (Rune rune in text.EnumerateRunes())
            {
                if (builder.Length == 0)
                {
                    currentChinese = WrittenBookFonts.PreviewRuneUsesChineseFont(rune, weight, style);
                    builder.Append(rune.ToString());
                    continue;
                }
                if (!Rune.IsControl(rune))
                {
                    bool chinese = WrittenBookFonts.PreviewRuneUsesChineseFont(rune, weight, style);
                    if (chinese != currentChinese)
                    {
                        segments.Add((builder.ToString(), currentChinese));
                        builder.Clear();
                        currentChinese = chinese;
                    }
                }
                builder.Append(rune.ToString());
            }
            if (builder.Length > 0)
            {
                segments.Add((builder.ToString(), currentChinese));
            }
            return segments;
        }

        private static RichRun ClonePreviewRun(RichRun source, string text, FontFamily fontFamily)
        {
            RichRun clone = new()
            {
                Text = text,
                UID = text,
                FontFamily = fontFamily,
                FontWeight = source.FontWeight,
                FontStyle = source.FontStyle,
                FontStretch = source.FontStretch,
                Foreground = source.Foreground,
                Background = source.Background,
                CurrentVersion = source.CurrentVersion,
                TocEntryId = source.TocEntryId,
                BookmarkId = source.BookmarkId,
                CrossReferenceId = source.CrossReferenceId,
                CrossReferenceBookmarkId = source.CrossReferenceBookmarkId,
                HasClickEvent = source.HasClickEvent,
                ClickEventActionItem = source.ClickEventActionItem,
                ClickEventValue = source.ClickEventValue,
                HasHoverEvent = source.HasHoverEvent,
                HoverEventActionItem = source.HoverEventActionItem,
                HoverEventValue = source.HoverEventValue,
                HasInsertion = source.HasInsertion,
                InsertionValue = source.InsertionValue,
                IsObfuscationAnimationEnabled = source.IsObfuscationAnimationEnabled
            };
            if (source.TextDecorations is not null && source.TextDecorations.Count > 0)
            {
                TextDecorationCollection decorations = new();
                foreach (TextDecoration decoration in source.TextDecorations)
                {
                    decorations.Add(decoration);
                }
                clone.TextDecorations = decorations;
            }
            return clone;
        }

        public static void SetObfuscationAnimation(FlowDocument document, bool enabled)
        {
            if (document is null) return;
            foreach (RichRun run in CollectRichRuns(document))
            {
                if (!enabled || run.IsObfuscated) run.IsObfuscationAnimationEnabled = enabled;
            }
        }

        public static List<RichRun> CollectRichRuns(FlowDocument document)
        {
            List<RichRun> runs = [];
            if (document is null) return runs;
            foreach (Block block in document.Blocks)
            {
                if (block is Paragraph paragraph) Collect(paragraph.Inlines, runs);
            }
            return runs;
        }

        private static void Collect(InlineCollection inlines, List<RichRun> runs)
        {
            foreach (Inline inline in inlines)
            {
                if (inline is RichRun run) runs.Add(run);
                else if (inline is Span span) Collect(span.Inlines, runs);
            }
        }
    }
}
