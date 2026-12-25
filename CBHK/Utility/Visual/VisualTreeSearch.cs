using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CBHK.Utility
{
    /// <summary>WPF 视觉/逻辑树通用查询：沿视觉树优先、逻辑树补充的父链与后代遍历。</summary>
    public static class VisualTreeSearch
    {
        public static DependencyObject Parent(DependencyObject node)
        {
            if (node is null) return null;
            return node is System.Windows.Media.Visual || node is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }

        public static bool IsDescendantOf(DependencyObject source, DependencyObject ancestor)
        {
            for (DependencyObject current = source; current is not null; current = Parent(current))
            {
                if (ReferenceEquals(current, ancestor)) return true;
            }
            return false;
        }

        public static T FindAncestor<T>(DependencyObject current) where T : DependencyObject
        {
            for (; current is not null; current = Parent(current))
            {
                if (current is T match) return match;
            }
            return null;
        }

        public static T FindDescendantByName<T>(DependencyObject root, string name) where T : DependencyObject
        {
            if (root is null) return null;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int index = 0; index < count; index++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, index);
                if (child is T match
                    && (string.IsNullOrEmpty(name) || (match is FrameworkElement element && string.Equals(element.Name, name, System.StringComparison.Ordinal))))
                {
                    return match;
                }
                T nested = FindDescendantByName<T>(child, name);
                if (nested is not null) return nested;
            }
            return null;
        }

        public static int CountVisuals(DependencyObject root)
        {
            if (root is null) return 0;
            int count = 1;
            if (root is System.Windows.Media.Visual || root is System.Windows.Media.Media3D.Visual3D)
            {
                int childCount = VisualTreeHelper.GetChildrenCount(root);
                for (int index = 0; index < childCount; index++) count += CountVisuals(VisualTreeHelper.GetChild(root, index));
            }
            return count;
        }

        public static IEnumerable<DependencyObject> VisualChildren(DependencyObject root)
        {
            if (root is null || !(root is System.Windows.Media.Visual || root is System.Windows.Media.Media3D.Visual3D)) yield break;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int index = 0; index < count; index++) yield return VisualTreeHelper.GetChild(root, index);
        }

        public static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            if (root is null) yield break;
            HashSet<DependencyObject> visited = [];
            Stack<DependencyObject> pending = new();
            pending.Push(root);
            while (pending.Count > 0)
            {
                DependencyObject node = pending.Pop();
                if (node is null || !visited.Add(node)) continue;
                yield return node;
                foreach (object child in LogicalTreeHelper.GetChildren(node))
                {
                    if (child is DependencyObject logical) pending.Push(logical);
                }
                if (node is System.Windows.Media.Visual || node is System.Windows.Media.Media3D.Visual3D)
                {
                    int count = VisualTreeHelper.GetChildrenCount(node);
                    for (int index = 0; index < count; index++) pending.Push(VisualTreeHelper.GetChild(node, index));
                }
            }
        }

        public static T FindDescendant<T>(DependencyObject root) where T : DependencyObject
        {
            if (root is null) return null;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int index = 0; index < count; index++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, index);
                if (child is T match) return match;
                T nested = FindDescendant<T>(child);
                if (nested is not null) return nested;
            }
            return null;
        }
    }
}