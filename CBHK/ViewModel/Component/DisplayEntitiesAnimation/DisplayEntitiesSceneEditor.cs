using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>管理活动页签的场景树、节点命令和合并选择。</summary>
public sealed partial class DisplayEntitiesSceneEditor : ObservableObject
{
    private bool updatingSelection;
    private readonly ObservableCollection<DisplayEntitiesAnimationNode> emptySceneNodes = [];
    private readonly HashSet<DisplayEntitiesAnimationNode> actionHandledNodes = [];
    private DisplayEntitiesNodeActionKind actionKind;
    private bool actionActive;
    private DisplayEntitiesSceneTab activeTab;

    public ObservableCollection<DisplayEntitiesAnimationNode> SceneNodes => activeTab?.SceneNodes ?? emptySceneNodes;
    public bool HasActiveScene => activeTab is not null;
    public bool IsSceneEmptyStateVisible => !HasActiveScene;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteNodeCommand))]
    private DisplayEntitiesAnimationNode selectedNode;

    [ObservableProperty]
    private DisplayEntitiesAnimationNode contextNode;

    internal void Activate(DisplayEntitiesSceneTab tab)
    {
        SelectNode(null);
        ContextNode = null;
        activeTab = tab;
        OnPropertyChanged(nameof(SceneNodes));
        OnPropertyChanged(nameof(HasActiveScene));
        OnPropertyChanged(nameof(IsSceneEmptyStateVisible));
        DeleteNodeCommand.NotifyCanExecuteChanged();
    }

    private DisplayEntitiesAnimationNode CreateNode(DisplayEntitiesAnimationNodeKind kind)
    {
        string name = kind == DisplayEntitiesAnimationNodeKind.Root
            ? "Root"
            : $"{kind} {GetNextNodeIndex(kind)}";
        return new(name, kind) { StateChanged = activeTab.Save };
    }

    private int GetNextNodeIndex(DisplayEntitiesAnimationNodeKind kind)
    {
        int maxIndex = 0;
        CollectMaxNodeIndex(SceneNodes, kind + " ", ref maxIndex);
        return maxIndex + 1;
    }

    private static void CollectMaxNodeIndex(IEnumerable<DisplayEntitiesAnimationNode> nodes, string prefix, ref int maxIndex)
    {
        foreach (DisplayEntitiesAnimationNode node in nodes)
        {
            if (node.Name?.StartsWith(prefix, StringComparison.Ordinal) == true)
            {
                ReadOnlySpan<char> suffix = node.Name.AsSpan(prefix.Length);
                if (int.TryParse(suffix, out int index) && index > maxIndex)
                {
                    maxIndex = index;
                }
            }
            CollectMaxNodeIndex(node.Children, prefix, ref maxIndex);
        }
    }

    [RelayCommand]
    private void AddNode(DisplayEntitiesAnimationNodeKind kind) => InsertNode(kind, SelectedNode);

    [RelayCommand]
    private void AddChildNode(DisplayEntitiesAnimationNodeKind kind) => InsertNode(kind, ContextNode ?? SelectedNode);

    private void InsertNode(DisplayEntitiesAnimationNodeKind kind, DisplayEntitiesAnimationNode parent)
    {
        if (activeTab is null)
        {
            return;
        }
        DisplayEntitiesAnimationNode node = CreateNode(kind);
        if (parent is null)
        {
            SceneNodes.Add(node);
        }
        else
        {
            node.Parent = parent;
            parent.Children.Add(node);
            parent.IsExpanded = true;
        }
        SelectNode(node);
        activeTab.Save();
    }

    [RelayCommand(CanExecute = nameof(CanDeleteNode))]
    private void DeleteNode(DisplayEntitiesAnimationNode node)
    {
        if (node is null || activeTab is null)
        {
            return;
        }
        DisplayEntitiesAnimationNode parent = node.Parent;
        bool selectedInSubtree = SelectedNode is not null && IsInSubtree(node, SelectedNode);
        updatingSelection = true;
        try
        {
            ClearSelectionFlag(node, null);
            if (parent is not null)
            {
                parent.Children.Remove(node);
            }
            else
            {
                SceneNodes.Remove(node);
            }
            node.Parent = null;
            node.StateChanged = null;
            if (selectedInSubtree)
            {
                SelectedNode = parent;
                if (parent is not null)
                {
                    parent.IsSelected = true;
                }
            }
        }
        finally
        {
            updatingSelection = false;
        }
        DeleteNodeCommand.NotifyCanExecuteChanged();
        activeTab.Save();
    }

    private bool CanDeleteNode(DisplayEntitiesAnimationNode node)
    {
        return HasActiveScene && node is not null;
    }

    /// <summary>节点的合并开关变化后刷新选择：若开启了合并且当前选中的是其后代，则改选该节点本身。</summary>
    public void RefreshSelectionAfterMergeChange(DisplayEntitiesAnimationNode node)
    {
        if (node is null || SelectedNode is null || ReferenceEquals(SelectedNode, node))
        {
            return;
        }
        if (node.IsMerged && IsInSubtree(node, SelectedNode))
        {
            SelectNode(node);
        }
    }

    /// <summary>合并路由：任意层级的后代被选中时，默认选中最近的已开启合并的祖先。</summary>
    public DisplayEntitiesAnimationNode RouteSelection(DisplayEntitiesAnimationNode node)
    {
        if (node is null)
        {
            return null;
        }
        DisplayEntitiesAnimationNode current = node.Parent;
        while (current is not null)
        {
            if (current.IsMerged)
            {
                return current;
            }
            current = current.Parent;
        }
        return node;
    }

    /// <summary>以代码设置选中节点并同步各节点的 IsSelected 标记。</summary>
    public void SelectNode(DisplayEntitiesAnimationNode node)
    {
        if (updatingSelection)
        {
            return;
        }
        updatingSelection = true;
        try
        {
            foreach (DisplayEntitiesAnimationNode topNode in SceneNodes)
            {
                ClearSelectionFlag(topNode, node);
            }
            SelectedNode = node;
            if (node is not null)
            {
                node.IsSelected = true;
            }
        }
        finally
        {
            updatingSelection = false;
        }
    }

    private static void ClearSelectionFlag(DisplayEntitiesAnimationNode node, DisplayEntitiesAnimationNode keep)
    {
        if (!ReferenceEquals(node, keep))
        {
            node.IsSelected = false;
        }
        foreach (DisplayEntitiesAnimationNode child in node.Children)
        {
            ClearSelectionFlag(child, keep);
        }
    }

    private static bool IsInSubtree(DisplayEntitiesAnimationNode subtreeRoot, DisplayEntitiesAnimationNode node)
    {
        DisplayEntitiesAnimationNode current = node;
        while (current is not null)
        {
            if (ReferenceEquals(current, subtreeRoot))
            {
                return true;
            }
            current = current.Parent;
        }
        return false;
    }

    /// <summary>接受场景树的选中项：按合并规则路由后选中目标节点，返回最终选中的节点供视图同步容器。</summary>
    public DisplayEntitiesAnimationNode AcceptTreeSelection(DisplayEntitiesAnimationNode node)
    {
        DisplayEntitiesAnimationNode target = RouteSelection(node);
        SelectNode(target);
        return target;
    }

    /// <summary>右键场景树节点：记录上下文节点并按合并规则选中。</summary>
    [RelayCommand]
    private void SelectContextNode(DisplayEntitiesAnimationNode node)
    {
        ContextNode = node;
        if (node is not null)
        {
            AcceptTreeSelection(node);
        }
    }

    /// <summary>对单个节点执行一次操作（显隐取反；合并仅在存在子节点时取反）。</summary>
    public void ApplyNodeAction(DisplayEntitiesNodeActionKind kind, DisplayEntitiesAnimationNode node)
    {
        if (node is null)
        {
            return;
        }
        if (kind == DisplayEntitiesNodeActionKind.Visibility)
        {
            node.IsVisible = !node.IsVisible;
            return;
        }
        if (kind == DisplayEntitiesNodeActionKind.Merge && node.HasChildren)
        {
            node.IsMerged = !node.IsMerged;
            RefreshSelectionAfterMergeChange(node);
        }
    }

    /// <summary>开始一次节点操作按钮拖拽手势：清空去重集合并对起始节点执行操作。</summary>
    public void BeginNodeAction(DisplayEntitiesNodeActionKind kind, DisplayEntitiesAnimationNode node)
    {
        actionActive = true;
        actionKind = kind;
        actionHandledNodes.Clear();
        ContinueNodeAction(node);
    }

    /// <summary>拖拽经过某个节点：手势期间对同一节点只执行一次操作。</summary>
    public void ContinueNodeAction(DisplayEntitiesAnimationNode node)
    {
        if (!actionActive || node is null)
        {
            return;
        }
        if (!actionHandledNodes.Add(node))
        {
            return;
        }
        ApplyNodeAction(actionKind, node);
    }

    /// <summary>结束节点操作手势并清空去重集合。</summary>
    public void EndNodeAction()
    {
        actionActive = false;
        actionHandledNodes.Clear();
    }

    [RelayCommand]
    private void ToggleNodeVisibility(DisplayEntitiesAnimationNode node)
    {
        ApplyNodeAction(DisplayEntitiesNodeActionKind.Visibility, node);
    }

    [RelayCommand(CanExecute = nameof(CanToggleNodeMerge))]
    private void ToggleNodeMerge(DisplayEntitiesAnimationNode node)
    {
        ApplyNodeAction(DisplayEntitiesNodeActionKind.Merge, node);
    }

    private static bool CanToggleNodeMerge(DisplayEntitiesAnimationNode node)
    {
        return node?.HasChildren == true;
    }
}
