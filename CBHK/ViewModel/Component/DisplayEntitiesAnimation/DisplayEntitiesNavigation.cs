using Prism.Navigation;
using Prism.Navigation.Regions;
using System;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>展示实体生成器的 Prism 页面导航。</summary>
public sealed class DisplayEntitiesNavigation(IRegionManager regionManager)
{
    /// <summary>主窗体内承载首页与编辑页的区域名称。</summary>
    public const string ContentRegion = "DisplayEntitiesContentRegion";

    /// <summary>解决方案首页的导航名称。</summary>
    public const string HomeView = "DisplayEntitiesHome";

    /// <summary>场景编辑页的导航名称。</summary>
    public const string EditorView = "DisplayEntitiesEditor";

    /// <summary>导航到编辑页时携带的解决方案文件完整路径参数名。</summary>
    public const string SolutionPathParameter = "solutionPath";

    public void OpenHome(Action<string> onError) => Navigate(HomeView, null, onError);

    public void OpenEditor(string solutionPath, Action<string> onError)
    {
        Navigate(EditorView, new NavigationParameters { { SolutionPathParameter, solutionPath } }, onError);
    }

    private void Navigate(string view, NavigationParameters parameters, Action<string> onError)
    {
        regionManager.RequestNavigate(ContentRegion, new Uri(view, UriKind.Relative), result =>
        {
            if (!result.Success)
            {
                onError(result.Exception?.Message ?? "导航失败");
            }
        }, parameters);
    }
}
