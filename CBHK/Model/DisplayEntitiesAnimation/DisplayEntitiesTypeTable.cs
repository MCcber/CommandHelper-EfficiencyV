using System;
using System.Collections.Generic;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>场景类型的 type 标识、显示名、图标资源键与支持的工作区。</summary>
public sealed class DisplayEntitiesSceneTypeMetadata
{
    internal DisplayEntitiesSceneTypeMetadata(
        DisplayEntitiesSceneKind kind,
        string typeId,
        string displayName,
        string iconResourceKey,
        params DisplayEntitiesWorkspace[] supportedWorkspaces)
    {
        Kind = kind;
        TypeId = typeId;
        DisplayName = displayName;
        IconResourceKey = iconResourceKey;
        SupportedWorkspaces = supportedWorkspaces ?? Array.Empty<DisplayEntitiesWorkspace>();
    }

    public DisplayEntitiesSceneKind Kind { get; }

    public string TypeId { get; }

    public string DisplayName { get; }

    public string IconResourceKey { get; }

    public IReadOnlyList<DisplayEntitiesWorkspace> SupportedWorkspaces { get; }

    public bool Supports(DisplayEntitiesWorkspace workspace)
    {
        for (int i = 0; i < SupportedWorkspaces.Count; i++)
        {
            if (SupportedWorkspaces[i] == workspace)
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>节点类型的显示名与字符图标。</summary>
public sealed class DisplayEntitiesNodeTypeMetadata
{
    internal DisplayEntitiesNodeTypeMetadata(DisplayEntitiesAnimationNodeKind kind, string kindLabel, string nodeIcon)
    {
        Kind = kind;
        KindLabel = kindLabel;
        NodeIcon = nodeIcon;
    }

    public DisplayEntitiesAnimationNodeKind Kind { get; }

    public string KindLabel { get; }

    public string NodeIcon { get; }
}

/// <summary>展示实体场景/节点类型的唯一元数据表；未知类型走回退元数据。</summary>
public static class DisplayEntitiesTypeTable
{
    public const string TextIconKey = "DisplayEntityTextIcon";
    public const string BlockIconKey = "DisplayEntityBlockIcon";
    public const string ItemIconKey = "DisplayEntityItemIcon";
    public const string FileIconKey = "DisplayEntityFileIcon";
    public const string FolderIconKey = "DisplayEntityFolderIcon";
    public const string SolutionIconKey = "DisplayEntitySolutionIcon";
    public const string ScriptIconKey = "DisplayEntityScriptIcon";
    public const string JsonResourceIconKey = "DisplayEntityJsonResourceIcon";
    public const string ImageResourceIconKey = "DisplayEntityImageResourceIcon";
    public const string TextFileIconKey = "DisplayEntityTextFileIcon";
    public const string FavoriteIconKey = "DisplayEntityFavoriteIcon";
    public const string MainSceneIconKey = "DisplayEntityMainSceneIcon";

    private static readonly DisplayEntitiesSceneTypeMetadata[] SceneTypeEntries =
    [
        new DisplayEntitiesSceneTypeMetadata(DisplayEntitiesSceneKind.Text, "text_display", "文本展示实体", TextIconKey, DisplayEntitiesWorkspace.TwoD),
        new DisplayEntitiesSceneTypeMetadata(DisplayEntitiesSceneKind.Block, "block_display", "方块展示实体", BlockIconKey, DisplayEntitiesWorkspace.ThreeD),
        new DisplayEntitiesSceneTypeMetadata(DisplayEntitiesSceneKind.Item, "item_display", "物品展示实体", ItemIconKey, DisplayEntitiesWorkspace.ThreeD)
    ];

    private static readonly DisplayEntitiesNodeTypeMetadata[] NodeTypeEntries =
    [
        new DisplayEntitiesNodeTypeMetadata(DisplayEntitiesAnimationNodeKind.Root, "场景根节点", "▣"),
        new DisplayEntitiesNodeTypeMetadata(DisplayEntitiesAnimationNodeKind.Marker, "标记 · marker", "◇"),
        new DisplayEntitiesNodeTypeMetadata(DisplayEntitiesAnimationNodeKind.ItemDisplayer, "展示实体 · item_display", "◆"),
        new DisplayEntitiesNodeTypeMetadata(DisplayEntitiesAnimationNodeKind.BlockDisplayer, "展示实体 · block_display", "◆"),
        new DisplayEntitiesNodeTypeMetadata(DisplayEntitiesAnimationNodeKind.TextDisplayer, "展示实体 · text_display", "◆")
    ];

    private static readonly DisplayEntitiesSceneTypeMetadata UnknownScene =
        new(DisplayEntitiesSceneKind.Unknown, string.Empty, "未知场景", FileIconKey);

    public static IReadOnlyList<DisplayEntitiesSceneTypeMetadata> SceneTypes => SceneTypeEntries;

    public static IReadOnlyList<DisplayEntitiesNodeTypeMetadata> NodeTypes => NodeTypeEntries;

    public static DisplayEntitiesSceneTypeMetadata GetScene(DisplayEntitiesSceneKind kind)
    {
        for (int i = 0; i < SceneTypeEntries.Length; i++)
        {
            if (SceneTypeEntries[i].Kind == kind)
            {
                return SceneTypeEntries[i];
            }
        }
        return UnknownScene;
    }

    public static bool TryGetSceneByTypeId(string typeId, out DisplayEntitiesSceneTypeMetadata metadata)
    {
        for (int i = 0; i < SceneTypeEntries.Length; i++)
        {
            if (string.Equals(SceneTypeEntries[i].TypeId, typeId, StringComparison.Ordinal))
            {
                metadata = SceneTypeEntries[i];
                return true;
            }
        }
        metadata = null;
        return false;
    }

    public static DisplayEntitiesNodeTypeMetadata GetNode(DisplayEntitiesAnimationNodeKind kind)
    {
        for (int i = 0; i < NodeTypeEntries.Length; i++)
        {
            if (NodeTypeEntries[i].Kind == kind)
            {
                return NodeTypeEntries[i];
            }
        }
        return new DisplayEntitiesNodeTypeMetadata(kind, kind.ToString(), "◆");
    }
}
