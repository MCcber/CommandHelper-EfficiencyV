using System.Windows;
using System.Windows.Media;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>从当前应用资源按资源键解析图标几何；找不到时返回 null。</summary>
public sealed class DisplayEntitiesIconProvider : IDisplayEntitiesIconProvider
{
    public Geometry Resolve(string resourceKey)
    {
        if (string.IsNullOrEmpty(resourceKey))
        {
            return null;
        }
        return Application.Current?.TryFindResource(resourceKey) as Geometry;
    }
}
