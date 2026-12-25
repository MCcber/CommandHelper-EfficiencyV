using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.Preview;
using CBHK.Utility;
using CBHK.View.Component.DisplayEntitiesAnimation.Behaviors;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation;
using Input = CBHK.CustomControl.Input;

namespace CBHK.View.Component.DisplayEntitiesAnimation;

/// <summary>展示实体生成器的场景编辑页：文件树、场景树、页签与视口骨架。</summary>
public partial class DisplayEntitiesAnimationEditorView : UserControl
{
    private DisplayEntitiesAnimationEditorViewModel subscribedViewModel;

    public DisplayEntitiesAnimationEditorView()
    {
        InitializeComponent();
        AddHandler(PreviewKeyDownEvent, new KeyEventHandler(OnPreviewKeyDown), true);
        AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(OnSliderDragStarted), true);
        AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(OnSliderDragCompleted), true);
        AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnNumericGotFocus), true);
        AddHandler(Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnNumericLostFocus), true);
        DisplayPreviewViewport.NodeSelected += OnViewportNodeSelected;
        DisplayPreviewViewport.DragStarted += OnGizmoDragStarted;
        DisplayPreviewViewport.TransformChanged += OnGizmoTransformChanged;
        DisplayPreviewViewport.PivotChanged += OnGizmoPivotChanged;
        DisplayPreviewViewport.DragCompleted += OnGizmoDragCompleted;
        DisplayPreviewViewport.DragCancelled += OnGizmoDragCancelled;
        DisplayEntitiesItemCommandBehavior.SetContextMenuPreparing(FileTree, PrepareFileTreeContextMenu);
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) =>
        {
            EnsureSubscribed();
            SyncSelectedNodeId();
        };
    }

    private DisplayEntitiesAnimationEditorViewModel ViewModel => DataContext as DisplayEntitiesAnimationEditorViewModel;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        EnsureSubscribed();
        SyncSelectedNodeId();
    }

    private void EnsureSubscribed()
    {
        DisplayEntitiesAnimationEditorViewModel current = ViewModel;
        if (ReferenceEquals(subscribedViewModel, current))
        {
            return;
        }
        if (subscribedViewModel is not null)
        {
            subscribedViewModel.Scene.PropertyChanged -= OnScenePropertyChanged;
        }
        subscribedViewModel = current;
        if (subscribedViewModel is not null)
        {
            subscribedViewModel.Scene.PropertyChanged += OnScenePropertyChanged;
        }
    }

    private void OnScenePropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DisplayEntitiesSceneEditor.SelectedNode))
        {
            SyncSelectedNodeId();
        }
    }

    private void SyncSelectedNodeId()
    {
        if (DataContext is DisplayEntitiesAnimationEditorViewModel viewModel)
        {
            DisplayPreviewViewport.SelectedNodeId = viewModel.Scene?.SelectedNode?.Id ?? string.Empty;
        }
    }

    private void PrepareFileTreeContextMenu(ContextMenu menu)
    {
        if (ViewModel?.Files is null || menu is not CBHK.CustomControl.Container.VectorContextMenu vectorMenu)
        {
            return;
        }
        CBHK.ViewModel.Component.DisplayEntitiesAnimation.DisplayEntitiesFileNode node = ViewModel.Files.Tree.ContextFileNode;
        if (node is null)
        {
            return;
        }
        var entries = ViewModel.Files.BuildNodeContextMenu(node);
        DisplayEntitiesFileMenuPresenter.Populate(vectorMenu, entries, key => FindResource(key));
    }

    private void OnViewportNodeSelected(string nodeId)
    {
        ViewModel?.Scene.SelectNodeById(nodeId);
    }

    private void OnGizmoDragStarted(string nodeId, DisplayEntitiesGizmoMode mode)
    {
        ViewModel?.Scene.BeginGizmoEdit(mode);
    }

    private void OnGizmoTransformChanged(string nodeId, DisplayEntitiesTransform transform)
    {
        ViewModel?.Scene.ApplyGizmoTransform(nodeId, transform);
    }

    private void OnGizmoPivotChanged(string nodeId, System.Windows.Media.Media3D.Vector3D pivot)
    {
        ViewModel?.Scene.ApplyGizmoPivot(nodeId, pivot);
    }

    private void OnGizmoDragCompleted(string nodeId)
    {
        ViewModel?.Scene.CommitGizmoEdit();
    }

    private void OnGizmoDragCancelled(string nodeId)
    {
        ViewModel?.Scene.CancelGizmoEdit();
    }

    private void OnSliderDragStarted(object sender, DragStartedEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindAncestor<Input.VectorSlider>(source) is not null)
        {
            ViewModel?.Inspector?.BeginContinuousEdit();
        }
    }

    private void OnSliderDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindAncestor<Input.VectorSlider>(source) is not null)
        {
            ViewModel?.Inspector?.CommitContinuousEdit();
        }
    }

    private void OnNumericGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is DependencyObject source && FindAncestor<Input.VectorNumbericUpDown>(source) is not null)
        {
            ViewModel?.Inspector?.BeginContinuousEdit();
        }
    }

    private void OnNumericLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.OldFocus is DependencyObject source && FindAncestor<Input.VectorNumbericUpDown>(source) is not null)
        {
            ViewModel?.Inspector?.CommitContinuousEdit();
        }
    }

    private static T FindAncestor<T>(DependencyObject source) where T : DependencyObject
    {
        return VisualTreeSearch.FindAncestor<T>(source);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBoxBase or PasswordBox)
        {
            return;
        }
        if (DataContext is not DisplayEntitiesAnimationEditorViewModel viewModel)
        {
            return;
        }
        bool control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (e.Key == Key.F2)
        {
            viewModel.Scene.RenameNodeCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Delete)
        {
            DisplayEntitiesAnimationNode target = viewModel.Scene.ContextNode ?? viewModel.Scene.SelectedNode;
            if (target is not null && viewModel.Scene.DeleteNodeCommand.CanExecute(target))
            {
                viewModel.Scene.DeleteNodeCommand.Execute(target);
                e.Handled = true;
            }
            return;
        }
        if (!control)
        {
            return;
        }
        if (e.Key == Key.S)
        {
            viewModel.SaveActiveSceneCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Z)
        {
            if (viewModel.Scene.UndoCommand.CanExecute(null))
            {
                viewModel.Scene.UndoCommand.Execute(null);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Y)
        {
            if (viewModel.Scene.RedoCommand.CanExecute(null))
            {
                viewModel.Scene.RedoCommand.Execute(null);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.C && shift)
        {
            viewModel.Scene.CopyNodePathCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.C)
        {
            viewModel.Scene.CopyNodeCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.X)
        {
            viewModel.Scene.CutNodeCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.V)
        {
            if (viewModel.Scene.PasteNodeCommand.CanExecute(null))
            {
                viewModel.Scene.PasteNodeCommand.Execute(null);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.D)
        {
            viewModel.Scene.DuplicateNodeCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.A && shift)
        {
            viewModel.Scene.InstantiateSubSceneCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.A)
        {
            viewModel.Scene.AddChildNodeDialogCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            if (viewModel.Scene.MoveNodeUpCommand.CanExecute(null))
            {
                viewModel.Scene.MoveNodeUpCommand.Execute(null);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            if (viewModel.Scene.MoveNodeDownCommand.CanExecute(null))
            {
                viewModel.Scene.MoveNodeDownCommand.Execute(null);
            }
            e.Handled = true;
        }
    }
}
