using CBHK.Model.DisplayEntitiesAnimation;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Commands;

public sealed class DisplayEntitiesAddChildNodeCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.AddChildNode;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        if (!context.HasActiveScene)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请先打开场景");
        }
        DisplayEntitiesAnimationNodeKind? picked = DisplayEntitiesNodeCommandSupport.PickNodeKind(context, "添加子节点");
        if (picked is null)
        {
            return DisplayEntitiesNodeCommandResult.Cancelled();
        }
        DisplayEntitiesAnimationNode parent = context.TargetNode;
        DisplayEntitiesAnimationNode node = DisplayEntitiesNodeStructure.CreateNode(context.SceneNodes, picked.Value, context.StateChanged);
        context.RecordDiscreteEdit("添加节点", () => DisplayEntitiesNodeStructure.InsertNode(context.SceneNodes, node, parent));
        return DisplayEntitiesNodeCommandResult.ExecutedSelecting(node);
    }
}

public sealed class DisplayEntitiesToggleExpandCollapseCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.ToggleExpandCollapse;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        bool expand = !node.IsExpanded;
        DisplayEntitiesNodeStructure.SetExpandedRecursive(node, expand);
        node.IsExpanded = expand;
        return DisplayEntitiesNodeCommandResult.Executed();
    }
}

public sealed class DisplayEntitiesChangeKindCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.ChangeKind;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        DisplayEntitiesAnimationNodeKind? picked = DisplayEntitiesNodeCommandSupport.PickNodeKind(context, "更改类型", node.Kind);
        if (picked is null || picked.Value == node.Kind)
        {
            return DisplayEntitiesNodeCommandResult.Cancelled();
        }
        context.RecordDiscreteEdit("更改节点类型", () => node.Kind = picked.Value);
        return DisplayEntitiesNodeCommandResult.Executed($"已将节点类型更改为：{picked.Value}");
    }
}

public sealed class DisplayEntitiesMoveNodeUpCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.MoveNodeUp;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context)
    {
        return DisplayEntitiesNodeStructure.TryGetSiblingPosition(context.SceneNodes, context.TargetNode, out int index) && index > 0;
    }

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context) => DisplayEntitiesMoveNodeCommandRunner.Move(context, -1, "向上移动节点");

    internal static DisplayEntitiesNodeCommandResult MoveBy(DisplayEntitiesNodeCommandContext context, int delta, string label)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        System.Collections.ObjectModel.ObservableCollection<DisplayEntitiesAnimationNode> siblings =
            DisplayEntitiesNodeStructure.GetSiblingList(context.SceneNodes, node);
        if (siblings is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        int index = siblings.IndexOf(node);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= siblings.Count)
        {
            return DisplayEntitiesNodeCommandResult.Cancelled();
        }
        context.RecordDiscreteEdit(label, () => siblings.Move(index, target));
        string message = delta < 0 ? "已向上移动节点" : "已向下移动节点";
        return DisplayEntitiesNodeCommandResult.ExecutedWithContext(node, false, null, message);
    }
}

internal static class DisplayEntitiesMoveNodeCommandRunner
{
    public static DisplayEntitiesNodeCommandResult Move(DisplayEntitiesNodeCommandContext context, int delta, string label)
    {
        return DisplayEntitiesMoveNodeUpCommand.MoveBy(context, delta, label);
    }
}

public sealed class DisplayEntitiesMoveNodeDownCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.MoveNodeDown;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context)
    {
        if (!DisplayEntitiesNodeStructure.TryGetSiblingPosition(context.SceneNodes, context.TargetNode, out int index))
        {
            return false;
        }
        System.Collections.ObjectModel.ObservableCollection<DisplayEntitiesAnimationNode> siblings =
            DisplayEntitiesNodeStructure.GetSiblingList(context.SceneNodes, context.TargetNode);
        return siblings is not null && index < siblings.Count - 1;
    }

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context) => DisplayEntitiesMoveNodeCommandRunner.Move(context, 1, "向下移动节点");
}

public sealed class DisplayEntitiesReparentNodeCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.ReparentNode;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        List<DisplayEntitiesChoiceOption> options = [new("__root__", "场景根级")];
        foreach (DisplayEntitiesAnimationNode candidate in DisplayEntitiesNodeStructure.EnumerateAll(context.SceneNodes))
        {
            if (ReferenceEquals(candidate, node) || DisplayEntitiesNodeStructure.IsInSubtree(node, candidate))
            {
                continue;
            }
            options.Add(new(candidate.Id, DisplayEntitiesNodeStructure.BuildNodePath(candidate)));
        }
        string selectedId = node.Parent?.Id ?? "__root__";
        string result = context.Dialogs?.PickChoice("重设父节点", "选择新的父节点：", options, selectedId);
        if (result is null || result == selectedId)
        {
            return DisplayEntitiesNodeCommandResult.Cancelled();
        }
        DisplayEntitiesAnimationNode newParent = result == "__root__" ? null : context.FindNodeById(result);
        if (result != "__root__" && (newParent is null || ReferenceEquals(newParent, node) || DisplayEntitiesNodeStructure.IsInSubtree(node, newParent)))
        {
            return DisplayEntitiesNodeCommandResult.Rejected("重设父节点失败：目标节点无效");
        }
        context.RecordDiscreteEdit("重设父节点", () =>
        {
            DisplayEntitiesNodeStructure.DetachNode(context.SceneNodes, node);
            DisplayEntitiesNodeStructure.InsertNode(context.SceneNodes, node, newParent);
        });
        string message = $"已重设父节点：{node.Name} → {(newParent is null ? "场景根级" : newParent.Name)}";
        return DisplayEntitiesNodeCommandResult.ExecutedSelecting(node, message);
    }
}

