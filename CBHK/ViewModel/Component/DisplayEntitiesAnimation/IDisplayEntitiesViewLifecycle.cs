namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>视图生命周期回调：由视图行为在 Loaded / Unloaded 时调用，视图模型据此订阅和释放主题事件。</summary>
public interface IDisplayEntitiesViewLifecycle
{
    void OnViewLoaded();

    void OnViewUnloaded();
}
