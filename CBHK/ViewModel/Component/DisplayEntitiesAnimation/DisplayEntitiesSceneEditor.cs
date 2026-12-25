using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Editing;
using CBHK.Model.DisplayEntitiesAnimation.Services;
using CBHK.Model.Preview;
using CBHK.Utility.Common;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Commands;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Media.Media3D;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>
/// 活动场景页签的编辑协调器：管理选中/合并路由、撤销重做、视口拖拽写入与节点命令调度；
/// 具体节点菜单动作由 DisplayEntitiesNodeCommandDispatcher 分派到独立命令类，本类不保存业务分支。
/// </summary>
public sealed partial class DisplayEntitiesSceneEditor : ObservableObject, IDisplayEntitiesSceneTargetHost, IDisplayEntitiesStatusReporter
{
    private bool updatingSelection;
    private readonly ObservableCollection<DisplayEntitiesAnimationNode> emptySceneNodes = [];
    private readonly HashSet<DisplayEntitiesAnimationNode> actionHandledNodes = [];
    private readonly DisplayEntitiesNodeClipboard clipboard = new();
    private readonly DisplayEntitiesNodeCommandDispatcher commandDispatcher = new();
    private DisplayEntitiesNodeActionKind actionKind;
    private bool actionActive;
    private DisplayEntitiesSceneTab activeTab;
    private DisplayEntitiesSceneSession subscribedSession;
    private string selectedNodeId;
    private readonly List<string> selectedAncestorIds = [];

    private IDisplayEntitiesDialogService dialogs;
    private IDisplayEntitiesSceneWorkspace sceneWorkspace;
    private IDisplayEntitiesSolutionWorkspace solutionWorkspace;
    private IDisplayEntitiesSceneInstantiationService instantiationService;
    private IDisplayEntitiesSceneTabHost tabHost;
    private IDisplayEntitiesFileHost fileHost;
    private Action<string> report;

    public DisplayEntitiesSceneEditor()
    {
        clipboard.Changed += Clipboard_Changed;
    }

    public DisplayEntitiesSceneEditor(
        IDisplayEntitiesDialogService dialogs,
        IDisplayEntitiesSceneWorkspace sceneWorkspace,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace)
        : this()
    {
        this.dialogs = dialogs;
        this.sceneWorkspace = sceneWorkspace;
        this.solutionWorkspace = solutionWorkspace;
        instantiationService = new DisplayEntitiesSceneInstantiationService();
    }

    /// <summary>由编辑页视图模型在页签/文件树创建完成后注入窄接口协作者。</summary>
    internal void AttachEnvironment(
        IDisplayEntitiesSceneTabHost tabHost,
        IDisplayEntitiesFileHost fileHost,
        Action<string> report)
    {
        this.tabHost = tabHost;
        this.fileHost = fileHost;
        this.report = report;
    }

    public void Report(string message) => report?.Invoke(message);

    public ObservableCollection<DisplayEntitiesAnimationNode> SceneNodes => activeTab?.SceneNodes ?? emptySceneNodes;
    public bool HasActiveScene => activeTab is not null;
    public bool IsSceneEmptyStateVisible => !HasActiveScene;
    public bool HasContextNode => ContextNode is not null;
    public bool CanPaste => HasActiveScene && clipboard.CanPaste;

    public bool CanUndo => activeTab?.Session?.CanUndo == true;
    public bool CanRedo => activeTab?.Session?.CanRedo == true;
    public DisplayEntitiesSceneSession ActiveSession => activeTab?.Session;
    public DisplayEntitiesSceneTab ActiveTab => activeTab;

