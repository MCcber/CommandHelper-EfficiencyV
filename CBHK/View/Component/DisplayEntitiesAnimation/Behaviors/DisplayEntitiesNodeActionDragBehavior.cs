using CBHK.ViewModel.Component.DisplayEntitiesAnimation;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;

/// <summary>场景节点操作按钮（眼睛 / 合并）的鼠标手势：按下即对起始节点执行操作，按住拖过其它节点时逐个执行一次，松开结束。</summary>
public static class DisplayEntitiesNodeActionDragBehavior
{
    private const DisplayEntitiesNodeActionKind NoAction = (DisplayEntitiesNodeActionKind)(-1);

    private sealed class State
    {
        public ButtonBase Button;
        public bool Attached;
        public bool Active;
        public DisplayEntitiesNodeActionKind? Kind;
    }

    private static readonly ConditionalWeakTable<ButtonBase, State> States = new();

    public static readonly DependencyProperty NodeActionKindProperty = DependencyProperty.RegisterAttached(
        "NodeActionKind", typeof(DisplayEntitiesNodeActionKind), typeof(DisplayEntitiesNodeActionDragBehavior), new PropertyMetadata(NoAction, OnNodeActionKindChanged));

    public static DisplayEntitiesNodeActionKind GetNodeActionKind(DependencyObject element) => (DisplayEntitiesNodeActionKind)element.GetValue(NodeActionKindProperty);

    public static void SetNodeActionKind(DependencyObject element, DisplayEntitiesNodeActionKind value) => element.SetValue(NodeActionKindProperty, value);

    private static void OnNodeActionKindChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ButtonBase button)
        {
            return;
        }
        State state = States.GetOrCreateValue(button);
        if (!state.Attached)
        {
            state.Attached = true;
            state.Button = button;
            button.PreviewMouseLeftButtonDown += Button_PreviewMouseLeftButtonDown;
            button.PreviewMouseMove += Button_PreviewMouseMove;
            button.PreviewMouseLeftButtonUp += Button_PreviewMouseLeftButtonUp;
            button.LostMouseCapture += Button_LostMouseCapture;
            button.Unloaded += Button_Unloaded;
        }
        DisplayEntitiesNodeActionKind kind = (DisplayEntitiesNodeActionKind)e.NewValue;
        state.Kind = kind is DisplayEntitiesNodeActionKind.Visibility or DisplayEntitiesNodeActionKind.Merge ? kind : null;
    }

    private static void Button_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ButtonBase button)
        {
            return;
        }
        State state = States.GetOrCreateValue(button);
        if (state.Kind is not DisplayEntitiesNodeActionKind kind || button.DataContext is not DisplayEntitiesAnimationNode node)
        {
            return;
        }
        DisplayEntitiesSceneEditor scene = FindScene(button);
        if (scene is null)
        {
            return;
        }
        e.Handled = true;
        state.Active = true;
        scene.BeginNodeAction(kind, node);
        if (!button.IsVisible)
        {
            state.Active = false;
            scene.EndNodeAction();
            return;
        }
        Mouse.Capture(button, CaptureMode.Element);
    }

    private static void Button_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (sender is not ButtonBase button)
        {
            return;
        }
        State state = States.GetOrCreateValue(button);
        if (!state.Active)
        {
            return;
        }
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndAction(state, FindScene(button));
            return;
        }
        TreeView tree = FindAncestor<TreeView>(button);
        if (tree is null)
        {
            return;
        }
        DisplayEntitiesSceneEditor scene = DisplayEntitiesSceneTreeBehavior.GetScene(tree);
        if (scene is null)
        {
            return;
        }
        DependencyObject hit = tree.InputHitTest(e.GetPosition(tree)) as DependencyObject;
        TreeViewItem item = FindAncestor<TreeViewItem>(hit);
        if (item?.DataContext is DisplayEntitiesAnimationNode node)
        {
            scene.ContinueNodeAction(node);
        }
    }

    private static void Button_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ButtonBase button)
        {
            return;
        }
        State state = States.GetOrCreateValue(button);
        if (!state.Active)
        {
            return;
        }
        e.Handled = true;
        EndAction(state, FindScene(button));
    }

    private static void Button_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (sender is not ButtonBase button)
        {
            return;
        }
        State state = States.GetOrCreateValue(button);
        if (!state.Active)
        {
            return;
        }
        state.Active = false;
        FindScene(button)?.EndNodeAction();
    }

    private static void Button_Unloaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ButtonBase button)
        {
            return;
        }
        State state = States.GetOrCreateValue(button);
        if (state.Active)
        {
            state.Active = false;
            FindScene(button)?.EndNodeAction();
        }
    }

    private static void EndAction(State state, DisplayEntitiesSceneEditor scene)
    {
        if (!state.Active)
        {
            return;
        }
        state.Active = false;
        scene?.EndNodeAction();
        if (Mouse.Captured is not null)
        {
            Mouse.Capture(null);
        }
    }

    private static DisplayEntitiesSceneEditor FindScene(ButtonBase button)
    {
        TreeView tree = FindAncestor<TreeView>(button);
        return tree is null ? null : DisplayEntitiesSceneTreeBehavior.GetScene(tree);
    }

    private static T FindAncestor<T>(DependencyObject current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T typed)
            {
                return typed;
            }
            current = current is Visual or Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return null;
    }
}
