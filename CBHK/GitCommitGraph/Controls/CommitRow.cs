#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GitCommitGraph.Layout;

namespace GitCommitGraph.Controls;

/// <summary>提交列表中的一行（数据绑定用）。</summary>
public sealed class CommitRow
{
    public const int MaxVisibleRefs = 2;

    public CommitRow(CommitInfo commit, CommitGraphRow layoutRow, int index)
    {
        Commit = commit;
        LayoutRow = layoutRow;
        Index = index;
        Subject = commit.Subject;
        Author = commit.Author;
        ShortSha = commit.ShortSha;
        DateText = commit.CommitDate.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);

        var ordered = OrderRefs(commit.Refs);
        var visible = new List<CommitRef>(Math.Min(ordered.Count, MaxVisibleRefs));
        for (int i = 0; i < ordered.Count && i < MaxVisibleRefs; i++)
        {
            visible.Add(ordered[i]);
        }

        VisibleRefs = visible;
        OverflowText = ordered.Count > MaxVisibleRefs ? "+" + (ordered.Count - MaxVisibleRefs).ToString(CultureInfo.InvariantCulture) : "";
        OverflowToolTip = ordered.Count > MaxVisibleRefs
            ? string.Join(", ", ordered.Skip(MaxVisibleRefs).Select(static item => item.Name))
            : "";
    }

    public CommitInfo Commit { get; }
    public CommitGraphRow LayoutRow { get; }
    public int Index { get; }
    public string Subject { get; }
    public string Author { get; }
    public string ShortSha { get; }
    public string DateText { get; }
    public IReadOnlyList<CommitRef> VisibleRefs { get; }
    public string OverflowText { get; }
    public string OverflowToolTip { get; }

    private static List<CommitRef> OrderRefs(IReadOnlyList<CommitRef> refs)
    {
        if (refs.Count <= 1)
        {
            return [.. refs];
        }

        var ordered = new List<CommitRef>(refs);
        ordered.Sort(static (a, b) => Compare(a).CompareTo(Compare(b)));
        return ordered;

        static int Compare(CommitRef item)
        {
            int kindRank = item.Kind switch
            {
                GitRefKind.Head => 0,
                GitRefKind.LocalBranch => 1,
                GitRefKind.Tag => 2,
                GitRefKind.RemoteBranch => 3,
                _ => 4
            };
            return kindRank * 2 + (item.IsHead ? 0 : 1);
        }
    }
}
