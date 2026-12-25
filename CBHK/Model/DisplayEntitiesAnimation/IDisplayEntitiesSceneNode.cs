using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Windows.Media.Media3D;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>可无损写回 .mcscene 的场景节点：保留载入时的原始 JSON 对象以携带未知字段。</summary>
public interface IDisplayEntitiesSceneNode
{
    /// <summary>稳定节点标识（用于撤销/重做后恢复选中与透视拾取映射）。</summary>
    string Id { get; set; }

    DisplayEntitiesAnimationNodeKind Kind { get; set; }

    string Name { get; set; }

    bool IsVisible { get; set; }

    bool IsMerged { get; set; }

    /// <summary>作为唯一名称访问：开启后节点名称在场景内必须唯一，供脚本与外部引用稳定定位。</summary>
    bool IsUniqueAccess { get; set; }

    /// <summary>附加到节点的脚本文件相对路径列表（.mcfunction）。</summary>
    IReadOnlyList<string> Scripts { get; }

    DisplayEntitiesTransform Transform { get; set; }

    /// <summary>节点局部空间轴心（默认取模型包围盒中心，无几何节点为原点）。</summary>
    Vector3D Pivot { get; set; }

    DisplayEntitiesDisplayData Display { get; set; }

    string ModelSource { get; set; }

    IReadOnlyList<DisplayEntitiesKeyframe> Keyframes { get; }

    IEnumerable<IDisplayEntitiesSceneNode> Children { get; }

    JsonObject RawJson { get; set; }
}
