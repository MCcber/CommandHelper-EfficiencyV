using System.Collections.Generic;
using System.Windows.Documents;
using CBHK.CustomControl.TextElement;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>
    /// 成书页面快照与文档换算门面；实现分别位于 WrittenBookFlowDocumentConverter / WrittenBookPagePaginator / WrittenBookFlatOffsetMap。
    /// 保持原有公开静态方法签名不变。
    /// </summary>
    public static class WrittenBookDocumentCodec
    {
        public static List<WrittenBookParagraphSnapshot> Flatten(FlowDocument document)
            => WrittenBookFlowDocumentConverter.Flatten(document);

        public static EnabledFlowDocument BuildDocument(List<WrittenBookParagraphSnapshot> paragraphs, bool animateObfuscation = false, System.Windows.Media.FontFamily fontFamily = null)
            => WrittenBookFlowDocumentConverter.BuildDocument(paragraphs, animateObfuscation, fontFamily);

        public static EnabledFlowDocument CreateEmptyDocument()
            => WrittenBookFlowDocumentConverter.CreateEmptyDocument();

        public static (int Bytes, int Lines) MeasureDocument(FlowDocument document)
            => WrittenBookPagePaginator.MeasureDocument(document);

        public static (int Bytes, int Lines) MeasureParagraphs(List<WrittenBookParagraphSnapshot> paragraphs)
            => WrittenBookPagePaginator.MeasureParagraphs(paragraphs);

        public static bool TrySplitByLimits(List<WrittenBookParagraphSnapshot> paragraphs, out List<WrittenBookParagraphSnapshot> prefix, out List<WrittenBookParagraphSnapshot> remainder)
            => WrittenBookPagePaginator.TrySplitByLimits(paragraphs, out prefix, out remainder);

        public static List<List<WrittenBookParagraphSnapshot>> BuildPages(List<WrittenBookParagraphSnapshot> source)
            => WrittenBookPagePaginator.BuildPages(source);

        public static int GetFlatLength(List<WrittenBookParagraphSnapshot> paragraphs)
            => WrittenBookFlatOffsetMap.GetFlatLength(paragraphs);

        public static int GetFlatLengthWithTrailingNewline(List<WrittenBookParagraphSnapshot> paragraphs)
            => WrittenBookFlatOffsetMap.GetFlatLengthWithTrailingNewline(paragraphs);

        public static string GetInlineText(Inline inline)
            => WrittenBookFlatOffsetMap.GetInlineText(inline);

        public static string GetParagraphText(Paragraph paragraph)
            => WrittenBookFlatOffsetMap.GetParagraphText(paragraph);

        public static int GetFlatOffset(FlowDocument document, TextPointer pointer)
            => WrittenBookFlatOffsetMap.GetFlatOffset(document, pointer);

        public static TextPointer FindPointer(FlowDocument document, int flatOffset)
            => WrittenBookFlatOffsetMap.FindPointer(document, flatOffset);

        public static TextPointer GetEndPointer(FlowDocument document)
            => WrittenBookFlatOffsetMap.GetEndPointer(document);
    }
}
