using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>页面/阅读视图的像素标尺：0–Length px，每 20px 刻度，并标出文本区起止位置。</summary>
    public sealed class WrittenBookRuler : FrameworkElement
    {
        public static readonly DependencyProperty LengthProperty = DependencyProperty.Register(
            nameof(Length), typeof(double), typeof(WrittenBookRuler),
            new FrameworkPropertyMetadata(CBHK.Model.Generator.WrittenBook.WrittenBookPageMetrics.PageWidth, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
            nameof(Orientation), typeof(Orientation), typeof(WrittenBookRuler),
            new FrameworkPropertyMetadata(Orientation.Horizontal, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty TextStartProperty = DependencyProperty.Register(
            nameof(TextStart), typeof(double), typeof(WrittenBookRuler),
            new FrameworkPropertyMetadata(CBHK.Model.Generator.WrittenBook.WrittenBookPageMetrics.TextLeft, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty TextEndProperty = DependencyProperty.Register(
            nameof(TextEnd), typeof(double), typeof(WrittenBookRuler),
            new FrameworkPropertyMetadata(CBHK.Model.Generator.WrittenBook.WrittenBookPageMetrics.TextRight, FrameworkPropertyMetadataOptions.AffectsRender));

        private static readonly Brush TickBrush = CreateBrush(Color.FromArgb(190, 60, 50, 40));
        private static readonly Brush MarkBrush = CreateBrush(Color.FromArgb(235, 178, 72, 30));
        private static readonly Pen TickPen = CreatePen(TickBrush, 1);
        private static readonly Pen MarkPen = CreatePen(MarkBrush, 2);

        public double Length { get => (double)GetValue(LengthProperty); set => SetValue(LengthProperty, value); }
        public Orientation Orientation { get => (Orientation)GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
        public double TextStart { get => (double)GetValue(TextStartProperty); set => SetValue(TextStartProperty, value); }
        public double TextEnd { get => (double)GetValue(TextEndProperty); set => SetValue(TextEndProperty, value); }

        private static Brush CreateBrush(Color color) { SolidColorBrush brush = new(color); brush.Freeze(); return brush; }
        private static Pen CreatePen(Brush brush, double thickness) { Pen pen = new(brush, thickness); pen.Freeze(); return pen; }

        public WrittenBookRuler()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double length = Math.Max(0, Length);
            return Orientation == Orientation.Horizontal ? new Size(length, 18) : new Size(18, length);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            double length = Math.Max(0, Length);
            if (length <= 0) return;
            if (Orientation == Orientation.Horizontal)
            {
                double bottom = ActualHeight;
                for (double x = 0; x <= length + 0.01; x += 20)
                {
                    double tick = Math.Abs(x % 100) < 0.01 ? 8 : 4;
                    drawingContext.DrawLine(TickPen, new Point(x, bottom), new Point(x, bottom - tick));
                }
                drawingContext.DrawLine(MarkPen, new Point(TextStart, 0), new Point(TextStart, bottom));
                drawingContext.DrawLine(MarkPen, new Point(TextEnd, 0), new Point(TextEnd, bottom));
            }
            else
            {
                double right = ActualWidth;
                for (double y = 0; y <= length + 0.01; y += 20)
                {
                    double tick = Math.Abs(y % 100) < 0.01 ? 8 : 4;
                    drawingContext.DrawLine(TickPen, new Point(right, y), new Point(right - tick, y));
                }
                drawingContext.DrawLine(MarkPen, new Point(0, TextStart), new Point(right, TextStart));
                drawingContext.DrawLine(MarkPen, new Point(0, TextEnd), new Point(right, TextEnd));
            }
        }
    }
}