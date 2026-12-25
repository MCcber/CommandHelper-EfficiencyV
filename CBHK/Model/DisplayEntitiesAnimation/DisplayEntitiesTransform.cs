using CBHK.Utility.Data;
using System;
using System.Text.Json.Nodes;
using System.Windows.Media.Media3D;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>
/// 展示实体节点的结构化变换：语义矩阵 <c>T · R_left · S · R_right</c>。
/// 四元数统一为 <c>[x, y, z, w]</c> 并归一化；零四元数在读取与写入校验中拒绝。
/// </summary>
public sealed record DisplayEntitiesTransform
{
    private static Quaternion UnitRotation => new(0, 0, 0, 1);

    public Vector3D Translation { get; init; }

    public Quaternion LeftRotation { get; init; }

    public Vector3D Scale { get; init; }

    public Quaternion RightRotation { get; init; }

    public static DisplayEntitiesTransform Identity { get; } = new();

    public DisplayEntitiesTransform()
    {
        Translation = default;
        LeftRotation = UnitRotation;
        Scale = new Vector3D(1, 1, 1);
        RightRotation = UnitRotation;
    }

    public DisplayEntitiesTransform(Vector3D translation, Quaternion leftRotation, Vector3D scale, Quaternion rightRotation)
    {
        Translation = translation;
        LeftRotation = leftRotation;
        Scale = scale;
        RightRotation = rightRotation;
    }

    /// <summary>由结构化字段重组为 WPF 行向量 <see cref="Matrix3D"/>（与 <see cref="MatrixDecomposer.Compose"/> 同一约定）。</summary>
    public Matrix3D Compose() => MatrixDecomposer.Compose(Translation, LeftRotation, Scale, RightRotation);

    /// <summary>由任意仿射矩阵经 <see cref="MatrixDecomposer.Decompose"/> 折回结构化字段。</summary>
    public static DisplayEntitiesTransform FromMatrix(Matrix3D matrix)
    {
        MatrixDecomposition decomposition = MatrixDecomposer.Decompose(matrix);
        return new DisplayEntitiesTransform(
            decomposition.Translation,
            decomposition.LeftRotation,
            decomposition.Scale,
            decomposition.RightRotation);
    }

    /// <summary>左旋转的四元数对应的 X→Y→Z 欧拉角（度）。</summary>
    public EulerDegrees GetLeftEulerDegrees()
    {
        return MatrixDecomposer.ToEulerDegrees(MatrixDecomposer.ToRotationMatrix(LeftRotation));
    }

    /// <summary>按 X→Y→Z 欧拉角（度）替换左旋转；其他字段不动。</summary>
    public DisplayEntitiesTransform WithLeftEuler(EulerDegrees euler)
    {
        Matrix3D rotationMatrix = MatrixDecomposer.FromEulerDegrees(euler);
        MatrixDecomposition decomposition = MatrixDecomposer.Decompose(rotationMatrix);
        return this with { LeftRotation = decomposition.LeftRotation };
    }

    /// <summary>尝试归一化四元数；长度过小或含非有限分量返回 false（视为无效输入）。</summary>
    public static bool TryNormalize(Quaternion value, out Quaternion normalized)
    {
        normalized = UnitRotation;
        if (!IsFinite(value.X) || !IsFinite(value.Y) || !IsFinite(value.Z) || !IsFinite(value.W))
        {
            return false;
        }
        double length = Math.Sqrt(value.X * value.X + value.Y * value.Y + value.Z * value.Z + value.W * value.W);
        if (length <= 1e-12)
        {
            return false;
        }
        normalized = new Quaternion(value.X / length, value.Y / length, value.Z / length, value.W / length);
        return true;
    }

