using CBHK.Model.Preview;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.IO;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>
/// 活动场景的预览场景协调器：订阅页签会话的变化，把当前快照重建为 <see cref="DisplayEntitiesPreviewScene"/>，
/// 供编辑器视口挂载并显示由 geo 解析模块转换的模型。
/// </summary>
public sealed partial class DisplayEntitiesPreviewViewModel : ObservableObject
{
    private readonly Action<string> report;
    private DisplayEntitiesSceneTab activeTab;

    [ObservableProperty]
    private DisplayEntitiesPreviewScene scene;

    /// <summary>视口手柄模式（选择、平移、轴心、旋转、缩放、切变）。</summary>
    [ObservableProperty]
    private DisplayEntitiesGizmoMode mode = DisplayEntitiesGizmoMode.Select;

    /// <summary>手柄吸附开关：平移 1/16 方块、旋转 15°、缩放 0.25、切变 0.05。</summary>
    [ObservableProperty]
    private bool snapEnabled = true;

    public bool IsSelectMode => Mode == DisplayEntitiesGizmoMode.Select;
    public bool IsMoveMode => Mode == DisplayEntitiesGizmoMode.Move;
    public bool IsPivotMode => Mode == DisplayEntitiesGizmoMode.Pivot;
    public bool IsRotateMode => Mode == DisplayEntitiesGizmoMode.Rotate;
    public bool IsScaleMode => Mode == DisplayEntitiesGizmoMode.Scale;
    public bool IsShearMode => Mode == DisplayEntitiesGizmoMode.Shear;

    public DisplayEntitiesPreviewViewModel(Action<string> report = null)
    {
        this.report = report;
    }

    partial void OnModeChanged(DisplayEntitiesGizmoMode value)
    {
        OnPropertyChanged(nameof(IsSelectMode));
        OnPropertyChanged(nameof(IsMoveMode));
        OnPropertyChanged(nameof(IsPivotMode));
        OnPropertyChanged(nameof(IsRotateMode));
        OnPropertyChanged(nameof(IsScaleMode));
        OnPropertyChanged(nameof(IsShearMode));
    }

    /// <summary>切换手柄模式；出于 ToggleButton 单选再次点击会本地取消勾选，这里翻转一次再切回来保持选中。</summary>
    [RelayCommand]
    private void SetMode(string modeName)
    {
        DisplayEntitiesGizmoMode next = Enum.TryParse(modeName, true, out DisplayEntitiesGizmoMode parsed)
            ? parsed
            : DisplayEntitiesGizmoMode.Select;
        if (Mode == next)
        {
            Mode = next == DisplayEntitiesGizmoMode.Select ? DisplayEntitiesGizmoMode.Move : DisplayEntitiesGizmoMode.Select;
        }
        Mode = next;
    }

    [RelayCommand]
    private void ToggleSnap()
    {
        SnapEnabled = !SnapEnabled;
    }

    public void Activate(DisplayEntitiesSceneTab tab)
    {
        if (ReferenceEquals(activeTab, tab))
        {
            return;
        }
        Unsubscribe();
        activeTab = tab;
        if (activeTab is not null)
        {
            activeTab.Session.Changed += Session_Changed;
        }
        Rebuild();
    }

    public void Refresh() => Rebuild();

    private void Unsubscribe()
    {
        if (activeTab?.Session is not null)
        {
            activeTab.Session.Changed -= Session_Changed;
        }
    }

    private void Session_Changed(object sender, EventArgs e) => Rebuild();

    private void Rebuild()
    {
        if (activeTab is null)
        {
            Scene = null;
            return;
        }
        try
        {
            string directory = string.IsNullOrWhiteSpace(activeTab.FilePath) ? null : Path.GetDirectoryName(activeTab.FilePath);
            Scene = new DisplayEntitiesPreviewScene(activeTab.Session.Current, directory);
        }
        catch (Exception exception)
        {
            Scene = null;
            report?.Invoke("生成预览失败：" + exception.Message);
        }
    }
}
