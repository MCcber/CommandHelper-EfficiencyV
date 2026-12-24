using System.Windows;
using System.Windows.Controls;

namespace CBHK.CustomControl.Container
{
    // 展示实体动画生成器场景树的本地节点容器。
    // 在 WPF 原生 TreeViewItem 的基础上增加右侧 Content 属性，可放入任意自定义操作控件。
    public class DisplayEntityTreeViewItem : TreeViewItem
    {
        // 节点行右侧的自定义内容（由模板中的 ContentPresenter 呈现）。
        public object Content
        {
            get { return GetValue(ContentProperty); }
            set { SetValue(ContentProperty, value); }
        }

        public static readonly DependencyProperty ContentProperty =
            DependencyProperty.Register(nameof(Content), typeof(object), typeof(DisplayEntityTreeViewItem), new PropertyMetadata(null));

        // 与 WPF ContentControl 一致的模板选择属性，便于通过样式或元素属性指定 Content 的呈现模板。
        public DataTemplate ContentTemplate
        {
            get { return (DataTemplate)GetValue(ContentTemplateProperty); }
            set { SetValue(ContentTemplateProperty, value); }
        }

        public static readonly DependencyProperty ContentTemplateProperty =
            DependencyProperty.Register(nameof(ContentTemplate), typeof(DataTemplate), typeof(DisplayEntityTreeViewItem), new PropertyMetadata(null));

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
