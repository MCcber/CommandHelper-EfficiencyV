#nullable enable

using System.Collections.Generic;

namespace GitCommitGraph.Layout;

/// <summary>从行顶贯穿到行底的直行泳道线。</summary>
public sealed class GraphVerticalLine
{
    public int Lane { get; init; }
    public int ColorIndex { get; init; }
}

/// <summary>从行顶汇入当前行圆点的连线。</summary>
public sealed class GraphIncomingLine
{
    public int FromLane { get; init; }
    public int ColorIndex { get; init; }
    /// <summary>正上方进入圆点（FromLane == DotLane）时为 true。</summary>
    public bool IsStraight { get; init; }
}

/// <summary>从当前行圆点出发、向下延伸的连线；按父提交顺序排列（第 0 条是第一个父提交）。</summary>
public sealed class GraphOutgoingLine
{
    public int ToLane { get; init; }
    public int ColorIndex { get; init; }
    public bool IsStraight { get; init; }
    public int ParentOrder { get; init; }
}

/// <summary>一行提交在图形列里要绘制的全部元素。</summary>
public sealed class CommitGraphRow
{
    public int CommitIndex { get; init; }
    public int DotLane { get; init; }
    public int DotColorIndex { get; init; }
    /// <summary>本行用到的列数（含空档），用于计算图形列宽度。</summary>
    public int LaneCount { get; init; }
    public IReadOnlyList<GraphVerticalLine> Verticals { get; init; } = [];
    public IReadOnlyList<GraphIncomingLine> Incoming { get; init; } = [];
    public IReadOnlyList<GraphOutgoingLine> Outgoing { get; init; } = [];
}

public sealed class CommitGraphLayout
{
    public static readonly CommitGraphLayout Empty = new([], 0);

    public CommitGraphLayout(IReadOnlyList<CommitGraphRow> rows, int maxLanes)
    {
        Rows = rows;
        MaxLanes = maxLanes;
    }

    public IReadOnlyList<CommitGraphRow> Rows { get; }
    public int MaxLanes { get; }
}
