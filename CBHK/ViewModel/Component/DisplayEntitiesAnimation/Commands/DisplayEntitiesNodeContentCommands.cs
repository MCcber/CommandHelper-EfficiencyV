using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Services;
using CBHK.Utility.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Commands;

public sealed class DisplayEntitiesAttachScriptCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.AttachScript;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null || context.Tab is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        string sceneDirectory = Path.GetDirectoryName(context.Tab.FilePath) ?? string.Empty;
        string solutionDirectory = context.FileHost?.ActiveSolution?.DirectoryPath ?? sceneDirectory;
        IReadOnlyList<string> picked = context.Dialogs?.PickScriptFiles("附加脚本", sceneDirectory);
        if (picked is null || picked.Count == 0)
        {
            return DisplayEntitiesNodeCommandResult.Cancelled();
        }
        List<string> added = [];
        int skipped = 0;
        foreach (string file in picked)
        {
            if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
            {
                skipped++;
                continue;
            }
            string full = Path.GetFullPath(file);
            if (!string.IsNullOrEmpty(solutionDirectory) && !DisplayEntitiesPathUtility.IsUnderOrSame(full, solutionDirectory))
            {
                skipped++;
                continue;
            }
            string relative = DisplayEntitiesPathUtility.ToRelative(string.IsNullOrEmpty(sceneDirectory) ? solutionDirectory : sceneDirectory, full);
            if (node.Scripts.Contains(relative, StringComparer.OrdinalIgnoreCase) || added.Contains(relative, StringComparer.OrdinalIgnoreCase))
            {
                skipped++;
                continue;
            }
            added.Add(relative);
        }
        if (added.Count > 0)
        {
            context.RecordDiscreteEdit("附加脚本", () =>
            {
                foreach (string script in added)
                {
                    node.Scripts.Add(script);
                }
                node.NotifyEdited();
            });
        }
        string message = $"已附加脚本 {added.Count} 个" + (skipped > 0 ? $"，跳过 {skipped} 个（已存在或不在解决方案目录内）" : string.Empty);
        return DisplayEntitiesNodeCommandResult.Executed(message);
    }
}

public sealed class DisplayEntitiesRenameNodeCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.RenameNode;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        string input = context.Dialogs?.Prompt("重命名节点", "请输入新的节点名称：", node.Name,
            value => DisplayEntitiesNodeCommandSupport.ValidateRename(context, node, value));
        if (input is null)
        {
            return DisplayEntitiesNodeCommandResult.Cancelled();
        }
        string name = input.Trim();
        if (string.Equals(name, node.Name, StringComparison.Ordinal))
        {
            return DisplayEntitiesNodeCommandResult.Cancelled();
        }
        context.RecordDiscreteEdit("重命名节点", () => node.Name = name);
        return DisplayEntitiesNodeCommandResult.Executed($"已重命名节点：{name}");
    }
}

public sealed class DisplayEntitiesCopyNodePathCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.CopyNodePath;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        string path = DisplayEntitiesNodeStructure.BuildNodePath(node);
        try
        {
            System.Windows.Clipboard.SetText(path);
            return DisplayEntitiesNodeCommandResult.Executed($"已复制节点路径：{path}");
        }
        catch (Exception)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("复制节点路径失败：剪贴板不可用");
        }
    }
}

public sealed class DisplayEntitiesOpenDocumentCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.OpenDocument;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        string title = LocalizedMessageFacade.Format("Ui.DisplayEntities.Scene.DocumentTitle", "节点文档") + " · " + node.KindLabel;
        string fallback = node.Kind switch
        {
            DisplayEntitiesAnimationNodeKind.Root => "场景根节点：作为场景的层级根节点参与父子变换合成，不直接生成展示实体命令。\n\n可在节点上设置变换、重设父节点、设为场景根节点。",
            DisplayEntitiesAnimationNodeKind.Marker => "标记节点：用于组织层级或标记位置，不直接生成展示实体命令。\n\n其变换会沿父子层级影响子节点。",
            DisplayEntitiesAnimationNodeKind.ItemDisplayer => "物品展示实体节点：输出 minecraft:item_display。\n\n可在检查器编辑变换、展示属性、item 与 item_transform；在视口使用选择/平移/轴心/旋转/缩放/切变手柄调整结构化变换。",
            DisplayEntitiesAnimationNodeKind.BlockDisplayer => "方块展示实体节点：输出 minecraft:block_display。\n\n可在检查器编辑变换、展示属性与 block_state；在视口使用变换手柄调整结构化变换。",
            DisplayEntitiesAnimationNodeKind.TextDisplayer => "文本展示实体节点：输出 minecraft:text_display。\n\n可在检查器编辑变换、展示属性与文本字段；左侧工作区支持 2D/3D 预览。",
            _ => "展示实体节点。",
        };
        string body = LocalizedMessageFacade.Format($"Message.DisplayEntities.Doc.{node.Kind}", fallback);
        if (node.IsUniqueAccess)
        {
            body += "\n\n当前已开启「作为唯一名称访问」，场景内节点名称必须唯一。";
        }
        if (node.Scripts.Count > 0)
        {
            body += "\n\n已附加脚本：\n" + string.Join("\n", node.Scripts);
        }
        context.Dialogs?.ShowDocumentation(title, body);
        return DisplayEntitiesNodeCommandResult.Executed();
    }
}

