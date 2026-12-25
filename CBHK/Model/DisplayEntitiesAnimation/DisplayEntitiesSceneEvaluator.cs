using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>求值结果中的一个节点：局部结构化变换、局部 WPF 矩阵与沿父链累乘的世界矩阵。</summary>
public sealed class DisplayEntitiesEvaluatedNode
{
    public string Id { get; init; } = string.Empty;
    public DisplayEntitiesAnimationNodeKind Kind { get; init; }
    public string Name { get; init; } = string.Empty;
    public DisplayEntitiesTransform LocalTransform { get; init; } = DisplayEntitiesTransform.Identity;
    public Matrix3D LocalMatrix { get; init; } = Matrix3D.Identity;
    public Matrix3D WorldMatrix { get; init; } = Matrix3D.Identity;
    public DisplayEntitiesNodeSnapshot Snapshot { get; init; }
}

/// <summary>某一时刻的整场景求值结果；按节点树前序排列，并提供按 Id 查找。</summary>
public sealed class DisplayEntitiesEvaluationResult
{
    public double Time { get; init; }
    public IReadOnlyList<DisplayEntitiesEvaluatedNode> Nodes { get; init; } = Array.Empty<DisplayEntitiesEvaluatedNode>();
    public IReadOnlyDictionary<string, DisplayEntitiesEvaluatedNode> ById { get; init; } = new Dictionary<string, DisplayEntitiesEvaluatedNode>();
}

/// <summary>
/// 展示实体动画的单一纯函数求值器：编辑器预览、时间轴与输出共用。
/// 不修改场景快照；无关键帧节点使用基础 transform，有关键帧节点按 tick 排序求值。
/// </summary>
public static class DisplayEntitiesSceneEvaluator
{
    public static DisplayEntitiesEvaluationResult Evaluate(DisplayEntitiesSceneSnapshot snapshot, double tick)
    {
        List<DisplayEntitiesEvaluatedNode> nodes = [];
        Dictionary<string, DisplayEntitiesEvaluatedNode> byId = new(StringComparer.Ordinal);
        if (snapshot?.Nodes is not null)
        {
            foreach (DisplayEntitiesNodeSnapshot node in snapshot.Nodes)
            {
                Visit(node, tick, Matrix3D.Identity, nodes, byId);
            }
        }
        return new DisplayEntitiesEvaluationResult
        {
            Time = tick,
            Nodes = nodes,
            ById = byId,
        };
    }

    /// <summary>求值单个节点在给定时间的局部结构化变换（不含轴心）。</summary>
    public static DisplayEntitiesTransform EvaluateNodeTransform(DisplayEntitiesNodeSnapshot node, double tick)
    {
        if (node is null)
        {
            return DisplayEntitiesTransform.Identity;
        }
        DisplayEntitiesTransform baseTransform = node.Transform ?? DisplayEntitiesTransform.Identity;
        if (node.Keyframes is null || node.Keyframes.Count == 0)
        {
            return baseTransform;
        }

        List<DisplayEntitiesKeyframe> frames = [.. node.Keyframes];
        frames.Sort((left, right) => left.Tick.CompareTo(right.Tick));
        if (tick <= frames[0].Tick)
        {
            return frames[0].Transform ?? DisplayEntitiesTransform.Identity;
        }
        if (tick >= frames[frames.Count - 1].Tick)
        {
            return frames[frames.Count - 1].Transform ?? DisplayEntitiesTransform.Identity;
        }

        for (int index = 0; index < frames.Count - 1; index++)
        {
            DisplayEntitiesKeyframe from = frames[index];
            DisplayEntitiesKeyframe to = frames[index + 1];
            if (tick < from.Tick || tick >= to.Tick)
            {
                continue;
            }
            if (to.Interpolation == DisplayEntitiesKeyframeInterpolation.Step)
            {
                return from.Transform ?? DisplayEntitiesTransform.Identity;
            }
            double span = to.Tick - from.Tick;
            double u = span <= 0 ? 1.0 : (tick - from.Tick) / span;
            u = Math.Clamp(u, 0.0, 1.0);
            return Interpolate(from.Transform ?? DisplayEntitiesTransform.Identity, to.Transform ?? DisplayEntitiesTransform.Identity, u);
        }
        return baseTransform;
    }

