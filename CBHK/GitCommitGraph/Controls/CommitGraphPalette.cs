#nullable enable

using System.Windows.Media;

namespace GitCommitGraph.Controls;

/// <summary>提交图泳道配色与画笔（冻结对象，绘制时零分配）。</summary>
public static class CommitGraphPalette
{
    private static readonly Color[] Colors =
    [
        Color.FromRgb(0x4F, 0xC1, 0xFF), // 天蓝
        Color.FromRgb(0xDC, 0xDC, 0xAA), // 浅黄
        Color.FromRgb(0xCE, 0x91, 0x78), // 橙
        Color.FromRgb(0xC5, 0x86, 0xC0), // 紫
        Color.FromRgb(0x4E, 0xC9, 0xB0), // 青绿
        Color.FromRgb(0xF4, 0x87, 0x71), // 珊瑚红
        Color.FromRgb(0xB5, 0xCE, 0xA8), // 浅绿
        Color.FromRgb(0xD7, 0xBA, 0x7D), // 金
        Color.FromRgb(0xE0, 0x6C, 0x75), // 红
        Color.FromRgb(0x82, 0xAA, 0xFF)  // 蓝紫
    ];

    private static readonly Pen[] LinePens;
    private static readonly Pen[] DotPens;

    static CommitGraphPalette()
    {
        LinePens = new Pen[Colors.Length];
        DotPens = new Pen[Colors.Length];
        for (int i = 0; i < Colors.Length; i++)
        {
            var brush = new SolidColorBrush(Colors[i]);
            brush.Freeze();

            var linePen = new Pen(brush, CommitGraphMetrics.LineThickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            linePen.Freeze();
            LinePens[i] = linePen;

            var dotPen = new Pen(brush, CommitGraphMetrics.DotStrokeThickness);
            dotPen.Freeze();
            DotPens[i] = dotPen;
        }
    }

    public static int Count => Colors.Length;

    public static Pen GetLinePen(int colorIndex) => LinePens[Normalize(colorIndex)];

    public static Pen GetDotPen(int colorIndex) => DotPens[Normalize(colorIndex)];

    public static Color GetColor(int colorIndex) => Colors[Normalize(colorIndex)];

    private static int Normalize(int colorIndex)
    {
        int count = Colors.Length;
        return ((colorIndex % count) + count) % count;
    }
}
