using CBHK.Model.Constant;
using CBHK.Utility.Visual;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Windows;
using System.Windows.Media;

namespace CBHK.ViewModel.Generator
{
    /// <summary>成书视图的主题派生画刷：主窗体设置改色后随 ThemeManager.ThemeChanged 自动重算。</summary>
    public partial class WrittenBookViewModel
    {
        [ObservableProperty]
        private Brush themeBaseBrush = new SolidColorBrush(Color.FromRgb(0xCC, 0x6B, 0x23));

        [ObservableProperty]
        private Brush themeForegroundBrush = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x22));

        private bool isThemeTracking;

        [ObservableProperty]
        private Brush popupBackgroundBrush;

        private void InitializeThemeTracking()
        {
            if (!isThemeTracking)
            {
                ThemeManager.ThemeChanged += HandleThemeChanged;
                isThemeTracking = true;
            }
            RefreshThemeBrushes();
        }

        private void DetachThemeTracking()
        {
            if (isThemeTracking)
            {
                ThemeManager.ThemeChanged -= HandleThemeChanged;
                isThemeTracking = false;
            }
        }

        private void HandleThemeChanged() => RefreshThemeBrushes();

        /// <summary>从当前应用的资源里读取主色，供 XAML 的 ThemeTintBrushConverter 派生偏淡画刷。</summary>
        public void RefreshThemeBrushes()
        {
            Color background = ResolveThemeColor(Theme.CommonBackground, Color.FromRgb(0xCC, 0x6B, 0x23));
            ThemeBaseBrush = new SolidColorBrush(background);
            Color surface = ColorTool.Lighten(background, 0.82f);
            PopupBackgroundBrush = new SolidColorBrush(surface);
            ThemeForegroundBrush = new SolidColorBrush(ColorTool.GetOptimalForeground(surface));
        }

        private static Color ResolveThemeColor(string key, Color fallback)
        {
            try
            {
                if (Application.Current?.TryFindResource(key) is SolidColorBrush brush)
                {
                    return brush.Color;
                }
                if (Application.Current?.Resources[key] is SolidColorBrush resourceBrush)
                {
                    return resourceBrush.Color;
                }
            }
            catch
            {
            }
            return fallback;
        }
    }
}
