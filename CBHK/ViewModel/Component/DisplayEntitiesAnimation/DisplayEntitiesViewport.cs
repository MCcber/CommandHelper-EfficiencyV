using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>工作区互斥选择（动画/脚本）及当前场景对应的视口可见性。</summary>
public sealed partial class DisplayEntitiesViewport : ObservableObject
{
    private DisplayEntitiesWorkspace selected = DisplayEntitiesWorkspace.Animation;
    private DisplayEntitiesSceneKind? sceneKind;

    public bool IsAnimationWorkspaceSelected => selected == DisplayEntitiesWorkspace.Animation;
    public bool IsScriptWorkspaceSelected => selected == DisplayEntitiesWorkspace.Script;

    /// <summary>有活动场景即显示真实三维预览视口。</summary>
    public bool IsSceneViewportVisible => sceneKind.HasValue;

    /// <summary>没有活动场景时显示占位提示。</summary>
    public bool IsViewportPlaceholderVisible => !sceneKind.HasValue;

    public bool IsViewportNoticeVisible => false;
    public string ViewportNotice => string.Empty;

    public string ViewportTitle => IsViewportPlaceholderVisible ? "视口占位" : string.Empty;

    public string ViewportSubtitle => IsViewportPlaceholderVisible
        ? "打开或新建场景后显示三维预览"
        : string.Empty;

    internal void SetScene(DisplayEntitiesSceneKind? kind)
    {
        if (sceneKind != kind)
        {
            sceneKind = kind;
            NotifyContentChanged();
        }
    }

    [RelayCommand]
    private void SelectAnimationWorkspace() => Select(DisplayEntitiesWorkspace.Animation);

    [RelayCommand]
    private void SelectScriptWorkspace() => Select(DisplayEntitiesWorkspace.Script);

    private void Select(DisplayEntitiesWorkspace workspace)
    {
        if (selected == workspace)
        {
            DisplayEntitiesWorkspace other = workspace == DisplayEntitiesWorkspace.Animation
                ? DisplayEntitiesWorkspace.Script
                : DisplayEntitiesWorkspace.Animation;
            selected = other;
            OnPropertyChanged(nameof(IsAnimationWorkspaceSelected));
            OnPropertyChanged(nameof(IsScriptWorkspaceSelected));
        }
        selected = workspace;
        OnPropertyChanged(nameof(IsAnimationWorkspaceSelected));
        OnPropertyChanged(nameof(IsScriptWorkspaceSelected));
        NotifyContentChanged();
    }

    private void NotifyContentChanged()
    {
        OnPropertyChanged(nameof(ViewportTitle));
        OnPropertyChanged(nameof(ViewportSubtitle));
        OnPropertyChanged(nameof(ViewportNotice));
        OnPropertyChanged(nameof(IsViewportNoticeVisible));
        OnPropertyChanged(nameof(IsViewportPlaceholderVisible));
        OnPropertyChanged(nameof(IsSceneViewportVisible));
    }
}
