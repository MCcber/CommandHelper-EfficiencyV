using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CBHK.View.Component.WrittenBook;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.ViewModel.Generator
{
    /// <summary>成书辅助能力：视图模式、专注/沉浸式、翻页辅助、标尺/网格/导航/批注标记、插入公式/符号/编号。</summary>
    public partial class WrittenBookViewModel
    {
        private bool assistInitialized;
        private readonly List<WrittenBookPageSurface> previewSurfaces = [];
        private TextBox trackedTreeTextBox;
        private McdocRow trackedTreeRow;
        private int trackedTreeCaretIndex = -1;
        private McdocTreeRowView trackedTreeOwner;

        [ObservableProperty] private bool isFormulaPanelOpen;
        [ObservableProperty] private bool isSymbolPanelOpen;
        [ObservableProperty] private bool isNumberingPanelOpen;
        [ObservableProperty] private string formulaInput = string.Empty;
        [ObservableProperty] private string formulaPreview = string.Empty;
        [ObservableProperty] private string formulaError = string.Empty;
        [ObservableProperty] private WrittenBookSymbolCategory selectedSymbolCategory;
        [ObservableProperty] private bool isImmersiveControlsVisible = true;
        [ObservableProperty] private string selectedNumberingKey = "decimal";

        public ObservableCollection<WrittenBookWebPage> WebPages { get; } = [];
        public ObservableCollection<WrittenBookDraftPage> DraftPages { get; } = [];
        public ObservableCollection<WrittenBookOutlineItem> OutlineItems { get; } = [];
        public ObservableCollection<WrittenBookNavigationItem> NavigationItems { get; } = [];
        public ObservableCollection<WrittenBookComment> CurrentPageComments { get; } = [];
        public ObservableCollection<WrittenBookSymbolCategory> SymbolCategories { get; } = [];
        public ObservableCollection<WrittenBookNumberingOption> NumberingStyles { get; } =
        [
            new() { Key = "decimal", Label = "1." },
            new() { Key = "circle", Label = "①" },
            new() { Key = "alpha", Label = "a)" },
            new() { Key = "bullet", Label = "•" },
            new() { Key = "cn", Label = "一、" }
        ];

        public bool HasCurrentPageComments => CurrentPageComments.Count > 0;
        public bool HasFormulaError => !string.IsNullOrEmpty(FormulaError);

        private void InitializeAssist()
        {
            if (assistInitialized) return;
            assistInitialized = true;
            InitializeSymbolCategories();
            Comments.CollectionChanged += (_, _) => { if (assistInitialized) RefreshCommentsPresentation(); };
            TocEntries.CollectionChanged += (_, _) => { if (assistInitialized) RefreshOutlineAndNavigation(); };
            Bookmarks.CollectionChanged += (_, _) => { if (assistInitialized) RefreshOutlineAndNavigation(); };
            UpdateFormulaState();
        }

        public void DetachPreviewSurface(WrittenBookPageSurface surface)
        {
            if (surface is not null)
            {
                previewSurfaces.Remove(surface);
            }
        }

        private void InitializeSymbolCategories()
        {
            SymbolCategories.Clear();
            SymbolCategories.Add(CreateCategory("数学", "∑ ∫ ∏ √ ∞ ≈ ≠ ≤ ≥ ± × ÷ ∂ ∇ ∈ ∉ ⊂ ⊃ ∪ ∩ ∀ ∃"));
            SymbolCategories.Add(CreateCategory("希腊", "α β γ δ ε ζ η θ ι κ λ μ ν ξ ο π ρ σ τ υ φ χ ψ ω Γ Δ Θ Λ Ξ Π Σ Φ Ψ Ω"));
            SymbolCategories.Add(CreateCategory("标点", "， 。 、 ； ： ？ ！ “ ” ‘ ’ （ ） 【 】 《 》 — … · ～"));
            SymbolCategories.Add(CreateCategory("箭头", "← → ↑ ↓ ↔ ⇒ ⇐ ⇔ ↦ ⇑ ⇓ ➜"));
            SymbolCategories.Add(CreateCategory("单位", "mm cm m km mg g kg mL L ℃ ℉ ° % ‰ Ω Hz kHz MHz"));
            SymbolCategories.Add(CreateCategory("货币", "¥ ￥ $ € £ ₩ ₽ ₹ ¢"));
            SymbolCategories.Add(CreateCategory("序号", "① ② ③ ④ ⑤ ⑥ ⑦ ⑧ ⑨ ⑩ ⑴ ⑵ ⑶ ⑷ ⑸ Ⅰ Ⅱ Ⅲ Ⅳ Ⅴ"));
            SymbolCategories.Add(CreateCategory("装饰", "★ ☆ ♥ ♡ ✦ ✧ ❖ ◆ ◇ ■ □ ▲ △ ▼ ▽ ♪ ♫ ✓ ✔ ✗ ✘ ※"));
            SelectedSymbolCategory = SymbolCategories[0];
        }

        private static WrittenBookSymbolCategory CreateCategory(string name, string symbols)
        {
            WrittenBookSymbolCategory category = new() { Name = name };
            foreach (string symbol in symbols.Split(' ', StringSplitOptions.RemoveEmptyEntries)) category.Symbols.Add(symbol);
            return category;
        }


        #region 专注/沉浸式/页面移动切换
        partial void OnIsFocusModeChanged(bool value)
        {
            if (value && IsImmersiveReader) IsImmersiveReader = false;
            NotifyPresentationChanged();
            Log(value ? "已进入专注模式，按 Esc 退出" : "已退出专注模式");
        }

        partial void OnIsImmersiveReaderChanged(bool value)
        {
            if (value && IsFocusMode) IsFocusMode = false;
            IsImmersiveControlsVisible = true;
            NotifyPresentationChanged();
            RebuildPresentation();
            Log(value ? "已进入沉浸式阅读，按 Esc 或点击退出按钮返回" : "已退出沉浸式阅读");
        }

        partial void OnIsImmersiveControlsVisibleChanged(bool value)
        {
            SyncPresentationState();
            OnPropertyChanged(nameof(IsImmersiveChromeVisible));
        }

        partial void OnIsVerticalPageMoveChanged(bool value)
        {
            if (value && IsPageFlipMode) IsPageFlipMode = false;
            Log(value ? "已开启垂直页面移动" : "已关闭垂直页面移动");
        }

        partial void OnIsPageFlipModeChanged(bool value)
        {
            if (value && IsVerticalPageMove) IsVerticalPageMove = false;
            Log(value ? "已开启翻页模式" : "已关闭翻页模式");
        }

        partial void OnShowNavigationPaneChanged(bool value)
        {
            SyncPresentationState();
            OnPropertyChanged(nameof(ShowNavigationPaneVisible));
            OnPropertyChanged(nameof(PreviewPaneWidth));
            if (value) RefreshNavigationItems(BuildPageSummaries());
            Log(value ? "已显示导航窗格" : "已隐藏导航窗格");
        }

        partial void OnShowReviewCommentsChanged(bool value)
        {
            if (!assistInitialized) return;
            RebuildPresentation();
        }
        #endregion


    }
}