    private static void Visit(
        DisplayEntitiesNodeSnapshot node,
        double tick,
        Matrix3D parentWorld,
        List<DisplayEntitiesEvaluatedNode> results,
        Dictionary<string, DisplayEntitiesEvaluatedNode> byId)
    {
        if (node is null)
        {
            return;
        }
        DisplayEntitiesTransform local = EvaluateNodeTransform(node, tick);
        Matrix3D localMatrix = local.Compose();
        Matrix3D worldMatrix = Matrix3D.Multiply(localMatrix, parentWorld);
        DisplayEntitiesEvaluatedNode evaluated = new()
        {
            Id = node.Id ?? string.Empty,
            Kind = node.Kind,
            Name = node.Name ?? string.Empty,
            LocalTransform = local,
            LocalMatrix = localMatrix,
            WorldMatrix = worldMatrix,
            Snapshot = node,
        };
        results.Add(evaluated);
        if (!string.IsNullOrEmpty(evaluated.Id))
        {
            byId[evaluated.Id] = evaluated;
        }
        if (node.Children is not null)
        {
            foreach (DisplayEntitiesNodeSnapshot child in node.Children)
            {
                Visit(child, tick, worldMatrix, results, byId);
            }
        }
    }

    /// <summary>线性插值平移/缩放与左右旋转的最短路径球面插值。</summary>
    public static DisplayEntitiesTransform Interpolate(DisplayEntitiesTransform from, DisplayEntitiesTransform to, double u)
    {
        if (u <= 0)
        {
            return from;
        }
        if (u >= 1)
        {
            return to;
        }
        Vector3D translation = Lerp(from.Translation, to.Translation, u);
        Vector3D scale = Lerp(from.Scale, to.Scale, u);
        Quaternion left = SlerpShortest(from.LeftRotation, to.LeftRotation, u);
        Quaternion right = SlerpShortest(from.RightRotation, to.RightRotation, u);
        return new DisplayEntitiesTransform(translation, left, scale, right);
    }

    public static Quaternion SlerpShortest(Quaternion from, Quaternion to, double u)
    {
        double ax = from.X, ay = from.Y, az = from.Z, aw = from.W;
        double bx = to.X, by = to.Y, bz = to.Z, bw = to.W;
        double aLength = Math.Sqrt(ax * ax + ay * ay + az * az + aw * aw);
        double bLength = Math.Sqrt(bx * bx + by * by + bz * bz + bw * bw);
        if (aLength <= 1e-12 || bLength <= 1e-12)
        {
            return aLength > 1e-12 ? Normalize(ax, ay, az, aw) : (bLength > 1e-12 ? Normalize(bx, by, bz, bw) : new Quaternion(0, 0, 0, 1));
        }
        ax /= aLength; ay /= aLength; az /= aLength; aw /= aLength;
        bx /= bLength; by /= bLength; bz /= bLength; bw /= bLength;

        double dot = ax * bx + ay * by + az * bz + aw * bw;
        if (dot < 0)
        {
            bx = -bx; by = -by; bz = -bz; bw = -bw;
            dot = -dot;
        }
        if (dot > 0.9995)
        {
            double x = ax + u * (bx - ax);
            double y = ay + u * (by - ay);
            double z = az + u * (bz - az);
            double w = aw + u * (bw - aw);
            return Normalize(x, y, z, w);
        }
        double clamped = Math.Clamp(dot, -1.0, 1.0);
        double theta = Math.Acos(clamped);
        double sinTheta = Math.Sin(theta);
        if (Math.Abs(sinTheta) <= 1e-12)
        {
            return Normalize(ax, ay, az, aw);
        }
        double weightA = Math.Sin((1.0 - u) * theta) / sinTheta;
        double weightB = Math.Sin(u * theta) / sinTheta;
        return Normalize(
            ax * weightA + bx * weightB,
            ay * weightA + by * weightB,
            az * weightA + bz * weightB,
            aw * weightA + bw * weightB);
    }

    private static Vector3D Lerp(Vector3D from, Vector3D to, double u)
    {
        return new Vector3D(
            from.X + (to.X - from.X) * u,
            from.Y + (to.Y - from.Y) * u,
            from.Z + (to.Z - from.Z) * u);
    }

    private static Quaternion Normalize(double x, double y, double z, double w)
    {
        double length = Math.Sqrt(x * x + y * y + z * z + w * w);
        if (length <= 1e-12)
        {
            return new Quaternion(0, 0, 0, 1);
        }
        return new Quaternion(x / length, y / length, z / length, w / length);
    }
}
