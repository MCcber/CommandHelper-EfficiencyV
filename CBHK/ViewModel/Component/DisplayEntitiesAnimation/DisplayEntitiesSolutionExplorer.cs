using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>在当前解决方案内操作动画场景，同步清单、文件树与打开的页签。</summary>
public sealed partial class DisplayEntitiesSolutionExplorer : ObservableObject
{
    private readonly Action<string> report;
    private readonly DisplayEntitiesSceneTabs tabs;
    private readonly IDisplayEntitiesSolutionWorkspace solutionWorkspace;
    private readonly IDisplayEntitiesSceneWorkspace sceneWorkspace;
    private readonly IDisplayEntitiesIconProvider icons;
    private readonly IDisplayEntitiesDialogService dialogs;

    public DisplayEntitiesFileTree Tree { get; }
    public DisplayEntitiesSolution ActiveSolution { get; private set; }
    public bool HasActiveSolution => ActiveSolution is not null;

    private string SolutionDirectory => ActiveSolution?.DirectoryPath;

    internal DisplayEntitiesSolutionExplorer(
        DisplayEntitiesSceneTabs tabs,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace,
        IDisplayEntitiesSceneWorkspace sceneWorkspace,
        IDisplayEntitiesIconProvider icons,
        IDisplayEntitiesDialogService dialogs,
        Action<string> report)
    {
        this.tabs = tabs;
        this.solutionWorkspace = solutionWorkspace;
        this.sceneWorkspace = sceneWorkspace;
        this.icons = icons;
        this.dialogs = dialogs;
        this.report = report;
        Tree = new(sceneWorkspace, icons, report);
    }

    internal void OpenSolutionFile(string filePath)
    {
        if (!solutionWorkspace.TryLoadSolution(filePath, out DisplayEntitiesSolution solution, out string error))
        {
            ResetSolution();
            report($"无法打开解决方案：{error}");
            return;
        }
        tabs.Clear();
        Tree.ContextFileNode = null;
        ActiveSolution = solution;
        NotifySolutionChanged();
        Tree.Refresh(solution);
        report($"已打开解决方案：{solution.Name}");
    }

    private void ResetSolution()
    {
        tabs.Clear();
        Tree.ContextFileNode = null;
        ActiveSolution = null;
        NotifySolutionChanged();
        Tree.Refresh(null);
    }

    private void NotifySolutionChanged()
    {
        OnPropertyChanged(nameof(ActiveSolution));
        OnPropertyChanged(nameof(HasActiveSolution));
        Create2DSceneCommand.NotifyCanExecuteChanged();
        CreateRootSceneCommand.NotifyCanExecuteChanged();
    }

    private string ContextDirectory => Tree.ContextFileNode switch
    {
        null => SolutionDirectory,
        { IsDirectory: true } folder => folder.FullPath,
        { } file => Path.GetDirectoryName(file.FullPath)
    };

    private bool CanCreateScene() => HasActiveSolution;

    /// <summary>场景树空状态按钮「新建2D场景」：在解决方案根目录新建文本展示实体场景并立即打开。</summary>
    [RelayCommand(CanExecute = nameof(CanCreateScene))]
    private void Create2DScene()
    {
        CreateRootScene(DisplayEntitiesSceneKind.Text);
    }

    /// <summary>场景树空状态按钮「新建3D场景」的二级菜单：在解决方案根目录新建方块 / 物品展示实体场景并立即打开。</summary>
    [RelayCommand(CanExecute = nameof(CanCreateScene))]
    private void CreateRootScene(DisplayEntitiesSceneKind kind)
    {
        if (kind == DisplayEntitiesSceneKind.Unknown || ActiveSolution is null)
        {
            return;
        }
        CreateSceneCore(ActiveSolution.DirectoryPath, kind, true);
    }

    /// <summary>在右键位置决定的目录里新建动画场景（空白处为解决方案目录，文件夹为自身，文件为其所在目录）。</summary>
    [RelayCommand]
    public void CreateScene(DisplayEntitiesSceneKind kind)
    {
        if (kind == DisplayEntitiesSceneKind.Unknown || ActiveSolution is null)
        {
            return;
        }
        CreateSceneCore(ContextDirectory, kind, false);
    }

