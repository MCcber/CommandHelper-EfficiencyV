using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CBHK.View.Component.WrittenBook;
using CBHK.ViewModel.Generator;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>
    /// 成书编辑工作区：左侧成书数据树 + 右侧多视图呈现 + 底部状态栏。
    /// 一个控件对应一个子窗口窗格；拆分视图时两个控件共享同一个 WrittenBookViewModel。
    /// </summary>
    public partial class WrittenBookEditorView : UserControl
    {
        private WrittenBookViewModel attachedViewModel;
        private readonly DispatcherTimer immersiveHideTimer;
        private bool slideAnimating;
        private bool treeHooked;

        public WrittenBookEditorView()
        {
            InitializeComponent();
            immersiveHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2800) };
            immersiveHideTimer.Tick += ImmersiveHideTimer_Tick;
            Loaded += EditorView_Loaded;
            DataContextChanged += EditorView_DataContextChanged;
            PreviewMouseMove += EditorView_PreviewMouseMove;
            PagePreviewSurface.PreviewEventInvoked += info => ViewModel?.HandlePreviewClick(info);
            PagePreviewSurface.CommentHovered += comment => ViewModel?.HoverCommentFromPreview(comment);
        }

        public WrittenBookViewModel ViewModel => attachedViewModel ?? DataContext as WrittenBookViewModel;

        public McdocTreeRowView Tree => BookTree;

        public WrittenBookPageSurface PreviewSurface => PagePreviewSurface;

        public ScrollViewer PreviewScroll => PreviewScrollViewer;

        public double PreviewViewportWidth
        {
            get
            {
                double width = PreviewScrollViewer.ViewportWidth;
                if (double.IsNaN(width) || width <= 0)
                {
                    width = PreviewScrollViewer.ActualWidth;
                }
                return width;
            }
        }

        public void ActivateTree()
        {
            ViewModel?.ActivateBookTree(BookTree);
        }

        public void DetachFromViewModel()
        {
            immersiveHideTimer.Stop();
            WrittenBookViewModel vm = attachedViewModel;
            if (vm is null)
            {
                return;
            }
            vm.PropertyChanged -= ViewModel_PropertyChanged;
            vm.FocusRequested -= ViewModel_FocusRequested;
            vm.DetachPreviewSurface(PagePreviewSurface);
            attachedViewModel = null;
        }

        private void EditorView_Loaded(object sender, RoutedEventArgs e)
        {
            if (!treeHooked)
            {
                treeHooked = true;
                BookTree.SelectionChanged += BookTree_SelectionChanged;
                BookTree.AddHandler(UIElement.PreviewGotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(BookTree_PreviewGotKeyboardFocus), true);
            }
            AttachToViewModel(DataContext as WrittenBookViewModel);
        }

        private void EditorView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsLoaded)
            {
                AttachToViewModel(e.NewValue as WrittenBookViewModel);
            }
        }

        private void AttachToViewModel(WrittenBookViewModel vm)
        {
            if (vm is null)
            {
                return;
            }

            if (!ReferenceEquals(attachedViewModel, vm))
            {
                if (attachedViewModel is not null)
                {
                    attachedViewModel.PropertyChanged -= ViewModel_PropertyChanged;
                    attachedViewModel.FocusRequested -= ViewModel_FocusRequested;
                }
                attachedViewModel = vm;
                vm.PropertyChanged += ViewModel_PropertyChanged;
                vm.FocusRequested += ViewModel_FocusRequested;
            }

            vm.AttachBookTree(BookTree);
            vm.AttachPageSurfaces(PagePreviewSurface);
            SyncImmersiveTimer();
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(WrittenBookViewModel.IsImmersiveReader))
            {
                SyncImmersiveTimer();
            }
        }

        private void ViewModel_FocusRequested(WrittenBookFocusTarget target)
        {
            WrittenBookViewModel vm = ViewModel;
            if (vm is null)
            {
                return;
            }
            if (target == WrittenBookFocusTarget.BookTree)
            {
                if (ReferenceEquals(vm.ActiveBookTree, BookTree))
                {
                    BookTree.Focus();
                }
                return;
            }
            vm.ModelEditor?.Focus();
        }

        private void SyncImmersiveTimer()
        {
            WrittenBookViewModel vm = ViewModel;
            if (vm?.IsImmersiveReader == true)
            {
                vm.IsImmersiveControlsVisible = true;
                immersiveHideTimer.Stop();
                immersiveHideTimer.Start();
            }
            else
            {
                immersiveHideTimer.Stop();
            }
        }

        private void ImmersiveHideTimer_Tick(object sender, EventArgs e)
        {
            immersiveHideTimer.Stop();
            WrittenBookViewModel vm = ViewModel;
            if (vm?.IsImmersiveReader == true)
            {
                vm.IsImmersiveControlsVisible = false;
            }
        }

        private void EditorView_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            WrittenBookViewModel vm = ViewModel;
            if (vm?.IsImmersiveReader != true)
            {
                return;
            }

            if (!vm.IsImmersiveControlsVisible)
            {
                vm.IsImmersiveControlsVisible = true;
            }
            immersiveHideTimer.Stop();
            immersiveHideTimer.Start();
        }

        private void BookTree_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // 共享数据源刷新时，两棵树都会清空选区。仅由实际选中新行的树接管命令。
            if (ReferenceEquals(e.OriginalSource, BookTree) && e.AddedItems.Count > 0)
                ViewModel?.ActivateBookTree(BookTree);
        }

        private void BookTree_PreviewGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            WrittenBookViewModel vm = ViewModel;
            if (vm is null)
            {
                return;
            }
            vm.ActivateBookTree(BookTree);
            if (FindAncestor<TextBox>(e.NewFocus as DependencyObject) is TextBox textBox)
            {
                McdocRow row = textBox.DataContext as McdocRow;
                if (row is null && textBox.DataContext is McdocTreeNode node)
                {
                    row = vm.Rows.FirstOrDefault(item => ReferenceEquals(item.Node, node))
                        ?? FindAncestor<ListBoxItem>(textBox)?.DataContext as McdocRow;
                }
                if (row is not null)
                {
                    vm.TrackTreeTextEditor(textBox, row);
                }
            }
        }

        private static T FindAncestor<T>(DependencyObject current) where T : DependencyObject
        {
            return CBHK.Utility.VisualTreeSearch.FindAncestor<T>(current);
        }

        private void OutlineItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement element && element.Tag is WrittenBookOutlineItem item)
            {
                ViewModel?.NavigateToOutlineItem(item);
                e.Handled = true;
            }
        }

        private void NavigationItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement element && element.Tag is WrittenBookNavigationItem item)
            {
                ViewModel?.NavigateToNavigationItem(item);
                e.Handled = true;
            }
        }

        private void RichPageView_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is WrittenBookRichPageView pageView && pageView.Tag is not true)
            {
                pageView.Tag = true;
                pageView.CommentInvoked += comment => ViewModel?.SelectCommentFromPreview(comment);
                pageView.CommentHovered += comment => ViewModel?.HoverCommentFromPreview(comment);
                pageView.PreviewEventInvoked += info => ViewModel?.HandlePreviewClick(info);
                pageView.PreviewBuildFailed += message => ViewModel?.LogMessage("预览文档生成失败：" + message);
            }
        }

        private void PreviewScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            WrittenBookViewModel vm = ViewModel;
            if (vm is null || e.Delta == 0)
            {
                return;
            }

            bool next = e.Delta < 0;
            if (vm.IsImmersiveReader || vm.IsPageFlipMode)
            {
                e.Handled = true;
                TurnPage(next);
                return;
            }

            if (vm.IsVerticalPageMove)
            {
                if (PreviewScrollViewer.ScrollableHeight > 0.5)
                {
                    bool atBoundary = next
                        ? PreviewScrollViewer.VerticalOffset >= PreviewScrollViewer.ScrollableHeight - 0.5
                        : PreviewScrollViewer.VerticalOffset <= 0.5;
                    if (!atBoundary)
                    {
                        return;
                    }
                }
                e.Handled = true;
                if (TurnPage(next))
                {
                    ScrollToTurnedEdge(next);
                }
            }
        }

        private void ScrollToTurnedEdge(bool wasNext)
        {
            if (PreviewScrollViewer.ScrollableHeight <= 0.5)
            {
                return;
            }
            if (wasNext)
            {
                PreviewScrollViewer.ScrollToTop();
            }
            else
            {
                PreviewScrollViewer.ScrollToBottom();
            }
        }

        /// <summary>翻到上一页/下一页；翻页模式下用约 120ms 的水平滑动呈现新页。</summary>
        public bool TurnPage(bool next)
        {
            WrittenBookViewModel vm = ViewModel;
            if (vm is null || slideAnimating)
            {
                return false;
            }
            if (next ? !vm.CanGoNext : !vm.CanGoPrevious)
            {
                return false;
            }

            if (vm.IsPageFlipMode && PreviewSlideTransform is not null)
            {
                slideAnimating = true;
                double from = next ? 36 : -36;
                PreviewSlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
                PreviewSlideTransform.X = from;
                ExecutePageTurn(vm, next);
                DoubleAnimation animation = new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(120))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                animation.Completed += (_, _) =>
                {
                    PreviewSlideTransform.X = 0;
                    slideAnimating = false;
                };
                PreviewSlideTransform.BeginAnimation(TranslateTransform.XProperty, animation);
                return true;
            }

            ExecutePageTurn(vm, next);
            return true;
        }

        private static void ExecutePageTurn(WrittenBookViewModel vm, bool next)
        {
            if (next)
            {
                vm.NextPageCommand.Execute(null);
            }
            else
            {
                vm.PreviousPageCommand.Execute(null);
            }
        }

        /// <summary>处理沉浸式、翻页、垂直页面移动模式下的方向键。返回是否已处理。</summary>
        public bool HandleNavigationKey(Key key)
        {
            WrittenBookViewModel vm = ViewModel;
            if (vm is null || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0)
            {
                return false;
            }

            if (vm.IsImmersiveReader)
            {
                if (key is Key.Left or Key.PageUp)
                {
                    TurnPage(false);
                    return true;
                }
                if (key is Key.Right or Key.PageDown)
                {
                    TurnPage(true);
                    return true;
                }
                return false;
            }

            if (vm.IsPageFlipMode)
            {
                if (key == Key.PageUp)
                {
                    TurnPage(false);
                    return true;
                }
                if (key == Key.PageDown)
                {
                    TurnPage(true);
                    return true;
                }
            }

            if (vm.IsVerticalPageMove && key is Key.Up or Key.Down)
            {
                bool up = key == Key.Up;
                if (PreviewScrollViewer.ScrollableHeight > 0.5)
                {
                    bool atBoundary = up
                        ? PreviewScrollViewer.VerticalOffset <= 0.5
                        : PreviewScrollViewer.VerticalOffset >= PreviewScrollViewer.ScrollableHeight - 0.5;
                    if (!atBoundary)
                    {
                        if (up)
                        {
                            PreviewScrollViewer.LineUp();
                        }
                        else
                        {
                            PreviewScrollViewer.LineDown();
                        }
                        return true;
                    }
                }
                bool turned = TurnPage(!up);
                if (turned)
                {
                    ScrollToTurnedEdge(!up);
                }
                return true;
            }

            return false;
        }

        private Point pageDragStart;
        private WrittenBookPageEntry pageDragSource;

        private void PageList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            pageDragSource = null;
            if (e.ChangedButton != MouseButton.Left)
            {
                return;
            }
            if (FindPageListItem(e.OriginalSource as DependencyObject)?.DataContext is not WrittenBookPageEntry entry)
            {
                return;
            }
            pageDragSource = entry;
            pageDragStart = e.GetPosition(PageList);
        }

        private void PageList_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (pageDragSource is null || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }
            Point current = e.GetPosition(PageList);
            if (Math.Abs(current.X - pageDragStart.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(current.Y - pageDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }
            WrittenBookPageEntry source = pageDragSource;
            try
            {
                DragDrop.DoDragDrop(PageList, source, DragDropEffects.Move);
            }
            finally
            {
                pageDragSource = null;
            }
        }

        private void PageList_DragOver(object sender, DragEventArgs e)
        {
            WrittenBookPageEntry target = FindPageEntry(e.OriginalSource as DependencyObject);
            e.Effects = pageDragSource is not null && target is not null && !ReferenceEquals(target, pageDragSource)
                ? DragDropEffects.Move
                : DragDropEffects.None;
            e.Handled = true;
        }

        private void PageList_Drop(object sender, DragEventArgs e)
        {
            WrittenBookPageEntry target = FindPageEntry(e.OriginalSource as DependencyObject);
            if (pageDragSource is not null && target is not null && !ReferenceEquals(target, pageDragSource))
            {
                ViewModel?.MovePage(pageDragSource.Index, target.Index);
            }
            e.Handled = true;
        }

        private ListBoxItem FindPageListItem(DependencyObject source)
        {
            return source is null ? null : ItemsControl.ContainerFromElement(PageList, source) as ListBoxItem;
        }

        private WrittenBookPageEntry FindPageEntry(DependencyObject source)
        {
            return FindPageListItem(source)?.DataContext as WrittenBookPageEntry;
        }
    }
}