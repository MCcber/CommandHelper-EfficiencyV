using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;

/// <summary>把列表 / 树控件上的双击与右键操作转发为带项参数的视图模型命令，并在右键时打开控件的 ContextMenu。</summary>
public static class DisplayEntitiesItemCommandBehavior
{
    private sealed class State
    {
        public FrameworkElement Element;
        public bool Attached;
    }

    private static readonly ConditionalWeakTable<FrameworkElement, State> States = new();

    public static readonly DependencyProperty ItemDoubleClickCommandProperty = DependencyProperty.RegisterAttached(
        "ItemDoubleClickCommand", typeof(ICommand), typeof(DisplayEntitiesItemCommandBehavior), new PropertyMetadata(null, OnPropertyChanged));

    public static readonly DependencyProperty ItemContextCommandProperty = DependencyProperty.RegisterAttached(
        "ItemContextCommand", typeof(ICommand), typeof(DisplayEntitiesItemCommandBehavior), new PropertyMetadata(null, OnPropertyChanged));

    public static readonly DependencyProperty IgnoreButtonSourceProperty = DependencyProperty.RegisterAttached(
        "IgnoreButtonSource", typeof(bool), typeof(DisplayEntitiesItemCommandBehavior), new PropertyMetadata(false, OnPropertyChanged));

    public static readonly DependencyProperty OpenContextOnEmptyProperty = DependencyProperty.RegisterAttached(
        "OpenContextOnEmpty", typeof(bool), typeof(DisplayEntitiesItemCommandBehavior), new PropertyMetadata(false, OnPropertyChanged));

    public static readonly DependencyProperty EmptyContextMenuProperty = DependencyProperty.RegisterAttached(
        "EmptyContextMenu", typeof(ContextMenu), typeof(DisplayEntitiesItemCommandBehavior), new PropertyMetadata(null, OnPropertyChanged));

    /// <summary>右键菜单打开前的填充回调：接收即将打开的 ContextMenu，用于按节点动态构建菜单条目。</summary>
    public static readonly DependencyProperty ContextMenuPreparingProperty = DependencyProperty.RegisterAttached(
        "ContextMenuPreparing", typeof(Action<ContextMenu>), typeof(DisplayEntitiesItemCommandBehavior), new PropertyMetadata(null, OnPropertyChanged));

    public static ICommand GetItemDoubleClickCommand(DependencyObject element) => (ICommand)element.GetValue(ItemDoubleClickCommandProperty);
    public static void SetItemDoubleClickCommand(DependencyObject element, ICommand value) => element.SetValue(ItemDoubleClickCommandProperty, value);
    public static ICommand GetItemContextCommand(DependencyObject element) => (ICommand)element.GetValue(ItemContextCommandProperty);
    public static void SetItemContextCommand(DependencyObject element, ICommand value) => element.SetValue(ItemContextCommandProperty, value);
    public static bool GetIgnoreButtonSource(DependencyObject element) => (bool)element.GetValue(IgnoreButtonSourceProperty);
    public static void SetIgnoreButtonSource(DependencyObject element, bool value) => element.SetValue(IgnoreButtonSourceProperty, value);
    public static bool GetOpenContextOnEmpty(DependencyObject element) => (bool)element.GetValue(OpenContextOnEmptyProperty);
    public static void SetOpenContextOnEmpty(DependencyObject element, bool value) => element.SetValue(OpenContextOnEmptyProperty, value);
    public static ContextMenu GetEmptyContextMenu(DependencyObject element) => (ContextMenu)element.GetValue(EmptyContextMenuProperty);
    public static void SetEmptyContextMenu(DependencyObject element, ContextMenu value) => element.SetValue(EmptyContextMenuProperty, value);
    public static Action<ContextMenu> GetContextMenuPreparing(DependencyObject element) => (Action<ContextMenu>)element.GetValue(ContextMenuPreparingProperty);
    public static void SetContextMenuPreparing(DependencyObject element, Action<ContextMenu> value) => element.SetValue(ContextMenuPreparingProperty, value);

    private static void OnPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }
        State state = States.GetOrCreateValue(element);
        if (state.Attached)
        {
            return;
        }
        state.Attached = true;
        state.Element = element;
        element.PreviewMouseLeftButtonDown += Element_PreviewMouseLeftButtonDown;
        element.PreviewMouseRightButtonUp += Element_PreviewMouseRightButtonUp;
    }

    private static void Element_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || sender is not FrameworkElement element || e.OriginalSource is not DependencyObject source)
        {
            return;
        }
        if (GetIgnoreButtonSource(element) && HasAncestor<ButtonBase>(source, element))
        {
            return;
        }
        object item = FindItem(source, element);
        if (item is null)
        {
            return;
        }
        ICommand command = GetItemDoubleClickCommand(element);
        if (command is null || !command.CanExecute(item))
        {
            return;
        }
        command.Execute(item);
        e.Handled = true;
    }

    private static void Element_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || e.OriginalSource is not DependencyObject source)
        {
            return;
        }
        object item = FindItem(source, element);
        if (item is null && !GetOpenContextOnEmpty(element))
        {
            return;
        }
        ICommand contextCommand = GetItemContextCommand(element);
        if (contextCommand is not null && contextCommand.CanExecute(item))
        {
            contextCommand.Execute(item);
        }
        ContextMenu menu = item is null ? GetEmptyContextMenu(element) ?? element.ContextMenu : element.ContextMenu;
        if (menu is ContextMenu targetMenu)
        {
            targetMenu.PlacementTarget = element;
            targetMenu.Placement = PlacementMode.MousePoint;
            targetMenu.DataContext = element.DataContext;
            GetContextMenuPreparing(element)?.Invoke(targetMenu);
            targetMenu.IsOpen = true;
            e.Handled = true;
        }
    }

    private static object FindItem(DependencyObject source, FrameworkElement element)
    {
        DependencyObject current = source;
        while (current is not null && !ReferenceEquals(current, element))
        {
            if (current is ListBoxItem or TreeViewItem)
            {
                return (current as FrameworkElement)?.DataContext;
            }
            current = GetParent(current);
        }
        return null;
    }

    private static bool HasAncestor<T>(DependencyObject source, DependencyObject stop) where T : DependencyObject
    {
        DependencyObject current = source;
        while (current is not null && !ReferenceEquals(current, stop))
        {
            if (current is T)
            {
                return true;
            }
            current = GetParent(current);
        }
        return false;
    }

    private static DependencyObject GetParent(DependencyObject current)
    {
        if (current is Visual or Visual3D)
        {
            return VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current);
        }
        return LogicalTreeHelper.GetParent(current);
    }
}