    /// <summary>文件树中的左键双击：目录切换展开状态，场景文件在编辑页打开。</summary>
    [RelayCommand]
    private void ActivateFileNode(DisplayEntitiesFileNode node)
    {
        if (node is null)
        {
            return;
        }
        if (node.IsDirectory)
        {
            node.IsExpanded = !node.IsExpanded;
        }
        else
        {
            tabs.OpenSceneFile(node.FullPath);
        }
    }

    /// <summary>文件树中的左键单击：同步右键上下文节点。</summary>
    [RelayCommand]
    private void SetContextFileNode(DisplayEntitiesFileNode node)
    {
        Tree.ContextFileNode = node;
    }

    private void CreateSceneCore(string directory, DisplayEntitiesSceneKind kind, bool openTab)
    {
        if (ActiveSolution is null || string.IsNullOrEmpty(directory))
        {
            report("请先打开解决方案");
            return;
        }
        string filePath;
        try
        {
            filePath = sceneWorkspace.CreateSceneFile(directory, kind);
        }
        catch (Exception ex)
        {
            report($"新建场景失败：{ex.Message}");
            return;
        }
        DisplayEntitiesFileTransaction transaction = new();
        transaction.TrackCreatedFile(filePath);
        bool appended;
        try
        {
            appended = solutionWorkspace.AppendScene(ActiveSolution, filePath);
        }
        catch (Exception ex)
        {
            string rollbackError = transaction.Rollback();
            report($"保存解决方案失败：{ex.Message}" + (string.IsNullOrEmpty(rollbackError) ? string.Empty : $"；回滚失败：{rollbackError}"));
            return;
        }
        if (!appended)
        {
            string rollbackError = transaction.Rollback();
            report("保存解决方案失败：无法写入解决方案清单" + (string.IsNullOrEmpty(rollbackError) ? string.Empty : $"；回滚失败：{rollbackError}"));
            return;
        }
        string commitWarning = transaction.Commit();
        Tree.Refresh(ActiveSolution);
        if (openTab)
        {
            tabs.OpenSceneFile(filePath);
        }
        else
        {
            Tree.ExpandFolderInFileTree(directory);
        }
        report($"已新建场景：{Path.GetFileName(filePath)}" + (string.IsNullOrEmpty(commitWarning) ? string.Empty : $"；清理失败：{commitWarning}"));
    }

    /// <summary>添加现有场景菜单项：弹出文件选择对话框，把选中的 .mcscene 添加进当前解决方案。</summary>
    [RelayCommand]
    private void AddExistingScenes()
    {
        if (ActiveSolution is null)
        {
            report("请先打开解决方案");
            return;
        }
        IReadOnlyList<string> files = dialogs.PickSceneFiles("添加现有场景");
        if (files is null || files.Count == 0)
        {
            return;
        }
        AddExistingSceneFiles(files);
    }

    /// <summary>把外部 .mcscene 场景复制进当前解决方案目录并追加到 scenes 列表（重名时自动编号）。</summary>
    public void AddExistingSceneFiles(IEnumerable<string> filePaths)
    {
        if (ActiveSolution is null)
        {
            report("请先打开解决方案");
            return;
        }
        if (filePaths is null)
        {
            return;
        }
        string directory = SolutionDirectory;
        int added = 0;
        int skipped = 0;
        int failed = 0;
        List<string> warnings = [];
        foreach (string source in filePaths)
        {
            if (string.IsNullOrWhiteSpace(source) || !File.Exists(source))
            {
                skipped++;
                continue;
            }
            DisplayEntitiesFileTransaction transaction = new();
            try
            {
                string sourceFull = Path.GetFullPath(source);
                string target = Path.Combine(directory, Path.GetFileName(sourceFull));
                if (!DisplayEntitiesPathUtility.IsSamePath(sourceFull, target))
                {
                    target = DisplayEntitiesFileNaming.ResolveUniquePath(directory, Path.GetFileName(sourceFull));
                    File.Copy(sourceFull, target);
                    transaction.TrackCreatedFile(target);
                }
                if (!solutionWorkspace.AppendScene(ActiveSolution, target))
                {
                    transaction.Rollback();
                    failed++;
                    continue;
                }
                string warning = transaction.Commit();
                if (!string.IsNullOrEmpty(warning))
                {
                    warnings.Add(warning);
                }
                added++;
            }
            catch (Exception)
            {
                transaction.Rollback();
                failed++;
            }
        }
        Tree.Refresh(ActiveSolution);
        string message = $"已添加场景：{added} 个";
        if (skipped > 0)
        {
            message += $"，跳过 {skipped} 个";
        }
        if (failed > 0)
        {
            message += $"，失败 {failed} 个";
        }
        if (warnings.Count > 0)
        {
            message += $"；清理失败：{string.Join("；", warnings)}";
        }
        report(message);
    }

