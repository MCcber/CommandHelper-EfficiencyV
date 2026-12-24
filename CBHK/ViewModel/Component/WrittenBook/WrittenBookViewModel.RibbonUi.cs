using CommunityToolkit.Mvvm.ComponentModel;

namespace CBHK.ViewModel.Generator
{
    /// <summary>
    /// 成书生成器功能区：视图/辅助显示/专注与沉浸式等界面状态。
    /// 这些成员只影响当前会话的界面呈现，不修改页面模型、FlowDocument、目录页码或导出的成书命令。
    /// </summary>
    public partial class WrittenBookViewModel
{
        #region 功能区本地开关（仅界面状态）
        [ObservableProperty]
        private bool isTrackChangesEnabled;

        [ObservableProperty]
        private bool showReviewComments;

        [ObservableProperty]
        private bool showRuler;

        [ObservableProperty]
        private bool showGridLines;

        [ObservableProperty]
        private bool showNavigationPane;

        [ObservableProperty]
        private bool isFocusMode;

        [ObservableProperty]
        private bool isImmersiveReader;

        [ObservableProperty]
        private bool isVerticalPageMove;

        [ObservableProperty]
        private bool isPageFlipMode;
        #endregion
    }
}
