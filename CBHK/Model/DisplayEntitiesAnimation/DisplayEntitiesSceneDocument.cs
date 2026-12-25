using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media.Media3D;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>
/// 单个 .mcscene 场景文档（v2）：载入时校验类型、设置与节点树，并保留原始 JSON 对象；
/// 保存时只覆盖根对象及节点的已知字段（含 transform/pivot/display/model_source/keyframes），未知字段原样写回。
/// </summary>
public sealed class DisplayEntitiesSceneDocument
{
    private JsonObject root;

    private DisplayEntitiesSceneDocument(string filePath, DisplayEntitiesSceneKind kind, JsonObject root, DisplayEntitiesSceneSettings settings)
    {
        FilePath = filePath;
        Kind = kind;
        this.root = root;
        Settings = settings;
    }

    public string FilePath { get; private set; }

    /// <summary>页签重命名或移动后同步文档保存目标路径。</summary>
    public void UpdateFilePath(string newPath)
    {
        if (!string.IsNullOrWhiteSpace(newPath))
        {
            FilePath = newPath;
        }
    }

    /// <summary>当前根对象副本（用于需要检查/修改元数据的场合）。</summary>
    public JsonObject CloneRoot() => root?.DeepClone() as JsonObject ?? new JsonObject();

    public DisplayEntitiesSceneKind Kind { get; }

    public DisplayEntitiesSceneSettings Settings { get; private set; }

