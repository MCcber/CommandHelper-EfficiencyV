namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>状态栏提示的窄接口；命令与服务只通过它报告文本，不直接依赖编辑器视图模型。</summary>
public interface IDisplayEntitiesStatusReporter
{
    void Report(string message);
}
