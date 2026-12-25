using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf.SharpDX;
using PerspectiveCamera = HelixToolkit.Wpf.SharpDX.PerspectiveCamera;

namespace CBHK.Model.Preview;

/// <summary>预览视口可挂载的通用场景契约：根节点、包围盒、置顶开关、轮廓与布局通知。</summary>
public interface IPreviewScene
{
    GroupModel3D Root { get; }

    Rect3D Bounds { get; }

    bool RenderOnTop { get; set; }

    Geometry BuildOutline(PerspectiveCamera camera, double width, double height);

    event EventHandler LayoutChanged;

    event EventHandler OutlineChanged;
}
