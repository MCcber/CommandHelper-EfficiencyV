#nullable enable

using System;
using System.Windows;
using System.Windows.Media;
using GitCommitGraph.Layout;

namespace GitCommitGraph.Controls;

public static class CommitGraphMetrics
{
    public const double LaneWidth = 14;
    public const double HorizontalPadding = 7;
    public const double LineThickness = 1.6;
    public const double DotStrokeThickness = 1.6;
    public const double DotRadius = 3.4;

    public static double GetColumnWidth(int maxLanes)
    {
        return Math.Max(48, maxLanes * LaneWidth + HorizontalPadding * 2);
    }
}

/// <summary>
/// “图形”列单元格：根据 <see cref="CommitGraphRow"/> 在一个行高内绘制泳道竖线、汇入/分出曲线和提交圆点。
/// 每个单元格只绘制自己这一行的图元，行与行上下拼接成完整提交图。
/// </summary>
public sealed class CommitGraphCell : FrameworkElement
{
    public static readonly DependencyProperty RowProperty = DependencyProperty.Register(
        nameof(Row),
        typeof(CommitGraphRow),
        typeof(CommitGraphCell),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public CommitGraphCell()
    {
        Focusable = false;
        IsHitTestVisible = false;
    }

    public CommitGraphRow? Row
    {
        get => (CommitGraphRow?)GetValue(RowProperty);
        set => SetValue(RowProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        CommitGraphRow? row = Row;
        double width = row is null
            ? 0
            : CommitGraphMetrics.HorizontalPadding * 2 + row.LaneCount * CommitGraphMetrics.LaneWidth;
        double height = double.IsInfinity(availableSize.Height) || availableSize.Height <= 0
            ? 26
            : Math.Min(availableSize.Height, 26);
        return new Size(width, height);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        CommitGraphRow? row = Row;
        double height = ActualHeight;
        if (row is null || height <= 0)
        {
            return;
        }

        double midY = height / 2;
        double dotX = LaneX(row.DotLane);

        // 1. 贯穿本行的竖线
        foreach (GraphVerticalLine vertical in row.Verticals)
        {
            double x = LaneX(vertical.Lane);
            drawingContext.DrawLine(CommitGraphPalette.GetLinePen(vertical.ColorIndex), new Point(x, 0), new Point(x, height));
        }

        // 2. 从上方汇入圆点的连线
        foreach (GraphIncomingLine incoming in row.Incoming)
        {
            double x = LaneX(incoming.FromLane);
            Pen pen = CommitGraphPalette.GetLinePen(incoming.ColorIndex);
            if (incoming.IsStraight)
            {
                drawingContext.DrawLine(pen, new Point(x, 0), new Point(x, midY));
            }
            else
            {
                DrawCurve(drawingContext, pen, new Point(x, 0), new Point(dotX, midY));
            }
        }

        // 3. 从圆点向下分出的连线
        foreach (GraphOutgoingLine outgoing in row.Outgoing)
        {
            double x = LaneX(outgoing.ToLane);
            Pen pen = CommitGraphPalette.GetLinePen(outgoing.ColorIndex);
            if (outgoing.IsStraight)
            {
                drawingContext.DrawLine(pen, new Point(x, midY), new Point(x, height));
            }
            else
            {
                DrawCurve(drawingContext, pen, new Point(dotX, midY), new Point(x, height));
            }
        }

        // 4. 圆点（空心环）
        drawingContext.DrawEllipse(
            null,
            CommitGraphPalette.GetDotPen(row.DotColorIndex),
            new Point(dotX, midY),
            CommitGraphMetrics.DotRadius,
            CommitGraphMetrics.DotRadius);
    }

    private static double LaneX(int lane)
    {
        return CommitGraphMetrics.HorizontalPadding
            + lane * CommitGraphMetrics.LaneWidth
            + CommitGraphMetrics.LaneWidth / 2;
    }

    private static void DrawCurve(DrawingContext drawingContext, Pen pen, Point start, Point end)
    {
        double controlY = (start.Y + end.Y) / 2;
        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            context.BeginFigure(start, false, false);
            context.BezierTo(
                new Point(start.X, controlY),
                new Point(end.X, controlY),
                end,
                true,
                true);
        }

        geometry.Freeze();
        drawingContext.DrawGeometry(null, pen, geometry);
    }
}
