using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>工作区互斥选择及当前场景对应的视口提示。</summary>
public sealed partial class DisplayEntitiesViewport : ObservableObject
{
    private DisplayEntitiesWorkspace selected = DisplayEntitiesWorkspace.ThreeD;
    private DisplayEntitiesSceneKind? sceneKind;

    public bool Is2DWorkspaceSelected => selected == DisplayEntitiesWorkspace.TwoD;
    public bool Is3DWorkspaceSelected => selected == DisplayEntitiesWorkspace.ThreeD;
    public bool IsAnimationWorkspaceSelected => selected == DisplayEntitiesWorkspace.Animation;
    public bool IsScriptWorkspaceSelected => selected == DisplayEntitiesWorkspace.Script;
    private bool IsPreview => selected is DisplayEntitiesWorkspace.Animation or DisplayEntitiesWorkspace.Script;

    public bool IsViewportPlaceholderVisible => selected switch
    {
        DisplayEntitiesWorkspace.TwoD or DisplayEntitiesWorkspace.ThreeD => sceneKind.HasValue && sceneKind.Value.Supports(selected),
        _ => true
    };

    public bool IsViewportNoticeVisible => sceneKind.HasValue && !IsViewportPlaceholderVisible;
    public string ViewportNotice => IsViewportNoticeVisible
        ? sceneKind.Value.GetUnsupportedViewText(selected)
        : string.Empty;

    public string ViewportTitle => !IsViewportPlaceholderVisible ? string.Empty : selected switch
    {
        DisplayEntitiesWorkspace.TwoD => "2D 视口占位",
        DisplayEntitiesWorkspace.ThreeD => "3D 视口占位",
        DisplayEntitiesWorkspace.Animation => "动画工作区占位",
        _ => "脚本工作区占位"
    };

    public string ViewportSubtitle => !IsViewportPlaceholderVisible ? string.Empty : IsPreview
        ? "工作区占位 — 对应编辑功能尚未接入"
        : "展示实体预览待接入 — 本阶段仅提供布局骨架";

    internal void SetScene(DisplayEntitiesSceneKind? kind)
    {
        if (sceneKind != kind)
        {
            sceneKind = kind;
            NotifyContentChanged();
        }
    }

    [RelayCommand]
    private void Select2DWorkspace() => Select(DisplayEntitiesWorkspace.TwoD);

    [RelayCommand]
    private void Select3DWorkspace() => Select(DisplayEntitiesWorkspace.ThreeD);

    [RelayCommand]
    private void SelectAnimationWorkspace() => Select(DisplayEntitiesWorkspace.Animation);

    [RelayCommand]
    private void SelectScriptWorkspace() => Select(DisplayEntitiesWorkspace.Script);

    private void Select(DisplayEntitiesWorkspace workspace)
    {
        if (selected == workspace)
        {
            return;
        }
        selected = workspace;
        OnPropertyChanged(nameof(Is2DWorkspaceSelected));
        OnPropertyChanged(nameof(Is3DWorkspaceSelected));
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
    }
}
