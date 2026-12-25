using CBHK.Model.DisplayEntitiesAnimation;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>场景编辑目标的窄接口：文件系统操作只通过它读取活动场景/选中节点并向其中插入快照。</summary>
public interface IDisplayEntitiesSceneTargetHost
{
    DisplayEntitiesSceneTab ActiveTab { get; }

    DisplayEntitiesAnimationNode SelectedNode { get; }

    DisplayEntitiesAnimationNode InsertSnapshotsAsChildren(
        string label,
        IReadOnlyList<DisplayEntitiesNodeSnapshot> snapshots,
        DisplayEntitiesAnimationNode parent,
        string dependencyRelative);

    void SelectNode(DisplayEntitiesAnimationNode node);
}
