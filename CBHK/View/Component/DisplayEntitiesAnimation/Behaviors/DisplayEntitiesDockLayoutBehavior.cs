using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;

/// <summary>把编辑器的场景 / 检查器 / 底部停靠面板可见性映射为网格行列尺寸，隐藏时保留用户拖动后的面板尺寸。</summary>
public static class DisplayEntitiesDockLayoutBehavior
{
    private const double SplitterThickness = 5;
    private const double DefaultInspectorWidth = 300;
    private const double DefaultBottomHeight = 280;

    private sealed class State
    {
        public Grid Grid;
        public bool Attached;
        public bool Resolved;
        public RowDefinition SceneTreeRow;
        public RowDefinition LeftSplitterRow;
        public ColumnDefinition InspectorDockColumn;
        public ColumnDefinition InspectorSplitterColumn;
        public RowDefinition BottomDockRow;
        public RowDefinition BottomSplitterRow;
        public double InspectorWidth = DefaultInspectorWidth;
        public double BottomHeight = DefaultBottomHeight;
    }

    private static readonly ConditionalWeakTable<Grid, State> States = new();

    public static readonly DependencyProperty SceneDockVisibleProperty = DependencyProperty.RegisterAttached(
        "SceneDockVisible", typeof(bool?), typeof(DisplayEntitiesDockLayoutBehavior), new PropertyMetadata(null, OnVisibilityChanged));

    public static readonly DependencyProperty InspectorDockVisibleProperty = DependencyProperty.RegisterAttached(
        "InspectorDockVisible", typeof(bool?), typeof(DisplayEntitiesDockLayoutBehavior), new PropertyMetadata(null, OnVisibilityChanged));

    public static readonly DependencyProperty BottomDockVisibleProperty = DependencyProperty.RegisterAttached(
        "BottomDockVisible", typeof(bool?), typeof(DisplayEntitiesDockLayoutBehavior), new PropertyMetadata(null, OnVisibilityChanged));

    public static bool? GetSceneDockVisible(DependencyObject element) => (bool?)element.GetValue(SceneDockVisibleProperty);
    public static void SetSceneDockVisible(DependencyObject element, bool? value) => element.SetValue(SceneDockVisibleProperty, value);
    public static bool? GetInspectorDockVisible(DependencyObject element) => (bool?)element.GetValue(InspectorDockVisibleProperty);
    public static void SetInspectorDockVisible(DependencyObject element, bool? value) => element.SetValue(InspectorDockVisibleProperty, value);
    public static bool? GetBottomDockVisible(DependencyObject element) => (bool?)element.GetValue(BottomDockVisibleProperty);
    public static void SetBottomDockVisible(DependencyObject element, bool? value) => element.SetValue(BottomDockVisibleProperty, value);

    private static void OnVisibilityChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Grid grid)
        {
            return;
        }
        State state = States.GetOrCreateValue(grid);
        if (!state.Attached)
        {
            state.Attached = true;
            state.Grid = grid;
            grid.Loaded += Grid_Loaded;
        }
        EnsureResolved(state);
        Apply(state);
    }

    private static void Grid_Loaded(object sender, RoutedEventArgs e)
    {
        State state = States.GetOrCreateValue((Grid)sender);
        EnsureResolved(state);
        Apply(state);
    }

    private static void EnsureResolved(State state)
    {
        if (state.Resolved)
        {
            return;
        }
        state.Resolved = true;
        state.SceneTreeRow = FindNamed<RowDefinition>(state.Grid, "SceneTreeRow");
        state.LeftSplitterRow = FindNamed<RowDefinition>(state.Grid, "LeftSplitterRow");
        state.InspectorDockColumn = FindNamed<ColumnDefinition>(state.Grid, "InspectorDockColumn");
        state.InspectorSplitterColumn = FindNamed<ColumnDefinition>(state.Grid, "InspectorSplitterColumn");
        state.BottomDockRow = FindNamed<RowDefinition>(state.Grid, "BottomDockRow");
        state.BottomSplitterRow = FindNamed<RowDefinition>(state.Grid, "BottomSplitterRow");
    }

    private static T FindNamed<T>(DependencyObject anchor, string name) where T : class
    {
        DependencyObject current = anchor;
        while (current is not null)
        {
            if (current is FrameworkElement element && element.FindName(name) is T typed)
            {
                return typed;
            }
            DependencyObject parent = LogicalTreeHelper.GetParent(current);
            parent ??= current is Visual or Visual3D ? VisualTreeHelper.GetParent(current) : null;
            current = parent;
        }
        return null;
    }

    private static void Apply(State state)
    {
        if (state.Grid is null)
        {
            return;
        }
        bool sceneVisible = GetSceneDockVisible(state.Grid) ?? true;
        bool inspectorVisible = GetInspectorDockVisible(state.Grid) ?? true;
        bool bottomVisible = GetBottomDockVisible(state.Grid) ?? true;
        if (state.SceneTreeRow is not null)
        {
            state.SceneTreeRow.Height = sceneVisible ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        }
        if (state.LeftSplitterRow is not null)
        {
            state.LeftSplitterRow.Height = sceneVisible ? new GridLength(SplitterThickness) : new GridLength(0);
        }
        if (state.InspectorDockColumn is not null && state.InspectorSplitterColumn is not null)
        {
            if (inspectorVisible)
            {
                state.InspectorDockColumn.Width = new GridLength(state.InspectorWidth);
                state.InspectorSplitterColumn.Width = new GridLength(SplitterThickness);
            }
            else
            {
                if (state.InspectorDockColumn.ActualWidth > SplitterThickness)
                {
                    state.InspectorWidth = state.InspectorDockColumn.ActualWidth;
                }
                state.InspectorDockColumn.Width = new GridLength(0);
                state.InspectorSplitterColumn.Width = new GridLength(0);
            }
        }
        if (state.BottomDockRow is not null && state.BottomSplitterRow is not null)
        {
            if (bottomVisible)
            {
                state.BottomDockRow.Height = new GridLength(state.BottomHeight);
                state.BottomSplitterRow.Height = new GridLength(SplitterThickness);
            }
            else
            {
                if (state.BottomDockRow.ActualHeight > SplitterThickness)
                {
                    state.BottomHeight = state.BottomDockRow.ActualHeight;
                }
                state.BottomDockRow.Height = new GridLength(0);
                state.BottomSplitterRow.Height = new GridLength(0);
            }
        }
    }
}
