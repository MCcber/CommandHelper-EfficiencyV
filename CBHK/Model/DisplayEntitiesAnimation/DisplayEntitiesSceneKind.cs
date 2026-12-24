namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>动画场景类型，对应 .mcscene 文件根对象的 type 字段。</summary>
public enum DisplayEntitiesSceneKind
{
    Unknown,
    Text,
    Block,
    Item
}

/// <summary>场景类型的 type 标识、显示名、图标与工作区支持判断（数据来自 <see cref="DisplayEntitiesTypeTable"/>）。</summary>
public static class DisplayEntitiesSceneKindExtensions
{
    public static DisplayEntitiesSceneKind FromTypeId(string typeId)
    {
        return DisplayEntitiesTypeTable.TryGetSceneByTypeId(typeId, out DisplayEntitiesSceneTypeMetadata metadata)
            ? metadata.Kind
            : DisplayEntitiesSceneKind.Unknown;
    }

    public static string GetTypeId(this DisplayEntitiesSceneKind kind)
    {
        return DisplayEntitiesTypeTable.GetScene(kind).TypeId;
    }

    public static string GetDisplayName(this DisplayEntitiesSceneKind kind)
    {
        return DisplayEntitiesTypeTable.GetScene(kind).DisplayName;
    }

    public static string GetIconResourceKey(this DisplayEntitiesSceneKind kind)
    {
        return DisplayEntitiesTypeTable.GetScene(kind).IconResourceKey;
    }

    /// <summary>该场景类型在指定工作区是否有对应的预览占位（2D 仅文本，3D 为方块与物品）。</summary>
    public static bool Supports(this DisplayEntitiesSceneKind kind, DisplayEntitiesWorkspace workspace)
    {
        return DisplayEntitiesTypeTable.GetScene(kind).Supports(workspace);
    }

    /// <summary>该场景在指定工作区不支持时显示的提示文字。</summary>
    public static string GetUnsupportedViewText(this DisplayEntitiesSceneKind kind, DisplayEntitiesWorkspace workspace)
    {
        return workspace == DisplayEntitiesWorkspace.TwoD ? "此实体不支持2D视口" : "此实体不支持3D视口";
    }
}
