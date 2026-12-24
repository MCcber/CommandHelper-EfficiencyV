using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;

/// <summary>窗口关闭辅助：Esc 关闭窗口；菜单项点击后关闭其所属窗口。</summary>
public static class WindowCloseBehavior
{
    public static readonly DependencyProperty CloseOnEscapeProperty = DependencyProperty.RegisterAttached(
        "CloseOnEscape", typeof(bool), typeof(WindowCloseBehavior), new PropertyMetadata(false, OnCloseOnEscapeChanged));

    public static readonly DependencyProperty CloseOnClickProperty = DependencyProperty.RegisterAttached(
        "CloseOnClick", typeof(bool), typeof(WindowCloseBehavior), new PropertyMetadata(false, OnCloseOnClickChanged));

    public static bool GetCloseOnEscape(DependencyObject element) => (bool)element.GetValue(CloseOnEscapeProperty);
    public static void SetCloseOnEscape(DependencyObject element, bool value) => element.SetValue(CloseOnEscapeProperty, value);
    public static bool GetCloseOnClick(DependencyObject element) => (bool)element.GetValue(CloseOnClickProperty);
    public static void SetCloseOnClick(DependencyObject element, bool value) => element.SetValue(CloseOnClickProperty, value);

    private static void OnCloseOnEscapeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window window)
        {
            return;
        }
        window.KeyDown -= Window_KeyDown;
        if (e.NewValue is true)
        {
            window.KeyDown += Window_KeyDown;
        }
    }

    private static void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || sender is not Window window)
        {
            return;
        }
        e.Handled = true;
        window.Close();
    }

    private static void OnCloseOnClickChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not MenuItem item)
        {
            return;
        }
        item.Click -= MenuItem_Click;
        if (e.NewValue is true)
        {
            item.Click += MenuItem_Click;
        }
    }

    private static void MenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem item)
        {
            return;
        }
        FindWindow(item)?.Close();
    }

    private static Window FindWindow(MenuItem item)
    {
        ContextMenu menu = FindContextMenu(item);
        if (menu?.PlacementTarget is DependencyObject target)
        {
            Window owner = Window.GetWindow(target);
            if (owner is not null)
            {
                return owner;
            }
        }
        return Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? Application.Current?.MainWindow;
    }

    private static ContextMenu FindContextMenu(MenuItem item)
    {
        DependencyObject current = item;
        for (int depth = 0; depth < 16 && current is not null; depth++)
        {
            if (current is ContextMenu menu)
            {
                return menu;
            }
            DependencyObject parent = current is MenuItem menuItem ? ItemsControl.ItemsControlFromItemContainer(menuItem) : null;
            parent ??= LogicalTreeHelper.GetParent(current);
            parent ??= current is Visual or Visual3D ? VisualTreeHelper.GetParent(current) : null;
            current = parent;
        }
        return null;
    }
}
