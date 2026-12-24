using System;
using System.Windows;

namespace CBHK.ViewModel.Generator
{
    /// <summary>成书视图模式、专注/沉浸式与导航窗格的源状态投影，集中计算由这些源状态派生的布局标志。</summary>
    internal sealed class WrittenBookPresentationState
    {
        public string SelectedViewMode { get; private set; } = "页面视图";
        public bool IsImmersiveReader { get; private set; }
        public bool IsFocusMode { get; private set; }
        public bool IsImmersiveControlsVisible { get; private set; } = true;
        public bool ShowNavigationPane { get; private set; }

        /// <summary>源状态变化后需要通知界面刷新的全部投影属性。</summary>
        public static readonly string[] PropertyNames =
        [
            nameof(IsPageViewSelected), nameof(EffectiveViewMode), nameof(IsPageViewMode), nameof(IsReadingViewMode),
            nameof(IsWebViewMode), nameof(IsOutlineViewMode), nameof(IsDraftViewMode), nameof(IsSinglePageMode),
            nameof(ShowTreePane), nameof(IsPreviewHeaderVisible), nameof(IsStatusBarVisible), nameof(IsRibbonVisible),
            nameof(IsImmersiveChromeVisible), nameof(ShowNavigationPaneVisible), nameof(ShowWebView), nameof(ShowOutlineView),
            nameof(ShowDraftView), nameof(LeftPaneWidth), nameof(LeftPaneMinWidth), nameof(SplitterWidth), nameof(PreviewPaneWidth)
        ];

        public void Update(string selectedViewMode, bool isImmersiveReader, bool isFocusMode, bool isImmersiveControlsVisible, bool showNavigationPane)
        {
            SelectedViewMode = selectedViewMode;
            IsImmersiveReader = isImmersiveReader;
            IsFocusMode = isFocusMode;
            IsImmersiveControlsVisible = isImmersiveControlsVisible;
            ShowNavigationPane = showNavigationPane;
        }

        public bool IsPageViewSelected => string.Equals(SelectedViewMode, "页面视图", StringComparison.Ordinal);
        public string EffectiveViewMode => IsImmersiveReader ? "阅读视图" : (string.IsNullOrWhiteSpace(SelectedViewMode) ? "页面视图" : SelectedViewMode);
        public bool IsPageViewMode => EffectiveViewMode == "页面视图";
        public bool IsReadingViewMode => EffectiveViewMode == "阅读视图";
        public bool IsWebViewMode => EffectiveViewMode == "Web 版式视图";
        public bool IsOutlineViewMode => EffectiveViewMode == "大纲视图";
        public bool IsDraftViewMode => EffectiveViewMode == "草稿视图";
        public bool IsSinglePageMode => IsPageViewMode || IsReadingViewMode;
        public bool ShowTreePane => !IsImmersiveReader && EffectiveViewMode != "阅读视图";
        public bool IsPreviewHeaderVisible => !IsImmersiveReader;
        public bool IsStatusBarVisible => !IsFocusMode && !IsImmersiveReader;
        public bool IsRibbonVisible => !IsFocusMode && !IsImmersiveReader;
        public bool IsImmersiveChromeVisible => IsImmersiveReader && IsImmersiveControlsVisible;
        public bool ShowNavigationPaneVisible => ShowNavigationPane && EffectiveViewMode != "大纲视图" && EffectiveViewMode != "大纲" && !IsImmersiveReader;
        public bool ShowWebView => IsWebViewMode;
        public bool ShowOutlineView => IsOutlineViewMode;
        public bool ShowDraftView => IsDraftViewMode;
        public GridLength LeftPaneWidth => ShowTreePane ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        public double LeftPaneMinWidth => ShowTreePane ? 380 : 0;
        public GridLength SplitterWidth => ShowTreePane ? new GridLength(8) : new GridLength(0);
        public GridLength PreviewPaneWidth => ShowTreePane ? new GridLength(ShowNavigationPaneVisible ? 1.25 : 1.15, GridUnitType.Star) : new GridLength(1, GridUnitType.Star);
    }
}