using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>JSON 文件的共用读写：统一缩进/中文不转义选项、UTF-8 无 BOM CRLF 的临时文件原子替换，以及字符串数组解析。</summary>
internal static class DisplayEntitiesJsonFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    /// <summary>读取 JSON 根对象；语法错误抛出 JsonException，重复属性或根不是对象抛出 InvalidDataException。</summary>
    public static JsonObject ReadObject(string filePath)
    {
        try
        {
            return ParseObject(filePath, "不是有效的 JSON 对象");
        }
        catch (ArgumentException ex)
        {
            throw new InvalidDataException("JSON 包含重复属性", ex);
        }
    }

    /// <summary>以统一的无效文档文案读取 JSON 根对象：语法错误、重复属性与根不是对象都转为 InvalidDataException。</summary>
    public static JsonObject ReadObject(string filePath, string invalidMessage)
    {
        try
        {
            return ParseObject(filePath, invalidMessage);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(invalidMessage, ex);
        }
        catch (ArgumentException ex)
        {
            throw new InvalidDataException(invalidMessage, ex);
        }
    }

    private static JsonObject ParseObject(string filePath, string invalidMessage)
    {
        JsonNode root = JsonNode.Parse(File.ReadAllText(filePath));
        JsonObject obj = root as JsonObject ?? throw new InvalidDataException(invalidMessage);
        MaterializeProperties(obj);
        return obj;
    }

    /// <summary>递归枚举 JSON 对象与数组，迫使延迟解析的 JsonObject 建立属性表以暴露重复属性。</summary>
    internal static void MaterializeProperties(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            foreach (KeyValuePair<string, JsonNode> property in obj)
            {
                MaterializeProperties(property.Value);
            }
        }
        else if (node is JsonArray array)
        {
            foreach (JsonNode item in array)
            {
                MaterializeProperties(item);
            }
        }
    }

    /// <summary>把根对象写入目标文件：先写同目录临时文件再覆盖，保留 CRLF 与 UTF-8 无 BOM。</summary>
    public static void WriteObjectAtomic(string filePath, JsonObject root)
    {
        string directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
        string temporary = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporary, root.ToJsonString(Options) + "\r\n", new UTF8Encoding(false));
            File.Move(temporary, filePath, true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    /// <summary>读取字符串数组：忽略非字符串与空白项，按忽略大小写去重。</summary>
    public static List<string> ReadStringArray(JsonNode node)
    {
        List<string> result = [];
        if (node is not JsonArray array)
        {
            return result;
        }
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonNode item in array)
        {
            if (item is JsonValue value && value.TryGetValue(out string text)
                && !string.IsNullOrWhiteSpace(text) && seen.Add(text.Trim()))
            {
                result.Add(text.Trim());
            }
        }
        return result;
    }

    /// <summary>读取场景数组：逐项保留；空串、非字符串与空白项规整为空字符串，供检查与移除缺失项识别。</summary>
    public static List<string> ReadSceneArray(JsonNode node)
    {
        List<string> result = [];
        if (node is not JsonArray array)
        {
            return result;
        }
        foreach (JsonNode item in array)
        {
            if (item is JsonValue value && value.TryGetValue(out string text))
            {
                result.Add(text.Trim());
            }
            else
            {
                result.Add(string.Empty);
            }
        }
        return result;
    }

    public static string ReadString(JsonObject obj, string key)
    {
        if (obj.TryGetPropertyValue(key, out JsonNode node) && node is JsonValue value && value.TryGetValue(out string text))
        {
            return text;
        }
        return string.Empty;
    }

    public static JsonArray ToJsonArray(IEnumerable<string> values)
    {
        JsonArray array = [];
        if (values is not null)
        {
            foreach (string value in values)
            {
                array.Add(value);
            }
        }
        return array;
    }

    /// <summary>比较两个 JSON 对象内容是否等价（null 与引用相同分别处理）；供快照与关键帧相等比较共用。</summary>
    public static bool JsonEquals(JsonObject left, JsonObject right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }
        if (left is null || right is null)
        {
            return false;
        }
        return JsonNode.DeepEquals(left, right);
    }
}
