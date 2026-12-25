using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Services;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;
using System;
using System.Collections.Generic;
using System.IO;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files.Operations;

public sealed class DisplayEntitiesOpenContextSceneOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.OpenContextScene;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ContextNode(context) is { IsScene: true };
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesFileNode node = ContextNode(context);
        if (node is not { IsScene: true })
        {
            return DisplayEntitiesFileOperationResult.Rejected("请选择一个场景文件");
        }
        context.TabHost?.OpenScene(node.FullPath);
        return DisplayEntitiesFileOperationResult.Executed();
    }
}

public sealed class DisplayEntitiesRunContextSceneOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.RunContextScene;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ContextNode(context) is { FileKind: DisplayEntitiesFileKind.Scene };
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesFileNode node = ContextNode(context);
        if (node is not { FileKind: DisplayEntitiesFileKind.Scene })
        {
            return DisplayEntitiesFileOperationResult.Rejected("请选择一个场景文件");
        }
        IReadOnlyList<string> issues = context.Metadata.ValidateSceneForRun(node.FullPath);
        if (issues.Count == 0)
        {
            try
            {
                DisplayEntitiesSceneDocument document = context.Repository.Load(node.FullPath);
                int count = DisplayEntitiesSceneNodeCounter.Count(document.LoadNodes());
                string message = $"场景“{node.Name}”检查通过：{count} 个节点。";
                context.Dialogs?.ShowMessage("运行场景", message);
                return DisplayEntitiesFileOperationResult.Executed(message: $"运行场景通过：{node.Name}（{count} 个节点）");
            }
            catch (Exception ex)
            {
                context.Dialogs?.ShowMessage("运行场景", ex.Message);
                return DisplayEntitiesFileOperationResult.Executed(message: $"运行场景失败：{ex.Message}");
            }
        }
        string details = "• " + string.Join(Environment.NewLine + "• ", issues);
        context.Dialogs?.ShowMessage("运行场景", $"场景“{node.Name}”检查发现问题：" + Environment.NewLine + Environment.NewLine + details);
        return DisplayEntitiesFileOperationResult.Executed(message: $"运行场景完成：发现 {issues.Count} 个问题");
    }
}

public sealed class DisplayEntitiesCreateInheritedSceneOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.CreateInheritedScene;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ActiveSolution(context) is not null && ContextNode(context) is { IsScene: true } && context.Dialogs is not null;
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesSolution solution = ActiveSolution(context);
        DisplayEntitiesFileNode node = ContextNode(context);
        if (solution is null || node is not { IsScene: true } || context.Dialogs is null)
        {
            return DisplayEntitiesFileOperationResult.Rejected("请选择一个场景文件并打开解决方案");
        }
        string directory = Path.GetDirectoryName(node.FullPath) ?? solution.DirectoryPath;
        DisplayEntitiesFileKindHandler handler = Registry(context).ForKind(DisplayEntitiesFileKind.Scene);
        string input = context.Dialogs.Prompt("新建继承场景", "请输入继承场景名称：", "name", value =>
        {
            string name = (value ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                return "场景名称不能为空";
            }
            string fileName = handler.NormalizeName(null, name);
            return DisplayEntitiesFileNaming.ValidateNewEntryName(
                directory,
                fileName,
                candidate => context.SceneWorkspace?.ValidateFileName(candidate));
        });
        if (input is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        DisplayEntitiesServiceResult<string> result = context.InstantiationService.CreateInheritedScene(
            node.FullPath, directory, input, solution, context.SolutionWorkspace);
        if (!result.Success)
        {
            return DisplayEntitiesFileOperationResult.Rejected(result.Error);
        }
        Host(context)?.OnSceneFileCreated(result.Value, directory, openTab: true);
        string message = $"已新建继承场景：{Path.GetFileName(result.Value)}" + (string.IsNullOrEmpty(result.Warning) ? string.Empty : $"；清理失败：{result.Warning}");
        return DisplayEntitiesFileOperationResult.Executed(result.Value, directory, message, result.Warning);
    }
}

