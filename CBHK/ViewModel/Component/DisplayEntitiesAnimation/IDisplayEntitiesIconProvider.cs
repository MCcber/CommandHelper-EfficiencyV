using System.Windows.Media;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>将元数据表里的图标资源键解析为几何图形，使视图模型不直接读取应用资源。</summary>
public interface IDisplayEntitiesIconProvider
{
    Geometry Resolve(string resourceKey);
}
