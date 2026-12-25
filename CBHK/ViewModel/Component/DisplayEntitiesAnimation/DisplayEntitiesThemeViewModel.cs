using CBHK.Model.Constant;
using CBHK.Utility.Visual;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Windows;
using System.Windows.Media;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>
/// 展示实体生成器相关页面共用的主题派生画刷：
/// 面板与边框在 XAML 里绑定 ThemeBaseBrush 经 ThemeTintBrushConverter 按层级调浅（外层稍浅于主题色、内层更浅）；
/// 文字画刷按内层表面明暗取对比度最高的前景色，并派生一档弱化文字色。
/// </summary>
public partial class DisplayEntitiesThemeViewModel : ObservableObject, IDisplayEntitiesViewLifecycle
{
    /// <summary>内层内容面板相对主题主色的调浅系数，前景色按该表面取最优对比色。</summary>
    private const float InnerSurfaceLightenFactor = 0.60f;

    [ObservableProperty]
    private Brush themeBaseBrush = new SolidColorBrush(Color.FromRgb(0xCC, 0x6B, 0x23));

    /// <summary>通用提示框和标签管理窗口共用的面板底色。</summary>
    [ObservableProperty]
    private Brush themePanelBrush;

    [ObservableProperty]
    private Brush themeForegroundBrush = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E));

    [ObservableProperty]
    private Brush themeMutedForegroundBrush = new SolidColorBrush(Color.FromRgb(0x4D, 0x4D, 0x4D));

    private bool isThemeTracking;

    /// <summary>订阅主窗体主题切换事件并立即刷新画刷；可重复调用。</summary>
    public void InitializeThemeTracking()
    {
        if (!isThemeTracking)
        {
            ThemeManager.ThemeChanged += HandleThemeChanged;
            isThemeTracking = true;
        }
        RefreshThemeBrushes();
    }

    /// <summary>窗体关闭时解除订阅，避免 ThemeManager 继续引用已关闭窗体的视图模型。</summary>
    public void DetachThemeTracking()
    {
        if (isThemeTracking)
        {
            ThemeManager.ThemeChanged -= HandleThemeChanged;
            isThemeTracking = false;
        }
    }

    /// <summary>视图加载时开始跟踪主题切换。</summary>
    public virtual void OnViewLoaded()
    {
        InitializeThemeTracking();
    }

    /// <summary>视图卸载时解除主题订阅。</summary>
    public virtual void OnViewUnloaded()
    {
        DetachThemeTracking();
    }

    /// <summary>窗口关闭前确认；默认允许关闭，派生页面可重写以拦截未保存修改。</summary>
    public virtual bool OnViewClosing()
    {
        return true;
    }

    private void HandleThemeChanged()
    {
        RefreshThemeBrushes();
    }

    /// <summary>从当前应用资源读取主题主色 CommonBackground 并重算文字画刷。</summary>
    public void RefreshThemeBrushes()
    {
        Color background = ResolveThemeColor(Theme.CommonBackground, Color.FromRgb(0xCC, 0x6B, 0x23));
        ThemeBaseBrush = new SolidColorBrush(background);
        Color surface = ColorTool.Lighten(background, InnerSurfaceLightenFactor);
        ThemePanelBrush = new SolidColorBrush(surface);
        Color foreground = ColorTool.GetOptimalForeground(surface);
        ThemeForegroundBrush = new SolidColorBrush(foreground);
        Color muted = foreground == Colors.White
            ? ColorTool.Darken(foreground, 0.30f)
            : ColorTool.Lighten(foreground, 0.30f);
        ThemeMutedForegroundBrush = new SolidColorBrush(muted);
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
