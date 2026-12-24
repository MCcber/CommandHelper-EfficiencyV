using System.Windows;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>成书页面像素几何：540×666 页面、按游戏内书页截图校准的正文文本框边界 (58,106)-(465,579) 与双页镜像页边距。上/下外边距含预览文档为高字形/深降部保留的留白（WrittenBookFonts.PreviewTopLeading/PreviewBottomLeading），页框文本区边界不变。</summary>
    public static class WrittenBookPageMetrics
    {
        public const double PageWidth = 540;
        public const double PageHeight = 666;
        public const double PageBorderThickness = 1;
        public const double TextLeft = 58;
        public const double TextTop = 106;
        public const double TextRight = 465;
        public const double TextBottom = 579;
        public const double LeftMargin = TextLeft - PageBorderThickness;
        public const double RightMargin = PageWidth - PageBorderThickness - TextRight;
        public const double TopMargin = TextTop - PageBorderThickness - WrittenBookFonts.PreviewTopLeading;
        public const double BottomMargin = PageHeight - PageBorderThickness - TextBottom - WrittenBookFonts.PreviewBottomLeading;
        public const double PreviewPageChromeWidth = 64;
        public static Thickness LeftPageEditorMargin => new(LeftMargin, TopMargin, RightMargin, BottomMargin);
        public static Thickness RightPageEditorMargin => new(RightMargin, TopMargin, LeftMargin, BottomMargin);
    }
}
