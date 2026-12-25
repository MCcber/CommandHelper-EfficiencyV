using CBHK.Model.DisplayEntitiesAnimation;
using System;
using System.Collections.Generic;
using System.IO;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.FileTree;

/// <summary>文件树节点导航帮助器：展开路径恢复、祖先展开、路径查找与选中标记清理。</summary>
public static class DisplayEntitiesFileTreeNodeNavigation
{
    public static void CollectExpandedPaths(DisplayEntitiesFileNode node, HashSet<string> expanded)
    {
        if (node is null)
        {
            return;
        }
        if (node.IsDirectory && node.IsExpanded)
        {
            expanded.Add(node.FullPath);
        }
        foreach (DisplayEntitiesFileNode child in node.Children)
        {
            CollectExpandedPaths(child, expanded);
        }
    }

    public static void RestoreExpandedPaths(DisplayEntitiesFileNode node, HashSet<string> expanded)
    {
        if (node is null || expanded is null)
        {
            return;
        }
        if (node.IsDirectory && expanded.Contains(node.FullPath))
        {
            node.IsExpanded = true;
        }
        foreach (DisplayEntitiesFileNode child in node.Children)
        {
            RestoreExpandedPaths(child, expanded);
        }
    }

    public static bool ExpandPathToFolder(DisplayEntitiesFileNode node, string directory)
    {
        if (node is null || !node.IsDirectory)
        {
            return false;
        }
        if (DisplayEntitiesPathUtility.IsSamePath(node.FullPath, directory))
        {
            node.IsExpanded = true;
            return true;
        }
        foreach (DisplayEntitiesFileNode child in node.Children)
        {
            if (ExpandPathToFolder(child, directory))
            {
                node.IsExpanded = true;
                return true;
            }
        }
        return false;
    }

    public static void ExpandAncestors(IEnumerable<DisplayEntitiesFileNode> roots, DisplayEntitiesFileNode node)
    {
        if (node is null)
        {
            return;
        }
        string directory = node.IsDirectory ? node.FullPath : Path.GetDirectoryName(node.FullPath) ?? string.Empty;
        foreach (DisplayEntitiesFileNode root in roots ?? [])
        {
            ExpandPathToFolder(root, directory);
        }
    }

    public static DisplayEntitiesFileNode Find(DisplayEntitiesFileNode node, string fullPath)
    {
        if (node is null || string.IsNullOrEmpty(fullPath))
        {
            return null;
        }
        if (DisplayEntitiesPathUtility.IsSamePath(node.FullPath, fullPath))
        {
            return node;
        }
        foreach (DisplayEntitiesFileNode child in node.Children)
        {
            DisplayEntitiesFileNode found = Find(child, fullPath);
            if (found is not null)
            {
                return found;
            }
        }
        return null;
    }

    public static DisplayEntitiesFileNode Find(IEnumerable<DisplayEntitiesFileNode> roots, string fullPath)
    {
        if (string.IsNullOrEmpty(fullPath))
        {
            return null;
        }
        foreach (DisplayEntitiesFileNode root in roots ?? [])
        {
            DisplayEntitiesFileNode found = Find(root, fullPath);
            if (found is not null)
            {
                return found;
            }
        }
        return null;
    }

    public static void ClearSelectionFlags(IEnumerable<DisplayEntitiesFileNode> nodes, DisplayEntitiesFileNode keep)
    {
        foreach (DisplayEntitiesFileNode node in nodes ?? [])
        {
            if (!ReferenceEquals(node, keep))
            {
                node.IsSelected = false;
            }
            ClearSelectionFlags(node.Children, keep);
        }
    }

    public static void SetExpandedRecursive(DisplayEntitiesFileNode node, bool expand)
    {
        if (node is null)
        {
            return;
        }
        node.IsExpanded = expand;
        foreach (DisplayEntitiesFileNode child in node.Children)
        {
            if (child.IsDirectory)
            {
                SetExpandedRecursive(child, expand);
            }
        }
    }
}
