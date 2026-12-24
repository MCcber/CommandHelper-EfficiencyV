using System.Windows;
using System.Windows.Controls;

namespace CBHK.CustomControl.Container
{
    // 展示实体动画生成器场景树使用的本地树控件：容器统一为 DisplayEntityTreeViewItem。
    public class DisplayEntityTreeView : TreeView
    {
        protected override DependencyObject GetContainerForItemOverride()
        {
            return new DisplayEntityTreeViewItem();
        }

        protected override bool IsItemItsOwnContainerOverride(object item)
        {
            return item is DisplayEntityTreeViewItem;
        }
    }
}
