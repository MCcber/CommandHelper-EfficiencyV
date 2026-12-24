namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>场景树可创建的节点类型。</summary>
public enum DisplayEntitiesAnimationNodeKind
{
    Root,
    Marker,
    ItemDisplayer,
    BlockDisplayer,
    TextDisplayer
}

/// <summary>节点类型的显示元数据（数据来自 <see cref="DisplayEntitiesTypeTable"/>）。</summary>
public static class DisplayEntitiesAnimationNodeKindHelper
{
    public static string GetKindLabel(this DisplayEntitiesAnimationNodeKind kind)
    {
        return DisplayEntitiesTypeTable.GetNode(kind).KindLabel;
    }

    public static string GetNodeIcon(this DisplayEntitiesAnimationNodeKind kind)
    {
        return DisplayEntitiesTypeTable.GetNode(kind).NodeIcon;
    }
}
