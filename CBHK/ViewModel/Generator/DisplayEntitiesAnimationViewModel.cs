using CBHK.ViewModel.Component.DisplayEntitiesAnimation;
using Prism.Navigation.Regions;

namespace CBHK.ViewModel.Generator;

/// <summary>管理展示实体生成器窗口首次导航和共享区域的生命周期。</summary>
public sealed class DisplayEntitiesAnimationViewModel(IRegionManager regionManager, IDisplayEntitiesDialogService dialogs)
{
    private readonly DisplayEntitiesNavigation navigation = new(regionManager);
    private bool started;

    internal IRegionManager RegionManager { get; } = regionManager;

    internal void OpenHome()
    {
        if (started)
        {
            return;
        }
        started = true;
        navigation.OpenHome(error => dialogs.ShowMessage("展示实体生成器", $"无法打开首页：{error}"));
    }

    internal void Close()
    {
        // 管理器在应用内共享，关闭时释放区域名以便重开。
        if (RegionManager.Regions.ContainsRegionWithName(DisplayEntitiesNavigation.ContentRegion))
        {
            RegionManager.Regions.Remove(DisplayEntitiesNavigation.ContentRegion);
        }
    }
}
