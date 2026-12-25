using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Text.Json.Nodes;
using System.Windows.Media.Media3D;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>
/// 动画场景树的节点。支持增删（由视图模型管理父子关系）、显隐切换与「合并」选择路由标记；
/// 携带 v2 结构化字段（transform / pivot / display / model_source / keyframes）并保留载入时的原始 JSON 用于无损写回。
/// 所有编辑属性变化统一通知 <see cref="StateChanged"/>（由会话/编辑器接线，不再直接写盘）。
/// </summary>
public partial class DisplayEntitiesAnimationNode : ObservableObject, IDisplayEntitiesSceneNode
{
    /// <summary>父节点；根级节点为 null。</summary>
    public DisplayEntitiesAnimationNode Parent { get; set; }

    /// <summary>节点状态变化后的回调（由编辑会话接线）。</summary>
    public Action StateChanged { get; set; }

    /// <summary>稳定节点标识。</summary>
    public string Id { get; set; } = DisplayEntitiesIdentity.NewId();

    /// <summary>载入时的原始 JSON 对象；新建节点为 null。</summary>
    internal JsonObject RawJson { get; set; }

    JsonObject IDisplayEntitiesSceneNode.RawJson
    {
        get => RawJson;
        set => RawJson = value;
    }

    IEnumerable<IDisplayEntitiesSceneNode> IDisplayEntitiesSceneNode.Children => Children;

    IReadOnlyList<DisplayEntitiesKeyframe> IDisplayEntitiesSceneNode.Keyframes => Keyframes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KindLabel))]
    [NotifyPropertyChangedFor(nameof(NodeIcon))]
    private DisplayEntitiesAnimationNodeKind kind;

    [ObservableProperty]
    private string name;

    public string KindLabel => Kind.GetKindLabel();

    public string NodeIcon => Kind.GetNodeIcon();

    public ObservableCollection<DisplayEntitiesAnimationNode> Children { get; } = [];

    [ObservableProperty]
    private bool isExpanded;

    [ObservableProperty]
    private bool isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VisibilityLabel))]
    private bool isVisible = true;

    /// <summary>合并开关：开启后选中本节点的任意后代时，默认选中最近的已开启合并的祖先节点。</summary>
    [ObservableProperty]
    private bool isMerged;

    [ObservableProperty]
    private bool isUniqueAccess;

    /// <summary>附加到节点的脚本文件相对路径列表（.mcfunction）。</summary>
    public List<string> Scripts { get; } = [];

    IReadOnlyList<string> IDisplayEntitiesSceneNode.Scripts => Scripts;

    [ObservableProperty]
    private bool hasChildren;

    [ObservableProperty]
    private DisplayEntitiesTransform transform = DisplayEntitiesTransform.Identity;

    [ObservableProperty]
    private Vector3D pivot;

    [ObservableProperty]
    private DisplayEntitiesDisplayData display = new();

    [ObservableProperty]
    private string modelSource = string.Empty;

    /// <summary>节点关键帧集合（按 tick 无序保存，求值时排序）。</summary>
    public ObservableCollection<DisplayEntitiesKeyframe> Keyframes { get; } = [];

    public string VisibilityLabel => IsVisible ? "可见性：可见" : "可见性：隐藏";

    public DisplayEntitiesAnimationNode(string name, DisplayEntitiesAnimationNodeKind kind)
    {
        Name = name;
        Kind = kind;
        Children.CollectionChanged += Children_CollectionChanged;
        Keyframes.CollectionChanged += Keyframes_CollectionChanged;
    }

    /// <summary>手动标记一次已完成的编辑（例如修改 Display 对象内部属性后）。</summary>
    public void NotifyEdited() => StateChanged?.Invoke();

    private void Children_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        HasChildren = Children.Count > 0;
    }

    private void Keyframes_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        StateChanged?.Invoke();
    }

    partial void OnNameChanged(string value)
    {
        StateChanged?.Invoke();
    }

    partial void OnIsVisibleChanged(bool value)
    {
        StateChanged?.Invoke();
    }

    partial void OnIsMergedChanged(bool value)
    {
        StateChanged?.Invoke();
    }

    partial void OnIsUniqueAccessChanged(bool value)
    {
        StateChanged?.Invoke();
    }

    partial void OnKindChanged(DisplayEntitiesAnimationNodeKind value)
    {
        StateChanged?.Invoke();
    }

    partial void OnTransformChanged(DisplayEntitiesTransform value)
    {
        StateChanged?.Invoke();
    }

    partial void OnPivotChanged(Vector3D value)
    {
        StateChanged?.Invoke();
    }

    partial void OnDisplayChanged(DisplayEntitiesDisplayData value)
    {
        StateChanged?.Invoke();
    }

    partial void OnModelSourceChanged(string value)
    {
        StateChanged?.Invoke();
    }
}
