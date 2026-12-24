#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using CBHK.CustomControl.Input;
using CommunityToolkit.Mvvm.Input;
using GitCommitGraph.Layout;
using Microsoft.Win32;

namespace GitCommitGraph.Controls;

/// <summary>
/// Git 提交图视图：顶部工具栏、左侧筛选与“分支/标记”树、右侧虚拟化提交表（含图形列）和底部提交详情。
/// 控件外观统一使用 CBHK 的样式与全局主题画刷，仅图形列的泳道圆点/连线使用自绘调色板。
/// </summary>
public partial class GitHistoryView : UserControl
{
    private readonly ObservableCollection<CommitRow> _rows = [];
    private readonly ObservableCollection<RefTreeNode> _treeRoots = [];
    private readonly Dictionary<string, RefTreeNode> _nodesByScope = new(StringComparer.Ordinal);
    private readonly DispatcherTimer _filterTimer;
    private readonly bool _ready;

    private IReadOnlyList<CommitInfo> _allCommits = [];
    private CommitGraphLayout _layout = CommitGraphLayout.Empty;
    private GitRepositoryRefs? _refs;
    private string? _repoRoot;
    private string _currentScope = GitCliRepository.AllScope;
    private string _defaultScope = GitCliRepository.AllScope;
    private int _loadVersion;
    private bool _suppressTreeSelection;
    private bool _suppressSelection;
    private RefTreeNode? _pendingTreeSelection;

    public GitHistoryView()
    {
        InitializeComponent();
        CommitsGrid.ItemsSource = _rows;
        RefsTree.ItemsSource = _treeRoots;

        FilterBox.SearchClick = new RelayCommand(ApplyFilterNow);
        FilterBox.ClearSearchClick = new RelayCommand(ClearFilterText);

        _filterTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(180)
        };
        _filterTimer.Tick += OnFilterTimerTick;
        RefsTree.Loaded += (_, _) => ApplyPendingTreeSelection();

