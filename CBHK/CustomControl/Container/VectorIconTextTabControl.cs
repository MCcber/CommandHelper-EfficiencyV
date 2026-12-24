using System.Windows;

namespace CBHK.CustomControl.Container
{
    /// <summary>
    /// 图标文本页签容器：配合 ItemsSource 生成 VectorIconTextTabItem 页签项，复用本地 VectorTabControl 与 VectorIconTextTabItem 样式。
    /// </summary>
    public class VectorIconTextTabControl : VectorTabControl
    {
        protected override DependencyObject GetContainerForItemOverride()
        {
            return new VectorIconTextTabItem();
        }
    }
}
