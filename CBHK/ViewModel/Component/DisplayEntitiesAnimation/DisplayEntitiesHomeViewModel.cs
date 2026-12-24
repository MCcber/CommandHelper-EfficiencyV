using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Prism.Navigation.Regions;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>
/// 展示实体生成器首页（Prism 区域导航 HomeView）的视图模型：
/// 扫描 Templates\DisplayEntities\Solutions 下的 .mcsln 解决方案，提供创建、导入、筛选、排序、收藏、重命名、创建副本、运行检查、移除缺失项与移除。
/// </summary>
public sealed partial class DisplayEntitiesHomeViewModel : DisplayEntitiesThemeViewModel
{
    private readonly DisplayEntitiesNavigation navigation;
    private readonly DisplayEntitiesSolutionCatalog catalog;
    private readonly IDisplayEntitiesSolutionWorkspace solutionWorkspace;
    private readonly IDisplayEntitiesDialogService dialogs;

    /// <summary>当前筛选与排序后显示在列表里的解决方案卡片。</summary>
    public ObservableCollection<DisplayEntitiesSolutionCard> Solutions { get; } = [];

    [ObservableProperty]
    private string searchText = string.Empty;

    /// <summary>当前排序方式。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortButtonText))]
    private DisplayEntitiesSolutionSort sort = DisplayEntitiesSolutionSort.ModifiedDescending;

    [ObservableProperty]
    private DisplayEntitiesSolutionCard selectedSolution;

    [ObservableProperty]
    private string statusMessage = "就绪";

    [ObservableProperty]
    private string footerInfo = string.Empty;

    public bool HasSelection => SelectedSolution is not null;

    public string SortButtonText => Sort.GetLabel();

    public DisplayEntitiesHomeViewModel(
        IRegionManager regionManager,
        DisplayEntitiesSolutionCatalog catalog,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace,
        IDisplayEntitiesDialogService dialogs)
    {
        navigation = new(regionManager);
        this.catalog = catalog;
        this.solutionWorkspace = solutionWorkspace;
        this.dialogs = dialogs;
    }

    /// <summary>视图加载时开始跟踪主题并重新扫描解决方案目录。</summary>
    public override void OnViewLoaded()
    {
        base.OnViewLoaded();
        Refresh();
    }

    partial void OnSearchTextChanged(string value)
    {
        ApplyFilterAndSort();
    }

    partial void OnSortChanged(DisplayEntitiesSolutionSort value)
    {
        ApplyFilterAndSort();
    }

    partial void OnSelectedSolutionChanged(DisplayEntitiesSolutionCard value)
    {
        OnPropertyChanged(nameof(HasSelection));
    }

    /// <summary>重新扫描解决方案目录，重建卡片列表并刷新状态栏。</summary>
    public void Refresh()
    {
        int skipped = catalog.Scan();
        ApplyFilterAndSort();
        StatusMessage = skipped > 0
            ? $"已扫描：{catalog.Count} 个解决方案，跳过 {skipped} 个无效文件"
            : $"已扫描：{catalog.Count} 个解决方案";
    }

    /// <summary>扫描按钮：重新扫描解决方案目录。</summary>
    [RelayCommand]
    private void Scan()
    {
        Refresh();
    }

    /// <summary>排序菜单项：参数为排序方式枚举。</summary>
    [RelayCommand]
    private void SetSort(DisplayEntitiesSolutionSort sort)
    {
        Sort = sort;
    }

    /// <summary>创建解决方案：弹出输入框，校验通过后创建并进入编辑页。</summary>
    [RelayCommand]
    private void CreateSolution()
    {
        string name = dialogs.Prompt("创建解决方案", "请输入解决方案名称：", "新解决方案", ValidateNewSolutionName);
        if (name is not null)
        {
            CreateAndOpenSolution(name);
        }
    }

