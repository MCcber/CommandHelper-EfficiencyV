using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>维护解决方案的文件层级、右键目标与目录展开状态。</summary>
public sealed partial class DisplayEntitiesFileTree : ObservableObject
{
    private readonly IDisplayEntitiesSceneWorkspace sceneWorkspace;
    private readonly IDisplayEntitiesIconProvider icons;
    private readonly Action<string> report;

    internal DisplayEntitiesFileTree(IDisplayEntitiesSceneWorkspace sceneWorkspace, IDisplayEntitiesIconProvider icons, Action<string> report)
    {
        this.sceneWorkspace = sceneWorkspace;
        this.icons = icons;
        this.report = report;
    }

    public ObservableCollection<DisplayEntitiesFileNode> FileNodes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanExpandContextNode))]
    [NotifyPropertyChangedFor(nameof(CanCollapseContextNode))]
    [NotifyPropertyChangedFor(nameof(CanRenameContextNode))]
    [NotifyPropertyChangedFor(nameof(CanDeleteContextNode))]
    private DisplayEntitiesFileNode contextFileNode;

    public bool CanExpandContextNode => ContextFileNode?.IsDirectory ?? FileNodes.Any(node => node.IsDirectory);
    public bool CanCollapseContextNode => CanExpandContextNode;
    public bool CanRenameContextNode => ContextFileNode is not null;
    public bool CanDeleteContextNode => ContextFileNode is not null;

    /// <summary>按当前解决方案的 scenes 列表重建文件树（只列出方案引用的场景及其相对目录层级），保留原先已展开的文件夹。</summary>
    internal void Refresh(DisplayEntitiesSolution solution)
    {
        HashSet<string> expanded = new(StringComparer.OrdinalIgnoreCase);
        foreach (DisplayEntitiesFileNode node in FileNodes)
        {
            CollectExpandedPaths(node, expanded);
        }
        ObservableCollection<DisplayEntitiesFileNode> fresh = solution is not null
            ? BuildTree(solution)
            : [];
        FileNodes.Clear();
        foreach (DisplayEntitiesFileNode node in fresh)
        {
            RestoreExpandedPaths(node, expanded);
            FileNodes.Add(node);
        }
        OnPropertyChanged(nameof(CanExpandContextNode));
        OnPropertyChanged(nameof(CanCollapseContextNode));
    }

    /// <summary>
    /// 按解决方案 scenes 列表在内存中构建文件树：只列出方案引用的场景及其相对目录层级，不枚举磁盘上未列入方案的其它文件。
    /// </summary>
    private ObservableCollection<DisplayEntitiesFileNode> BuildTree(DisplayEntitiesSolution solution)
    {
        ObservableCollection<DisplayEntitiesFileNode> nodes = [];
        if (solution is null || string.IsNullOrEmpty(solution.DirectoryPath))
        {
            return nodes;
        }
        string root = Path.GetFullPath(solution.DirectoryPath).TrimEnd(Path.DirectorySeparatorChar);
        string rootPrefix = root + Path.DirectorySeparatorChar;
        Dictionary<string, DisplayEntitiesFileNode> folders = new(StringComparer.OrdinalIgnoreCase);
        foreach (string relative in solution.Scenes)
        {
            if (string.IsNullOrWhiteSpace(relative))
            {
                continue;
            }
            string fullPath = solution.ResolveScenePath(relative);
            if (string.IsNullOrEmpty(fullPath))
            {
                continue;
            }
            string relativeFromRoot = fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)
                ? fullPath[rootPrefix.Length..]
                : Path.GetFileName(fullPath);
            string[] parts = relativeFromRoot.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                continue;
            }
            ObservableCollection<DisplayEntitiesFileNode> target = nodes;
            string currentPath = root;
            for (int index = 0; index < parts.Length - 1; index++)
            {
                currentPath = Path.Combine(currentPath, parts[index]);
                if (!folders.TryGetValue(currentPath, out DisplayEntitiesFileNode folder))
                {
                    folder = new(parts[index], currentPath, true, DisplayEntitiesSceneKind.Unknown, icons);
                    folders[currentPath] = folder;
                    target.Add(folder);
                }
                target = folder.Children;
            }
            string fileName = parts[^1];
            DisplayEntitiesSceneKind kind = File.Exists(fullPath) ? sceneWorkspace.ReadSceneKind(fullPath) : DisplayEntitiesSceneKind.Unknown;
            DisplayEntitiesFileNode fileNode = new(fileName, fullPath, false, kind, icons);
            target.Add(fileNode);
        }
        SortTree(nodes);
        return nodes;
    }

    private static void SortTree(ObservableCollection<DisplayEntitiesFileNode> nodes)
    {
        if (nodes.Count == 0)
        {
            return;
        }
        List<DisplayEntitiesFileNode> ordered = [.. nodes];
        ordered.Sort((left, right) =>
        {
            if (left.IsDirectory != right.IsDirectory)
            {
                return left.IsDirectory ? -1 : 1;
            }
            return StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
        });
        nodes.Clear();
        foreach (DisplayEntitiesFileNode node in ordered)
        {
            SortTree(node.Children);
            nodes.Add(node);
        }
    }

    private static void CollectExpandedPaths(DisplayEntitiesFileNode node, HashSet<string> expanded)
    {
        if (node.IsDirectory && node.IsExpanded)
        {
            expanded.Add(node.FullPath);
        }
        foreach (DisplayEntitiesFileNode child in node.Children)
        {
            CollectExpandedPaths(child, expanded);
        }
    }

    private static void RestoreExpandedPaths(DisplayEntitiesFileNode node, HashSet<string> expanded)
    {
        if (node.IsDirectory && expanded.Contains(node.FullPath))
        {
            node.IsExpanded = true;
        }
        foreach (DisplayEntitiesFileNode child in node.Children)
        {
            RestoreExpandedPaths(child, expanded);
        }
    }

    internal void ExpandFolderInFileTree(string directory)
    {
        foreach (DisplayEntitiesFileNode node in FileNodes)
        {
            if (ExpandPathToFolder(node, directory))
            {
                return;
            }
        }
    }

    private static bool ExpandPathToFolder(DisplayEntitiesFileNode node, string directory)
    {
        if (!node.IsDirectory)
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

    internal DisplayEntitiesFileNode FindFileNode(string fullPath)
    {
        foreach (DisplayEntitiesFileNode node in FileNodes)
        {
            DisplayEntitiesFileNode found = FindFileNode(node, fullPath);
            if (found is not null)
            {
                return found;
            }
        }
        return null;
    }

    private static DisplayEntitiesFileNode FindFileNode(DisplayEntitiesFileNode node, string fullPath)
    {
        if (DisplayEntitiesPathUtility.IsSamePath(node.FullPath, fullPath))
        {
            return node;
        }
        foreach (DisplayEntitiesFileNode child in node.Children)
        {
            DisplayEntitiesFileNode found = FindFileNode(child, fullPath);
            if (found is not null)
            {
                return found;
            }
        }
        return null;
    }

    [RelayCommand]
    private void ExpandContextSubtree()
    {
        ApplySubtreeExpansion(true);
        report("已展开子结构");
    }

    [RelayCommand]
    private void CollapseContextSubtree()
    {
        ApplySubtreeExpansion(false);
        report("已折叠子结构");
    }

    private void ApplySubtreeExpansion(bool expand)
    {
        if (ContextFileNode is null)
        {
            foreach (DisplayEntitiesFileNode node in FileNodes)
            {
                if (node.IsDirectory)
                {
                    SetExpandedRecursive(node, expand);
                }
            }
            return;
        }
        if (ContextFileNode.IsDirectory)
        {
            SetExpandedRecursive(ContextFileNode, expand);
        }
    }

    private static void SetExpandedRecursive(DisplayEntitiesFileNode node, bool expand)
    {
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
