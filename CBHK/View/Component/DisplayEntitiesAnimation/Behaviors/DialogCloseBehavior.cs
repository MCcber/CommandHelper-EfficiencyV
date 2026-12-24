using CBHK.ViewModel.Component.DisplayEntitiesAnimation;
using System;
using System.Runtime.CompilerServices;
using System.Windows;

namespace CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;

/// <summary>把对话框视图模型的 CloseRequested 事件转为模态窗口的 DialogResult。</summary>
public static class DialogCloseBehavior
{
    private sealed class State
    {
        public Window Window;
        public IDisplayEntitiesDialogViewModel ViewModel;
        public bool Attached;
        public Action<bool> CloseHandler;
    }

    private static readonly ConditionalWeakTable<Window, State> States = new();

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.RegisterAttached(
        "ViewModel", typeof(IDisplayEntitiesDialogViewModel), typeof(DialogCloseBehavior), new PropertyMetadata(null, OnViewModelChanged));

    public static IDisplayEntitiesDialogViewModel GetViewModel(DependencyObject element) => (IDisplayEntitiesDialogViewModel)element.GetValue(ViewModelProperty);

    public static void SetViewModel(DependencyObject element, IDisplayEntitiesDialogViewModel value) => element.SetValue(ViewModelProperty, value);

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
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
            window.Closed += Window_Closed;
        }
        state.CloseHandler ??= result => Close(state, result);
        if (state.ViewModel is not null)
        {
            state.ViewModel.CloseRequested -= state.CloseHandler;
        }
        state.ViewModel = e.NewValue as IDisplayEntitiesDialogViewModel;
        if (state.ViewModel is not null)
        {
            state.ViewModel.CloseRequested += state.CloseHandler;
        }
    }

    private static void Window_Closed(object sender, EventArgs e)
    {
        State state = States.GetOrCreateValue((Window)sender);
        if (state.ViewModel is not null && state.CloseHandler is not null)
        {
            state.ViewModel.CloseRequested -= state.CloseHandler;
        }
        state.ViewModel = null;
    }

    private static void Close(State state, bool result)
    {
        Window window = state.Window;
        if (window is null || !window.IsLoaded)
        {
            return;
        }
        if (window.Dispatcher.CheckAccess())
        {
            ApplyResult(window, result);
        }
        else
        {
            window.Dispatcher.BeginInvoke(new Action(() => ApplyResult(window, result)));
        }
    }

    private static void ApplyResult(Window window, bool result)
    {
        try
        {
            window.DialogResult = result;
        }
        catch (InvalidOperationException)
        {
            window.Close();
        }
    }
}