public sealed class DisplayEntitiesSaveBranchAsSceneCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.SaveBranchAsScene;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null || context.Tab is null || context.FileHost is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点并打开解决方案");
        }
        string directory = Path.GetDirectoryName(context.Tab.FilePath) ?? context.FileHost.ActiveSolution?.DirectoryPath;
        string input = context.Dialogs?.Prompt("将分支保存为场景", "请输入新场景名称：", "name", value =>
        {
            string name = (value ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                return "场景名称不能为空";
            }
            string fileName = context.SceneWorkspace?.NormalizeSceneFileName(name)
                ?? DisplayEntitiesFileExtensions.NormalizeFileName(DisplayEntitiesFileKind.Scene, name);
            string error = context.SceneWorkspace?.ValidateFileName(fileName);
            if (error is not null)
            {
                return error;
            }
            if (!string.IsNullOrEmpty(directory)
                && (File.Exists(Path.Combine(directory, fileName)) || Directory.Exists(Path.Combine(directory, fileName))))
            {
                return "已存在同名文件或文件夹";
            }
            return null;
        });
        if (input is null)
        {
            return DisplayEntitiesNodeCommandResult.Cancelled();
        }
        DisplayEntitiesSceneSettings settings = context.Session?.Settings ?? new DisplayEntitiesSceneSettings();
        DisplayEntitiesSceneSettings branchSettings = new()
        {
            Duration = settings.Duration,
            Loop = settings.Loop,
            TargetVersion = settings.TargetVersion,
        };
        IReadOnlyList<DisplayEntitiesNodeSnapshot> snapshots = DisplayEntitiesNodeSnapshot.CloneListWithIds(
            [DisplayEntitiesNodeSnapshot.From(node)], regenerateIds: true);
        DisplayEntitiesServiceResult<string> result = context.InstantiationService.CreateBranchScene(
            context.Tab.SceneKind,
            directory,
            input,
            branchSettings,
            snapshots,
            context.FileHost.ActiveSolution,
            context.SolutionWorkspace);
        if (!result.Success)
        {
            return DisplayEntitiesNodeCommandResult.Rejected(result.Error);
        }
        context.FileHost.OnSceneFileCreated(result.Value, Path.GetDirectoryName(result.Value) ?? directory, openTab: true);
        string message = $"已将分支保存为场景：{Path.GetFileName(result.Value)}" + (string.IsNullOrEmpty(result.Warning) ? string.Empty : $"；清理失败：{result.Warning}");
        return DisplayEntitiesNodeCommandResult.Executed(message);
    }
}

public sealed class DisplayEntitiesInstantiateSubSceneCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.InstantiateSubScene;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.FileHost?.ActiveSolution is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        if (context.Tab is null || context.FileHost?.ActiveSolution is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("实例化子场景失败：请先打开场景与解决方案");
        }
        string activeFull = Path.GetFullPath(context.Tab.FilePath);
        string activeDirectory = Path.GetDirectoryName(activeFull) ?? context.FileHost.ActiveSolution.DirectoryPath;
        List<DisplayEntitiesChoiceOption> options = [];
        Dictionary<string, string> pathByRelative = new(StringComparer.Ordinal);
        foreach (string relative in context.FileHost.ActiveSolution.Scenes)
        {
            if (string.IsNullOrWhiteSpace(relative))
            {
                continue;
            }
            string full = context.FileHost.ActiveSolution.ResolveScenePath(relative);
            if (string.IsNullOrEmpty(full) || DisplayEntitiesPathUtility.IsSamePath(full, activeFull))
            {
                continue;
            }
            string label = relative.Replace('\\', '/');
            options.Add(new(label, label));
            pathByRelative[label] = full;
        }
        if (options.Count == 0)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("实例化子场景失败：当前解决方案没有其它可实例化的场景");
        }
        string selected = context.Dialogs?.PickChoice("实例化子场景", "选择要实例化到当前场景的子场景：", options, options[0].Id);
        if (selected is null)
        {
            return DisplayEntitiesNodeCommandResult.Cancelled();
        }
        if (!pathByRelative.TryGetValue(selected, out string sceneFullPath))
        {
            return DisplayEntitiesNodeCommandResult.Rejected($"实例化子场景失败：找不到场景（{selected}）");
        }
        DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan> planResult =
            context.InstantiationService.CreateInstantiationPlan(sceneFullPath, activeFull, activeDirectory);
        if (!planResult.Success)
        {
            return DisplayEntitiesNodeCommandResult.Rejected(planResult.Error);
        }
        context.SceneTarget?.InsertSnapshotsAsChildren(
            "实例化子场景",
            planResult.Value.Snapshots,
            context.SelectedNode,
            planResult.Value.DependencyRelative);
        return DisplayEntitiesNodeCommandResult.Executed($"已实例化子场景：{selected}（{planResult.Value.Snapshots.Count} 项）");
    }
}
