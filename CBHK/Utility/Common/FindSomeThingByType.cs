using System.Windows.Media;
using System.Windows;

namespace CBHK.Utility.Common
{
    public static class FindSomeThingByType
    {
        /// <summary>
        /// WPF中查找元素的子元素
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="depObj"></param>
        /// <returns></returns>
        public static T FindVisualChildByUID<T>(this DependencyObject depObj,string targetUid = "") where T : DependencyObject
        {
            if (depObj is null)
            {
                return null;
            }

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(depObj); i++)
            {
                var child = VisualTreeHelper.GetChild(depObj, i);

                var result = child as T ?? child.FindVisualChildByUID<T>(targetUid);
                if (result is not null && (targetUid.Length == 0 || (result as FrameworkElement).Uid == targetUid))
                {
                    return result;
                }
            }
            return null;
        }

        public static T FindVisualChildByName<T>(DependencyObject parent, string name) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T result)
                {
                    return result;
                }

                var childResult = FindVisualChildByName<T>(child, name);
                if (childResult != null)
                {
                    return childResult;
                }
            }
            return null;
        }

        /// <summary>
        /// WPF中查找元素的父元素
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="element"></param>
        /// <returns></returns>
        public static T FindParent<T>(this DependencyObject element, string targetUid = "") where T : DependencyObject
        {
            DependencyObject parent = VisualTreeHelper.GetParent(element);
            if (parent is not null)
            {
                if (parent is T type)
                {
                    return type;
                }
                else
                {
                    parent = parent.FindParent<T>(targetUid);
                    if (parent is not null and T && (targetUid.Length == 0 || (parent as FrameworkElement).Uid == targetUid))
                    {
                        return (T)parent;
                    }
                }
            }
            return null;
        }
    }
}