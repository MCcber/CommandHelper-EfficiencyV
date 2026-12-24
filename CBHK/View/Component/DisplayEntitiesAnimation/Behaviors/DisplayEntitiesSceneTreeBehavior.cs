using CBHK.ViewModel.Component.DisplayEntitiesAnimation;
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;

/// <summary>把场景树的选中变化路由到场景编辑器，并把视图模型的选择状态回写到树容器。</summary>
public static class DisplayEntitiesSceneTreeBehavior
{
    private sealed class State
    {
        public TreeView Tree;
        public DisplayEntitiesSceneEditor Scene;
        public PropertyChangedEventHandler SceneHandler;
        public DispatcherOperation PendingSync;
        public bool Subscribed;
        public bool Syncing;
        public bool Attached;
        public bool Loaded;
    }

    private static readonly ConditionalWeakTable<TreeView, State> States = new();

    public static readonly DependencyProperty SceneProperty =
        DependencyProperty.RegisterAttached("Scene", typeof(DisplayEntitiesSceneEditor), typeof(DisplayEntitiesSceneTreeBehavior), new PropertyMetadata(null, OnSceneChanged));

    public static DisplayEntitiesSceneEditor GetScene(DependencyObject element) => (DisplayEntitiesSceneEditor)element.GetValue(SceneProperty);

    public static void SetScene(DependencyObject element, DisplayEntitiesSceneEditor value) => element.SetValue(SceneProperty, value);

    private static void OnSceneChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TreeView tree)
        {
            return;
        }
        State state = States.GetOrCreateValue(tree);
        if (!state.Attached)
        {
            state.Attached = true;
            state.Tree = tree;
            state.SceneHandler = (_, args) =>
            {
                if (args.PropertyName == nameof(DisplayEntitiesSceneEditor.SelectedNode))
                {
                    ScheduleSync(state);
                }
            };
            tree.Loaded += Tree_Loaded;
            tree.Unloaded += Tree_Unloaded;
            tree.SelectedItemChanged += Tree_SelectedItemChanged;
        }
        UpdateSubscription(state, false);
        state.Scene = e.NewValue as DisplayEntitiesSceneEditor;
        UpdateSubscription(state, state.Loaded);
        CancelPending(state);
        if (state.Loaded)
        {
            ScheduleSync(state);
        }
    }

    private static void UpdateSubscription(State state, bool subscribe)
    {
        if (state.Scene is null || state.SceneHandler is null)
        {
            state.Subscribed = false;
            return;
        }
        if (subscribe && !state.Subscribed)
        {
            state.Scene.PropertyChanged += state.SceneHandler;
            state.Subscribed = true;
        }
        else if (!subscribe && state.Subscribed)
        {
            state.Scene.PropertyChanged -= state.SceneHandler;
            state.Subscribed = false;
        }
    }

    private static void Tree_Loaded(object sender, RoutedEventArgs e)
    {
        State state = States.GetOrCreateValue((TreeView)sender);
        state.Loaded = true;
        UpdateSubscription(state, true);
        ScheduleSync(state);
    }

    private static void Tree_Unloaded(object sender, RoutedEventArgs e)
    {
        State state = States.GetOrCreateValue((TreeView)sender);
        state.Loaded = false;
        UpdateSubscription(state, false);
        CancelPending(state);
    }

    private static void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        State state = States.GetOrCreateValue((TreeView)sender);
        if (state.Syncing || state.Scene is null)
        {
            return;
        }
        if (e.NewValue is not DisplayEntitiesAnimationNode node)
        {
            if (state.Scene.SelectedNode is not null)
            {
                ScheduleSync(state);
            }
            return;
        }
        DisplayEntitiesAnimationNode target = state.Scene.AcceptTreeSelection(node);
        if (!ReferenceEquals(target, node))
        {
            ScheduleSync(state);
        }
    }

    private static void ScheduleSync(State state)
    {
        if (state.PendingSync is not null || state.Tree is null)
        {
            return;
        }
        state.PendingSync = state.Tree.Dispatcher.BeginInvoke(new Action(() =>
        {
            state.PendingSync = null;
            SyncSelection(state);
        }), DispatcherPriority.Loaded);
    }

    private static void CancelPending(State state)
    {
        state.PendingSync?.Abort();
        state.PendingSync = null;
    }

    private static void SyncSelection(State state)
    {
        DisplayEntitiesAnimationNode selected = state.Scene?.SelectedNode;
        if (selected is null)
        {
            return;
        }
        TreeViewItem container = FindContainer(state.Tree, selected);
        if (container is null || container.IsSelected)
        {
            return;
        }
        state.Syncing = true;
        try
        {
            container.IsSelected = true;
            container.BringIntoView();
        }
        finally
        {
            state.Syncing = false;
        }
    }

    private static TreeViewItem FindContainer(ItemsControl parent, object item)
    {
        if (parent is null)
        {
            return null;
        }
        if (parent.ItemContainerGenerator.ContainerFromItem(item) is TreeViewItem direct)
        {
            return direct;
        }
        foreach (object child in parent.Items)
        {
            if (parent.ItemContainerGenerator.ContainerFromItem(child) is TreeViewItem childContainer)
            {
                TreeViewItem found = FindContainer(childContainer, item);
                if (found is not null)
                {
                    return found;
                }
            }
        }
        return null;
    }
}
