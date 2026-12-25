using System;
using System.Collections.Generic;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Commands;

/// <summary>节点命令标识常量，供 XAML 转发命令与右键菜单引用。</summary>
public static class DisplayEntitiesNodeCommandIds
{
    public const string AddChildNode = "add-child-node";
    public const string InstantiateSubScene = "instantiate-sub-scene";
    public const string ToggleExpandCollapse = "toggle-expand-collapse";
    public const string CutNode = "cut-node";
    public const string CopyNode = "copy-node";
    public const string PasteNode = "paste-node";
    public const string DuplicateNode = "duplicate-node";
    public const string AttachScript = "attach-script";
    public const string RenameNode = "rename-node";
    public const string ChangeKind = "change-kind";
    public const string MoveNodeUp = "move-node-up";
    public const string MoveNodeDown = "move-node-down";
    public const string ReparentNode = "reparent-node";
    public const string ReparentToNewNode = "reparent-to-new-node";
    public const string SetAsSceneRoot = "set-as-scene-root";
    public const string SaveBranchAsScene = "save-branch-as-scene";
    public const string CopyNodePath = "copy-node-path";
    public const string ToggleUniqueAccess = "toggle-unique-access";
    public const string OpenDocument = "open-document";
    public const string DeleteNode = "delete-node";
}

/// <summary>节点命令表述接口：节点菜单动作是可独立测试/替换的策略对象。</summary>
public interface IDisplayEntitiesNodeCommand
{
    string Id { get; }

    bool CanExecute(DisplayEntitiesNodeCommandContext context);

    DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context);
}

/// <summary>节点命令注册与执行调度器：只负责按 id 查找命令、执行并统一捕获异常，不持有编辑器状态。</summary>
public sealed class DisplayEntitiesNodeCommandDispatcher
{
    private readonly Dictionary<string, IDisplayEntitiesNodeCommand> commands = new(StringComparer.Ordinal);

    public DisplayEntitiesNodeCommandDispatcher(IEnumerable<IDisplayEntitiesNodeCommand> commands = null)
    {
        foreach (IDisplayEntitiesNodeCommand command in commands ?? CreateDefaultCommands())
        {
            if (command is not null)
            {
                this.commands[command.Id] = command;
            }
        }
    }

    public static IEnumerable<IDisplayEntitiesNodeCommand> CreateDefaultCommands()
    {
        return
        [
            new DisplayEntitiesAddChildNodeCommand(),
            new DisplayEntitiesInstantiateSubSceneCommand(),
            new DisplayEntitiesToggleExpandCollapseCommand(),
            new DisplayEntitiesCutNodeCommand(),
            new DisplayEntitiesCopyNodeCommand(),
            new DisplayEntitiesPasteNodeCommand(),
            new DisplayEntitiesDuplicateNodeCommand(),
            new DisplayEntitiesAttachScriptCommand(),
            new DisplayEntitiesRenameNodeCommand(),
            new DisplayEntitiesChangeKindCommand(),
            new DisplayEntitiesMoveNodeUpCommand(),
            new DisplayEntitiesMoveNodeDownCommand(),
            new DisplayEntitiesReparentNodeCommand(),
            new DisplayEntitiesReparentToNewNodeCommand(),
            new DisplayEntitiesSetAsSceneRootCommand(),
            new DisplayEntitiesSaveBranchAsSceneCommand(),
            new DisplayEntitiesCopyNodePathCommand(),
            new DisplayEntitiesToggleUniqueAccessCommand(),
            new DisplayEntitiesOpenDocumentCommand(),
            new DisplayEntitiesDeleteNodeCommand(),
        ];
    }

    public IReadOnlyCollection<IDisplayEntitiesNodeCommand> Commands => commands.Values;

    public IDisplayEntitiesNodeCommand Find(string id)
    {
        return !string.IsNullOrEmpty(id) && commands.TryGetValue(id, out IDisplayEntitiesNodeCommand command) ? command : null;
    }

    public bool CanExecute(string id, DisplayEntitiesNodeCommandContext context)
    {
        IDisplayEntitiesNodeCommand command = Find(id);
        return command is not null && context is not null && command.CanExecute(context);
    }

    public DisplayEntitiesNodeCommandResult Execute(string id, DisplayEntitiesNodeCommandContext context)
    {
        IDisplayEntitiesNodeCommand command = Find(id);
        if (command is null || context is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("节点命令不存在");
        }
        try
        {
            return command.Execute(context) ?? DisplayEntitiesNodeCommandResult.Cancelled();
        }
        catch (Exception ex)
        {
            return DisplayEntitiesNodeCommandResult.Rejected($"操作失败：{ex.Message}");
        }
    }
}