    [RelayCommand]
    public void CopyContextAbsolutePath()
    {
        string path = Tree.ContextFileNode?.FullPath ?? SolutionDirectory;
        if (string.IsNullOrEmpty(path))
        {
            report("复制绝对路径失败：没有可复制的路径");
            return;
        }
        try
        {
            Clipboard.SetText(path);
            report($"已复制绝对路径：{path}");
        }
        catch (Exception)
        {
            report("复制绝对路径失败：剪贴板不可用");
        }
    }

    /// <summary>重命名输入的校验：合法返回 null，否则返回对话框内显示的错误文字。</summary>
    public string ValidateRenameContextNode(string input)
    {
        DisplayEntitiesFileNode node = Tree.ContextFileNode;
        if (node is null)
        {
            return "没有可重命名的节点";
        }
        string name = node.IsDirectory ? (input ?? string.Empty).Trim() : sceneWorkspace.NormalizeSceneFileName(input);
        string error = sceneWorkspace.ValidateFileName(name);
        if (error is not null)
        {
            return error;
        }
        string parent = Path.GetDirectoryName(node.FullPath);
        string target = Path.Combine(parent, name);
        if (DisplayEntitiesPathUtility.IsSamePath(target, node.FullPath))
        {
            return "名称未发生变化";
        }
        if (File.Exists(target) || Directory.Exists(target))
        {
            return "已存在同名文件或文件夹";
        }
        return null;
    }

    /// <summary>文件树「重命名...」菜单项：弹出输入框，校验通过后重命名上下文节点。</summary>
    [RelayCommand]
    private void RenameContextNode()
    {
        DisplayEntitiesFileNode node = Tree.ContextFileNode;
        if (node is null)
        {
            return;
        }
        string input = dialogs.Prompt("重命名", "请输入新的名称：", node.Name, ValidateRenameContextNode);
        if (input is not null)
        {
            RenameContextNodeTo(input);
        }
    }

    /// <summary>执行重命名并同步已打开场景页签的路径、标题与图标（文件夹重命名会级联其下页签）；解决方案保存失败时回滚移动。</summary>
    public void RenameContextNodeTo(string input)
    {
        DisplayEntitiesFileNode node = Tree.ContextFileNode;
        if (node is null)
        {
            return;
        }
        string error = ValidateRenameContextNode(input);
        if (error is not null)
        {
            report($"重命名失败：{error}");
            return;
        }
        string name = node.IsDirectory ? (input ?? string.Empty).Trim() : sceneWorkspace.NormalizeSceneFileName(input);
        string oldPath = node.FullPath;
        string parent = Path.GetDirectoryName(oldPath);
        string newPath = Path.Combine(parent, name);
        DisplayEntitiesFileTransaction transaction = new();
        try
        {
            if (node.IsDirectory)
            {
                Directory.Move(oldPath, newPath);
            }
            else
            {
                File.Move(oldPath, newPath);
            }
            transaction.TrackMovedPath(oldPath, newPath);
        }
        catch (Exception ex)
        {
            report($"重命名失败：{ex.Message}");
            return;
        }
        if (ActiveSolution is not null)
        {
            try
            {
                solutionWorkspace.RewriteScenePathsAfterMove(ActiveSolution, oldPath, newPath);
            }
            catch (Exception ex)
            {
                string rollbackError = transaction.Rollback();
                string solutionError = string.IsNullOrEmpty(rollbackError) ? ex.Message : $"{ex.Message}；回滚失败：{rollbackError}";
                Tree.Refresh(ActiveSolution);
                Tree.ExpandFolderInFileTree(parent);
                Tree.ContextFileNode = Tree.FindFileNode(oldPath);
                report($"重命名失败：保存解决方案失败：{solutionError}");
                return;
            }
        }
        string commitWarning = transaction.Commit();
        tabs.SyncTabsAfterRename(oldPath, newPath, node.IsDirectory);
        Tree.Refresh(ActiveSolution);
        Tree.ExpandFolderInFileTree(parent);
        Tree.ContextFileNode = Tree.FindFileNode(newPath);
        report($"已重命名：{name}" + (string.IsNullOrEmpty(commitWarning) ? string.Empty : $"；清理失败：{commitWarning}"));
    }

