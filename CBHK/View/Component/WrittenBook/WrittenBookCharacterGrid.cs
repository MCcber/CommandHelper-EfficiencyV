using System;
using System.Windows;
using System.Windows.Media;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>文本区内的淡色 20px 字符网格：随页面缩放，位于纹理之上、文字之下。</summary>
    public sealed class WrittenBookCharacterGrid : FrameworkElement
    {
        public static readonly DependencyProperty ShowGridLinesProperty = DependencyProperty.Register(
            nameof(ShowGridLines), typeof(bool), typeof(WrittenBookCharacterGrid),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        private static readonly Pen MinorPen = CreatePen(70);
        private static readonly Pen MajorPen = CreatePen(110);

        public bool ShowGridLines { get => (bool)GetValue(ShowGridLinesProperty); set => SetValue(ShowGridLinesProperty, value); }

        private static Pen CreatePen(byte alpha)
        {
            SolidColorBrush brush = new(Color.FromArgb(alpha, 70, 110, 140));
            brush.Freeze();
            Pen pen = new(brush, 0.8);
            pen.Freeze();
            return pen;
        }

        public WrittenBookCharacterGrid()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (!ShowGridLines) return;
            const double left = CBHK.Model.Generator.WrittenBook.WrittenBookPageMetrics.TextLeft, top = CBHK.Model.Generator.WrittenBook.WrittenBookPageMetrics.TextTop, right = CBHK.Model.Generator.WrittenBook.WrittenBookPageMetrics.TextRight, bottom = CBHK.Model.Generator.WrittenBook.WrittenBookPageMetrics.TextBottom;
            for (double x = left + 20; x < right; x += 20)
            {
                bool major = Math.Abs((x - left) % 100) < 0.01;
                drawingContext.DrawLine(major ? MajorPen : MinorPen, new Point(x, top), new Point(x, bottom));
            }
            for (double y = top + 20; y < bottom; y += 20)
            {
                bool major = Math.Abs((y - top) % 100) < 0.01;
                drawingContext.DrawLine(major ? MajorPen : MinorPen, new Point(left, y), new Point(right, y));
            }
        }
    }
}