using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Text.Json.Nodes;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>
/// 动画场景树的节点。支持增删（由视图模型管理父子关系）、显隐切换与「合并」选择路由标记；
/// 并保留载入时的原始 JSON 对象，供场景文档无损写回未知字段。
/// </summary>
public partial class DisplayEntitiesAnimationNode : ObservableObject, IDisplayEntitiesSceneNode
{
    /// <summary>父节点；根级节点为 null。</summary>
    public DisplayEntitiesAnimationNode Parent { get; set; }

    /// <summary>节点持久化状态（名称 / 显隐 / 合并）变化后的回调，由视图模型挂载以写回 .mcscene 文件。</summary>
    public Action StateChanged { get; set; }

    /// <summary>载入时的原始 JSON 对象；新建节点为 null。</summary>
    internal JsonObject RawJson { get; set; }

    JsonObject IDisplayEntitiesSceneNode.RawJson
    {
        get => RawJson;
        set => RawJson = value;
    }

    IEnumerable<IDisplayEntitiesSceneNode> IDisplayEntitiesSceneNode.Children => Children;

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
    private bool hasChildren;

    public string VisibilityLabel => IsVisible ? "可见性：可见" : "可见性：隐藏";

    public DisplayEntitiesAnimationNode(string name, DisplayEntitiesAnimationNodeKind kind)
    {
        Name = name;
        Kind = kind;
        Children.CollectionChanged += Children_CollectionChanged;
    }

    private void Children_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        HasChildren = Children.Count > 0;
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
}
