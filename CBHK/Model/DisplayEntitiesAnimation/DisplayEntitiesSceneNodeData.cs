using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Windows.Media.Media3D;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>从 .mcscene 载入的节点数据（尚未转换为视图模型节点），携带原始 JSON 对象供无损写回。</summary>
public sealed class DisplayEntitiesSceneNodeData : IDisplayEntitiesSceneNode
{
    public string Id { get; set; } = string.Empty;

    public DisplayEntitiesAnimationNodeKind Kind { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool IsVisible { get; set; } = true;

    public bool IsMerged { get; set; }

    public bool IsUniqueAccess { get; set; }

    public List<string> Scripts { get; } = [];

    IReadOnlyList<string> IDisplayEntitiesSceneNode.Scripts => Scripts;

    public DisplayEntitiesTransform Transform { get; set; } = DisplayEntitiesTransform.Identity;

    public Vector3D Pivot { get; set; }

    public DisplayEntitiesDisplayData Display { get; set; } = new();

    public string ModelSource { get; set; } = string.Empty;

    public List<DisplayEntitiesKeyframe> Keyframes { get; } = [];

    IReadOnlyList<DisplayEntitiesKeyframe> IDisplayEntitiesSceneNode.Keyframes => Keyframes;

    public List<DisplayEntitiesSceneNodeData> Children { get; } = [];

    IEnumerable<IDisplayEntitiesSceneNode> IDisplayEntitiesSceneNode.Children => Children;

    public JsonObject RawJson { get; set; }
}
