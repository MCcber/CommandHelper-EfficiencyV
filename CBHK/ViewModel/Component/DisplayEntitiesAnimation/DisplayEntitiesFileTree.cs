using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.FileTree;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>
/// 文件系统树的视图状态协调器：只维护显示节点、搜索/排序条件、选中/上下文与命令；
/// 扫描构建委托 FileTreeBuilder，过滤排序委托 FileTreeQuery，历史委托 SelectionHistory。
/// </summary>
public sealed partial class DisplayEntitiesFileTree : ObservableObject
{
    private readonly IDisplayEntitiesSceneWorkspace sceneWorkspace;
    private readonly IDisplayEntitiesIconProvider icons;
    private readonly Action<string> report;
    private readonly DisplayEntitiesFileTreeQuery query = new();
    private readonly DisplayEntitiesSelectionHistory history = new(50);
    private IDisplayEntitiesHomeSettingsStore settingsStore;
    private DisplayEntitiesFileKindRegistry kindRegistry;
    private DisplayEntitiesFileTreeBuilder builder;
    private DisplayEntitiesSolution currentSolution;
    private bool navigatingHistory;

    internal DisplayEntitiesFileTree(IDisplayEntitiesSceneWorkspace sceneWorkspace, IDisplayEntitiesIconProvider icons, Action<string> report)
    {
        this.sceneWorkspace = sceneWorkspace;
        this.icons = icons;
        this.report = report;
        kindRegistry = new DisplayEntitiesFileKindRegistry();
        builder = new DisplayEntitiesFileTreeBuilder(sceneWorkspace, icons, kindRegistry);
        history.Changed += History_Changed;
    }

    internal void AttachSettingsStore(IDisplayEntitiesHomeSettingsStore store)
    {
        settingsStore = store;
    }

    internal void AttachKindRegistry(DisplayEntitiesFileKindRegistry registry)
    {
        kindRegistry = registry ?? new DisplayEntitiesFileKindRegistry();
        builder = new DisplayEntitiesFileTreeBuilder(sceneWorkspace, icons, kindRegistry);
        OnPropertyChanged(nameof(CanRenameContextNode));
        OnPropertyChanged(nameof(CanDeleteContextNode));
    }

    public ObservableCollection<DisplayEntitiesFileNode> FileNodes { get; } = [];

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private DisplayEntitiesFileSort sort = DisplayEntitiesFileSort.NameAscending;