public sealed class DisplayEntitiesSetAsMainSceneOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.SetAsMainScene;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ActiveSolution(context) is not null && ContextNode(context) is { IsScene: true };
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesSolution solution = ActiveSolution(context);
        DisplayEntitiesFileNode node = ContextNode(context);
        if (solution is null || node is not { IsScene: true })
        {
            return DisplayEntitiesFileOperationResult.Rejected("请选择一个场景文件并打开解决方案");
        }
        string relative = DisplayEntitiesPathUtility.ToRelative(solution.DirectoryPath, node.FullPath);
        string previous = solution.MainScene;
        solution.MainScene = relative;
        try
        {
            context.SolutionWorkspace.SaveSolution(solution);
        }
        catch (Exception ex)
        {
            solution.MainScene = previous;
            return DisplayEntitiesFileOperationResult.Rejected($"设置主场景失败：{ex.Message}");
        }
        IDisplayEntitiesFileOperationHost host = Host(context);
        host?.RefreshFileTree();
        host?.SelectFileNode(node.FullPath);
        return DisplayEntitiesFileOperationResult.Executed(message: $"已设置为主场景：{node.Name}");
    }
}

public sealed class DisplayEntitiesInstantiateContextSceneOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.InstantiateContextScene;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ContextNode(context) is { IsScene: true };
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesFileNode node = ContextNode(context);
        if (node is not { IsScene: true })
        {
            return DisplayEntitiesFileOperationResult.Rejected("请选择一个场景文件");
        }
        DisplayEntitiesSceneTab activeTab = context.SceneTarget?.ActiveTab;
        if (activeTab is null)
        {
            return DisplayEntitiesFileOperationResult.Rejected("实例化失败：请先打开一个场景");
        }
        string activeFull = Path.GetFullPath(activeTab.FilePath);
        string activeDirectory = Path.GetDirectoryName(activeFull) ?? ActiveSolution(context)?.DirectoryPath ?? string.Empty;
        DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan> planResult =
            context.InstantiationService.CreateInstantiationPlan(node.FullPath, activeFull, activeDirectory);
        if (!planResult.Success)
        {
            return DisplayEntitiesFileOperationResult.Rejected(planResult.Error);
        }
        DisplayEntitiesAnimationNode first = context.SceneTarget.InsertSnapshotsAsChildren(
            "实例化场景",
            planResult.Value.Snapshots,
            context.SceneTarget.SelectedNode,
            planResult.Value.DependencyRelative);
        return DisplayEntitiesFileOperationResult.Executed(message: first is null ? "实例化失败" : $"已实例化场景：{node.Name}");
    }
}

/// <summary>把外部 .mcscene 场景复制进当前解决方案目录并追加到 scenes 列表（重名时自动编号）。</summary>
public sealed class DisplayEntitiesAddExistingScenesOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.AddExistingScenes;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ActiveSolution(context) is not null;
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        return AddFiles(context, context?.Paths);
    }

    internal static DisplayEntitiesFileOperationResult AddFiles(DisplayEntitiesFileOperationContext context, IEnumerable<string> filePaths)
    {
        DisplayEntitiesSolution solution = ActiveSolution(context);
        if (solution is null)
        {
            return DisplayEntitiesFileOperationResult.Rejected("请先打开解决方案");
        }
        if (filePaths is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        string directory = context.ContextDirectory;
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
            try
            {
                string sourceFull = Path.GetFullPath(source);
                if (DisplayEntitiesPathUtility.IsSamePath(sourceFull, Path.Combine(directory, Path.GetFileName(sourceFull))))
                {
                    if (!context.SolutionWorkspace.AppendScene(solution, sourceFull))
                    {
                        failed++;
                        continue;
                    }
                    added++;
                    continue;
                }
                DisplayEntitiesFileNode node = new(
                    Path.GetFileName(sourceFull),
                    sourceFull,
                    false,
                    context.SceneWorkspace.ReadSceneKind(sourceFull),
                    context.Icons,
                    DisplayEntitiesFileKind.Scene);
                string target = DisplayEntitiesFileNaming.ResolveUniquePath(directory, Path.GetFileName(sourceFull));
                DisplayEntitiesServiceResult<string> result = Mutations(context).CopyTo(context, node, target);
                if (!result.Success)
                {
                    failed++;
                    continue;
                }
                if (!string.IsNullOrEmpty(result.Warning))
                {
                    warnings.Add(result.Warning);
                }
                added++;
            }
            catch (Exception)
            {
                failed++;
            }
        }
        Host(context)?.RefreshFileTree();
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
        return DisplayEntitiesFileOperationResult.Executed(message: message);
    }
}