    /// <summary>导入按钮：选择外部 .mcsln，在 Solutions 下新建文件夹并复制可读取的场景。</summary>
    [RelayCommand]
    private void ImportSolution()
    {
        string sourcePath = dialogs.PickSolutionFile("导入解决方案");
        if (sourcePath is null)
        {
            return;
        }
        DisplayEntitiesSolution imported = solutionWorkspace.ImportSolution(sourcePath, out string error, out List<string> skippedScenes);
        if (imported is null)
        {
            StatusMessage = error ?? "导入失败";
            dialogs.ShowMessage("导入解决方案", StatusMessage);
            return;
        }
        SearchText = string.Empty;
        Refresh();
        SelectedSolution = FindCard(imported.FilePath);
        if (skippedScenes.Count == 0)
        {
            StatusMessage = $"已导入解决方案：{imported.Name}（{imported.Scenes.Count} 个场景）";
            return;
        }
        StatusMessage = $"已导入解决方案：{imported.Name}（{imported.Scenes.Count} 个场景，跳过 {skippedScenes.Count} 个缺失或无效场景）";
        List<string> skippedLines = skippedScenes.Select(item => $"• {item}").ToList();
        string message = $"已导入解决方案“{imported.Name}”，以下 {skippedScenes.Count} 个场景未复制：{Environment.NewLine}{Environment.NewLine}{string.Join(Environment.NewLine, skippedLines)}{Environment.NewLine}{Environment.NewLine}其余场景已复制，跳过的条目未写入解决方案清单。";
        dialogs.ShowMessage("导入解决方案", message);
    }

    private void ApplyFilterAndSort()
    {
        string selectedPath = SelectedSolution?.FilePath;
        Solutions.Clear();
        foreach (DisplayEntitiesSolutionCard card in catalog.Query(SearchText, Sort))
        {
            Solutions.Add(card);
        }
        SelectedSolution = FindCard(selectedPath);
        FooterInfo = Solutions.Count == catalog.Count
            ? $"共 {catalog.Count} 个解决方案"
            : $"筛选出 {Solutions.Count} 个，共 {catalog.Count} 个解决方案";
    }

    private DisplayEntitiesSolutionCard FindCard(string path) => path is null ? null
        : Solutions.FirstOrDefault(card => string.Equals(card.FilePath, path, StringComparison.OrdinalIgnoreCase));

    /// <summary>校验新建解决方案名称；合法返回 null，否则返回中文错误说明。</summary>
    public string ValidateNewSolutionName(string input)
    {
        return solutionWorkspace.ValidateSolutionName(input);
    }

    /// <summary>创建空 .mcsln 解决方案并立即通过区域导航进入编辑页。</summary>
    public void CreateAndOpenSolution(string input)
    {
        try
        {
            DisplayEntitiesSolution solution = solutionWorkspace.CreateSolution(input);
            SearchText = string.Empty;
            Refresh();
            DisplayEntitiesSolutionCard card = FindCard(solution.FilePath);
            if (card is null)
            {
                StatusMessage = "创建解决方案失败：无法找到新建文件";
                return;
            }
            SelectedSolution = card;
            StatusMessage = $"已创建解决方案：{solution.Name}";
            OpenSolution(card);
        }
        catch (Exception ex)
        {
            StatusMessage = $"创建解决方案失败：{ex.Message}";
        }
    }

    /// <summary>打开当前选中的解决方案。</summary>
    /// <summary>在编辑页中打开当前选中的解决方案。</summary>
    [RelayCommand]
    public void OpenSelectedSolution()
    {
        OpenSolution(SelectedSolution);
    }

    /// <summary>通过 Prism 区域导航进入编辑页，并把解决方案文件路径作为导航参数传入。</summary>
    [RelayCommand]
    public void OpenSolution(DisplayEntitiesSolutionCard card)
    {
        if (card is null)
        {
            return;
        }
        if (!File.Exists(card.FilePath))
        {
            Refresh();
            StatusMessage = "无法打开解决方案：文件不存在";
            return;
        }
        navigation.OpenEditor(card.FilePath, error => StatusMessage = $"无法打开编辑器：{error}");
    }