    DisplayEntitiesSceneTab IDisplayEntitiesSceneTargetHost.ActiveTab => activeTab;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteNodeCommand))]
    [NotifyCanExecuteChangedFor(nameof(MoveNodeUpCommand))]
    [NotifyCanExecuteChangedFor(nameof(MoveNodeDownCommand))]
    [NotifyPropertyChangedFor(nameof(CanMoveNodeUp))]
    [NotifyPropertyChangedFor(nameof(CanMoveNodeDown))]
    private DisplayEntitiesAnimationNode selectedNode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasContextNode))]
    [NotifyPropertyChangedFor(nameof(CanMoveNodeUp))]
    [NotifyPropertyChangedFor(nameof(CanMoveNodeDown))]
    [NotifyCanExecuteChangedFor(nameof(MoveNodeUpCommand))]
    [NotifyCanExecuteChangedFor(nameof(MoveNodeDownCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleUniqueNameAccessCommand))]
    private DisplayEntitiesAnimationNode contextNode;

    private DisplayEntitiesAnimationNode TargetNode => ContextNode ?? SelectedNode;

    public void Activate(DisplayEntitiesSceneTab tab)
    {
        if (ReferenceEquals(activeTab, tab))
        {
            return;
        }
        UnsubscribeSession();
        SelectNode(null);
        ContextNode = null;
        activeTab = tab;
        SubscribeSession();
        OnPropertyChanged(nameof(SceneNodes));
        OnPropertyChanged(nameof(HasActiveScene));
        OnPropertyChanged(nameof(IsSceneEmptyStateVisible));
        OnPropertyChanged(nameof(ActiveSession));
        OnPropertyChanged(nameof(ActiveTab));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(CanPaste));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        DeleteNodeCommand.NotifyCanExecuteChanged();
        PasteNodeCommand.NotifyCanExecuteChanged();
        MoveNodeUpCommand.NotifyCanExecuteChanged();
        MoveNodeDownCommand.NotifyCanExecuteChanged();
    }

    private void SubscribeSession()
    {
        DisplayEntitiesSceneSession session = activeTab?.Session;
        if (session is null)
        {
            return;
        }
        subscribedSession = session;
        session.Changed += Session_Changed;
        session.Restored += Session_Restored;
    }

    private void UnsubscribeSession()
    {
        if (subscribedSession is null)
        {
            return;
        }
        subscribedSession.Changed -= Session_Changed;
        subscribedSession.Restored -= Session_Restored;
        subscribedSession = null;
    }

    private void Session_Changed(object sender, EventArgs e)
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    private void Session_Restored(object sender, EventArgs e)
    {
        RestoreSelection(selectedNodeId);
    }

    private void Clipboard_Changed(object sender, EventArgs e)
    {
        OnPropertyChanged(nameof(CanPaste));
        PasteNodeCommand.NotifyCanExecuteChanged();
    }

    private void NotifyNodeCommandsChanged()
    {
        OnPropertyChanged(nameof(CanPaste));
        OnPropertyChanged(nameof(CanMoveNodeUp));
        OnPropertyChanged(nameof(CanMoveNodeDown));
        MoveNodeUpCommand.NotifyCanExecuteChanged();
        MoveNodeDownCommand.NotifyCanExecuteChanged();
        PasteNodeCommand.NotifyCanExecuteChanged();
        DeleteNodeCommand.NotifyCanExecuteChanged();
    }

    #region 命令调度

    private DisplayEntitiesNodeCommandContext CreateCommandContext(DisplayEntitiesAnimationNode targetOverride = null)
    {
        return new DisplayEntitiesNodeCommandContext
        {
            Tab = activeTab,
            ContextNode = targetOverride ?? ContextNode,
            SelectedNode = SelectedNode,
            Clipboard = clipboard,
            Dialogs = dialogs is null ? null : new DisplayEntitiesNodeCommandDialogs(dialogs),
            InstantiationService = instantiationService ??= new DisplayEntitiesSceneInstantiationService(),
            SceneTarget = this,
            FileHost = fileHost,
            TabHost = tabHost,
            SolutionWorkspace = solutionWorkspace,
            SceneWorkspace = sceneWorkspace,
            Reporter = this,
        };
    }

    private DisplayEntitiesNodeCommandResult ExecuteNodeCommand(string commandId, DisplayEntitiesAnimationNode targetOverride = null)
    {
        DisplayEntitiesNodeCommandContext context = CreateCommandContext(targetOverride);
        DisplayEntitiesNodeCommandResult result = commandDispatcher.Execute(commandId, context);
        if (!string.IsNullOrEmpty(result.Message))
        {
            Report(result.Message);
        }
        if (result.Outcome == DisplayEntitiesNodeCommandOutcome.Executed)
        {
            if (result.ContextChanged)
            {
                ContextNode = result.ContextNode;
            }
            if (result.SelectionChanged)
            {
                SelectNode(result.SelectedNode);
            }
            NotifyNodeCommandsChanged();
        }
        return result;
    }

    [RelayCommand]
    private void AddChildNodeDialog() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.AddChildNode);

    [RelayCommand]
    private void InstantiateSubScene() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.InstantiateSubScene);

    [RelayCommand]
    private void ToggleExpandCollapse() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.ToggleExpandCollapse);

    [RelayCommand]
    private void CopyNode() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.CopyNode);

    [RelayCommand]
    private void CutNode() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.CutNode);

    [RelayCommand(CanExecute = nameof(CanPaste))]
    private void PasteNode() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.PasteNode);

    [RelayCommand]
    private void DuplicateNode() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.DuplicateNode);

    [RelayCommand]
    private void AttachScript() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.AttachScript);

    [RelayCommand]
    private void RenameNode() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.RenameNode);

    public string ValidateNodeRename(DisplayEntitiesAnimationNode node, string input)
    {
        return DisplayEntitiesNodeCommandSupport.ValidateRename(CreateCommandContext(node), node, input);
    }

    [RelayCommand]
    private void ChangeKind() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.ChangeKind);

    private bool CanMoveNodeUp => DisplayEntitiesNodeStructure.TryGetSiblingPosition(SceneNodes, TargetNode, out int index) && index > 0;

    private bool CanMoveNodeDown
    {
        get
        {
            if (!DisplayEntitiesNodeStructure.TryGetSiblingPosition(SceneNodes, TargetNode, out int index))
            {
                return false;
            }
            ObservableCollection<DisplayEntitiesAnimationNode> siblings =
                DisplayEntitiesNodeStructure.GetSiblingList(SceneNodes, TargetNode);
            return siblings is not null && index < siblings.Count - 1;
        }
    }

    [RelayCommand(CanExecute = nameof(CanMoveNodeUp))]
    private void MoveNodeUp() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.MoveNodeUp);

    [RelayCommand(CanExecute = nameof(CanMoveNodeDown))]
    private void MoveNodeDown() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.MoveNodeDown);

    [RelayCommand]
    private void ReparentNode() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.ReparentNode);

    [RelayCommand]
    private void ReparentToNewNode() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.ReparentToNewNode);

    [RelayCommand]
    private void SetAsSceneRoot() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.SetAsSceneRoot);

    [RelayCommand]
    private void SaveBranchAsScene() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.SaveBranchAsScene);

    [RelayCommand]
    private void CopyNodePath() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.CopyNodePath);

    [RelayCommand(CanExecute = nameof(HasContextNode))]
    private void ToggleUniqueNameAccess() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.ToggleUniqueAccess);

    [RelayCommand]
    private void OpenNodeDocument() => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.OpenDocument);

    [RelayCommand(CanExecute = nameof(CanDeleteNode))]
    private void DeleteNode(DisplayEntitiesAnimationNode node) => ExecuteNodeCommand(DisplayEntitiesNodeCommandIds.DeleteNode, node);

    private bool CanDeleteNode(DisplayEntitiesAnimationNode node)
    {
        return HasActiveScene && node is not null;
    }

    #endregion

    #region 树操作与预设

    [RelayCommand]
    private void AddNode(DisplayEntitiesAnimationNodeKind kind) => InsertNode(kind, SelectedNode);

    [RelayCommand]
    private void AddChildNode(DisplayEntitiesAnimationNodeKind kind) => InsertNode(kind, ContextNode ?? SelectedNode);

    private void InsertNode(DisplayEntitiesAnimationNodeKind kind, DisplayEntitiesAnimationNode parent)
    {
        if (activeTab is null)
        {
            return;
        }
        DisplayEntitiesAnimationNode node = DisplayEntitiesNodeStructure.CreateNode(
            SceneNodes,
            kind,
            () => activeTab?.Session?.NotifyEdited());
        activeTab.Session.RecordDiscreteEdit("添加节点", () =>
            DisplayEntitiesNodeStructure.InsertNode(SceneNodes, node, parent));
        FocusNode(node);
        NotifyNodeCommandsChanged();
    }

    /// <summary>预设成员入口：实例化单个原版方块/物品节点到当前选中节点之下（无选中时根级），一步撤销。</summary>
    public DisplayEntitiesAnimationNode InsertPresetMember(DisplayEntitiesPresetMember member)
    {
        if (member is null || activeTab is null)
        {
            return null;
        }
        DisplayEntitiesAnimationNode parent = SelectedNode;
        DisplayEntitiesAnimationNode node = new(member.DisplayName, member.Kind)
        {
            Id = Guid.NewGuid().ToString("N"),
            Transform = member.DefaultTransform,
            Pivot = member.Pivot,
            Display = member.CreateDisplay(),
            StateChanged = () => activeTab?.Session?.NotifyEdited(),
        };
        activeTab.Session.RecordDiscreteEdit("实例化预设展示实体", () =>
            DisplayEntitiesNodeStructure.InsertNode(SceneNodes, node, parent));
        FocusNode(node);
        NotifyNodeCommandsChanged();
        return node;
    }

    /// <summary>把快照子树作为子节点插入当前场景（可同时记录场景依赖），一步撤销；供场景实例化与保存分支复用。</summary>
    public DisplayEntitiesAnimationNode InsertSnapshotsAsChildren(
        string label,
        IReadOnlyList<DisplayEntitiesNodeSnapshot> snapshots,
        DisplayEntitiesAnimationNode parent,
        string dependencyRelative)
    {
        if (activeTab is null || snapshots is null || snapshots.Count == 0)
        {
            return null;
        }
        DisplayEntitiesAnimationNode first = null;
        activeTab.Session.RecordDiscreteEdit(label, () =>
        {
            if (!string.IsNullOrWhiteSpace(dependencyRelative))
            {
                activeTab.Session.RecordSettingsEdit("记录场景依赖", settings =>
                {
                    if (!settings.Dependencies.Contains(dependencyRelative, StringComparer.OrdinalIgnoreCase))
                    {
                        settings.Dependencies.Add(dependencyRelative);
                    }
                });
            }
            foreach (DisplayEntitiesNodeSnapshot snapshot in snapshots)
            {
                DisplayEntitiesAnimationNode node = DisplayEntitiesNodeStructure.CreateTreeFromSnapshot(
                    snapshot,
                    () => activeTab?.Session?.NotifyEdited());
                if (node is null)
                {
                    continue;
                }
                DisplayEntitiesNodeStructure.InsertNode(SceneNodes, node, parent);
                first ??= node;
            }
        });
        if (first is not null)
        {
            FocusNode(first);
        }
        NotifyNodeCommandsChanged();
        return first;
    }

    #endregion

    #region 选择、合并与节点动作

    /// <summary>节点的合并开关变化后刷新选择：若开启了合并且当前选中的是其后代，则改选该节点本身。</summary>
    public void RefreshSelectionAfterMergeChange(DisplayEntitiesAnimationNode node)
    {
        if (node is null || SelectedNode is null || ReferenceEquals(SelectedNode, node))
        {
            return;
        }
        if (node.IsMerged && DisplayEntitiesNodeStructure.IsInSubtree(node, SelectedNode))
        {
            SelectNode(node);
        }
    }

    /// <summary>合并路由：任意层级的后代被选中时，默认选中最近的已开启合并的祖先。</summary>
    public DisplayEntitiesAnimationNode RouteSelection(DisplayEntitiesAnimationNode node)
    {
        if (node is null)
        {
            return null;
        }
        DisplayEntitiesAnimationNode current = node.Parent;
        while (current is not null)
        {
            if (current.IsMerged)
            {
                return current;
            }
            current = current.Parent;
        }
        return node;
    }

    /// <summary>以代码设置选中节点并同步各节点的 IsSelected 标记。</summary>
    public void SelectNode(DisplayEntitiesAnimationNode node)
    {
        if (updatingSelection)
        {
            return;
        }
        updatingSelection = true;
        try
        {
            DisplayEntitiesNodeStructure.ClearSelectionFlags(SceneNodes, node);
            SelectedNode = node;
            selectedNodeId = node?.Id;
            selectedAncestorIds.Clear();
            DisplayEntitiesAnimationNode ancestor = node?.Parent;
            while (ancestor is not null)
            {
                selectedAncestorIds.Add(ancestor.Id);
                ancestor = ancestor.Parent;
            }
            if (node is not null)
            {
                node.IsSelected = true;
            }
        }
        finally
        {
            updatingSelection = false;
        }
    }

    private void FocusNode(DisplayEntitiesAnimationNode node)
    {
        ContextNode = node;
        SelectNode(node);
    }

    private void RestoreSelection(string nodeId)
    {
        DisplayEntitiesAnimationNode node = FindNodeById(nodeId);
        if (node is null)
        {
            for (int index = selectedAncestorIds.Count - 1; index >= 0; index--)
            {
                node = FindNodeById(selectedAncestorIds[index]);
                if (node is not null)
                {
                    break;
                }
            }
        }
        SelectNode(node);
    }

    private DisplayEntitiesAnimationNode FindNodeById(string nodeId)
    {
        return DisplayEntitiesNodeStructure.FindNodeById(SceneNodes, nodeId);
    }

    /// <summary>接受场景树的选中项：按合并规则路由后选中目标节点，返回最终选中的节点供视图同步容器。</summary>
    public DisplayEntitiesAnimationNode AcceptTreeSelection(DisplayEntitiesAnimationNode node)
    {
        DisplayEntitiesAnimationNode target = RouteSelection(node);
        SelectNode(target);
        return target;
    }

    /// <summary>按节点 id 选中（视口点模型时用）：未知或空 id 清空选中，返回最终选中的节点。</summary>
    public DisplayEntitiesAnimationNode SelectNodeById(string nodeId)
    {
        DisplayEntitiesAnimationNode node = FindNodeById(nodeId);
        if (node is null)
        {
            SelectNode(null);
            return null;
        }
        return AcceptTreeSelection(node);
    }

    /// <summary>右键场景树：记录上下文节点；空处右键清空上下文节点但保留当前选中节点。</summary>
    [RelayCommand]
    private void SelectContextNode(DisplayEntitiesAnimationNode node)
    {
        ContextNode = node;
        if (node is not null)
        {
            AcceptTreeSelection(node);
        }
    }

    partial void OnContextNodeChanged(DisplayEntitiesAnimationNode value)
    {
        MoveNodeUpCommand.NotifyCanExecuteChanged();
        MoveNodeDownCommand.NotifyCanExecuteChanged();
        ToggleUniqueNameAccessCommand.NotifyCanExecuteChanged();
    }

    /// <summary>对单个节点执行一次操作（显隐取反；合并仅在存在子节点时取反）。</summary>
    public void ApplyNodeAction(DisplayEntitiesNodeActionKind kind, DisplayEntitiesAnimationNode node)
    {
        if (node is null)
        {
            return;
        }
        if (kind == DisplayEntitiesNodeActionKind.Visibility)
        {
            node.IsVisible = !node.IsVisible;
            return;
        }
        if (kind == DisplayEntitiesNodeActionKind.Merge && node.HasChildren)
        {
            node.IsMerged = !node.IsMerged;
            RefreshSelectionAfterMergeChange(node);
        }
    }

    /// <summary>开始一次节点操作按钮拖拽手势：清空去重集合并对起始节点执行操作（整段手势为一步撤销）。</summary>
    public void BeginNodeAction(DisplayEntitiesNodeActionKind kind, DisplayEntitiesAnimationNode node)
    {
        if (activeTab is null)
        {
            return;
        }
        actionActive = true;
        actionKind = kind;
        actionHandledNodes.Clear();
        activeTab.Session.BeginTransaction(kind == DisplayEntitiesNodeActionKind.Visibility ? "批量切换显隐" : "批量切换合并");
        ContinueNodeAction(node);
    }

    /// <summary>拖拽经过某个节点：手势期间对同一节点只执行一次操作。</summary>
    public void ContinueNodeAction(DisplayEntitiesAnimationNode node)
    {
        if (!actionActive || node is null)
        {
            return;
        }
        if (!actionHandledNodes.Add(node))
        {
            return;
        }
        ApplyNodeAction(actionKind, node);
    }

    /// <summary>结束节点操作手势：提交一步事务并清空去重集合。</summary>
    public void EndNodeAction()
    {
        if (!actionActive)
        {
            return;
        }
        actionActive = false;
        actionHandledNodes.Clear();
        activeTab?.Session.CommitTransaction();
    }

    [RelayCommand]
    private void ToggleNodeVisibility(DisplayEntitiesAnimationNode node)
    {
        ApplyNodeAction(DisplayEntitiesNodeActionKind.Visibility, node);
    }

    [RelayCommand(CanExecute = nameof(CanToggleNodeMerge))]
    private void ToggleNodeMerge(DisplayEntitiesAnimationNode node)
    {
        ApplyNodeAction(DisplayEntitiesNodeActionKind.Merge, node);
    }

    private static bool CanToggleNodeMerge(DisplayEntitiesAnimationNode node)
    {
        return node?.HasChildren == true;
    }

    #endregion

    #region 视口拖拽与撤销

    /// <summary>开始一次视口手柄拖拽：开启撤销事务，拖拽中的变换写入不单独记步。</summary>
    public void BeginGizmoEdit(DisplayEntitiesGizmoMode mode)
    {
        if (activeTab is null)
        {
            return;
        }
        string label = mode switch
        {
            DisplayEntitiesGizmoMode.Move => "平移节点",
            DisplayEntitiesGizmoMode.Pivot => "编辑轴心",
            DisplayEntitiesGizmoMode.Rotate => "旋转节点",
            DisplayEntitiesGizmoMode.Scale => "缩放节点",
            DisplayEntitiesGizmoMode.Shear => "切变节点",
            _ => "编辑节点变换",
        };
        activeTab.Session.BeginTransaction(label);
    }

    /// <summary>拖拽中写入节点变换。</summary>
    public void ApplyGizmoTransform(string nodeId, DisplayEntitiesTransform transform)
    {
        DisplayEntitiesAnimationNode node = FindNodeById(nodeId);
        if (node is not null && transform is not null)
        {
            node.Transform = transform;
        }
    }

    /// <summary>拖拽中写入节点轴心。</summary>
    public void ApplyGizmoPivot(string nodeId, Vector3D pivot)
    {
        DisplayEntitiesAnimationNode node = FindNodeById(nodeId);
        if (node is not null)
        {
            node.Pivot = pivot;
        }
    }

    /// <summary>提交视口手柄拖拽为一步撤销。</summary>
    public void CommitGizmoEdit()
    {
        activeTab?.Session.CommitTransaction();
    }

    /// <summary>取消视口手柄拖拽并回填起点快照。</summary>
    public void CancelGizmoEdit()
    {
        activeTab?.Session.CancelTransaction();
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        activeTab?.Session.Undo();
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        activeTab?.Session.Redo();
    }

    #endregion
}
