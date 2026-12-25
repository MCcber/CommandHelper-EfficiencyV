using CBHK.Utility.Data;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows.Media.Media3D;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>不可变节点快照：用于撤销/重做与脏比较，包含节点全部编辑字段与原始未知 JSON。</summary>
public sealed class DisplayEntitiesNodeSnapshot
{
    public string Id { get; init; } = string.Empty;
    public DisplayEntitiesAnimationNodeKind Kind { get; init; }
    public string Name { get; init; } = string.Empty;
    public bool IsVisible { get; init; } = true;
    public bool IsMerged { get; init; }
    public bool IsUniqueAccess { get; init; }
    public IReadOnlyList<string> Scripts { get; init; } = Array.Empty<string>();
    public DisplayEntitiesTransform Transform { get; init; } = DisplayEntitiesTransform.Identity;
    public Vector3D Pivot { get; init; }
    public DisplayEntitiesDisplayData Display { get; init; } = new();
    public string ModelSource { get; init; } = string.Empty;
    public IReadOnlyList<DisplayEntitiesKeyframe> Keyframes { get; init; } = Array.Empty<DisplayEntitiesKeyframe>();
    public JsonObject RawJson { get; init; }
    public IReadOnlyList<DisplayEntitiesNodeSnapshot> Children { get; init; } = Array.Empty<DisplayEntitiesNodeSnapshot>();

    /// <summary>从可编辑节点（文档数据或视图模型节点）捕获不可变快照（RawJson 深拷贝）。</summary>
    public static DisplayEntitiesNodeSnapshot From(IDisplayEntitiesSceneNode node)
    {
        return CopyFromNode(node, id => id ?? string.Empty);
    }

    public static IReadOnlyList<DisplayEntitiesNodeSnapshot> FromAll(IEnumerable<IDisplayEntitiesSceneNode> nodes)
    {
        return CopyList(nodes, From);
    }

    /// <summary>把文档节点数据转换为不可变快照，可重新生成全部节点 Id（用于实例化、继承与复制）。</summary>
    public static DisplayEntitiesNodeSnapshot FromData(DisplayEntitiesSceneNodeData node, bool regenerateIds = true)
    {
        return CopyFromNode(node, id => regenerateIds || string.IsNullOrEmpty(id) ? DisplayEntitiesIdentity.NewId() : id);
    }

    public static IReadOnlyList<DisplayEntitiesNodeSnapshot> FromDataList(IEnumerable<DisplayEntitiesSceneNodeData> nodes, bool regenerateIds = true)
    {
        return CopyList(nodes, node => FromData(node, regenerateIds));
    }

    /// <summary>深拷贝快照并可重新生成整棵子树的节点 Id。</summary>
    public static DisplayEntitiesNodeSnapshot CloneWithIds(DisplayEntitiesNodeSnapshot snapshot, bool regenerateIds = true)
    {
        return CopySnapshot(snapshot, id => regenerateIds ? DisplayEntitiesIdentity.NewId() : id);
    }

    public static IReadOnlyList<DisplayEntitiesNodeSnapshot> CloneListWithIds(IEnumerable<DisplayEntitiesNodeSnapshot> snapshots, bool regenerateIds = true)
    {
        return CopyList(snapshots, snapshot => CloneWithIds(snapshot, regenerateIds));
    }

    private static DisplayEntitiesNodeSnapshot CopyFromNode(IDisplayEntitiesSceneNode node, Func<string, string> idFactory)
    {
        if (node is null)
        {
            return null;
        }
        List<DisplayEntitiesNodeSnapshot> children = [];
        if (node.Children is not null)
        {
            foreach (IDisplayEntitiesSceneNode child in node.Children)
            {
                children.Add(CopyFromNode(child, idFactory));
            }
        }
        return CopyCore(
            node.Id,
            node.Kind,
            node.Name ?? string.Empty,
            node.IsVisible,
            node.IsMerged,
            node.IsUniqueAccess,
            node.Scripts,
            node.Transform ?? DisplayEntitiesTransform.Identity,
            node.Pivot,
            node.Display,
            node.ModelSource ?? string.Empty,
            node.Keyframes,
            node.RawJson,
            children,
            idFactory);
    }

