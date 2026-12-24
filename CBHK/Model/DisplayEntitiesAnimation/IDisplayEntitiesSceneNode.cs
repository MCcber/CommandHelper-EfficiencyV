using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>可无损写回 .mcscene 的场景节点：保留载入时的原始 JSON 对象以携带未知字段。</summary>
public interface IDisplayEntitiesSceneNode
{
    DisplayEntitiesAnimationNodeKind Kind { get; set; }

    string Name { get; set; }

    bool IsVisible { get; set; }

    bool IsMerged { get; set; }

    IEnumerable<IDisplayEntitiesSceneNode> Children { get; }

    JsonObject RawJson { get; set; }
}