    /// <summary>切换收藏并写入 %LOCALAPPDATA%\CBHK\DisplayEntitiesAnimation\home.json。</summary>
    [RelayCommand]
    public void ToggleFavorite(DisplayEntitiesSolutionCard card)
    {
        if (card is null)
        {
            return;
        }
        string error = catalog.ToggleFavorite(card);
        if (error is not null)
        {
            StatusMessage = $"收藏保存失败：{error}";
            dialogs.ShowMessage("收藏", $"无法保存收藏设置：{error}");
            return;
        }
        StatusMessage = card.IsFavorite ? $"已添加到收藏：{card.Name}" : $"已取消收藏：{card.Name}";
    }

    /// <summary>校验重命名后的解决方案文件名；合法返回 null，否则返回中文错误说明。</summary>
    public string ValidateRenameSolutionName(string input)
    {
        DisplayEntitiesSolutionCard card = SelectedSolution;
        if (card is null)
        {
            return "未选择解决方案";
        }
        return catalog.ValidateRename(card, input);
    }

    /// <summary>重命名按钮：弹出输入框，校验通过后重命名选中的解决方案。</summary>
    [RelayCommand]
    private void RenameSolution()
    {
        DisplayEntitiesSolutionCard card = SelectedSolution;
        if (card is null)
        {
            return;
        }
        string name = dialogs.Prompt("重命名解决方案", "请输入新的名称：", card.Name, ValidateRenameSolutionName);
        if (name is not null)
        {
            RenameSelectedSolution(name);
        }
    }

    /// <summary>重命名 .mcsln 文件并同步 name 字段、收藏路径与卡片。</summary>
    public void RenameSelectedSolution(string input)
    {
        DisplayEntitiesSolutionCard card = SelectedSolution;
        if (card is null)
        {
            return;
        }
        string error = catalog.TryRename(card, input, out string favoriteWarning);
        if (error is not null)
        {
            StatusMessage = $"重命名失败：{error}";
            return;
        }
        Refresh();
        SelectedSolution = FindCard(card.Solution.FilePath);
        StatusMessage = string.IsNullOrEmpty(favoriteWarning)
            ? $"已重命名解决方案：{card.Solution.Name}"
            : $"已重命名解决方案：{card.Solution.Name}（{favoriteWarning}）";
    }

    /// <summary>创建副本：新文件夹内深拷贝 .mcsln 与引用场景并重写相对路径。</summary>
    [RelayCommand]
    private void DuplicateSelectedSolution()
    {
        DisplayEntitiesSolutionCard card = SelectedSolution;
        if (card is null)
        {
            return;
        }
        DisplayEntitiesSolution copy = solutionWorkspace.DuplicateSolution(card.Solution, out string error);
        if (copy is null)
        {
            StatusMessage = error ?? "创建副本失败";
            return;
        }
        string name = copy.Name;
        Refresh();
        SelectedSolution = FindCard(copy.FilePath);
        StatusMessage = $"已创建副本：{name}";
    }

    /// <summary>移除按钮：弹出确认框，确认后移除选中的解决方案。</summary>
    [RelayCommand]
    private void RemoveSolution()
    {
        DisplayEntitiesSolutionCard card = SelectedSolution;
        if (card is null)
        {
            return;
        }
        if (dialogs.Confirm("移除", $"确定要移除解决方案“{card.Name}”吗？仅删除 .mcsln 文件，引用的场景文件会保留。", "移除"))
        {
            RemoveSelectedSolution();
        }
    }