    private static DisplayEntitiesNodeSnapshot CopySnapshot(DisplayEntitiesNodeSnapshot snapshot, Func<string, string> idFactory)
    {
        if (snapshot is null)
        {
            return null;
        }
        List<DisplayEntitiesNodeSnapshot> children = [];
        if (snapshot.Children is not null)
        {
            foreach (DisplayEntitiesNodeSnapshot child in snapshot.Children)
            {
                children.Add(CopySnapshot(child, idFactory));
            }
        }
        return CopyCore(
            snapshot.Id,
            snapshot.Kind,
            snapshot.Name ?? string.Empty,
            snapshot.IsVisible,
            snapshot.IsMerged,
            snapshot.IsUniqueAccess,
            snapshot.Scripts,
            snapshot.Transform ?? DisplayEntitiesTransform.Identity,
            snapshot.Pivot,
            snapshot.Display,
            snapshot.ModelSource ?? string.Empty,
            snapshot.Keyframes,
            snapshot.RawJson,
            children,
            idFactory);
    }

    private static DisplayEntitiesNodeSnapshot CopyCore(
        string sourceId,
        DisplayEntitiesAnimationNodeKind kind,
        string name,
        bool isVisible,
        bool isMerged,
        bool isUniqueAccess,
        IEnumerable<string> scripts,
        DisplayEntitiesTransform transform,
        Vector3D pivot,
        DisplayEntitiesDisplayData display,
        string modelSource,
        IEnumerable<DisplayEntitiesKeyframe> keyframes,
        JsonObject rawJson,
        IReadOnlyList<DisplayEntitiesNodeSnapshot> children,
        Func<string, string> idFactory)
    {
        List<string> scriptList = [];
        if (scripts is not null)
        {
            scriptList.AddRange(scripts);
        }
        List<DisplayEntitiesKeyframe> keyframeList = [];
        if (keyframes is not null)
        {
            foreach (DisplayEntitiesKeyframe keyframe in keyframes)
            {
                if (keyframe is not null)
                {
                    keyframeList.Add(keyframe.Clone());
                }
            }
        }
        return new DisplayEntitiesNodeSnapshot
        {
            Id = idFactory(sourceId),
            Kind = kind,
            Name = name,
            IsVisible = isVisible,
            IsMerged = isMerged,
            IsUniqueAccess = isUniqueAccess,
            Scripts = scriptList,
            Transform = transform ?? DisplayEntitiesTransform.Identity,
            Pivot = pivot,
            Display = display?.Clone() ?? new DisplayEntitiesDisplayData(),
            ModelSource = modelSource ?? string.Empty,
            Keyframes = keyframeList,
            RawJson = rawJson?.DeepClone() as JsonObject,
            Children = children ?? Array.Empty<DisplayEntitiesNodeSnapshot>(),
        };
    }

    private static IReadOnlyList<DisplayEntitiesNodeSnapshot> CopyList<T>(IEnumerable<T> items, Func<T, DisplayEntitiesNodeSnapshot> copy)
    {
        List<DisplayEntitiesNodeSnapshot> result = [];
        if (items is not null)
        {
            foreach (T item in items)
            {
                if (item is not null)
                {
                    DisplayEntitiesNodeSnapshot snapshot = copy(item);
                    if (snapshot is not null)
                    {
                        result.Add(snapshot);
                    }
                }
            }
        }
        return result;
    }

    public override bool Equals(object obj)
    {
        if (obj is not DisplayEntitiesNodeSnapshot other)
        {
            return false;
        }
        return string.Equals(Id, other.Id, StringComparison.Ordinal)
            && Kind == other.Kind
            && string.Equals(Name, other.Name, StringComparison.Ordinal)
            && IsVisible == other.IsVisible
            && IsMerged == other.IsMerged
            && IsUniqueAccess == other.IsUniqueAccess
            && DisplayEntitiesListEquality.ListsEqual(Scripts, other.Scripts)
            && Equals(Transform, other.Transform)
            && Pivot.Equals(other.Pivot)
            && Equals(Display, other.Display)
            && string.Equals(ModelSource, other.ModelSource, StringComparison.Ordinal)
            && DisplayEntitiesListEquality.ListsEqual(Keyframes, other.Keyframes)
            && DisplayEntitiesJsonFile.JsonEquals(RawJson, other.RawJson)
            && DisplayEntitiesListEquality.ListsEqual(Children, other.Children);
    }

    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(Id, StringComparer.Ordinal);
        hash.Add(Kind);
        hash.Add(Name, StringComparer.Ordinal);
        hash.Add(IsVisible);
        hash.Add(IsMerged);
        hash.Add(IsUniqueAccess);
        foreach (string script in Scripts ?? [])
        {
            hash.Add(script ?? string.Empty, StringComparer.Ordinal);
        }
        hash.Add(Transform);
        hash.Add(Pivot);
        hash.Add(Display);
        hash.Add(ModelSource, StringComparer.Ordinal);
        foreach (DisplayEntitiesKeyframe keyframe in Keyframes ?? [])
        {
            hash.Add(keyframe);
        }
        hash.Add(RawJson?.ToJsonString() ?? string.Empty, StringComparer.Ordinal);
        foreach (DisplayEntitiesNodeSnapshot child in Children ?? [])
        {
            hash.Add(child);
        }
        return hash.ToHashCode();
    }
}

