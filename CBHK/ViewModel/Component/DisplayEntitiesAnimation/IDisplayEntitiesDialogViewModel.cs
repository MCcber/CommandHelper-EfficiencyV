using System;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>可请求宿主关闭的模态对话框视图模型（公共提示框与标签编辑窗口共用）。</summary>
public interface IDisplayEntitiesDialogViewModel
{
    /// <summary>请求宿主关闭窗口；参数为对话框结果。</summary>
    event Action<bool> CloseRequested;
}
