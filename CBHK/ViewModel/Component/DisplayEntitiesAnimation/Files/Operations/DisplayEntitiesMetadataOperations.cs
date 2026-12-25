using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Services;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files.Operations;

public sealed class DisplayEntitiesEditDependenciesOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.EditDependencies;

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
        string currentFull = Path.GetFullPath(node.FullPath);
        DisplayEntitiesSceneSettings settings;
        try
        {
            DisplayEntitiesSceneTab openTab = context.TabHost?.FindOpenTab(currentFull);
            settings = openTab is not null ? openTab.Session.Settings : context.Repository.ReadSettings(currentFull);
        }
        catch (Exception ex)
        {
            return DisplayEntitiesFileOperationResult.Rejected($"编辑依赖项失败：{ex.Message}");
        }
        HashSet<string> currentDependencies = new(settings.Dependencies, StringComparer.OrdinalIgnoreCase);
        List<DisplayEntitiesChoiceOption> options = [];
        foreach (string relative in solution.Scenes)
        {
            if (string.IsNullOrWhiteSpace(relative))
            {
                continue;
            }
            string full = solution.ResolveScenePath(relative);
            if (string.IsNullOrEmpty(full) || DisplayEntitiesPathUtility.IsSamePath(full, currentFull) || !File.Exists(full))
            {
                continue;
            }
            if (context.Metadata.WouldCreateDependencyCycle(currentFull, full))
            {
                continue;
            }
            string label = relative.Replace('\\', '/');
            options.Add(new(label, label));
        }
        IReadOnlyList<string> selected = context.Dialogs?.PickMultiChoice("编辑依赖项", $"选择场景“{node.Name}”依赖的场景：", options, currentDependencies);
        if (selected is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        List<string> dependencies = [.. selected.Where(item => !string.IsNullOrWhiteSpace(item)).Distinct(StringComparer.OrdinalIgnoreCase)];
        string selfRelative = DisplayEntitiesPathUtility.ToRelative(solution.DirectoryPath, currentFull);
        if (dependencies.Any(item => string.Equals(item.Replace('\\', '/'), selfRelative, StringComparison.OrdinalIgnoreCase)))
        {
            return DisplayEntitiesFileOperationResult.Rejected("编辑依赖项失败：场景不能依赖自身");
        }
        if (!context.Metadata.ValidateDependencies(currentFull, dependencies, out string validationError))
        {
            return DisplayEntitiesFileOperationResult.Rejected($"编辑依赖项失败：{validationError}");
        }
        DisplayEntitiesServiceResult applyResult = Mutations(context).ApplySceneSettings(context, currentFull, "编辑依赖项",
            value =>
            {
                value.Dependencies.Clear();
                value.Dependencies.AddRange(dependencies);
            });
        if (!applyResult.Success)
        {
            return DisplayEntitiesFileOperationResult.Rejected(applyResult.Error);
        }
        IDisplayEntitiesFileOperationHost host = Host(context);
        host?.RefreshFileTree();
        host?.SelectFileNode(currentFull);
        return DisplayEntitiesFileOperationResult.Executed(message: $"已更新依赖项：{node.Name}（{dependencies.Count} 项）");
    }
}

public sealed class DisplayEntitiesViewOwnersOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.ViewOwners;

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
        IReadOnlyList<DisplayEntitiesSceneOwner> owners = context.Metadata.FindOwners(solution.DirectoryPath, solution.Scenes, node.FullPath);
        if (owners.Count == 0)
        {
            context.Dialogs?.ShowMessage("查看所有者", $"没有场景引用“{node.Name}”。");
            return DisplayEntitiesFileOperationResult.Executed(message: "查看所有者：没有引用者");
        }
        string lines = string.Join(Environment.NewLine, owners.Select(owner => $"• {owner.SceneRelativePath}（{owner.Relation}）"));
        context.Dialogs?.ShowMessage("查看所有者", $"引用“{node.Name}”的场景：" + Environment.NewLine + Environment.NewLine + lines);
        return DisplayEntitiesFileOperationResult.Executed(message: $"查看所有者：找到 {owners.Count} 个引用者");
    }
}

/// <summary>弹出场景文件多选对话框并交给统一添加逻辑。</summary>
public sealed class DisplayEntitiesAddExistingScenesDialogOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.AddExistingScenesDialog;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ActiveSolution(context) is not null;
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        if (ActiveSolution(context) is null)
        {
            return DisplayEntitiesFileOperationResult.Rejected("请先打开解决方案");
        }
        IReadOnlyList<string> files = context.Dialogs?.PickSceneFiles("添加现有场景");
        if (files is null || files.Count == 0)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        return DisplayEntitiesAddExistingScenesOperation.AddFiles(context, files);
    }
}
