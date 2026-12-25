using CBHK.Model.Constant;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Utility.Common;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Prism.Navigation;
using Prism.Navigation.Regions;
using System;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>协调编辑页的导航、停靠面板和各场景组件。</summary>
public sealed partial class DisplayEntitiesAnimationEditorViewModel : DisplayEntitiesThemeViewModel, INavigationAware, IConfirmNavigationRequest
{
    private readonly IDisplayEntitiesDialogService dialogs;

    public DisplayEntitiesSceneEditor Scene { get; }
    public DisplayEntitiesViewport Viewport { get; } = new();
    public DisplayEntitiesSceneTabs Tabs { get; }
    public DisplayEntitiesSolutionExplorer Files { get; }
    public DisplayEntitiesPresetPanelViewModel Preset { get; }
    public DisplayEntitiesPreviewViewModel Preview { get; }
    public DisplayEntitiesInspectorViewModel Inspector { get; }

    [ObservableProperty]
    private string statusMessage = LocalizedMessageFacade.Format("Message.DisplayEntities.Ready", "就绪");

    private LocalizedMessage statusDescriptor = LocalizedMessage.Template("Message.DisplayEntities.Ready", "就绪");
    private readonly LocalizedLanguageSubscription languageSubscription;

    [ObservableProperty]
    private bool isSceneDockVisible = true;

    [ObservableProperty]
    private bool isInspectorDockVisible = true;

    [ObservableProperty]
    private bool isBottomDockVisible = true;

    [ObservableProperty]
    private bool isCommandOutputSelected = true;

    [ObservableProperty]
    private bool isPacketOutputSelected;

    public DisplayEntitiesAnimationEditorViewModel(
        IRegionManager regionManager,
        IDisplayEntitiesSceneWorkspace sceneWorkspace,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace,
        IDisplayEntitiesIconProvider icons,
        IDisplayEntitiesDialogService dialogs,
        IDisplayEntitiesHomeSettingsStore settingsStore,
        Resource resource)
    {
        this.dialogs = dialogs;
        Scene = new DisplayEntitiesSceneEditor(dialogs, sceneWorkspace, solutionWorkspace);
        Tabs = new(sceneWorkspace, icons, dialogs, ReportStatus, ActivateScene);
        Files = new(Tabs, solutionWorkspace, sceneWorkspace, icons, dialogs, settingsStore, Scene, ReportStatus);
        Scene.AttachEnvironment(Tabs, Files, ReportStatus);
        Preview = new DisplayEntitiesPreviewViewModel(ReportStatus);
        Inspector = new DisplayEntitiesInspectorViewModel(Scene);
        Preset = new DisplayEntitiesPresetPanelViewModel(
            resource,
            dialogs,
            () => Tabs.SelectedSceneTab,
            () => Files.Tree.ContextFileNode,
            path => Tabs.OpenSceneFile(path),
            member => Scene.InsertPresetMember(member),
            ReportStatus);
        Files.PresetPickGroupCommand = Preset.PickGroupCommand;
        languageSubscription = new LocalizedLanguageSubscription(RefreshLocalizedStatus);
    }

    public override void OnViewLoaded()
    {
        base.OnViewLoaded();
        languageSubscription.Subscribe();
        RefreshLocalizedStatus();
    }

    public override void OnViewUnloaded()
    {
        languageSubscription.Unsubscribe();
        base.OnViewUnloaded();
    }

    /// <summary>关闭窗口前确认所有脏页签；取消或保存失败时取消关闭。</summary>
    public override bool OnViewClosing()
    {
        return ConfirmCloseTabs();
    }

    /// <summary>离开编辑页前确认所有脏页签；取消或保存失败时阻止导航。</summary>
    public void ConfirmNavigationRequest(NavigationContext navigationContext, Action<bool> continuationCallback)
    {
        continuationCallback?.Invoke(ConfirmCloseTabs());
    }

    private bool ConfirmCloseTabs()
    {
        foreach (DisplayEntitiesSceneTab tab in Tabs.OpenSceneTabs.ToList())
        {
            if (!tab.IsDirty)
            {
                continue;
            }
            DisplayEntitiesSaveChangesChoice choice = dialogs.ConfirmSaveChanges("关闭场景", $"场景“{tab.Name}”有未保存的修改，是否保存？");
            if (choice == DisplayEntitiesSaveChangesChoice.Cancel)
            {
                ReportStatus($"已取消关闭：{tab.Name} 有未保存的修改");
                return false;
            }
            if (choice == DisplayEntitiesSaveChangesChoice.Save && !tab.Save())
            {
                return false;
            }
        }
        return true;
    }

    private void RefreshLocalizedStatus()
    {
        if (statusDescriptor is not null)
        {
            StatusMessage = statusDescriptor.Resolve();
        }
    }

    private void SetStatus(LocalizedMessage message)
    {
        statusDescriptor = message;
        StatusMessage = message is null ? string.Empty : message.Resolve();
    }

    private void ReportStatus(string message) => SetStatus(LocalizedMessage.Raw(message));

    private void ActivateScene(DisplayEntitiesSceneTab tab)
    {
        Scene.Activate(tab);
        Viewport.SetScene(tab?.SceneKind);
        Preview.Activate(tab);
        Preset.SetVersion(tab?.Session?.Settings?.TargetVersion);
    }

    public void OnNavigatedTo(NavigationContext navigationContext)
    {
        string solutionPath = null;
        navigationContext?.Parameters?.TryGetValue(DisplayEntitiesNavigation.SolutionPathParameter, out solutionPath);
        if (string.IsNullOrWhiteSpace(solutionPath))
        {
            SetStatus(LocalizedMessage.Template("Message.DisplayEntities.MissingSolutionPath", "无法打开解决方案：缺少解决方案路径"));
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
    private void SaveActiveScene()
    {
        DisplayEntitiesSceneTab tab = Tabs.SelectedSceneTab;
        if (tab is null)
        {
            ReportStatus("没有打开的场景可保存");
            return;
        }
        tab.Save();
    }

    [RelayCommand]
    private void SelectCommandOutput() => SelectOutput(true);

    [RelayCommand]
    private void SelectPacketOutput() => SelectOutput(false);

    private void SelectOutput(bool command)
    {
        if (IsCommandOutputSelected == command && IsPacketOutputSelected == !command)
        {
            IsCommandOutputSelected = !command;
            IsPacketOutputSelected = command;
            OnPropertyChanged(nameof(IsCommandOutputSelected));
            OnPropertyChanged(nameof(IsPacketOutputSelected));
        }
        IsCommandOutputSelected = command;
        IsPacketOutputSelected = !command;
        OnPropertyChanged(nameof(IsCommandOutputSelected));
        OnPropertyChanged(nameof(IsPacketOutputSelected));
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