/// <summary>整场景不可变快照：设置 + 根节点树；用作撤销栈的备忘录状态。</summary>
public sealed class DisplayEntitiesSceneSnapshot
{
    public DisplayEntitiesSceneSettings Settings { get; }
    public IReadOnlyList<DisplayEntitiesNodeSnapshot> Nodes { get; }

    public DisplayEntitiesSceneSnapshot(DisplayEntitiesSceneSettings settings, IReadOnlyList<DisplayEntitiesNodeSnapshot> nodes)
    {
        Settings = settings?.Clone() ?? new DisplayEntitiesSceneSettings();
        Nodes = nodes ?? Array.Empty<DisplayEntitiesNodeSnapshot>();
    }

    public override bool Equals(object obj)
    {
        if (obj is not DisplayEntitiesSceneSnapshot other)
        {
            return false;
        }
        if (!Equals(Settings, other.Settings))
        {
            return false;
        }
        return DisplayEntitiesListEquality.ListsEqual(Nodes, other.Nodes);
    }

    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(Settings);
        foreach (DisplayEntitiesNodeSnapshot node in Nodes ?? [])
        {
            hash.Add(node);
        }
        return hash.ToHashCode();
    }
}

/// <summary>节点轴心（pivot）默认值：模型源取几何包围盒中心，代用体以原点为几何中心。</summary>
public static class DisplayEntitiesPivotDefaults
{
    public static Vector3D Compute(DisplayEntitiesAnimationNodeKind kind, string modelSource, string sceneFilePath)
    {
        if (kind is DisplayEntitiesAnimationNodeKind.Root or DisplayEntitiesAnimationNodeKind.Marker)
        {
            return default;
        }
        if (string.IsNullOrWhiteSpace(modelSource))
        {
            return default;
        }
        try
        {
            string directory = string.IsNullOrWhiteSpace(sceneFilePath) ? null : Path.GetDirectoryName(sceneFilePath);
            if (string.IsNullOrEmpty(directory))
            {
                return default;
            }
            string fullPath = Path.GetFullPath(Path.Combine(directory, modelSource.Replace('/', Path.DirectorySeparatorChar)));
            if (!File.Exists(fullPath))
            {
                return default;
            }
            string json = File.ReadAllText(fullPath);
            if (!GeoModelParser.TryParseAll(json, out ImmutableArray<CBHK.Model.Geo.GeoModel> models, out _) || models.IsDefaultOrEmpty)
            {
                return default;
            }
            Rect3D bounds = GeoMeshBuilder.Build(models[0]).Bounds;
            if (bounds.IsEmpty)
            {
                return default;
            }
            return new Vector3D(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2);
        }
        catch (Exception)
        {
            return default;
        }
    }
}

/// <summary>有序列表的逐项相等比较：按默认相等比较器手写循环，避免热路径 LINQ 分配。</summary>
internal static class DisplayEntitiesListEquality
{
    public static bool ListsEqual<T>(IReadOnlyList<T> left, IReadOnlyList<T> right)
    {
        IReadOnlyList<T> a = left ?? Array.Empty<T>();
        IReadOnlyList<T> b = right ?? Array.Empty<T>();
        if (a.Count != b.Count)
        {
            return false;
        }
        for (int index = 0; index < a.Count; index++)
        {
            if (!EqualityComparer<T>.Default.Equals(a[index], b[index]))
            {
                return false;
            }
        }
        return true;
    }
}

/// <summary>场景节点树计数：文档节点数据与视图模型节点共用的递归入口。</summary>
public static class DisplayEntitiesSceneNodeCounter
{
    public static int Count(IEnumerable<IDisplayEntitiesSceneNode> nodes)
    {
        int count = 0;
        if (nodes is null)
        {
            return 0;
        }
        foreach (IDisplayEntitiesSceneNode node in nodes)
        {
            if (node is not null)
            {
                count += 1 + Count(node.Children);
            }
        }
        return count;
    }
}