    /// <summary>文件树「删除」菜单项：确认后把节点暂存并从解决方案清单中移除，失败时回滚暂存。</summary>
    [RelayCommand]
    public void DeleteContextNode()
    {
        DisplayEntitiesFileNode node = Tree.ContextFileNode;
        if (node is null)
        {
            return;
        }
        string message = node.IsDirectory
            ? $"确定要删除文件夹“{node.Name}”及其全部子项吗？此操作不可撤销。"
            : $"确定要删除动画场景“{node.Name}”吗？此操作不可撤销。";
        if (!dialogs.Confirm("删除", message, "删除"))
        {
            return;
        }
        DeleteContextNodeCore(node);
    }

    private void DeleteContextNodeCore(DisplayEntitiesFileNode node)
    {
        string path = node.FullPath;
        DisplayEntitiesFileTransaction transaction = new();
        try
        {
            transaction.StageDelete(path);
        }
        catch (Exception ex)
        {
            report($"删除失败：{ex.Message}");
            return;
        }
        string solutionError = null;
        if (ActiveSolution is not null)
        {
            try
            {
                solutionWorkspace.RemoveScenesUnder(ActiveSolution, path);
            }
            catch (Exception ex)
            {
                solutionError = $"保存解决方案失败：{ex.Message}";
            }
        }
        if (solutionError is not null)
        {
            string rollbackError = transaction.Rollback();
            report($"删除失败：{solutionError}" + (string.IsNullOrEmpty(rollbackError) ? string.Empty : $"；回滚失败：{rollbackError}"));
            return;
        }
        string commitWarning = transaction.Commit();
        tabs.CloseUnder(path);
        Tree.ContextFileNode = null;
        Tree.Refresh(ActiveSolution);
        report($"已删除：{node.Name}" + (string.IsNullOrEmpty(commitWarning) ? string.Empty : $"；清理暂存失败：{commitWarning}"));
    }

    [RelayCommand]
    public void ShowPlaceholderMenuItem(string itemName)
    {
        report($"占位：尚未接入（{itemName}）");
    }

    /// <summary>在终端中打开右键目录：优先 Windows Terminal（wt.exe -d），失败回退 PowerShell 7。</summary>
    [RelayCommand]
    public void OpenContextInTerminal()
    {
        string directory = ContextDirectory;
        if (string.IsNullOrEmpty(directory))
        {
            report("请先打开解决方案");
            return;
        }
        try
        {
            Directory.CreateDirectory(directory);
        }
        catch (Exception)
        {
        }
        try
        {
            ProcessStartInfo info = new("wt.exe");
            info.UseShellExecute = true;
            info.Arguments = "-d \"" + directory + "\"";
            Process.Start(info);
            report($"已在终端中打开：{directory}");
            return;
        }
        catch (Exception)
        {
        }
        try
        {
            string escaped = directory.Replace("'", "''");
            ProcessStartInfo info = new("pwsh.exe");
            info.UseShellExecute = true;
            info.WorkingDirectory = directory;
            info.Arguments = "-NoExit -Command Set-Location -LiteralPath '" + escaped + "'";
            Process.Start(info);
            report($"已在终端中打开：{directory}");
        }
        catch (Exception ex)
        {
            report($"无法打开终端：{ex.Message}");
        }
    }

    [RelayCommand]
    public void OpenContextInFileExplorer()
    {
        DisplayEntitiesFileNode node = Tree.ContextFileNode;
        try
        {
            if (node is { IsDirectory: false })
            {
                Process.Start("explorer.exe", "/select,\"" + node.FullPath + "\"");
                report($"已在文件资源管理器中显示：{node.Name}");
                return;
            }
            string directory = node?.FullPath ?? SolutionDirectory;
            if (string.IsNullOrEmpty(directory))
            {
                report("请先打开解决方案");
                return;
            }
            Process.Start("explorer.exe", "\"" + directory + "\"");
            report($"已在文件资源管理器中打开：{directory}");
        }
        catch (Exception ex)
        {
            report($"无法打开文件资源管理器：{ex.Message}");
        }
    }
}
