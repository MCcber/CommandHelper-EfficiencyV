using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Utility.Common;
using System;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Commands;

/// <summary>节点命令共用的选项构造与校验规则。</summary>
public static class DisplayEntitiesNodeCommandSupport
{
    public static List<DisplayEntitiesChoiceOption> GetNodeKindOptions()
    {
        return
        [
            new(DisplayEntitiesAnimationNodeKind.Root.ToString(), LocalizedMessageFacade.Format("Ui.DisplayEntities.NodeKind.Root", "场景根节点")),
            new(DisplayEntitiesAnimationNodeKind.Marker.ToString(), LocalizedMessageFacade.Format("Ui.DisplayEntities.NodeKind.Marker", "标记节点（Marker）")),
            new(DisplayEntitiesAnimationNodeKind.ItemDisplayer.ToString(), LocalizedMessageFacade.Format("Ui.DisplayEntities.NodeKind.ItemDisplayer", "物品展示实体（ItemDisplayer）")),
            new(DisplayEntitiesAnimationNodeKind.BlockDisplayer.ToString(), LocalizedMessageFacade.Format("Ui.DisplayEntities.NodeKind.BlockDisplayer", "方块展示实体（BlockDisplayer）")),
            new(DisplayEntitiesAnimationNodeKind.TextDisplayer.ToString(), LocalizedMessageFacade.Format("Ui.DisplayEntities.NodeKind.TextDisplayer", "文本展示实体（TextDisplayer）")),
        ];
    }

    /// <summary>弹窗选择节点类型；取消或无效返回 null。</summary>
    public static DisplayEntitiesAnimationNodeKind? PickNodeKind(
        DisplayEntitiesNodeCommandContext context,
        string title,
        DisplayEntitiesAnimationNodeKind current = DisplayEntitiesAnimationNodeKind.Marker,
        bool allowRoot = true)
    {
        if (context.Dialogs is null)
        {
            return current;
        }
        string result = context.Dialogs.PickChoice(title, "选择节点类型：", GetNodeKindOptions(), current.ToString());
        if (result is null || !Enum.TryParse(result, true, out DisplayEntitiesAnimationNodeKind kind))
        {
            return null;
        }
        if (!allowRoot && kind == DisplayEntitiesAnimationNodeKind.Root)
        {
            return null;
        }
        return kind;
    }

    public static string ValidateRename(DisplayEntitiesNodeCommandContext context, DisplayEntitiesAnimationNode node, string input)
    {
        string name = (input ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            return "节点名称不能为空";
        }
        if (node is not null && node.IsUniqueAccess
            && !DisplayEntitiesNodeStructure.IsNameUniqueInScene(context.SceneNodes, name, node))
        {
            return "该名称已被场景中的其它节点使用（唯一名称访问要求名称唯一）";
        }
        return null;
    }
}
