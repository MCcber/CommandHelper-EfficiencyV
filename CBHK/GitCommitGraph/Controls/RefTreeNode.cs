#nullable enable

using System.Collections.ObjectModel;

namespace GitCommitGraph.Controls;

/// <summary>左侧“分支/标记”树节点。</summary>
public sealed class RefTreeNode
{
    public string Title { get; init; } = "";
    public string? Scope { get; init; }
    public string FullName { get; init; } = "";
    public bool IsCurrent { get; init; }
    public bool IsExpanded { get; set; }
    public ObservableCollection<RefTreeNode> Children { get; } = [];
}