    /// <summary>移除解决方案：仅删除 .mcsln 文件并清理收藏，引用的场景文件保留。</summary>
    public void RemoveSelectedSolution()
    {
        DisplayEntitiesSolutionCard card = SelectedSolution;
        if (card is null)
        {
            return;
        }
        string name = card.Name;
        string error = catalog.Remove(card, out string favoriteWarning);
        if (error is not null)
        {
            StatusMessage = $"移除解决方案失败：{error}";
            return;
        }
        Refresh();
        StatusMessage = string.IsNullOrEmpty(favoriteWarning)
            ? $"已移除解决方案：{name}（场景文件已保留）"
            : $"已移除解决方案：{name}（场景文件已保留，{favoriteWarning}）";
    }

    /// <summary>运行按钮：从磁盘读取选中的 .mcsln，检查场景引用与节点结构并汇总报告。</summary>
    [RelayCommand]
    private void RunSelectedSolution()
    {
        DisplayEntitiesSolutionCard card = SelectedSolution;
        if (card is null)
        {
            return;
        }
        if (!File.Exists(card.FilePath))
        {
            Refresh();
            StatusMessage = "运行检查失败：解决方案文件不存在";
            dialogs.ShowMessage("运行检查", "解决方案文件不存在。");
            return;
        }
        if (!solutionWorkspace.TryLoadSolution(card.FilePath, out DisplayEntitiesSolution solution, out string error))
        {
            StatusMessage = $"运行检查失败：{error}";
            dialogs.ShowMessage("运行检查", $"无法读取解决方案：{error}");
            return;
        }
        DisplayEntitiesSolutionValidationReport report = DisplayEntitiesSolutionValidator.Validate(solution);
        if (!report.HasIssues)
        {
            dialogs.ShowMessage("运行检查", $"解决方案“{solution.Name}”检查通过：{report.SceneCount} 个场景，{report.NodeCount} 个节点。");
            StatusMessage = $"运行检查通过：{report.SceneCount} 个场景，{report.NodeCount} 个节点";
            return;
        }
        int issueCount = report.Issues.Count;
        string message = $"发现 {issueCount} 个问题（可读取 {report.SceneCount} 个场景，{report.NodeCount} 个节点）：{Environment.NewLine}{Environment.NewLine}{FormatIssueList(report.Issues)}";
        dialogs.ShowMessage("运行检查", message);
        StatusMessage = $"运行检查完成：发现 {issueCount} 个问题";
    }

