using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;

/// <summary>左键点击按钮时以按钮为锚点打开其 ContextMenu。</summary>
public static class ButtonContextMenuBehavior
{
    public static readonly DependencyProperty OpenOnLeftClickProperty =
        DependencyProperty.RegisterAttached("OpenOnLeftClick", typeof(bool), typeof(ButtonContextMenuBehavior), new PropertyMetadata(false, OnOpenOnLeftClickChanged));

    public static bool GetOpenOnLeftClick(DependencyObject element) => (bool)element.GetValue(OpenOnLeftClickProperty);

    public static void SetOpenOnLeftClick(DependencyObject element, bool value) => element.SetValue(OpenOnLeftClickProperty, value);

    private static void OnOpenOnLeftClickChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ButtonBase button)
        {
            return;
        }
        button.Click -= Button_Click;
        if (e.NewValue is true)
        {
            button.Click += Button_Click;
        }
    }

    private static void Button_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ButtonBase button || button.ContextMenu is null)
        {
            return;
        }
        ContextMenu menu = button.ContextMenu;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.HorizontalOffset = 0;
        menu.VerticalOffset = 2;
        menu.DataContext = button.DataContext;
        menu.IsOpen = true;
    }
}
