namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>视图生命周期回调：由视图行为在 Loaded / Unloaded / Window Closing 时调用，视图模型据此订阅释放主题事件并做关闭保护。</summary>
public interface IDisplayEntitiesViewLifecycle
{
    void OnViewLoaded();

    void OnViewUnloaded();

    /// <summary>窗口正在关闭；返回 false 取消关闭（例如仍有未保存修改且用户选择取消）。</summary>
    bool OnViewClosing();
}
