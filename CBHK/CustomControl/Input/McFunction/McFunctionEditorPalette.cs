using System.Windows.Media;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>
    /// 函数编辑器与补全弹窗共用的配色。画刷创建后冻结，可跨控件复用。
    /// </summary>
    public sealed class McFunctionEditorPalette
    {
        public static McFunctionEditorPalette Default { get; } = new();

        public SolidColorBrush LightBlueBrush { get; }

        public SolidColorBrush GrayBrush { get; }

        public SolidColorBrush WhiteBrush { get; }

        public Brush TransparentBrush { get; }

        private McFunctionEditorPalette()
        {
            LightBlueBrush = CreateBrush(0x78, 0xA2, 0xF5);
            GrayBrush = CreateBrush(0x20, 0x20, 0x20);
            WhiteBrush = CreateBrush(0xFF, 0xFF, 0xFF);
            TransparentBrush = Brushes.Transparent;
        }

        private static SolidColorBrush CreateBrush(byte red, byte green, byte blue)
        {
            SolidColorBrush brush = new(Color.FromRgb(red, green, blue));
            brush.Freeze();
            return brush;
        }
    }
}

