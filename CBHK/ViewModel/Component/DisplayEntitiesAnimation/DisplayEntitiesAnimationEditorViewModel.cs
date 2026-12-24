using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Prism.Navigation;
using Prism.Navigation.Regions;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>协调编辑页的导航、停靠面板和各场景组件。</summary>
public sealed partial class DisplayEntitiesAnimationEditorViewModel : DisplayEntitiesThemeViewModel, INavigationAware
{
    public DisplayEntitiesSceneEditor Scene { get; } = new();
    public DisplayEntitiesViewport Viewport { get; } = new();
    public DisplayEntitiesSceneTabs Tabs { get; }
    public DisplayEntitiesSolutionExplorer Files { get; }

    [ObservableProperty]
    private string statusMessage = "就绪";

    [ObservableProperty]
    private bool isSceneDockVisible = true;

    [ObservableProperty]
    private bool isInspectorDockVisible = true;

    [ObservableProperty]
    private bool isBottomDockVisible = true;

    [ObservableProperty]
    private bool isAnimationDockSelected = true;

    [ObservableProperty]
    private bool isOutputDockSelected;

    [ObservableProperty]
    private bool isCommandOutputSelected = true;

    [ObservableProperty]
    private bool isPacketOutputSelected;

    public DisplayEntitiesAnimationEditorViewModel(
        IRegionManager regionManager,
        IDisplayEntitiesSceneWorkspace sceneWorkspace,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace,
        IDisplayEntitiesIconProvider icons,
        IDisplayEntitiesDialogService dialogs)
    {
        Tabs = new(sceneWorkspace, icons, ReportStatus, ActivateScene);
        Files = new(Tabs, solutionWorkspace, sceneWorkspace, icons, dialogs, ReportStatus);
    }

    private void ReportStatus(string message) => StatusMessage = message;

    private void ActivateScene(DisplayEntitiesSceneTab tab)
    {
        Scene.Activate(tab);
        Viewport.SetScene(tab?.SceneKind);
    }

    public void OnNavigatedTo(NavigationContext navigationContext)
    {
        string solutionPath = null;
        navigationContext?.Parameters?.TryGetValue(DisplayEntitiesNavigation.SolutionPathParameter, out solutionPath);
        if (string.IsNullOrWhiteSpace(solutionPath))
        {
            StatusMessage = "无法打开解决方案：缺少解决方案路径";
            return;
        }
        Files.OpenSolutionFile(solutionPath);
    }

    public bool IsNavigationTarget(NavigationContext navigationContext)
    {
        return false;
    }

    public void OnNavigatedFrom(NavigationContext navigationContext)
    {
    }

    [RelayCommand]
    private void ShowAnimationDock()
    {
        IsAnimationDockSelected = true;
        IsOutputDockSelected = false;
    }

    [RelayCommand]
    private void ShowOutputDock()
    {
        IsAnimationDockSelected = false;
        IsOutputDockSelected = true;
    }

    [RelayCommand]
    private void SelectCommandOutput()
    {
        IsCommandOutputSelected = true;
        IsPacketOutputSelected = false;
    }

    [RelayCommand]
    private void SelectPacketOutput()
    {
        IsCommandOutputSelected = false;
        IsPacketOutputSelected = true;
    }

    [RelayCommand]
    private void ToggleSceneDock()
    {
        IsSceneDockVisible = !IsSceneDockVisible;
    }

    [RelayCommand]
    private void ToggleInspectorDock()
    {
        IsInspectorDockVisible = !IsInspectorDockVisible;
    }

    [RelayCommand]
    private void ToggleBottomDock()
    {
        IsBottomDockVisible = !IsBottomDockVisible;
    }
}
