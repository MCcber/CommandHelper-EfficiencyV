using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>从 .mcscene 载入的节点数据（尚未转换为视图模型节点），携带原始 JSON 对象供无损写回。</summary>
public sealed class DisplayEntitiesSceneNodeData : IDisplayEntitiesSceneNode
{
    public DisplayEntitiesAnimationNodeKind Kind { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool IsVisible { get; set; } = true;

    public bool IsMerged { get; set; }

    public List<DisplayEntitiesSceneNodeData> Children { get; } = [];

    IEnumerable<IDisplayEntitiesSceneNode> IDisplayEntitiesSceneNode.Children => Children;

    public JsonObject RawJson { get; set; }
}
