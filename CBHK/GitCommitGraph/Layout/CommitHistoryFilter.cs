#nullable enable

using System;
using System.Collections.Generic;

namespace GitCommitGraph.Layout;

/// <summary>按谓词筛选提交，并把被隐藏的父提交重新接到最近的可见祖先上（与 git log 的路径简化类似）。</summary>
public static class CommitHistoryFilter
{
    public static IReadOnlyList<CommitInfo> Filter(IReadOnlyList<CommitInfo> commits, Func<CommitInfo, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(commits);
        ArgumentNullException.ThrowIfNull(predicate);

        int count = commits.Count;
        if (count == 0)
        {
            return [];
        }

        var indexBySha = new Dictionary<string, int>(count, StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            indexBySha.TryAdd(commits[i].Sha, i);
        }

        var visible = new bool[count];
        for (int i = 0; i < count; i++)
        {
            visible[i] = predicate(commits[i]);
        }

        // resolved[i]：从提交 i 出发（含自身）向祖先方向遇到的最近可见提交列表。
        var resolved = new List<string>[count];
        for (int i = count - 1; i >= 0; i--)
        {
            if (visible[i])
            {
                resolved[i] = [commits[i].Sha];
                continue;
            }

            var aggregated = new List<string>();
            foreach (string parentSha in commits[i].Parents)
            {
                if (!indexBySha.TryGetValue(parentSha, out int parentIndex) || parentIndex <= i)
                {
                    continue;
                }

                foreach (string sha in resolved[parentIndex])
                {
                    if (!aggregated.Contains(sha))
                    {
                        aggregated.Add(sha);
                    }
                }
            }

            resolved[i] = aggregated;
        }

        var result = new List<CommitInfo>();
        for (int i = 0; i < count; i++)
        {
            if (!visible[i])
            {
                continue;
            }

            var newParents = new List<string>();
            foreach (string parentSha in commits[i].Parents)
            {
                if (!indexBySha.TryGetValue(parentSha, out int parentIndex) || parentIndex <= i)
                {
                    continue;
                }

                foreach (string sha in resolved[parentIndex])
                {
                    if (!newParents.Contains(sha))
                    {
                        newParents.Add(sha);
                    }
                }
            }

            result.Add(commits[i] with { Parents = newParents });
        }

        return result;
    }
}
