using CBHK.Model.DisplayEntitiesAnimation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Commands;

/// <summary>节点树集合操作帮助器：集中插入/摘除/移动/路径/唯一名称/选择标志与子树复制，不依赖会话或 UI 服务。</summary>
public static class DisplayEntitiesNodeStructure
{
    public static IEnumerable<DisplayEntitiesAnimationNode> EnumerateAll(IEnumerable<DisplayEntitiesAnimationNode> nodes)
    {
        foreach (DisplayEntitiesAnimationNode node in nodes ?? [])
        {
            yield return node;
            foreach (DisplayEntitiesAnimationNode child in EnumerateAll(node.Children))
            {
                yield return child;
            }
        }
    }

    public static DisplayEntitiesAnimationNode FindNodeById(IEnumerable<DisplayEntitiesAnimationNode> nodes, string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId))
        {
            return null;
        }
        foreach (DisplayEntitiesAnimationNode node in nodes ?? [])
        {
            if (string.Equals(node.Id, nodeId, StringComparison.Ordinal))
            {
                return node;
            }
            DisplayEntitiesAnimationNode child = FindNodeById(node.Children, nodeId);
            if (child is not null)
            {
                return child;
            }
        }
        return null;
    }

    public static ObservableCollection<DisplayEntitiesAnimationNode> GetSiblingList(
        ObservableCollection<DisplayEntitiesAnimationNode> roots,
        DisplayEntitiesAnimationNode node)
    {
        if (node is null)
        {
            return null;
        }
        return node.Parent is not null ? node.Parent.Children : roots;
    }

    public static bool TryGetSiblingPosition(ObservableCollection<DisplayEntitiesAnimationNode> roots, DisplayEntitiesAnimationNode node, out int index)
    {
        index = -1;
        ObservableCollection<DisplayEntitiesAnimationNode> siblings = GetSiblingList(roots, node);
        if (siblings is null)
        {
            return false;
        }
        index = siblings.IndexOf(node);
        return index >= 0;
    }

    public static void InsertNode(
        ObservableCollection<DisplayEntitiesAnimationNode> roots,
        DisplayEntitiesAnimationNode node,
        DisplayEntitiesAnimationNode parent,
        int? index = null)
    {
        if (node is null)
        {
            return;
        }
        if (parent is null)
        {
            int targetIndex = index is >= 0 && index < roots.Count ? index.Value : roots.Count;
            roots.Insert(Math.Min(targetIndex, roots.Count), node);
            node.Parent = null;
        }
        else
        {
            node.Parent = parent;
            int targetIndex = index is >= 0 && index <= parent.Children.Count ? index.Value : parent.Children.Count;
            parent.Children.Insert(targetIndex, node);
            parent.IsExpanded = true;
        }
    }

    public static void DetachNode(ObservableCollection<DisplayEntitiesAnimationNode> roots, DisplayEntitiesAnimationNode node)
    {
        if (node is null)
        {
            return;
        }
        if (node.Parent is not null)
        {
            node.Parent.Children.Remove(node);
        }
        else
        {
            roots.Remove(node);
        }
        node.Parent = null;
    }

    public static void RemoveNode(
        ObservableCollection<DisplayEntitiesAnimationNode> roots,
        DisplayEntitiesAnimationNode node)
    {
        if (node is null)
        {
            return;
        }
        ClearSelectionFlags(roots, null);
        DetachNode(roots, node);
        node.StateChanged = null;
    }

    public static void ClearSelectionFlags(IEnumerable<DisplayEntitiesAnimationNode> nodes, DisplayEntitiesAnimationNode keep)
    {
        foreach (DisplayEntitiesAnimationNode node in nodes ?? [])
        {
            if (!ReferenceEquals(node, keep))
            {
                node.IsSelected = false;
            }
            ClearSelectionFlags(node.Children, keep);
        }
    }

    public static bool IsInSubtree(DisplayEntitiesAnimationNode subtreeRoot, DisplayEntitiesAnimationNode node)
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

    public static string BuildNodePath(DisplayEntitiesAnimationNode node)
    {
        List<string> names = [];
        DisplayEntitiesAnimationNode current = node;
        while (current is not null)
        {
            names.Add(current.Name ?? string.Empty);
            current = current.Parent;
        }
        names.Reverse();
        return string.Join("/", names);
    }

    public static bool IsNameUniqueInScene(IEnumerable<DisplayEntitiesAnimationNode> roots, string name, DisplayEntitiesAnimationNode exclude)
    {
        string target = (name ?? string.Empty).Trim();
        foreach (DisplayEntitiesAnimationNode node in EnumerateAll(roots))
        {
            if (!ReferenceEquals(node, exclude) && string.Equals(node.Name?.Trim(), target, StringComparison.Ordinal))
            {
                return false;
            }
        }
        return true;
    }

    public static string MakeUniqueSiblingName(
        ObservableCollection<DisplayEntitiesAnimationNode> roots,
        string baseName,
        DisplayEntitiesAnimationNode parent,
        DisplayEntitiesAnimationNode exclude = null)
    {
        ObservableCollection<DisplayEntitiesAnimationNode> siblings = parent?.Children ?? roots;
        string candidate = (baseName ?? string.Empty).Trim();
        if (candidate.Length == 0)
        {
            candidate = "Node";
        }
        string original = candidate;
        int suffix = 2;
        while (siblings.Any(child => !ReferenceEquals(child, exclude) && string.Equals(child.Name, candidate, StringComparison.Ordinal)))
        {
            candidate = $"{original} {suffix}";
            suffix++;
        }
        return candidate;
    }

    public static int GetNextNodeIndex(IEnumerable<DisplayEntitiesAnimationNode> roots, DisplayEntitiesAnimationNodeKind kind)
    {
        int maxIndex = 0;
        CollectMaxNodeIndex(roots, kind + " ", ref maxIndex);
        return maxIndex + 1;
    }

    private static void CollectMaxNodeIndex(IEnumerable<DisplayEntitiesAnimationNode> nodes, string prefix, ref int maxIndex)
    {
        foreach (DisplayEntitiesAnimationNode node in nodes ?? [])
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

    public static string NextNodeName(IEnumerable<DisplayEntitiesAnimationNode> roots, DisplayEntitiesAnimationNodeKind kind)
    {
        return kind == DisplayEntitiesAnimationNodeKind.Root
            ? "Root"
            : $"{kind} {GetNextNodeIndex(roots, kind)}";
    }

    public static DisplayEntitiesAnimationNode CreateNode(
        IEnumerable<DisplayEntitiesAnimationNode> roots,
        DisplayEntitiesAnimationNodeKind kind,
        Action stateChanged)
    {
        return new DisplayEntitiesAnimationNode(NextNodeName(roots, kind), kind)
        {
            Id = DisplayEntitiesIdentity.NewId(),
            StateChanged = stateChanged,
        };
    }

    public static DisplayEntitiesAnimationNode CreateTreeFromSnapshot(
        DisplayEntitiesNodeSnapshot snapshot,
        Action stateChanged,
        string rootName = null,
        bool regenerateIds = true)
    {
        DisplayEntitiesAnimationNode node = DisplayEntitiesNodeTransfer.CreateFromSnapshot(
            snapshot,
            stateChanged,
            regenerateIds,
            (clone, isRoot) => { if (isRoot && rootName is not null) clone.Name = rootName; });
        return node;
    }

    public static DisplayEntitiesAnimationNode CloneTree(
        DisplayEntitiesAnimationNode source,
        Action stateChanged,
        string rootName = null)
    {
        return DisplayEntitiesNodeTransfer.CloneNode(
            source,
            (clone, isRoot) => { if (isRoot && rootName is not null) clone.Name = rootName; },
            regenerateIds: true,
            stateChanged);
    }

    public static void SetExpandedRecursive(DisplayEntitiesAnimationNode node, bool expand)
    {
        if (node is null)
        {
            return;
        }
        foreach (DisplayEntitiesAnimationNode child in node.Children)
        {
            child.IsExpanded = expand;
            SetExpandedRecursive(child, expand);
        }
    }

    public static int CountNodes(IEnumerable<DisplayEntitiesAnimationNode> nodes)
    {
        return DisplayEntitiesSceneNodeCounter.Count(nodes);
    }
}