public sealed class DisplayEntitiesReparentToNewNodeCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.ReparentToNewNode;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        DisplayEntitiesAnimationNodeKind? kind = DisplayEntitiesNodeCommandSupport.PickNodeKind(context, "重设父节点为新节点", DisplayEntitiesAnimationNodeKind.Marker, allowRoot: true);
        if (kind is null)
        {
            return DisplayEntitiesNodeCommandResult.Cancelled();
        }
        DisplayEntitiesAnimationNode parent = node.Parent;
        System.Collections.ObjectModel.ObservableCollection<DisplayEntitiesAnimationNode> siblings =
            DisplayEntitiesNodeStructure.GetSiblingList(context.SceneNodes, node);
        int index = siblings?.IndexOf(node) ?? -1;
        string baseName = kind.Value == DisplayEntitiesAnimationNodeKind.Root
            ? "Root"
            : $"{kind.Value} {DisplayEntitiesNodeStructure.GetNextNodeIndex(context.SceneNodes, kind.Value)}";
        string name = DisplayEntitiesNodeStructure.MakeUniqueSiblingName(context.SceneNodes, baseName, parent);
        DisplayEntitiesAnimationNode wrapper = null;
        context.RecordDiscreteEdit("重设父节点为新节点", () =>
        {
            wrapper = new DisplayEntitiesAnimationNode(name, kind.Value)
            {
                Id = DisplayEntitiesIdentity.NewId(),
                StateChanged = context.StateChanged,
            };
            DisplayEntitiesNodeStructure.DetachNode(context.SceneNodes, node);
            DisplayEntitiesNodeStructure.InsertNode(context.SceneNodes, wrapper, parent, index >= 0 ? index : null);
            node.Parent = wrapper;
            wrapper.Children.Add(node);
            wrapper.IsExpanded = true;
        });
        return DisplayEntitiesNodeCommandResult.ExecutedSelecting(wrapper, $"已创建新父节点：{wrapper?.Name}");
    }
}

public sealed class DisplayEntitiesSetAsSceneRootCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.SetAsSceneRoot;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        if (node.Parent is null && context.SceneNodes.Count > 0 && ReferenceEquals(context.SceneNodes[0], node))
        {
            return DisplayEntitiesNodeCommandResult.Executed("节点已是场景根节点");
        }
        context.RecordDiscreteEdit("设为场景根节点", () =>
        {
            DisplayEntitiesNodeStructure.DetachNode(context.SceneNodes, node);
            context.SceneNodes.Insert(0, node);
            node.Parent = null;
        });
        return DisplayEntitiesNodeCommandResult.ExecutedSelecting(node, $"已设为场景根节点：{node.Name}");
    }
}

public sealed class DisplayEntitiesDeleteNodeCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.DeleteNode;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        DisplayEntitiesAnimationNode parent = node.Parent;
        bool selectedInSubtree = context.SelectedNode is not null && DisplayEntitiesNodeStructure.IsInSubtree(node, context.SelectedNode);
        context.RecordDiscreteEdit("删除节点", () => DisplayEntitiesNodeStructure.RemoveNode(context.SceneNodes, node));
        return DisplayEntitiesNodeCommandResult.ExecutedWithContext(parent, selectedInSubtree, selectedInSubtree ? parent : context.SelectedNode);
    }
}

public sealed class DisplayEntitiesToggleUniqueAccessCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.ToggleUniqueAccess;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        bool target = !node.IsUniqueAccess;
        if (target && !DisplayEntitiesNodeStructure.IsNameUniqueInScene(context.SceneNodes, node.Name, node))
        {
            return DisplayEntitiesNodeCommandResult.Rejected($"无法开启唯一名称访问：“{node.Name}”与场景内其它节点重名");
        }
        context.RecordDiscreteEdit("切换唯一名称访问", () => node.IsUniqueAccess = target);
        return DisplayEntitiesNodeCommandResult.Executed(target ? $"已开启唯一名称访问：{node.Name}" : $"已关闭唯一名称访问：{node.Name}");
    }
}
