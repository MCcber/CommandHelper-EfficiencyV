#nullable enable

using System;
using System.Collections.Generic;

namespace GitCommitGraph.Layout;

/// <summary>
/// Git 提交图泳道布局引擎。
/// 输入必须按拓扑序排列（子提交在父提交之前），输出每行需要绘制的竖线、汇入线、分出线与圆点。
/// 支持多分支、合并、章鱼合并（多个父提交）、交叉合并（同一提交被多条泳道等待）、多根仓库等复杂情形。
/// </summary>
public static class CommitGraphLayoutEngine
{
    public const int DefaultPaletteSize = 10;

    private readonly record struct Lane(string Expected, int Color);

    public static CommitGraphLayout Build(IReadOnlyList<CommitInfo> commits, int paletteSize = DefaultPaletteSize)
    {
        ArgumentNullException.ThrowIfNull(commits);
        if (paletteSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(paletteSize));
        }

        int count = commits.Count;
        if (count == 0)
        {
            return CommitGraphLayout.Empty;
        }

        var indexBySha = new Dictionary<string, int>(count, StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            if (!indexBySha.TryAdd(commits[i].Sha, i))
            {
                throw new ArgumentException($"提交 {commits[i].Sha} 在输入中重复出现。", nameof(commits));
            }
        }

        // 仅保留出现在本次加载范围内的父提交，去重并保持父提交顺序。
        var parents = new List<string>[count];
        for (int i = 0; i < count; i++)
        {
            var rawParents = commits[i].Parents;
            var list = new List<string>(rawParents.Count);
            foreach (string parentSha in rawParents)
            {
                if (!indexBySha.TryGetValue(parentSha, out int parentIndex))
                {
                    continue; // 浅克隆或窗口外的父提交
                }

                if (parentIndex <= i)
                {
                    throw new ArgumentException(
                        $"提交顺序不是拓扑序：{commits[i].Sha} 的父提交 {parentSha} 排在其后。",
                        nameof(commits));
                }

                if (!list.Contains(parentSha))
                {
                    list.Add(parentSha);
                }
            }

            parents[i] = list;
        }

        var lanes = new List<Lane?>();
        var rows = new CommitGraphRow[count];
        int nextColor = 0;
        int maxLanes = 0;

        for (int i = 0; i < count; i++)
        {
            CommitInfo commit = commits[i];

            var matches = new List<int>();
            for (int k = 0; k < lanes.Count; k++)
            {
                if (lanes[k] is { } lane && string.Equals(lane.Expected, commit.Sha, StringComparison.Ordinal))
                {
                    matches.Add(k);
                }
            }

            bool hadLaneAbove = matches.Count > 0;
            int dotLane;
            int dotColor;
            if (hadLaneAbove)
            {
                dotLane = matches[0];
                dotColor = lanes[dotLane]!.Value.Color;
            }
            else
            {
                dotLane = FindFreeSlot(lanes);
                if (dotLane == lanes.Count)
                {
                    lanes.Add(null);
                }

                dotColor = nextColor;
                nextColor = (nextColor + 1) % paletteSize;
            }

            // 本行之前（上方）的泳道快照。
            var before = lanes.ToArray();
            var matchSet = new HashSet<int>(matches);

            var verticals = new List<GraphVerticalLine>();
            var incoming = new List<GraphIncomingLine>();
            var outgoing = new List<GraphOutgoingLine>();
            int laneCount = dotLane + 1;

            // 1. 汇入圆点的连线。
            if (hadLaneAbove)
            {
                foreach (int k in matches)
                {
                    Lane lane = before[k]!.Value;
                    incoming.Add(new GraphIncomingLine
                    {
                        FromLane = k,
                        ColorIndex = lane.Color,
                        IsStraight = k == dotLane
                    });
                    laneCount = Math.Max(laneCount, k + 1);
                }
            }

            // 2. 与当前提交无关、继续向下的泳道。
            for (int k = 0; k < before.Length; k++)
            {
                if (k == dotLane || matchSet.Contains(k))
                {
                    continue;
                }

                if (before[k] is { } lane)
                {
                    verticals.Add(new GraphVerticalLine { Lane = k, ColorIndex = lane.Color });
                    laneCount = Math.Max(laneCount, k + 1);
                }
            }

            // 3. 计算本行之后的泳道状态。
            var after = new List<Lane?>(before);
            foreach (int k in matches)
            {
                if (k != dotLane)
                {
                    after[k] = null;
                }
            }

            after[dotLane] = null;

            List<string> commitParents = parents[i];
            if (commitParents.Count > 0)
            {
                // 第一个父提交留在当前圆点所在泳道，颜色延续。
                string firstParent = commitParents[0];
                after[dotLane] = new Lane(firstParent, dotColor);
                outgoing.Add(new GraphOutgoingLine
                {
                    ToLane = dotLane,
                    ColorIndex = dotColor,
                    IsStraight = true,
                    ParentOrder = 0
                });

                // 其余父提交优先进驻本行刚关闭的泳道（保持图紧凑），否则取最左侧空位。
                var closedSlots = new List<int>();
                foreach (int k in matches)
                {
                    if (k != dotLane)
                    {
                        closedSlots.Add(k);
                    }
                }

                closedSlots.Sort();
                int closedUsed = 0;
                for (int parentOrder = 1; parentOrder < commitParents.Count; parentOrder++)
                {
                    int slot;
                    if (closedUsed < closedSlots.Count)
                    {
                        slot = closedSlots[closedUsed++];
                    }
                    else
                    {
                        slot = FindFreeSlot(after);
                    }

                    while (after.Count <= slot)
                    {
                        after.Add(null);
                    }

                    int color = nextColor;
                    nextColor = (nextColor + 1) % paletteSize;
                    after[slot] = new Lane(commitParents[parentOrder], color);
                    outgoing.Add(new GraphOutgoingLine
                    {
                        ToLane = slot,
                        ColorIndex = color,
                        IsStraight = false,
                        ParentOrder = parentOrder
                    });
                    laneCount = Math.Max(laneCount, slot + 1);
                }
            }

            // 去掉尾部空位，保持泳道数组紧凑。
            int liveLength = after.Count;
            while (liveLength > 0 && after[liveLength - 1] is null)
            {
                liveLength--;
            }

            lanes = after.GetRange(0, liveLength);

            maxLanes = Math.Max(maxLanes, laneCount);
            rows[i] = new CommitGraphRow
            {
                CommitIndex = i,
                DotLane = dotLane,
                DotColorIndex = dotColor,
                LaneCount = laneCount,
                Verticals = verticals,
                Incoming = incoming,
                Outgoing = outgoing
            };
        }

        return new CommitGraphLayout(rows, maxLanes);
    }

    private static int FindFreeSlot(List<Lane?> lanes)
    {
        for (int i = 0; i < lanes.Count; i++)
        {
            if (lanes[i] is null)
            {
                return i;
            }
        }

        return lanes.Count;
    }
}
