using CBHK.ViewModel.Component.DisplayEntitiesAnimation;
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;

namespace CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;

/// <summary>把视图的 Loaded / Unloaded 与所属窗口 Closing / Closed 转发给实现了 IDisplayEntitiesViewLifecycle 的数据上下文。</summary>
public static class DisplayEntitiesViewLifecycleBehavior
{
    private sealed class State
    {
        public FrameworkElement Element;
        public Window Window;
        public IDisplayEntitiesViewLifecycle Lifecycle;
        public EventHandler WindowClosedHandler;
        public CancelEventHandler WindowClosingHandler;
        public bool Attached;
    }

    private static readonly ConditionalWeakTable<FrameworkElement, State> States = new();

    public static readonly DependencyProperty LifecycleProperty =
        DependencyProperty.RegisterAttached("Lifecycle", typeof(IDisplayEntitiesViewLifecycle), typeof(DisplayEntitiesViewLifecycleBehavior), new PropertyMetadata(null, OnLifecycleChanged));

    public static IDisplayEntitiesViewLifecycle GetLifecycle(DependencyObject element) => (IDisplayEntitiesViewLifecycle)element.GetValue(LifecycleProperty);

    public static void SetLifecycle(DependencyObject element, IDisplayEntitiesViewLifecycle value) => element.SetValue(LifecycleProperty, value);

    private static void OnLifecycleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }
        State state = States.GetOrCreateValue(element);
        if (!state.Attached)
        {
            state.Attached = true;
            state.Element = element;
            element.Loaded += Element_Loaded;
            element.Unloaded += Element_Unloaded;
        }
        if (state.Lifecycle is not null && (element.IsLoaded || state.Window is not null))
        {
            state.Lifecycle.OnViewUnloaded();
        }
        DetachWindow(state);
        state.Lifecycle = e.NewValue as IDisplayEntitiesViewLifecycle;
        if (state.Lifecycle is not null && element.IsLoaded)
        {
            AttachWindow(state);
            state.Lifecycle.OnViewLoaded();
        }
    }

    private static void Element_Loaded(object sender, RoutedEventArgs e)
    {
        State state = States.GetOrCreateValue((FrameworkElement)sender);
        AttachWindow(state);
        state.Lifecycle?.OnViewLoaded();
    }

    private static void Element_Unloaded(object sender, RoutedEventArgs e)
    {
        State state = States.GetOrCreateValue((FrameworkElement)sender);
        DetachWindow(state);
        state.Lifecycle?.OnViewUnloaded();
    }

    private static void AttachWindow(State state)
    {
        if (state.Window is not null || state.Element is null)
        {
            return;
        }
        Window window = Window.GetWindow(state.Element);
        if (window is null)
        {
            return;
        }
        state.Window = window;
        state.WindowClosedHandler ??= (_, _) =>
        {
            DetachWindow(state);
            state.Lifecycle?.OnViewUnloaded();
        };
        state.WindowClosingHandler ??= (_, e) =>
        {
            if (state.Lifecycle is not null && !state.Lifecycle.OnViewClosing())
            {
                e.Cancel = true;
            }
        };
        window.Closing += state.WindowClosingHandler;
        window.Closed += state.WindowClosedHandler;
    }

    private static void DetachWindow(State state)
    {
        if (state.Window is not null)
        {
            if (state.WindowClosingHandler is not null)
            {
                state.Window.Closing -= state.WindowClosingHandler;
            }
            if (state.WindowClosedHandler is not null)
            {
                state.Window.Closed -= state.WindowClosedHandler;
            }
        }
        state.Window = null;
    }
}
