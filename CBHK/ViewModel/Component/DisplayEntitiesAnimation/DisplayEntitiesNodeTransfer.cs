using CBHK.Model.DisplayEntitiesAnimation;
using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Windows.Media.Media3D;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>节点子树复制/实例化工厂：把节点、快照或文档节点数据转换为新节点树，字段清单集中在此。</summary>
public static class DisplayEntitiesNodeTransfer
{
    /// <summary>深拷贝一棵节点树并重新生成全部节点 Id；nameMutator 仅在根节点或指定层级调整名称。</summary>
    public static DisplayEntitiesAnimationNode CloneNode(
        DisplayEntitiesAnimationNode source,
        Action<DisplayEntitiesAnimationNode, bool> nameMutator,
        bool regenerateIds,
        Action stateChanged,
        bool isRoot = true)
    {
        if (source is null)
        {
            return null;
        }
        DisplayEntitiesAnimationNode clone = CreateNodeCore(
            source.Name,
            source.Kind,
            regenerateIds ? DisplayEntitiesIdentity.NewId() : source.Id,
            source.IsVisible,
            source.IsMerged,
            source.IsUniqueAccess,
            source.Scripts,
            source.Transform,
            source.Pivot,
            source.Display,
            source.ModelSource,
            source.Keyframes,
            source.RawJson,
            stateChanged);
        foreach (DisplayEntitiesAnimationNode child in source.Children)
        {
            DisplayEntitiesAnimationNode clonedChild = CloneNode(child, nameMutator, regenerateIds, stateChanged, isRoot: false);
            clonedChild.Parent = clone;
            clone.Children.Add(clonedChild);
        }
        nameMutator?.Invoke(clone, isRoot);
        clone.IsExpanded = source.IsExpanded || clone.HasChildren;
        return clone;
    }

    /// <summary>把节点子树快照转换为带新 Id 的节点树。</summary>
    public static DisplayEntitiesAnimationNode CreateFromSnapshot(
        DisplayEntitiesNodeSnapshot snapshot,
        Action stateChanged,
        bool regenerateIds = true,
        Action<DisplayEntitiesAnimationNode, bool> nameMutator = null,
        bool isRoot = true)
    {
        return CreateFromSnapshotCore(snapshot, stateChanged, id => regenerateIds ? DisplayEntitiesIdentity.NewId() : id, nameMutator, isRoot, null);
    }

    /// <summary>把文档节点数据转换为节点树（保留载入的 Id，空 Id 补齐新 Id）。</summary>
    internal static DisplayEntitiesAnimationNode CreateFromData(DisplayEntitiesSceneNodeData data)
    {
        if (data is null)
        {
            return null;
        }
        DisplayEntitiesAnimationNode node = CreateNodeCore(
            data.Name,
            data.Kind,
            DisplayEntitiesIdentity.EnsureId(data.Id),
            data.IsVisible,
            data.IsMerged,
            data.IsUniqueAccess,
            data.Scripts,
            data.Transform,
            data.Pivot,
            data.Display,
            data.ModelSource,
            data.Keyframes,
            data.RawJson,
            null);
        foreach (DisplayEntitiesSceneNodeData childData in data.Children)
        {
            DisplayEntitiesAnimationNode child = CreateFromData(childData);
            child.Parent = node;
            node.Children.Add(child);
        }
        node.IsExpanded = node.HasChildren;
        return node;
    }

    /// <summary>按快照恢复节点树并保留展开状态字典（页签撤销/重做回填用），空 Id 补齐新 Id。</summary>
    internal static DisplayEntitiesAnimationNode CreateFromSnapshot(DisplayEntitiesNodeSnapshot snapshot, Dictionary<string, bool> expanded)
    {
        return CreateFromSnapshotCore(snapshot, null, DisplayEntitiesIdentity.EnsureId, null, true, expanded);
    }

    private static DisplayEntitiesAnimationNode CreateFromSnapshotCore(
        DisplayEntitiesNodeSnapshot snapshot,
        Action stateChanged,
        Func<string, string> idFactory,
        Action<DisplayEntitiesAnimationNode, bool> nameMutator,
        bool isRoot,
        Dictionary<string, bool> expanded)
    {
        if (snapshot is null)
        {
            return null;
        }
        DisplayEntitiesAnimationNode node = CreateNodeCore(
            snapshot.Name,
            snapshot.Kind,
            idFactory(snapshot.Id),
            snapshot.IsVisible,
            snapshot.IsMerged,
            snapshot.IsUniqueAccess,
            snapshot.Scripts,
            snapshot.Transform,
            snapshot.Pivot,
            snapshot.Display,
            snapshot.ModelSource,
            snapshot.Keyframes,
            snapshot.RawJson,
            stateChanged);
        foreach (DisplayEntitiesNodeSnapshot childSnapshot in snapshot.Children ?? [])
        {
            DisplayEntitiesAnimationNode child = CreateFromSnapshotCore(childSnapshot, stateChanged, idFactory, nameMutator, isRoot: false, expanded);
            if (child is null)
            {
                continue;
            }
            child.Parent = node;
            node.Children.Add(child);
        }
        nameMutator?.Invoke(node, isRoot);
        node.IsExpanded = expanded is not null && expanded.TryGetValue(node.Id, out bool wasExpanded) ? wasExpanded : node.HasChildren;
        return node;
    }

    private static DisplayEntitiesAnimationNode CreateNodeCore(
        string name,
        DisplayEntitiesAnimationNodeKind kind,
        string id,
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
        Action stateChanged)
    {
        DisplayEntitiesAnimationNode node = new(name, kind)
        {
            Id = id,
            IsVisible = isVisible,
            IsMerged = isMerged,
            IsUniqueAccess = isUniqueAccess,
            Transform = transform ?? DisplayEntitiesTransform.Identity,
            Pivot = pivot,
            Display = display?.Clone() ?? new DisplayEntitiesDisplayData(),
            ModelSource = modelSource ?? string.Empty,
            RawJson = rawJson?.DeepClone() as JsonObject,
            StateChanged = stateChanged,
        };
        if (scripts is not null)
        {
            node.Scripts.AddRange(scripts);
        }
        if (keyframes is not null)
        {
            foreach (DisplayEntitiesKeyframe keyframe in keyframes)
            {
                if (keyframe is not null)
                {
                    node.Keyframes.Add(keyframe.Clone());
                }
            }
        }
        return node;
    }

    public static IReadOnlyList<DisplayEntitiesNodeSnapshot> CloneSnapshots(IEnumerable<DisplayEntitiesNodeSnapshot> snapshots, bool regenerateIds = true)
    {
        return DisplayEntitiesNodeSnapshot.CloneListWithIds(snapshots, regenerateIds);
    }
}