    /// <summary>读取 JSON 中的 <c>transform</c> 对象；缺省字段按恒等变换补齐，已知字段错误返回中文原因。</summary>
    public static bool TryRead(JsonNode node, string context, out DisplayEntitiesTransform transform, out string error)
    {
        transform = Identity;
        error = string.Empty;
        if (node is null)
        {
            error = $"{context}：transform 不能为空";
            return false;
        }
        if (node is not JsonObject obj)
        {
            error = $"{context}：transform 必须是对象";
            return false;
        }

        Vector3D translation = default;
        if (obj.TryGetPropertyValue("translation", out JsonNode translationNode))
        {
            if (!TryReadVector(translationNode, "translation", context, out translation, out error))
            {
                return false;
            }
        }

        Vector3D scale = new(1, 1, 1);
        if (obj.TryGetPropertyValue("scale", out JsonNode scaleNode))
        {
            if (!TryReadVector(scaleNode, "scale", context, out scale, out error))
            {
                return false;
            }
        }

        Quaternion leftRotation = UnitRotation;
        if (obj.TryGetPropertyValue("left_rotation", out JsonNode leftNode))
        {
            if (!TryReadQuaternion(leftNode, "left_rotation", context, out leftRotation, out error))
            {
                return false;
            }
        }

        Quaternion rightRotation = UnitRotation;
        if (obj.TryGetPropertyValue("right_rotation", out JsonNode rightNode))
        {
            if (!TryReadQuaternion(rightNode, "right_rotation", context, out rightRotation, out error))
            {
                return false;
            }
        }

        transform = new DisplayEntitiesTransform(translation, leftRotation, scale, rightRotation);
        return true;
    }

    /// <summary>把已知字段写入 <paramref name="target"/>；<paramref name="target"/> 由调用方从原 JSON 深拷贝而来，未知键保留。</summary>
    public void WriteTo(JsonObject target)
    {
        target["translation"] = ToJsonArray(Translation);
        target["left_rotation"] = ToJsonArray(LeftRotation);
        target["scale"] = ToJsonArray(Scale);
        target["right_rotation"] = ToJsonArray(RightRotation);
    }

    public static JsonArray ToJsonArray(Vector3D value)
    {
        return [value.X, value.Y, value.Z];
    }

    public static JsonArray ToJsonArray(Quaternion value)
    {
        return [value.X, value.Y, value.Z, value.W];
    }

    public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    public static bool TryReadVector(JsonNode node, string fieldName, string context, out Vector3D vector, out string error)
    {
        vector = default;
        error = string.Empty;
        if (!TryReadNumbers(node, 3, fieldName, context, out double[] numbers, out error))
        {
            return false;
        }
        vector = new Vector3D(numbers[0], numbers[1], numbers[2]);
        return true;
    }

    private static bool TryReadQuaternion(JsonNode node, string fieldName, string context, out Quaternion rotation, out string error)
    {
        rotation = UnitRotation;
        error = string.Empty;
        if (!TryReadNumbers(node, 4, fieldName, context, out double[] numbers, out error))
        {
            return false;
        }
        Quaternion raw = new(numbers[0], numbers[1], numbers[2], numbers[3]);
        if (!TryNormalize(raw, out rotation))
        {
            error = $"{context}：{fieldName} 四元数长度为零或分量非有限数";
            return false;
        }
        return true;
    }

    private static bool TryReadNumbers(JsonNode node, int count, string fieldName, string context, out double[] numbers, out string error)
    {
        numbers = Array.Empty<double>();
        error = string.Empty;
        if (node is not JsonArray array)
        {
            error = $"{context}：{fieldName} 必须是 {count} 个数字的数组";
            return false;
        }
        if (array.Count != count)
        {
            error = $"{context}：{fieldName} 必须恰好包含 {count} 个数字";
            return false;
        }
        double[] result = new double[count];
        for (int index = 0; index < count; index++)
        {
            if (array[index] is not JsonValue value || !value.TryGetValue(out double number) || !IsFinite(number))
            {
                error = $"{context}：{fieldName}[{index}] 必须是有限数字";
                return false;
            }
            result[index] = number;
        }
        numbers = result;
        return true;
    }
}
