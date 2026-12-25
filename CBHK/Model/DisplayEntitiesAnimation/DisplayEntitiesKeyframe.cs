using System;
using System.Text.Json.Nodes;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>关键帧之间「从上一关键帧到本关键帧」的过渡方式。</summary>
public enum DisplayEntitiesKeyframeInterpolation
{
    Linear,
    Step,
}

/// <summary>节点的一个关键帧：完整变换快照；不含轴心（pivot 不参与关键帧动画）。</summary>
public sealed class DisplayEntitiesKeyframe
{
    public int Tick { get; init; }

    public DisplayEntitiesTransform Transform { get; init; } = DisplayEntitiesTransform.Identity;

    public DisplayEntitiesKeyframeInterpolation Interpolation { get; init; } = DisplayEntitiesKeyframeInterpolation.Linear;

    /// <summary>写入时的原始 JSON 对象（保留关键帧内的未知键）。</summary>
    public JsonObject RawJson { get; init; }

    public DisplayEntitiesKeyframe Clone()
    {
        return new DisplayEntitiesKeyframe
        {
            Tick = Tick,
            Transform = Transform,
            Interpolation = Interpolation,
            RawJson = RawJson?.DeepClone() as JsonObject,
        };
    }

    public override bool Equals(object obj)
    {
        if (obj is not DisplayEntitiesKeyframe other)
        {
            return false;
        }
        return Tick == other.Tick
            && Equals(Transform, other.Transform)
            && Interpolation == other.Interpolation
            && DisplayEntitiesJsonFile.JsonEquals(RawJson, other.RawJson);
    }

    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(Tick);
        hash.Add(Transform);
        hash.Add(Interpolation);
        hash.Add(RawJson?.ToJsonString() ?? string.Empty, StringComparer.Ordinal);
        return hash.ToHashCode();
    }

    /// <summary>读取单个关键帧对象；tick 非负整数、transform 必须存在且合法、interpolation 只能为 linear/step。</summary>
    public static bool TryRead(JsonObject obj, string context, out DisplayEntitiesKeyframe keyframe, out string error)
    {
        keyframe = null;
        error = string.Empty;
        if (obj is null)
        {
            error = $"{context}：关键帧必须是对象";
            return false;
        }
        if (!obj.TryGetPropertyValue("tick", out JsonNode tickNode)
            || tickNode is not JsonValue tickValue
            || !tickValue.TryGetValue(out int tick))
        {
            error = $"{context}：关键帧 tick 必须是整数";
            return false;
        }
        if (tick < 0)
        {
            error = $"{context}：关键帧 tick 不能为负数";
            return false;
        }
        if (!obj.TryGetPropertyValue("transform", out JsonNode transformNode) || transformNode is null)
        {
            error = $"{context}：关键帧缺少 transform";
            return false;
        }
        if (!DisplayEntitiesTransform.TryRead(transformNode, $"{context} tick={tick}", out DisplayEntitiesTransform transform, out error))
        {
            return false;
        }

        DisplayEntitiesKeyframeInterpolation interpolation = DisplayEntitiesKeyframeInterpolation.Linear;
        if (obj.TryGetPropertyValue("interpolation", out JsonNode interpolationNode) && interpolationNode is not null)
        {
            if (interpolationNode is not JsonValue interpolationValue
                || !interpolationValue.TryGetValue(out string interpolationText)
                || !Enum.TryParse(interpolationText, true, out interpolation)
                || !Enum.IsDefined(typeof(DisplayEntitiesKeyframeInterpolation), interpolation))
            {
                error = $"{context}：关键帧 interpolation 只能是 linear 或 step";
                return false;
            }
        }

        keyframe = new DisplayEntitiesKeyframe
        {
            Tick = tick,
            Transform = transform,
            Interpolation = interpolation,
            RawJson = (JsonObject)obj.DeepClone(),
        };
        return true;
    }

    /// <summary>覆盖写回已知键，保留 <paramref name="target"/> 中的未知键。</summary>
    public void WriteTo(JsonObject target)
    {
        target["tick"] = Tick;
        JsonObject transform = target["transform"] as JsonObject ?? new JsonObject();
        Transform.WriteTo(transform);
        target["transform"] = transform;
        target["interpolation"] = Interpolation == DisplayEntitiesKeyframeInterpolation.Step ? "step" : "linear";
    }
}
