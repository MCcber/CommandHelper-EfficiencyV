using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Utility.Data;
using System.Windows.Media.Media3D;

namespace CBHK.Utility.Data.DisplayEntities;

/// <summary>SNBT 书写助手：统一 InvariantCulture 浮点（确保小数点）、字符串转义、数字类型后缀与确定性复合标签顺序。</summary>
public static class DisplayEntitiesSnbtWriter
{
    public static string Quote(string value)
    {
        return SnbtText.Quote(value ?? string.Empty, SnbtEscapeMode.Multiline);
    }

    public static string QuoteKey(string key)
    {
        return SnbtText.QuoteKey(key);
    }

    public static string FormatBool(bool value) => value ? "1b" : "0b";

    public static string FormatInt(int value) => value.ToString(CultureInfo.InvariantCulture);

    public static string FormatByte(int value) => value.ToString(CultureInfo.InvariantCulture) + "b";

    public static string FormatFloat(double value)
    {
        EnsureFinite(value);
        return EnsureDecimalPoint(value.ToString("R", CultureInfo.InvariantCulture)) + "f";
    }

    public static string FormatDouble(double value)
    {
        EnsureFinite(value);
        return EnsureDecimalPoint(value.ToString("R", CultureInfo.InvariantCulture)) + "d";
    }

    public static string FormatFloatArray(Vector3D value)
    {
        return $"[{FormatFloat(value.X)},{FormatFloat(value.Y)},{FormatFloat(value.Z)}]";
    }

    public static string FormatQuaternionArray(Quaternion value)
    {
        return $"[{FormatFloat(value.X)},{FormatFloat(value.Y)},{FormatFloat(value.Z)},{FormatFloat(value.W)}]";
    }

    public static string FormatFloatList(IEnumerable<double> values)
    {
        return JoinArray(values, FormatFloat);
    }

    public static string FormatIntArray(IEnumerable<int> values)
    {
        return JoinArray(values, FormatInt);
    }

    public static string BuildCompound(IEnumerable<KeyValuePair<string, string>> entries)
    {
        if (entries is null)
        {
            return "{}";
        }
        return "{" + string.Join(",", entries.Select(entry => QuoteKey(entry.Key) + ":" + entry.Value)) + "}";
    }

    public static string BuildList(IEnumerable<string> values)
    {
        return JoinArray(values, value => value ?? string.Empty);
    }

    /// <summary>展示实体 transformation 的 canonical 分解对象。</summary>
    public static string BuildTransformation(DisplayEntitiesTransform transform)
    {
        DisplayEntitiesTransform value = transform ?? DisplayEntitiesTransform.Identity;
        return BuildCompound(
        [
            Pair("translation", FormatFloatArray(value.Translation)),
            Pair("left_rotation", FormatQuaternionArray(value.LeftRotation)),
            Pair("scale", FormatFloatArray(value.Scale)),
            Pair("right_rotation", FormatQuaternionArray(value.RightRotation)),
        ]);
    }

    public static string BuildStringList(IEnumerable<string> values)
    {
        return JoinArray(values, value => Quote(value));
    }

    public static KeyValuePair<string, string> Pair(string key, string value) => new(key, value);

    private static string JoinArray<T>(IEnumerable<T> values, Func<T, string> format)
    {
        if (values is null)
        {
            return "[]";
        }
        return "[" + string.Join(",", values.Select(format)) + "]";
    }

    private static string EnsureDecimalPoint(string text)
    {
        if (text.IndexOf('.') < 0 && text.IndexOf('E') < 0 && text.IndexOf('e') < 0)
        {
            return text + ".0";
        }
        return text;
    }

    private static void EnsureFinite(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new ArgumentException("SNBT 不允许非有限浮点数值", nameof(value));
        }
    }
}
