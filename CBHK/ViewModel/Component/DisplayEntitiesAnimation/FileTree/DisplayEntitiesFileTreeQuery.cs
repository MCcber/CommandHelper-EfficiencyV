using CBHK.Model.DisplayEntitiesAnimation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.FileTree;

/// <summary>文件树纯查询算法：搜索过滤（保留祖先链）与排序（文件夹优先），不依赖 ObservableObject 或 UI 服务。</summary>
public sealed class DisplayEntitiesFileTreeQuery
{
    public void FilterAndSort(DisplayEntitiesFileNode root, string searchText, DisplayEntitiesFileSort sort)
    {
        if (root is null)
        {
            return;
        }
        FilterTree(root, searchText);
        SortTree(root.Children, sort);
    }

    public void FilterTree(DisplayEntitiesFileNode root, string searchText)
    {
        string filter = searchText?.Trim() ?? string.Empty;
        if (filter.Length == 0 || root is null)
        {
            return;
        }
        FilterNodeRecursive(root, filter, isRoot: true);
    }

    private bool FilterNodeRecursive(DisplayEntitiesFileNode node, string filter, bool isRoot)
    {
        bool selfMatches = (node.Name?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
            || (node.FullPath?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);
        if (!node.IsDirectory)
        {
            return selfMatches;
        }
        if (selfMatches && !isRoot)
        {
            return true;
        }
        List<DisplayEntitiesFileNode> keep = [];
        foreach (DisplayEntitiesFileNode child in node.Children.ToList())
        {
            bool keepChild = child.IsDirectory
                ? FilterNodeRecursive(child, filter, false)
                : ((child.Name?.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) == true);
            if (keepChild)
            {
                keep.Add(child);
            }
            else
            {
                node.Children.Remove(child);
            }
        }
        return isRoot || keep.Count > 0;
    }

    public void SortTree(ObservableCollection<DisplayEntitiesFileNode> nodes, DisplayEntitiesFileSort sort)
    {
        if (nodes is null || nodes.Count == 0)
        {
            return;
        }
        List<DisplayEntitiesFileNode> ordered = [.. nodes];
        ordered.Sort((left, right) => CompareNodes(left, right, sort));
        nodes.Clear();
        foreach (DisplayEntitiesFileNode node in ordered)
        {
            SortTree(node.Children, sort);
            nodes.Add(node);
        }
    }

    private static int CompareNodes(DisplayEntitiesFileNode left, DisplayEntitiesFileNode right, DisplayEntitiesFileSort sort)
    {
        if (left.IsDirectory != right.IsDirectory)
        {
            return left.IsDirectory ? -1 : 1;
        }
        int compare = sort switch
        {
            DisplayEntitiesFileSort.NameDescending => StringComparer.OrdinalIgnoreCase.Compare(right.Name, left.Name),
            DisplayEntitiesFileSort.Type => CompareByType(left, right),
            DisplayEntitiesFileSort.ModifiedDescending => right.ModifiedTime.CompareTo(left.ModifiedTime),
            _ => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name),
        };
        return compare != 0 ? compare : StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
    }

    private static int CompareByType(DisplayEntitiesFileNode left, DisplayEntitiesFileNode right)
    {
        int kindCompare = left.FileKind.CompareTo(right.FileKind);
        if (kindCompare != 0)
        {
            return kindCompare;
        }
        return StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
    }
}