    [ObservableProperty]
    private DisplayEntitiesFileNode selectedFileNode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanExpandContextNode))]
    [NotifyPropertyChangedFor(nameof(CanCollapseContextNode))]
    [NotifyPropertyChangedFor(nameof(CanRenameContextNode))]
    [NotifyPropertyChangedFor(nameof(CanDeleteContextNode))]
    [NotifyPropertyChangedFor(nameof(HasContextNode))]
    [NotifyPropertyChangedFor(nameof(IsContextScene))]
    [NotifyPropertyChangedFor(nameof(IsContextFolder))]
    [NotifyPropertyChangedFor(nameof(IsContextFile))]
    [NotifyPropertyChangedFor(nameof(IsContextRoot))]
    private DisplayEntitiesFileNode contextFileNode;

    public bool CanExpandContextNode => ContextFileNode?.IsDirectory ?? FileNodes.Any(node => node.IsDirectory);
    public bool CanCollapseContextNode => CanExpandContextNode;
    public bool CanRenameContextNode => GetContextCapabilities()?.CanRename == true;
    public bool CanDeleteContextNode => GetContextCapabilities()?.CanDelete == true;
    public bool HasContextNode => ContextFileNode is not null;
    public bool IsContextScene => ContextFileNode?.IsScene == true;
    public bool IsContextFolder => ContextFileNode?.IsDirectory == true;
    public bool IsContextFile => ContextFileNode is { IsDirectory: false };
    public bool IsContextRoot => ContextFileNode?.IsRoot == true;

    public int HistoryIndex => history.Index;
    public bool CanGoBack => history.CanGoBack;
    public bool CanGoForward => history.CanGoForward;

    private DisplayEntitiesFileNodeCapabilities GetContextCapabilities()
    {
        if (ContextFileNode is null)
        {
            return null;
        }
        return kindRegistry.ForNode(ContextFileNode).GetCapabilities(ContextFileNode, currentSolution is not null);
    }

    partial void OnSearchTextChanged(string value)
    {
        RebuildTree();
    }

    partial void OnSortChanged(DisplayEntitiesFileSort value)
    {
        RebuildTree();
    }

    partial void OnContextFileNodeChanged(DisplayEntitiesFileNode value)
    {
        NotifyHistoryCommands();
    }

    partial void OnSelectedFileNodeChanged(DisplayEntitiesFileNode value)
    {
        NotifyHistoryCommands();
    }

    private void History_Changed(object sender, EventArgs e)
    {
        NotifyHistoryCommands();
    }

    private void NotifyHistoryCommands()
    {
        OnPropertyChanged(nameof(HistoryIndex));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        GoBackCommand.NotifyCanExecuteChanged();
        GoForwardCommand.NotifyCanExecuteChanged();
    }

    /// <summary>按当前解决方案重建文件树：固定 root 根目录，扫描目录与场景引用，保留展开、选中与上下文路径。</summary>
    internal void Refresh(DisplayEntitiesSolution solution)
    {
        currentSolution = solution;
        RebuildTree();
    }

    internal void RefreshFavorites()
    {
        HashSet<string> favorites = settingsStore?.LoadSceneFavorites() ?? new(StringComparer.OrdinalIgnoreCase);
        foreach (DisplayEntitiesFileNode node in FileNodes)
        {
            ApplyFavoriteFlags(node, favorites);
        }
    }

    private static void ApplyFavoriteFlags(DisplayEntitiesFileNode node, HashSet<string> favorites)
    {
        if (!node.IsDirectory)
        {
            node.IsFavorite = favorites.Contains(node.FullPath);
        }
        foreach (DisplayEntitiesFileNode child in node.Children)
        {
            ApplyFavoriteFlags(child, favorites);
        }
    }

    private void RebuildTree()
    {
        HashSet<string> expanded = new(StringComparer.OrdinalIgnoreCase);
        foreach (DisplayEntitiesFileNode node in FileNodes)
        {
            DisplayEntitiesFileTreeNodeNavigation.CollectExpandedPaths(node, expanded);
        }
        string selectedPath = SelectedFileNode?.FullPath ?? ContextFileNode?.FullPath;
        string contextPath = ContextFileNode?.FullPath;

        HashSet<string> favorites = settingsStore?.LoadSceneFavorites() ?? new(StringComparer.OrdinalIgnoreCase);
        ObservableCollection<DisplayEntitiesFileNode> fresh = currentSolution is not null
            ? builder.Build(currentSolution, favorites)
            : [];
        DisplayEntitiesFileNode root = fresh.FirstOrDefault();
        if (root is not null)
        {
            query.FilterAndSort(root, SearchText, Sort);
            DisplayEntitiesFileTreeNodeNavigation.RestoreExpandedPaths(root, expanded);
            root.IsExpanded = true;
        }
        FileNodes.Clear();
        foreach (DisplayEntitiesFileNode node in fresh)
        {
            FileNodes.Add(node);
        }
        DisplayEntitiesFileNode selected = DisplayEntitiesFileTreeNodeNavigation.Find(FileNodes, selectedPath);
        DisplayEntitiesFileNode context = DisplayEntitiesFileTreeNodeNavigation.Find(FileNodes, contextPath);
        if (selected is not null)
        {
            selected.IsSelected = true;
            SelectedFileNode = selected;
        }
        else if (SelectedFileNode is not null)
        {
            SelectedFileNode = null;
        }
        if (context is not null)
        {
            ContextFileNode = context;
        }
        else if (ContextFileNode is not null)
        {
            ContextFileNode = null;
        }
        OnPropertyChanged(nameof(CanExpandContextNode));
        OnPropertyChanged(nameof(CanCollapseContextNode));
        OnPropertyChanged(nameof(CanRenameContextNode));
        OnPropertyChanged(nameof(CanDeleteContextNode));
    }

    internal void ExpandFolderInFileTree(string directory)
    {
        foreach (DisplayEntitiesFileNode node in FileNodes)
        {
            if (DisplayEntitiesFileTreeNodeNavigation.ExpandPathToFolder(node, directory))
            {
                return;
            }
        }
    }

    internal DisplayEntitiesFileNode FindFileNode(string fullPath)
    {
        return DisplayEntitiesFileTreeNodeNavigation.Find(FileNodes, fullPath);
    }

    /// <summary>设置逻辑选中/上下文节点；recordHistory 为 true 时记录选中历史并截断前进分支。</summary>
    internal void SelectFileNode(DisplayEntitiesFileNode node, bool recordHistory)
    {
        if (node is null)
        {
            return;
        }
        if (recordHistory && !navigatingHistory
            && ReferenceEquals(SelectedFileNode, node) && ReferenceEquals(ContextFileNode, node))
        {
            return;
        }
        DisplayEntitiesFileTreeNodeNavigation.ClearSelectionFlags(FileNodes, node);
        node.IsSelected = true;
        SelectedFileNode = node;
        ContextFileNode = node;
        DisplayEntitiesFileTreeNodeNavigation.ExpandAncestors(FileNodes, node);
        if (recordHistory && !navigatingHistory)
        {
            history.Push(node.FullPath);
        }
    }

    internal void ResetHistory()
    {
        history.Reset();
    }

    private void NavigateToHistoryPath(string fullPath)
    {
        DisplayEntitiesFileNode node = FindFileNode(fullPath);
        if (node is null)
        {
            return;
        }
        navigatingHistory = true;
        try
        {
            SelectFileNode(node, recordHistory: false);
        }
        finally
        {
            navigatingHistory = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void GoBack()
    {
        while (history.TryBack(out string path))
        {
            if (FindFileNode(path) is not null)
            {
                NavigateToHistoryPath(path);
                return;
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void GoForward()
    {
        while (history.TryForward(out string path))
        {
            if (FindFileNode(path) is not null)
            {
                NavigateToHistoryPath(path);
                return;
            }
        }
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
    }

    [RelayCommand]
    private void SetSort(DisplayEntitiesFileSort sort)
    {
        Sort = sort;
    }

    [RelayCommand]
    private void ApplySearch()
    {
        RebuildTree();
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
                    DisplayEntitiesFileTreeNodeNavigation.SetExpandedRecursive(node, expand);
                }
            }
            return;
        }
        if (ContextFileNode.IsDirectory)
        {
            DisplayEntitiesFileTreeNodeNavigation.SetExpandedRecursive(ContextFileNode, expand);
        }
    }
}