        _ready = true;
    }

    /// <summary>成功打开或刷新仓库后触发，参数为仓库根目录；开始打开新仓库时会先触发一次 null。</summary>
    public event EventHandler<string?>? RepositoryChanged;

    /// <summary>选中提交变化时触发；没有选中时为 null。</summary>
    public event EventHandler<CommitInfo?>? SelectedCommitChanged;

    /// <summary>当前已加载仓库的根目录。</summary>
    public string? RepositoryPath => _repoRoot;

    /// <summary>当前提交表对应的布局结果。</summary>
    public CommitGraphLayout CurrentLayout => _layout;

    /// <summary>当前提交表的行集合（已应用筛选）。</summary>
    public IReadOnlyList<CommitRow> Rows => _rows;

    /// <summary>当前作用域：<see cref="GitCliRepository.AllScope"/> 或完整引用名。</summary>
    public string CurrentScope => _currentScope;

    /// <summary>当前选中的提交。</summary>
    public CommitInfo? SelectedCommit => (CommitsGrid.SelectedItem as CommitRow)?.Commit;

    /// <summary>
    /// 打开（或切换到）一个 Git 仓库。会读取引用与提交历史，并默认显示当前分支；失败时在视图内显示错误并返回 false。
    /// </summary>
    public async Task<bool> OpenRepositoryAsync(string path)
    {
        int version = ++_loadVersion;
        _repoRoot = null;
        _refs = null;
        _allCommits = [];
        _layout = CommitGraphLayout.Empty;
        _defaultScope = GitCliRepository.AllScope;
        _currentScope = GitCliRepository.AllScope;
        _pendingTreeSelection = null;

        _suppressSelection = true;
        try
        {
            _rows.Clear();
            CommitsGrid.SelectedIndex = -1;
        }
        finally
        {
            _suppressSelection = false;
        }

        _nodesByScope.Clear();
        _suppressTreeSelection = true;
        try
        {
            _treeRoots.Clear();
        }
        finally
        {
            _suppressTreeSelection = false;
        }

        RepoPathText.Text = string.IsNullOrWhiteSpace(path) ? "未打开仓库" : path;
        ScopeTitle.Text = "分支/标记: 正在打开…";
        SummaryText.Text = "";
        DetailSubject.Text = "未选择提交";
        DetailSubject.ToolTip = null;
        DetailMeta.Text = "";
        DetailMeta.ToolTip = null;
        DetailBody.Text = "";
        DetailBody.Visibility = Visibility.Collapsed;
        EmptyHint.Text = "正在读取仓库…";
        EmptyHint.Visibility = Visibility.Visible;

        RepositoryChanged?.Invoke(this, null);
        SelectedCommitChanged?.Invoke(this, null);

        try
        {
            (string root, GitRepositoryRefs refs) loaded = await Task.Run(() =>
            {
                string rootPath = GitCliRepository.GetRoot(path);
                GitRepositoryRefs repositoryRefs = GitCliRepository.GetRefs(rootPath);
                return (rootPath, repositoryRefs);
            });

            if (version != _loadVersion)
            {
                return false;
            }

            _repoRoot = loaded.root;
            _refs = loaded.refs;
            _defaultScope = ResolveDefaultScope(_refs);
            _currentScope = _defaultScope;
            RepoPathText.Text = _repoRoot;
            PopulateRefTree(_refs);
            UpdateScopeTitle();
            QueueTreeSelectionForScope(_currentScope);
            if (!await LoadCommitsAsync(_currentScope, version, null) || version != _loadVersion)
                return false;
            RepositoryChanged?.Invoke(this, _repoRoot);
            return version == _loadVersion;
        }
        catch (Exception ex) when (ex is GitRepositoryException or IOException or UnauthorizedAccessException)
        {
            if (version != _loadVersion)
            {
                return false;
            }

            ShowError(ex.Message);
            return false;
        }
    }

    /// <summary>重新读取引用与提交历史，尽量保留当前作用域与选中提交。</summary>
    public async Task RefreshAsync()
    {
        if (_repoRoot is null || _refs is null)
        {
            return;
        }

        string root = _repoRoot;
        string previousScope = _currentScope;
        string? selectedSha = GetSelectedSha();
        int version = ++_loadVersion;
        SummaryText.Text = "正在刷新…";

        try
        {
            GitRepositoryRefs refs = await Task.Run(() => GitCliRepository.GetRefs(root));
            if (version != _loadVersion)
            {
                return;
            }

            _refs = refs;
            _defaultScope = ResolveDefaultScope(refs);
            string targetScope = ResolveScopeAfterRefresh(previousScope, refs);
            _currentScope = targetScope;
            PopulateRefTree(refs);
            UpdateScopeTitle();
            QueueTreeSelectionForScope(targetScope);
            if (await LoadCommitsAsync(targetScope, version, selectedSha) && version == _loadVersion)
                RepositoryChanged?.Invoke(this, _repoRoot);
        }
        catch (GitRepositoryException ex)
        {
            if (version != _loadVersion)
            {
                return;
            }

            ShowError(ex.Message);
        }
    }

    private static string ResolveDefaultScope(GitRepositoryRefs refs)
    {
        if (!string.IsNullOrEmpty(refs.CurrentBranch))
        {
            string fullName = "refs/heads/" + refs.CurrentBranch;
            foreach (RefInfo info in refs.Refs)
            {
                if (info.Kind == GitRefKind.LocalBranch && string.Equals(info.FullName, fullName, StringComparison.Ordinal))
                {
                    return fullName;
                }
            }
        }

        return GitCliRepository.AllScope;
    }

    private string ResolveScopeAfterRefresh(string preferredScope, GitRepositoryRefs refs)
    {
        if (string.Equals(preferredScope, GitCliRepository.AllScope, StringComparison.Ordinal))
        {
            return GitCliRepository.AllScope;
        }

        foreach (RefInfo info in refs.Refs)
        {
            if (string.Equals(info.FullName, preferredScope, StringComparison.Ordinal))
            {
                return preferredScope;
            }
        }

        return _defaultScope;
    }

    private async Task<bool> LoadCommitsAsync(string scope, int version, string? selectSha)
    {
        string root = _repoRoot!;
        GitRepositoryRefs refs = _refs!;

        try
        {
            IReadOnlyList<CommitInfo> commits = await Task.Run(() => GitCliRepository.GetCommits(root, scope, refs));
            if (version != _loadVersion)
            {
                return false;
            }

            _allCommits = commits;
            ApplyFilter(selectSha);
            return true;
        }
        catch (GitRepositoryException ex)
        {
            if (version != _loadVersion)
            {
                return false;
            }

            ShowError(ex.Message);
            return false;
        }
    }

    /// <summary>切换作用域（<see cref="GitCliRepository.AllScope"/> 或完整引用名），并重新加载提交历史。</summary>
    public async Task SelectScopeAsync(string scope)
    {
        if (_repoRoot is null || _refs is null)
        {
            return;
        }

        int version = ++_loadVersion;
        _currentScope = scope;
        UpdateScopeTitle();
        QueueTreeSelectionForScope(scope);
        SummaryText.Text = "正在读取…";
        await LoadCommitsAsync(scope, version, null);
    }

    /// <summary>立即应用筛选文本（跳过输入防抖）；传 null 或空串表示清除筛选。</summary>
    public void SetFilter(string? text)
    {
        string value = text ?? "";
        if (!string.Equals(FilterBox.Text, value, StringComparison.Ordinal))
        {
            FilterBox.Text = value;
        }

        _filterTimer.Stop();
        if (_repoRoot is not null)
        {
            ApplyFilter(GetSelectedSha());
        }
    }

    /// <summary>选中指定行并滚动到可见位置。</summary>
    public bool SelectRow(int index, bool scrollIntoView = true)
    {
        if (index < 0 || index >= _rows.Count)
        {
            return false;
        }

        CommitRow row = _rows[index];
        if (!ReferenceEquals(CommitsGrid.SelectedItem, row))
        {
            _suppressSelection = true;
            try
            {
                CommitsGrid.SelectedIndex = index;
            }
            finally
            {
                _suppressSelection = false;
            }

            UpdateDetails(row);
            SelectedCommitChanged?.Invoke(this, row.Commit);
        }

        if (scrollIntoView)
        {
            CommitsGrid.ScrollIntoView(row);
        }

        return true;
    }

    /// <summary>按完整 SHA 选中某一行；找不到时返回 false。</summary>
    public bool SelectCommit(string sha, bool scrollIntoView = true)
    {
        if (string.IsNullOrEmpty(sha))
        {
            return false;
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            if (string.Equals(_rows[i].Commit.Sha, sha, StringComparison.Ordinal))
            {
                return SelectRow(i, scrollIntoView);
            }
        }

        return false;
    }

    private void ApplyFilter(string? selectSha)
    {
        string query = FilterBox.Text.Trim();
        IReadOnlyList<CommitInfo> filtered = query.Length == 0
            ? _allCommits
            : CommitHistoryFilter.Filter(_allCommits, commit => Matches(commit, query));

        CommitGraphLayout layout;
        try
        {
            layout = CommitGraphLayoutEngine.Build(filtered);
        }
        catch (ArgumentException ex)
        {
            ShowError("布局失败：" + ex.Message);
            return;
        }

        _layout = layout;
        _suppressSelection = true;
        try
        {
            _rows.Clear();
            for (int i = 0; i < filtered.Count; i++)
            {
                _rows.Add(new CommitRow(filtered[i], layout.Rows[i], i));
            }

            int targetIndex = -1;
            if (_rows.Count > 0)
            {
                targetIndex = 0;
                if (!string.IsNullOrEmpty(selectSha))
                {
                    for (int i = 0; i < _rows.Count; i++)
                    {
                        if (string.Equals(_rows[i].Commit.Sha, selectSha, StringComparison.Ordinal))
                        {
                            targetIndex = i;
                            break;
                        }
                    }
                }
            }

            CommitsGrid.SelectedIndex = targetIndex;
        }
        finally
        {
            _suppressSelection = false;
        }

        CommitsGrid.Columns[1].Width = new DataGridLength(CommitGraphMetrics.GetColumnWidth(layout.MaxLanes));

        string laneText = layout.MaxLanes > 0 ? " · 最多 " + layout.MaxLanes + " 条泳道" : "";
        SummaryText.Text = query.Length == 0
            ? _rows.Count + " 个提交" + laneText
            : _rows.Count + " / " + _allCommits.Count + " 个提交" + laneText;

        if (_repoRoot is null)
        {
            EmptyHint.Visibility = Visibility.Visible;
        }
        else if (_rows.Count == 0)
        {
            EmptyHint.Text = _allCommits.Count == 0 ? "该范围内没有任何提交。" : "没有符合筛选条件的提交。";
            EmptyHint.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyHint.Visibility = Visibility.Collapsed;
        }

        CommitRow? selectedRow = CommitsGrid.SelectedItem as CommitRow;
        UpdateDetails(selectedRow);
        SelectedCommitChanged?.Invoke(this, selectedRow?.Commit);

        if (selectedRow is not null)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (ReferenceEquals(CommitsGrid.SelectedItem, selectedRow))
                {
                    CommitsGrid.ScrollIntoView(selectedRow);
                }
            }));
        }
    }

    private static bool Matches(CommitInfo commit, string query)
    {
        if (commit.Subject.Contains(query, StringComparison.OrdinalIgnoreCase)
            || commit.Body.Contains(query, StringComparison.OrdinalIgnoreCase)
            || commit.Author.Contains(query, StringComparison.OrdinalIgnoreCase)
            || commit.AuthorEmail.Contains(query, StringComparison.OrdinalIgnoreCase)
            || commit.Sha.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (CommitRef commitRef in commit.Refs)
        {
            if (commitRef.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void ShowError(string message)
    {
        _allCommits = [];
        _layout = CommitGraphLayout.Empty;

        _suppressSelection = true;
        try
        {
            _rows.Clear();
            CommitsGrid.SelectedIndex = -1;
        }
        finally
        {
            _suppressSelection = false;
        }

        CommitsGrid.Columns[1].Width = new DataGridLength(120);
        SummaryText.Text = "";
        ScopeTitle.Text = _repoRoot is null ? "分支/标记: 无法打开仓库" : "分支/标记: 读取失败";
        EmptyHint.Text = message;
        EmptyHint.Visibility = Visibility.Visible;
        UpdateDetails(null);
        SelectedCommitChanged?.Invoke(this, null);
    }

    private void UpdateDetails(CommitRow? row)
    {
        if (row is null)
        {
            DetailSubject.Text = "未选择提交";
            DetailSubject.ToolTip = null;
            DetailMeta.Text = "";
            DetailMeta.ToolTip = null;
            DetailBody.Text = "";
            DetailBody.Visibility = Visibility.Collapsed;
            return;
        }

        CommitInfo commit = row.Commit;
        DetailSubject.Text = commit.Subject;
        DetailSubject.ToolTip = commit.Subject;

        string emailText = string.IsNullOrEmpty(commit.AuthorEmail) ? "" : " <" + commit.AuthorEmail + ">";
        string parentsText = commit.Parents.Count == 0
            ? ""
            : " · 父提交 " + string.Join(", ", commit.Parents.Select(Shorten));
        string refsText = commit.Refs.Count == 0
            ? ""
            : " · 引用 " + string.Join(", ", commit.Refs.Select(static item => item.Name));
        string meta = "提交 " + commit.Sha + " · 作者 " + commit.Author + emailText + " · 提交时间 " + row.DateText + parentsText + refsText;
        DetailMeta.Text = meta;
        DetailMeta.ToolTip = meta;

        DetailBody.Text = commit.Body;
        DetailBody.Visibility = commit.Body.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string Shorten(string sha)
    {
        return sha.Length <= 7 ? sha : sha[..7];
    }

    private void PopulateRefTree(GitRepositoryRefs refs)
    {
        _nodesByScope.Clear();

        var root = new RefTreeNode
        {
            Title = "全部分支",
            FullName = GitCliRepository.AllScope,
            Scope = GitCliRepository.AllScope,
            IsExpanded = true
        };
        _nodesByScope[GitCliRepository.AllScope] = root;

        AddGroup(root, refs.Refs, GitRefKind.LocalBranch, "本地分支");
        AddGroup(root, refs.Refs, GitRefKind.RemoteBranch, "远程分支");
        AddGroup(root, refs.Refs, GitRefKind.Tag, "标记");

        _pendingTreeSelection = null;
        _suppressTreeSelection = true;
        try
        {
            _treeRoots.Clear();
            _treeRoots.Add(root);
        }
        finally
        {
            _suppressTreeSelection = false;
        }
    }

    private void AddGroup(RefTreeNode root, IReadOnlyList<RefInfo> refs, GitRefKind kind, string label)
    {
        var members = new List<RefInfo>();
        foreach (RefInfo info in refs)
        {
            if (info.Kind == kind)
            {
                members.Add(info);
            }
        }

        if (members.Count == 0)
        {
            return;
        }

        var group = new RefTreeNode
        {
            Title = label + " (" + members.Count + ")",
            IsExpanded = true
        };

        foreach (RefInfo info in members)
        {
            var node = new RefTreeNode
            {
                Title = info.DisplayName,
                Scope = info.FullName,
                FullName = info.FullName,
                IsCurrent = info.IsCurrent
            };
            group.Children.Add(node);
            _nodesByScope[info.FullName] = node;
        }

        root.Children.Add(group);
    }

    private void QueueTreeSelectionForScope(string scope)
    {
        if (_nodesByScope.TryGetValue(scope, out RefTreeNode? node))
        {
            _pendingTreeSelection = node;
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(ApplyPendingTreeSelection));
        }
    }

    private void ApplyPendingTreeSelection()
    {
        RefTreeNode? target = _pendingTreeSelection;
        if (target is null)
        {
            return;
        }

        RefsTree.UpdateLayout();
        TreeViewItem? container = FindContainer(RefsTree, target);
        if (container is null)
        {
            return; // 尚未生成容器，等下次 Loaded / 布局完成后再试
        }

        _pendingTreeSelection = null;
        _suppressTreeSelection = true;
        try
        {
            container.IsSelected = true;
        }
        finally
        {
            _suppressTreeSelection = false;
        }
    }

    private static TreeViewItem? FindContainer(ItemsControl parent, RefTreeNode target)
    {
        foreach (object item in parent.Items)
        {
            if (item is not RefTreeNode node)
            {
                continue;
            }

            TreeViewItem? container = parent.ItemContainerGenerator.ContainerFromItem(item) as TreeViewItem;
            if (ReferenceEquals(node, target))
            {
                return container;
            }

            if (container is null || node.Children.Count == 0)
            {
                continue;
            }

            if (!container.IsExpanded)
            {
                container.IsExpanded = true;
            }

            container.ApplyTemplate();
            container.UpdateLayout();
            TreeViewItem? found = FindContainer(container, target);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private void UpdateScopeTitle()
    {
        if (_repoRoot is null)
        {
            ScopeTitle.Text = "分支/标记: 未打开仓库";
            return;
        }

        string title = _nodesByScope.TryGetValue(_currentScope, out RefTreeNode? node)
            ? node.Title
            : _currentScope;
        ScopeTitle.Text = "分支/标记: " + title;
    }

    private string? GetSelectedSha()
    {
        return (CommitsGrid.SelectedItem as CommitRow)?.Commit.Sha;
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        _ = OpenFromDialogAsync();
    }

    private async Task OpenFromDialogAsync()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "打开 Git 仓库",
            Multiselect = false
        };

        if (!string.IsNullOrEmpty(_repoRoot) && Directory.Exists(_repoRoot))
        {
            dialog.InitialDirectory = _repoRoot;
        }

        Window? owner = Window.GetWindow(this);
        bool? result = owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        if (result == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            await OpenRepositoryAsync(dialog.FolderName);
        }
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        await RefreshAsync();
    }

    private void OnFilterTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }

        _filterTimer.Stop();
        if (_repoRoot is not null)
        {
            _filterTimer.Start();
        }
    }

    private void OnFilterTimerTick(object? sender, EventArgs e)
    {
        _filterTimer.Stop();
        ApplyFilter(GetSelectedSha());
    }

    private void ApplyFilterNow()
    {
        _filterTimer.Stop();
        if (_repoRoot is not null)
        {
            ApplyFilter(GetSelectedSha());
        }
    }

    private void ClearFilterText()
    {
        SetFilter(null);
    }

    private void OnFilterKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (FilterBox.Text.Length > 0)
            {
                SetFilter(null);
            }
            else
            {
                CommitsGrid.Focus();
            }
        }
    }

    private void OnRefSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (_suppressTreeSelection || !_ready)
        {
            return;
        }

        if (e.NewValue is not RefTreeNode node || _repoRoot is null || _refs is null)
        {
            return;
        }

        if (node.Scope is null)
        {
            // 分组节点本身不加载数据，把选中态还给当前作用域节点。
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => QueueTreeSelectionForScope(_currentScope)));
            return;
        }

        if (string.Equals(node.Scope, _currentScope, StringComparison.Ordinal))
        {
            return;
        }

        _ = SelectScopeAsync(node.Scope);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection)
        {
            return;
        }

        CommitRow? row = CommitsGrid.SelectedItem as CommitRow;
        UpdateDetails(row);
        SelectedCommitChanged?.Invoke(this, row?.Commit);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        if (e.Key == Key.F5)
        {
            e.Handled = true;
            _ = RefreshAsync();
        }
        else if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            FilterBox.Focus();
            FilterBox.SelectAll();
        }
    }
}