    /// <summary>载入并校验场景文件；失败抛出 InvalidDataException 说明具体原因（含文件路径与节点名）。</summary>
    public static DisplayEntitiesSceneDocument Load(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            throw new InvalidDataException("文件不存在");
        }
        JsonObject root = DisplayEntitiesJsonFile.ReadObject(filePath, "内容不是有效的 .mcscene 场景文件");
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
        DisplayEntitiesSceneSettings settings = DisplayEntitiesSceneSettings.Read(root, filePath, out string settingsError);
        if (settings is null)
        {
            throw new InvalidDataException(settingsError);
        }
        return new DisplayEntitiesSceneDocument(filePath, kind, root, settings);
    }

    /// <summary>返回当前设置的副本。</summary>
    public DisplayEntitiesSceneSettings LoadSettings() => Settings.Clone();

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
                throw new InvalidDataException($"{FilePath}：场景节点格式无效（节点必须是对象）");
            }
            nodes.Add(ReadNode(childObject));
        }
        return nodes;
    }

    /// <summary>按快照写回根对象并原子保存：保留根对象与节点的未知字段，未知的嵌套键也原样保留。</summary>
    public void Save(DisplayEntitiesSceneSettings settings, IReadOnlyList<DisplayEntitiesNodeSnapshot> nodes)
    {
        JsonObject output = root?.DeepClone() as JsonObject ?? new JsonObject();
        settings?.WriteTo(output);
        output["nodes"] = BuildNodeArray(nodes);
        DisplayEntitiesJsonFile.WriteObjectAtomic(FilePath, output);
        root = output;
        Settings = settings?.Clone() ?? new DisplayEntitiesSceneSettings();
    }

    /// <summary>创建并写入一份全新的场景文件（新 UID、按需设置父场景/依赖项与节点快照）。</summary>
    public static string CreateNew(
        string filePath,
        DisplayEntitiesSceneKind kind,
        DisplayEntitiesSceneSettings settings,
        IReadOnlyList<DisplayEntitiesNodeSnapshot> nodes)
    {
        if (kind == DisplayEntitiesSceneKind.Unknown)
        {
            throw new ArgumentException("场景类型未知", nameof(kind));
        }
        DisplayEntitiesSceneSettings effective = settings?.Clone() ?? new DisplayEntitiesSceneSettings();
        effective.EnsureUid();
        JsonObject root = new()
        {
            ["type"] = kind.GetTypeId()
        };
        effective.WriteTo(root);
        root["nodes"] = BuildNodeArray(nodes);
        DisplayEntitiesJsonFile.WriteObjectAtomic(filePath, root);
        return filePath;
    }

    /// <summary>兼容入口：从节点集合保存（内部先捕获快照）。</summary>
    public void SaveNodes(IEnumerable<IDisplayEntitiesSceneNode> nodes)
    {
        Save(Settings, DisplayEntitiesNodeSnapshot.FromAll(nodes));
    }

    private DisplayEntitiesSceneNodeData ReadNode(JsonObject obj)
    {
        string fileContext = FilePath;
        DisplayEntitiesAnimationNodeKind kind = ReadNodeKind(obj, fileContext);
        string name = ReadNodeName(obj, kind, fileContext);
        string context = $"{fileContext} 节点「{name}」";
        string id = ReadNodeId(obj, context);
        bool isVisible = ReadBool(obj, "visible", true, context);
        bool isMerged = ReadBool(obj, "merged", false, context);
        bool isUniqueAccess = ReadBool(obj, "unique_access", false, context);
        List<string> scripts = ReadScripts(obj, context);
        string modelSource = ReadModelSource(obj, context);
        DisplayEntitiesTransform transform = ReadTransform(obj, context);
        Vector3D pivot = ReadPivot(obj, context, kind, modelSource);
        DisplayEntitiesDisplayData display = ReadDisplay(obj, context);
        List<DisplayEntitiesKeyframe> keyframes = ReadKeyframes(obj, context);

        DisplayEntitiesSceneNodeData data = new()
        {
            Id = id,
            Kind = kind,
            Name = name,
            IsVisible = isVisible,
            IsMerged = isMerged,
            IsUniqueAccess = isUniqueAccess,
            Transform = transform,
            Pivot = pivot,
            Display = display,
            ModelSource = modelSource,
            RawJson = (JsonObject)obj.DeepClone(),
        };
        data.Scripts.AddRange(scripts);
        data.Keyframes.AddRange(keyframes);
        ReadChildren(obj, context, data);
        return data;
    }

    private static DisplayEntitiesAnimationNodeKind ReadNodeKind(JsonObject obj, string fileContext)
    {
        if (!obj.TryGetPropertyValue("kind", out JsonNode kindNode)
            || kindNode is not JsonValue kindValue
            || !kindValue.TryGetValue(out string kindText)
            || string.IsNullOrWhiteSpace(kindText))
        {
            throw new InvalidDataException($"{fileContext}：场景节点格式无效（缺少 kind）");
        }
        if (!Enum.TryParse(kindText, true, out DisplayEntitiesAnimationNodeKind kind)
            || !Enum.IsDefined(typeof(DisplayEntitiesAnimationNodeKind), kind))
        {
            throw new InvalidDataException($"{fileContext}：场景节点类型未知：{kindText}");
        }
        return kind;
    }

    private static string ReadNodeName(JsonObject obj, DisplayEntitiesAnimationNodeKind kind, string fileContext)
    {
        string name = kind.ToString();
        if (obj.TryGetPropertyValue("name", out JsonNode nameNode) && nameNode is not null)
        {
            if (nameNode is not JsonValue nameValue || !nameValue.TryGetValue(out string nameText))
            {
                throw new InvalidDataException($"{fileContext}：节点「{name}」的 name 必须是字符串");
            }
            name = nameText;
        }
        return name;
    }

    private static string ReadNodeId(JsonObject obj, string context)
    {
        string id = string.Empty;
        if (obj.TryGetPropertyValue("id", out JsonNode idNode) && idNode is not null)
        {
            if (idNode is not JsonValue idValue || !idValue.TryGetValue(out string idText) || string.IsNullOrWhiteSpace(idText))
            {
                throw new InvalidDataException($"{context}：id 必须是非空字符串");
            }
            id = idText;
        }
        return string.IsNullOrEmpty(id) ? DisplayEntitiesIdentity.NewId() : id;
    }

    private static List<string> ReadScripts(JsonObject obj, string context)
    {
        List<string> scripts = [];
        if (obj.TryGetPropertyValue("scripts", out JsonNode scriptsNode) && scriptsNode is not null)
        {
            if (scriptsNode is not JsonArray scriptArray)
            {
                throw new InvalidDataException($"{context}：scripts 必须是字符串数组");
            }
            foreach (JsonNode scriptNode in scriptArray)
            {
                if (scriptNode is not JsonValue scriptValue || !scriptValue.TryGetValue(out string scriptText))
                {
                    throw new InvalidDataException($"{context}：scripts 必须是字符串数组");
                }
                string script = scriptText?.Trim() ?? string.Empty;
                if (script.Length > 0 && !scripts.Contains(script, StringComparer.OrdinalIgnoreCase))
                {
                    scripts.Add(script);
                }
            }
        }
        return scripts;
    }

    private static string ReadModelSource(JsonObject obj, string context)
    {
        string modelSource = string.Empty;
        if (obj.TryGetPropertyValue("model_source", out JsonNode modelSourceNode) && modelSourceNode is not null)
        {
            if (modelSourceNode is not JsonValue modelSourceValue || !modelSourceValue.TryGetValue(out string modelSourceText))
            {
                throw new InvalidDataException($"{context}：model_source 必须是字符串");
            }
            modelSource = modelSourceText;
        }
        return modelSource;
    }

    private static DisplayEntitiesTransform ReadTransform(JsonObject obj, string context)
    {
        DisplayEntitiesTransform transform = DisplayEntitiesTransform.Identity;
        if (obj.TryGetPropertyValue("transform", out JsonNode transformNode))
        {
            if (!DisplayEntitiesTransform.TryRead(transformNode, context, out transform, out string error))
            {
                throw new InvalidDataException(error);
            }
        }
        return transform;
    }

    private Vector3D ReadPivot(JsonObject obj, string context, DisplayEntitiesAnimationNodeKind kind, string modelSource)
    {
        if (obj.TryGetPropertyValue("pivot", out JsonNode pivotNode))
        {
            if (!DisplayEntitiesTransform.TryReadVector(pivotNode, "pivot", context, out Vector3D pivot, out string error))
            {
                throw new InvalidDataException(error);
            }
            return pivot;
        }
        return DisplayEntitiesPivotDefaults.Compute(kind, modelSource, FilePath);
    }

    private static DisplayEntitiesDisplayData ReadDisplay(JsonObject obj, string context)
    {
        if (obj.TryGetPropertyValue("display", out JsonNode displayNode))
        {
            if (!DisplayEntitiesDisplayData.TryRead(displayNode, context, out DisplayEntitiesDisplayData display, out string error))
            {
                throw new InvalidDataException(error);
            }
            return display;
        }
        return new DisplayEntitiesDisplayData();
    }

    private static List<DisplayEntitiesKeyframe> ReadKeyframes(JsonObject obj, string context)
    {
        List<DisplayEntitiesKeyframe> keyframes = [];
        if (obj.TryGetPropertyValue("keyframes", out JsonNode keyframesNode) && keyframesNode is not null)
        {
            if (keyframesNode is not JsonArray keyframeArray)
            {
                throw new InvalidDataException($"{context}：keyframes 必须是数组");
            }
            HashSet<int> ticks = [];
            for (int index = 0; index < keyframeArray.Count; index++)
            {
                if (keyframeArray[index] is not JsonObject keyframeObject)
                {
                    throw new InvalidDataException($"{context}：关键帧[{index}] 必须是对象");
                }
                if (!DisplayEntitiesKeyframe.TryRead(keyframeObject, $"{context} 关键帧[{index}]", out DisplayEntitiesKeyframe keyframe, out string error))
                {
                    throw new InvalidDataException(error);
                }
                if (!ticks.Add(keyframe.Tick))
                {
                    throw new InvalidDataException($"{context}：关键帧 tick {keyframe.Tick} 重复");
                }
                keyframes.Add(keyframe);
            }
        }
        return keyframes;
    }

    private void ReadChildren(JsonObject obj, string context, DisplayEntitiesSceneNodeData data)
    {
        if (obj.TryGetPropertyValue("children", out JsonNode childrenNode) && childrenNode is not null)
        {
            if (childrenNode is not JsonArray children)
            {
                throw new InvalidDataException($"{context}：children 必须是数组");
            }
            foreach (JsonNode child in children)
            {
                if (child is not JsonObject childObject)
                {
                    throw new InvalidDataException($"{context}：子节点必须是对象");
                }
                data.Children.Add(ReadNode(childObject));
            }
        }
    }

    private static JsonArray BuildNodeArray(IReadOnlyList<DisplayEntitiesNodeSnapshot> nodes)
    {
        JsonArray array = [];
        if (nodes is not null)
        {
            foreach (DisplayEntitiesNodeSnapshot node in nodes)
            {
                if (node is not null)
                {
                    array.Add(WriteNode(node));
                }
            }
        }
        return array;
    }

    private static JsonObject WriteNode(DisplayEntitiesNodeSnapshot node)
    {
        JsonObject obj = node.RawJson?.DeepClone() as JsonObject ?? new JsonObject();
        obj["id"] = node.Id ?? string.Empty;
        obj["kind"] = node.Kind.ToString();
        obj["name"] = node.Name ?? string.Empty;
        obj["visible"] = node.IsVisible;
        obj["merged"] = node.IsMerged;
        if (node.IsUniqueAccess)
        {
            obj["unique_access"] = true;
        }
        else
        {
            obj.Remove("unique_access");
        }
        if (node.Scripts is not null && node.Scripts.Count > 0)
        {
            JsonArray scripts = [];
            foreach (string script in node.Scripts)
            {
                if (!string.IsNullOrWhiteSpace(script))
                {
                    scripts.Add(script);
                }
            }
            if (scripts.Count > 0)
            {
                obj["scripts"] = scripts;
            }
            else
            {
                obj.Remove("scripts");
            }
        }
        else
        {
            obj.Remove("scripts");
        }

        JsonObject transform = obj["transform"] as JsonObject ?? new JsonObject();
        (node.Transform ?? DisplayEntitiesTransform.Identity).WriteTo(transform);
        obj["transform"] = transform;
        obj["pivot"] = DisplayEntitiesTransform.ToJsonArray(node.Pivot);

        JsonObject display = obj["display"] as JsonObject ?? new JsonObject();
        (node.Display ?? new DisplayEntitiesDisplayData()).WriteTo(display, node.Kind);
        obj["display"] = display;

        if (!string.IsNullOrWhiteSpace(node.ModelSource))
        {
            obj["model_source"] = node.ModelSource;
        }
        else
        {
            obj.Remove("model_source");
        }

        JsonArray keyframes = [];
        if (node.Keyframes is not null)
        {
            foreach (DisplayEntitiesKeyframe keyframe in node.Keyframes)
            {
                if (keyframe is null)
                {
                    continue;
                }
                JsonObject keyframeObject = keyframe.RawJson?.DeepClone() as JsonObject ?? new JsonObject();
                keyframe.WriteTo(keyframeObject);
                keyframes.Add(keyframeObject);
            }
        }
        obj["keyframes"] = keyframes;

        JsonArray children = [];
        if (node.Children is not null)
        {
            foreach (DisplayEntitiesNodeSnapshot child in node.Children)
            {
                if (child is not null)
                {
                    children.Add(WriteNode(child));
                }
            }
        }
        obj["children"] = children;
        return obj;
    }

    private static bool ReadBool(JsonObject obj, string key, bool fallback, string context)
    {
        if (obj.TryGetPropertyValue(key, out JsonNode node) && node is not null)
        {
            if (node is not JsonValue value || !value.TryGetValue(out bool flag))
            {
                throw new InvalidDataException($"{context}：{key} 必须是布尔值");
            }
            return flag;
        }
        return fallback;
    }
}
