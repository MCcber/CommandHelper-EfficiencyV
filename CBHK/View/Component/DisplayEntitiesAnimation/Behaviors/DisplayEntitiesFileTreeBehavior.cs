using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;

/// <summary>把文件树控件的左键选中变化转发为带节点参数的视图模型命令。</summary>
public static class DisplayEntitiesFileTreeBehavior
{
    private sealed class State
    {
        public bool Attached;
    }

    private static readonly ConditionalWeakTable<TreeView, State> States = new();

    public static readonly DependencyProperty SelectionCommandProperty = DependencyProperty.RegisterAttached(
        "SelectionCommand", typeof(ICommand), typeof(DisplayEntitiesFileTreeBehavior), new PropertyMetadata(null, OnSelectionCommandChanged));

    public static ICommand GetSelectionCommand(DependencyObject element) => (ICommand)element.GetValue(SelectionCommandProperty);

    public static void SetSelectionCommand(DependencyObject element, ICommand value) => element.SetValue(SelectionCommandProperty, value);

    private static void OnSelectionCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TreeView tree)
        {
            return;
        }
        State state = States.GetOrCreateValue(tree);
        if (!state.Attached)
        {
            state.Attached = true;
            tree.SelectedItemChanged += Tree_SelectedItemChanged;
        }
    }

    private static void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (sender is not TreeView tree)
        {
            return;
        }
        ICommand command = GetSelectionCommand(tree);
        if (command is null || e.NewValue is null || !command.CanExecute(e.NewValue))
        {
            return;
        }
        command.Execute(e.NewValue);
    }
}