    /// <summary>移除缺失项按钮：确认后从选中方案的 .mcsln 中移除缺失或无法解析的场景引用，不删除磁盘文件；当前无法读取的场景保留并在弹窗说明。</summary>
    [RelayCommand]
    private void RemoveMissingItems()
    {
        DisplayEntitiesSolutionCard card = SelectedSolution;
        if (card is null)
        {
            return;
        }
        if (!File.Exists(card.FilePath))
        {
            Refresh();
            StatusMessage = "移除缺失项失败：解决方案文件不存在";
            dialogs.ShowMessage("移除缺失项", "解决方案文件不存在。");
            return;
        }
        if (!solutionWorkspace.TryLoadSolution(card.FilePath, out DisplayEntitiesSolution solution, out string error))
        {
            StatusMessage = $"移除缺失项失败：{error}";
            dialogs.ShowMessage("移除缺失项", $"无法读取解决方案：{error}");
            return;
        }
        DisplayEntitiesSolutionValidationReport report = DisplayEntitiesSolutionValidator.Validate(solution);
        if (!report.HasIssues)
        {
            dialogs.ShowMessage("移除缺失项", "所选解决方案没有缺失或无效的场景引用。");
            StatusMessage = $"没有需要移除的缺失项：{card.Name}";
            return;
        }
        List<DisplayEntitiesSceneIssue> removable = report.Issues.Where(issue => issue.CanRemove).ToList();
        List<DisplayEntitiesSceneIssue> unreadable = report.Issues.Where(issue => !issue.CanRemove).ToList();
        if (removable.Count == 0)
        {
            string blockedMessage = $"以下 {unreadable.Count} 个场景当前无法读取，未移除任何条目（可稍后重试）：{Environment.NewLine}{Environment.NewLine}{FormatIssueList(unreadable)}";
            dialogs.ShowMessage("移除缺失项", blockedMessage);
            StatusMessage = $"没有可移除的缺失项：{card.Name}（{unreadable.Count} 个场景暂时无法读取）";
            return;
        }
        string message = $"以下场景引用缺失或无效，确定从解决方案“{solution.Name}”中移除吗？仅删除清单条目，不删除磁盘文件。{Environment.NewLine}{Environment.NewLine}{FormatIssueList(removable)}";
        if (unreadable.Count > 0)
        {
            message += $"{Environment.NewLine}{Environment.NewLine}另有 {unreadable.Count} 个场景当前无法读取，将保留在清单中。";
        }
        if (!dialogs.Confirm("移除缺失项", message, "移除"))
        {
            return;
        }
        HashSet<int> removeIndexes = new(removable.Select(issue => issue.EntryIndex));
        List<string> keptScenes = [];
        for (int index = 0; index < solution.Scenes.Count; index++)
        {
            if (!removeIndexes.Contains(index))
            {
                keptScenes.Add(solution.Scenes[index]);
            }
        }
        int removedCount = solution.Scenes.Count - keptScenes.Count;
        solution.Scenes.Clear();
        solution.Scenes.AddRange(keptScenes);
        try
        {
            solutionWorkspace.SaveSolution(solution);
        }
        catch (Exception ex)
        {
            StatusMessage = $"移除缺失项失败：{ex.Message}";
            dialogs.ShowMessage("移除缺失项", $"保存失败：{ex.Message}");
            return;
        }
        string name = solution.Name;
        Refresh();
        SelectedSolution = FindCard(card.FilePath);
        StatusMessage = unreadable.Count == 0
            ? $"已移除 {removedCount} 个缺失项：{name}"
            : $"已移除 {removedCount} 个缺失项：{name}（保留 {unreadable.Count} 个暂时无法读取的场景）";
    }

    /// <summary>把检查问题格式化为展示行。</summary>
    private static List<string> CreateIssueLines(IReadOnlyList<DisplayEntitiesSceneIssue> issues)
    {
        List<string> lines = [];
        foreach (DisplayEntitiesSceneIssue issue in issues)
        {
            string relative = string.IsNullOrWhiteSpace(issue.RelativePath) ? "（空路径）" : issue.RelativePath;
            lines.Add($"• {relative}：{issue.Message}");
        }
        return lines;
    }

    /// <summary>把检查问题完整格式化为多行文本，由可滚动弹窗展示。</summary>
    private static string FormatIssueList(IReadOnlyList<DisplayEntitiesSceneIssue> issues)
    {
        return string.Join(Environment.NewLine, CreateIssueLines(issues));
    }

    /// <summary>管理标签按钮：打开标签编辑窗口，保存成功后刷新标签与状态栏。</summary>
    [RelayCommand]
    private void ManageTags(DisplayEntitiesSolutionCard card)
    {
        if (card is null)
        {
            return;
        }
        DisplayEntitiesTagEditorViewModel editor = CreateTagEditorViewModel(card);
        if (dialogs.ShowTagEditor(editor))
        {
            OnTagsSaved(card);
        }
    }

    /// <summary>为指定方案卡片创建标签编辑窗口的视图模型，标签保存复用解决方案工作区。</summary>
    public DisplayEntitiesTagEditorViewModel CreateTagEditorViewModel(DisplayEntitiesSolutionCard card)
    {
        return new(card, solutionWorkspace);
    }

    public void OnTagsSaved(DisplayEntitiesSolutionCard card)
    {
        ApplyFilterAndSort();
        StatusMessage = $"已保存标签：{card.Name}";
    }

}
