using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Editing;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>顶部场景页签栏中的一个已打开动画场景页签，持有该场景的文档、编辑会话与节点树。</summary>
public partial class DisplayEntitiesSceneTab : ObservableObject
{
    private readonly Action<string> report;
    private readonly DisplayEntitiesSceneDocument document;

    public string FilePath { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TabWidth))]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    private string name;

    [ObservableProperty]
    private Geometry icon;

    [ObservableProperty]
    private DisplayEntitiesSceneKind sceneKind;

    /// <summary>该场景的编辑会话（撤销栈、事务、脏标记与保存协调）。</summary>
    public DisplayEntitiesSceneSession Session { get; }

    /// <summary>该场景文件自己的场景树（与 .mcscene 文件中的 nodes 字段对应，每个页签各自独立）。</summary>
    public ObservableCollection<DisplayEntitiesAnimationNode> SceneNodes { get; } = [];

    /// <summary>关闭当前页签的命令（绑定到页签头上的关闭按钮）。</summary>
    public IRelayCommand CloseCommand { get; set; }

    /// <summary>是否有未保存修改。</summary>
    public bool IsDirty => Session?.IsDirty == true;

    /// <summary>页签显示名：脏状态在名称后追加 *。</summary>
    public string DisplayName => IsDirty ? $"{Name} *" : Name;

    /// <summary>
    /// 页签宽度。本地 VectorIconTextTabItem 模板在自动宽度（未设置 Width）下会把两侧的 2px 装饰列撑宽，
    /// 因此由页签按名称长度算出明确宽度供页签样式绑定，名称/脏状态改变时同步刷新。
    /// </summary>
    public double TabWidth => Math.Clamp(62 + EstimateTextWidth(DisplayName), 96, 320);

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
        }
        Session = new DisplayEntitiesSceneSession(document, CaptureNodes, ApplySnapshot);
        foreach (DisplayEntitiesAnimationNode node in SceneNodes)
        {
            AttachNode(node);
        }
        Session.Changed += Session_Changed;
        Session.DirtyChanged += Session_DirtyChanged;
    }

    private void Session_Changed(object sender, EventArgs e)
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(TabWidth));
    }

    private void Session_DirtyChanged(object sender, EventArgs e)
    {
        Session_Changed(sender, e);
    }

    private IReadOnlyList<DisplayEntitiesNodeSnapshot> CaptureNodes()
    {
        return DisplayEntitiesNodeSnapshot.FromAll(SceneNodes);
    }

    private void ApplySnapshot(DisplayEntitiesSceneSnapshot snapshot)
    {
        Dictionary<string, bool> expanded = [];
        CollectExpanded(SceneNodes, expanded);
        SceneNodes.Clear();
        foreach (DisplayEntitiesNodeSnapshot node in snapshot?.Nodes ?? [])
        {
            DisplayEntitiesAnimationNode created = DisplayEntitiesNodeTransfer.CreateFromSnapshot(node, expanded);
            if (created is not null)
            {
                SceneNodes.Add(created);
            }
        }
        foreach (DisplayEntitiesAnimationNode node in SceneNodes)
        {
            AttachNode(node);
        }
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(TabWidth));
    }

    private static void CollectExpanded(IEnumerable<DisplayEntitiesAnimationNode> nodes, Dictionary<string, bool> expanded)
    {
        foreach (DisplayEntitiesAnimationNode node in nodes)
        {
            expanded[node.Id] = node.IsExpanded;
            CollectExpanded(node.Children, expanded);
        }
    }

    private static DisplayEntitiesAnimationNode CreateNode(DisplayEntitiesSceneNodeData data)
    {
        return DisplayEntitiesNodeTransfer.CreateFromData(data);
    }

    internal void AttachNode(DisplayEntitiesAnimationNode node)
    {
        node.StateChanged = () => Session?.NotifyEdited();
        foreach (DisplayEntitiesAnimationNode child in node.Children)
        {
            AttachNode(child);
        }
    }

    /// <summary>显式保存当前场景：成功清脏并报告，失败保留脏状态并报告具体原因。</summary>
    internal bool Save()
    {
        try
        {
            Session.Save();
            report($"已保存场景：{Name}");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            report($"保存场景失败：{ex.Message}");
            return false;
        }
        catch (Exception ex)
        {
            report($"保存场景失败：{ex.Message}");
            return false;
        }
    }

    /// <summary>页签文件路径变化（重命名/移动）：同步文档保存目标路径，避免保存写回旧路径。</summary>
    public void UpdateFilePath(string newPath)
    {
        if (string.IsNullOrWhiteSpace(newPath))
        {
            return;
        }
        FilePath = newPath;
        Name = Path.GetFileNameWithoutExtension(newPath);
        document.UpdateFilePath(newPath);
    }

    /// <summary>修改当前场景根元数据并立即保存，返回保存是否成功。</summary>
    public bool EditSettingsAndSave(string label, Action<DisplayEntitiesSceneSettings> mutate)
    {
        try
        {
            Session.RecordSettingsEdit(label, mutate);
        }
        catch (Exception ex)
        {
            report($"修改场景设置失败：{ex.Message}");
            return false;
        }
        return Save();
    }

    /// <summary>供检查器/视口写入新节点后重新挂接线（新增节点的 StateChanged 指向会话）。</summary>
    internal void AttachNewNode(DisplayEntitiesAnimationNode node)
    {
        AttachNode(node);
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
