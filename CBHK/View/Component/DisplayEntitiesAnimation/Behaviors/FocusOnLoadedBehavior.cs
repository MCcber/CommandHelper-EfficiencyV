using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;

/// <summary>文本框加载后聚焦并在需要时全选（用于对话框输入框与标签输入框）。</summary>
public static class FocusOnLoadedBehavior
{
    private sealed class State
    {
        public TextBox TextBox;
        public bool Attached;
    }

    private static readonly ConditionalWeakTable<TextBox, State> States = new();

    public static readonly DependencyProperty FocusOnLoadProperty = DependencyProperty.RegisterAttached(
        "FocusOnLoad", typeof(bool), typeof(FocusOnLoadedBehavior), new PropertyMetadata(false, OnFocusPropertyChanged));

    public static readonly DependencyProperty SelectAllOnLoadProperty = DependencyProperty.RegisterAttached(
        "SelectAllOnLoad", typeof(bool), typeof(FocusOnLoadedBehavior), new PropertyMetadata(false, OnFocusPropertyChanged));

    public static bool GetFocusOnLoad(DependencyObject element) => (bool)element.GetValue(FocusOnLoadProperty);
    public static void SetFocusOnLoad(DependencyObject element, bool value) => element.SetValue(FocusOnLoadProperty, value);
    public static bool GetSelectAllOnLoad(DependencyObject element) => (bool)element.GetValue(SelectAllOnLoadProperty);
    public static void SetSelectAllOnLoad(DependencyObject element, bool value) => element.SetValue(SelectAllOnLoadProperty, value);

    private static void OnFocusPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox textBox)
        {
            return;
        }
        State state = States.GetOrCreateValue(textBox);
        if (state.Attached)
        {
            return;
        }
        state.Attached = true;
        state.TextBox = textBox;
        textBox.Loaded += TextBox_Loaded;
    }

    private static void TextBox_Loaded(object sender, RoutedEventArgs e)
    {
        TextBox textBox = (TextBox)sender;
        textBox.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!textBox.IsLoaded || !textBox.IsVisible)
            {
                return;
            }
            if (GetFocusOnLoad(textBox))
            {
                textBox.Focus();
                if (textBox.IsKeyboardFocused && GetSelectAllOnLoad(textBox))
                {
                    textBox.SelectAll();
                }
            }
            else if (GetSelectAllOnLoad(textBox))
            {
                textBox.SelectAll();
            }
        }), DispatcherPriority.Input);
    }
}
