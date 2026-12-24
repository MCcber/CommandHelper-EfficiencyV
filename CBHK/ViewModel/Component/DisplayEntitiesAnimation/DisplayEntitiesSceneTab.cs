using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>顶部场景页签栏中的一个已打开动画场景页签，持有该场景的文档与节点树。</summary>
public partial class DisplayEntitiesSceneTab : ObservableObject
{
    private readonly Action<string> report;
    private readonly DisplayEntitiesSceneDocument document;

    public string FilePath { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TabWidth))]
    private string name;

    [ObservableProperty]
    private Geometry icon;

    [ObservableProperty]
    private DisplayEntitiesSceneKind sceneKind;

    /// <summary>该场景文件自己的场景树（与 .mcscene 文件中的 nodes 字段对应，每个页签各自独立）。</summary>
    public ObservableCollection<DisplayEntitiesAnimationNode> SceneNodes { get; } = [];

    /// <summary>关闭当前页签的命令（绑定到页签头上的关闭按钮）。</summary>
    public IRelayCommand CloseCommand { get; set; }

    /// <summary>
    /// 页签宽度。本地 VectorIconTextTabItem 模板在自动宽度（未设置 Width）下会把两侧的 2px 装饰列撑宽，
    /// 因此由页签按名称长度算出明确宽度供页签样式绑定，名称改变时同步刷新。
    /// </summary>
    public double TabWidth => Math.Clamp(62 + EstimateTextWidth(Name), 96, 320);

    public DisplayEntitiesSceneTab(
        string filePath,
        string name,
        Geometry icon,
        DisplayEntitiesSceneKind sceneKind,
        DisplayEntitiesSceneDocument document,
        Action<string> report)
    {
        this.report = report;
        this.document = document;
        FilePath = filePath;
        Name = name;
        Icon = icon;
        SceneKind = sceneKind;
        foreach (DisplayEntitiesSceneNodeData data in document.LoadNodes())
        {
            DisplayEntitiesAnimationNode node = CreateNode(data);
            SceneNodes.Add(node);
            AttachNode(node);
        }
    }

    private static DisplayEntitiesAnimationNode CreateNode(DisplayEntitiesSceneNodeData data)
    {
        DisplayEntitiesAnimationNode node = new(data.Name, data.Kind)
        {
            IsVisible = data.IsVisible,
            IsMerged = data.IsMerged,
            RawJson = data.RawJson
        };
        foreach (DisplayEntitiesSceneNodeData childData in data.Children)
        {
            DisplayEntitiesAnimationNode child = CreateNode(childData);
            child.Parent = node;
            node.Children.Add(child);
        }
        node.IsExpanded = node.HasChildren;
        return node;
    }

    private void AttachNode(DisplayEntitiesAnimationNode node)
    {
        node.StateChanged = Save;
        foreach (DisplayEntitiesAnimationNode child in node.Children)
        {
            AttachNode(child);
        }
    }

    // 回调始终保存节点所属的页签，即使用户已切换到另一个场景。
    internal void Save()
    {
        try
        {
            document.SaveNodes(SceneNodes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            report($"保存场景失败：{ex.Message}");
        }
    }

    private static double EstimateTextWidth(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }
        double width = 0;
        foreach (char c in text)
        {
            width += c switch
            {
                > '\u2E80' => 12.0,
                ' ' => 3.6,
                _ => 6.8
            };
        }
        return width;
    }
}
