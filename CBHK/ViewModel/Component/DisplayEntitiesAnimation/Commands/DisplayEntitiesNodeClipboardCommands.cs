using CBHK.Model.DisplayEntitiesAnimation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Commands;

public sealed class DisplayEntitiesCopyNodeCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.CopyNode;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        context.Clipboard?.Set(DisplayEntitiesNodeSnapshot.CloneListWithIds([DisplayEntitiesNodeSnapshot.From(node)], regenerateIds: true));
        return DisplayEntitiesNodeCommandResult.Executed($"已复制节点：{node.Name}");
    }
}

public sealed class DisplayEntitiesCutNodeCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.CutNode;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        context.Clipboard?.Set(DisplayEntitiesNodeSnapshot.CloneListWithIds([DisplayEntitiesNodeSnapshot.From(node)], regenerateIds: true));
        DisplayEntitiesAnimationNode parent = node.Parent;
        bool selectedInSubtree = context.SelectedNode is not null && DisplayEntitiesNodeStructure.IsInSubtree(node, context.SelectedNode);
        context.RecordDiscreteEdit("剪切节点", () => DisplayEntitiesNodeStructure.RemoveNode(context.SceneNodes, node));
        return DisplayEntitiesNodeCommandResult.ExecutedWithContext(parent, selectedInSubtree, selectedInSubtree ? parent : context.SelectedNode, $"已剪切节点：{node.Name}");
    }
}

public sealed class DisplayEntitiesPasteNodeCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.PasteNode;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context)
    {
        return context.HasActiveScene && context.Clipboard?.CanPaste == true;
    }

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        if (context.Clipboard is null || !context.Clipboard.CanPaste)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("剪贴板中没有可粘贴的节点");
        }
        DisplayEntitiesAnimationNode parent = context.TargetNode;
        DisplayEntitiesAnimationNode first = null;
        IReadOnlyList<DisplayEntitiesNodeSnapshot> snapshots = context.Clipboard.Snapshots;
        context.RecordDiscreteEdit("粘贴节点", () =>
        {
            foreach (DisplayEntitiesNodeSnapshot snapshot in snapshots)
            {
                if (snapshot is null)
                {
                    continue;
                }
                string name = DisplayEntitiesNodeStructure.MakeUniqueSiblingName(context.SceneNodes, snapshot.Name, parent);
                DisplayEntitiesAnimationNode node = DisplayEntitiesNodeStructure.CreateTreeFromSnapshot(snapshot, context.StateChanged, name);
                if (node is null)
                {
                    continue;
                }
                DisplayEntitiesNodeStructure.InsertNode(context.SceneNodes, node, parent);
                first ??= node;
            }
        });
        return first is null
            ? DisplayEntitiesNodeCommandResult.Cancelled()
            : DisplayEntitiesNodeCommandResult.ExecutedSelecting(first, $"已粘贴节点：{first.Name}");
    }
}

public sealed class DisplayEntitiesDuplicateNodeCommand : IDisplayEntitiesNodeCommand
{
    public string Id => DisplayEntitiesNodeCommandIds.DuplicateNode;

    public bool CanExecute(DisplayEntitiesNodeCommandContext context) => context.HasActiveScene && context.TargetNode is not null;

    public DisplayEntitiesNodeCommandResult Execute(DisplayEntitiesNodeCommandContext context)
    {
        DisplayEntitiesAnimationNode node = context.TargetNode;
        if (node is null)
        {
            return DisplayEntitiesNodeCommandResult.Rejected("请选择一个节点");
        }
        DisplayEntitiesAnimationNode parent = node.Parent;
        ObservableCollection<DisplayEntitiesAnimationNode> siblings = parent?.Children ?? context.SceneNodes;
        int index = siblings.IndexOf(node);
        string name = DisplayEntitiesNodeStructure.MakeUniqueSiblingName(context.SceneNodes, node.Name + " 副本", parent);
        DisplayEntitiesAnimationNode clone = DisplayEntitiesNodeStructure.CloneTree(node, context.StateChanged, name);
        context.RecordDiscreteEdit("创建节点副本", () => DisplayEntitiesNodeStructure.InsertNode(context.SceneNodes, clone, parent, index + 1));
        return DisplayEntitiesNodeCommandResult.ExecutedSelecting(clone, $"已创建节点副本：{clone.Name}");
    }
}
