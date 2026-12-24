using CBHK.ViewModel.Generator;
using Prism.Navigation.Regions;
using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;

namespace CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;

/// <summary>为展示实体生成器窗口挂接 Prism 区域管理器，在窗口加载后导航到首页，并在关闭时释放共享区域。</summary>
public static class PrismRegionHostBehavior
{
    private sealed class State
    {
        public Window Window;
        public DisplayEntitiesAnimationViewModel Host;
        public DispatcherOperation PendingHome;
        public bool HomeScheduled;
        public bool Attached;
    }

    private static readonly ConditionalWeakTable<Window, State> States = new();

    public static readonly DependencyProperty HostProperty =
        DependencyProperty.RegisterAttached("Host", typeof(DisplayEntitiesAnimationViewModel), typeof(PrismRegionHostBehavior), new PropertyMetadata(null, OnHostChanged));

    public static DisplayEntitiesAnimationViewModel GetHost(DependencyObject element) => (DisplayEntitiesAnimationViewModel)element.GetValue(HostProperty);

    public static void SetHost(DependencyObject element, DisplayEntitiesAnimationViewModel value) => element.SetValue(HostProperty, value);

    private static void OnHostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window window)
        {
            return;
        }
        State state = States.GetOrCreateValue(window);
        if (!state.Attached)
        {
            state.Attached = true;
            state.Window = window;
            window.Loaded += Window_Loaded;
            window.Closed += Window_Closed;
        }
        state.PendingHome?.Abort();
        state.PendingHome = null;
        state.HomeScheduled = false;
        state.Host?.Close();
        state.Host = e.NewValue as DisplayEntitiesAnimationViewModel;
        if (state.Host is null)
        {
            return;
        }
        RegionManager.SetRegionManager(window, state.Host.RegionManager);
        RegionManager.UpdateRegions();
        if (window.IsLoaded)
        {
            ScheduleHome(state);
        }
    }

    private static void Window_Loaded(object sender, RoutedEventArgs e)
    {
        State state = States.GetOrCreateValue((Window)sender);
        ScheduleHome(state);
    }

    private static void Window_Closed(object sender, EventArgs e)
    {
        Window window = (Window)sender;
        State state = States.GetOrCreateValue(window);
        state.PendingHome?.Abort();
        state.PendingHome = null;
        state.HomeScheduled = true;
        state.Host?.Close();
        window.Loaded -= Window_Loaded;
        window.Closed -= Window_Closed;
        state.Attached = false;
    }

    private static void ScheduleHome(State state)
    {
        if (state.Host is null || state.HomeScheduled || state.PendingHome is not null)
        {
            return;
        }
        state.PendingHome = state.Window.Dispatcher.InvokeAsync(() =>
        {
            state.PendingHome = null;
            state.HomeScheduled = true;
            state.Host?.OpenHome();
        }, DispatcherPriority.Loaded);
    }
}
