using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>
/// 单个 .mcscene 场景文档：载入时校验类型与节点树并保留原始 JSON 对象，
/// 保存时只覆盖 nodes 数组及节点的已知字段，根对象与节点的未知字段原样写回。
/// </summary>
public sealed class DisplayEntitiesSceneDocument
{
    private readonly JsonObject root;

    private DisplayEntitiesSceneDocument(string filePath, DisplayEntitiesSceneKind kind, JsonObject root)
    {
        FilePath = filePath;
        Kind = kind;
        this.root = root;
    }

    public string FilePath { get; }

    public DisplayEntitiesSceneKind Kind { get; }

    /// <summary>载入并校验场景文件；失败抛出 InvalidDataException 说明具体原因。</summary>
    public static DisplayEntitiesSceneDocument Load(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            throw new InvalidDataException("文件不存在");
        }
        JsonObject root;
        try
        {
            root = JsonNode.Parse(File.ReadAllText(filePath)) as JsonObject
                ?? throw new InvalidDataException("内容不是有效的 .mcscene 场景文件");
            DisplayEntitiesJsonFile.MaterializeProperties(root);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("内容不是有效的 .mcscene 场景文件", ex);
        }
        catch (ArgumentException ex)
        {
            throw new InvalidDataException("内容不是有效的 .mcscene 场景文件", ex);
        }
        if (!root.TryGetPropertyValue("type", out JsonNode typeNode)
            || typeNode is not JsonValue typeValue
            || !typeValue.TryGetValue(out string typeId)
            || string.IsNullOrWhiteSpace(typeId))
        {
            throw new InvalidDataException("内容不是有效的 .mcscene 场景文件");
        }
        DisplayEntitiesSceneKind kind = DisplayEntitiesSceneKindExtensions.FromTypeId(typeId);
        if (kind == DisplayEntitiesSceneKind.Unknown)
        {
            throw new InvalidDataException($"场景类型未知：{typeId}");
        }
        if (root.TryGetPropertyValue("nodes", out JsonNode nodesNode) && nodesNode is not null && nodesNode is not JsonArray)
        {
            throw new InvalidDataException("场景节点格式无效");
        }
        return new DisplayEntitiesSceneDocument(filePath, kind, root);
    }

    /// <summary>按 nodes 字段构建节点数据树；缺少 nodes 时返回空集合。</summary>
    public ObservableCollection<DisplayEntitiesSceneNodeData> LoadNodes()
    {
        ObservableCollection<DisplayEntitiesSceneNodeData> nodes = [];
        if (root["nodes"] is not JsonArray array)
        {
            return nodes;
        }
        foreach (JsonNode child in array)
        {
            if (child is not JsonObject childObject)
            {
                throw new InvalidDataException("场景节点格式无效");
            }
            nodes.Add(ReadNode(childObject));
        }
        return nodes;
    }

    /// <summary>把场景树写回文档的 nodes 字段并原子保存，保留根对象与节点的未知字段。</summary>
    public void SaveNodes(IEnumerable<IDisplayEntitiesSceneNode> nodes)
    {
        JsonArray array = [];
        if (nodes is not null)
        {
            foreach (IDisplayEntitiesSceneNode node in nodes)
            {
                array.Add(WriteNode(node));
            }
        }
        root["nodes"] = array;
        DisplayEntitiesJsonFile.WriteObjectAtomic(FilePath, root);
    }

    private static DisplayEntitiesSceneNodeData ReadNode(JsonObject obj)
    {
        if (!obj.TryGetPropertyValue("kind", out JsonNode kindNode)
            || kindNode is not JsonValue kindValue
            || !kindValue.TryGetValue(out string kindText)
            || string.IsNullOrWhiteSpace(kindText))
        {
            throw new InvalidDataException("场景节点格式无效");
        }
        if (!Enum.TryParse(kindText, true, out DisplayEntitiesAnimationNodeKind kind)
            || !Enum.IsDefined(typeof(DisplayEntitiesAnimationNodeKind), kind))
        {
            throw new InvalidDataException($"场景节点类型未知：{kindText}");
        }
        string name = obj.TryGetPropertyValue("name", out JsonNode nameNode)
            && nameNode is JsonValue nameValue
            && nameValue.TryGetValue(out string nameText)
            ? nameText
            : kind.ToString();
        DisplayEntitiesSceneNodeData data = new()
        {
            Kind = kind,
            Name = name,
            IsVisible = ReadBool(obj, "visible", true),
            IsMerged = ReadBool(obj, "merged", false),
            RawJson = (JsonObject)obj.DeepClone()
        };
        if (obj.TryGetPropertyValue("children", out JsonNode childrenNode) && childrenNode is not null)
        {
            if (childrenNode is not JsonArray children)
            {
                throw new InvalidDataException("场景节点格式无效");
            }
            foreach (JsonNode child in children)
            {
                if (child is not JsonObject childObject)
                {
                    throw new InvalidDataException("场景节点格式无效");
                }
                data.Children.Add(ReadNode(childObject));
            }
        }
        return data;
    }

    private static JsonObject WriteNode(IDisplayEntitiesSceneNode node)
    {
        JsonObject obj = node.RawJson?.DeepClone() as JsonObject ?? new JsonObject();
        obj["kind"] = node.Kind.ToString();
        obj["name"] = node.Name;
        obj["visible"] = node.IsVisible;
        obj["merged"] = node.IsMerged;
        JsonArray children = [];
        foreach (IDisplayEntitiesSceneNode child in node.Children)
        {
            children.Add(WriteNode(child));
        }
        obj["children"] = children;
        return obj;
    }

    private static bool ReadBool(JsonObject obj, string key, bool fallback)
    {
        if (obj.TryGetPropertyValue(key, out JsonNode node) && node is JsonValue value && value.TryGetValue(out bool flag))
        {
            return flag;
        }
        return fallback;
    }
}
