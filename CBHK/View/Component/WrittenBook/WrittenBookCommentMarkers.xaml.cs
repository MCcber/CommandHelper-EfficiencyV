using CBHK.Model.Generator.WrittenBook;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>预览区的批注角标层：角标贴在批注文本块的右上角，鼠标悬停弹出作者与正文（动态 ToolTip），点击固定，再次点击收起。</summary>
    public partial class WrittenBookCommentMarkers : UserControl
    {
        private const double BadgeSize = 16;
        private const double HorizontalTolerance = 0.01;
        private const int MaxAnchorCharacters = 8192;

        private sealed class BadgeEntry
        {
            public Border Badge { get; init; }
            public WrittenBookComment Comment { get; init; }
            public double Left { get; set; } = double.NaN;
            public double Top { get; set; } = double.NaN;
        }

        private readonly List<BadgeEntry> badges = new();
        private RichTextBox attachedEditor;
        private Window attachedWindow;
        private bool recomputeQueued;
        private readonly WrittenBookCommentPopupState popupState = new();

        public event Action<WrittenBookComment> CommentInvoked;

        /// <summary>鼠标悬停到某条批注角标时触发，供审阅面板把该批注设为当前定位批注。</summary>
        public event Action<WrittenBookComment> CommentHovered;

        /// <summary>当前角标直径（探针与布局共用）。</summary>
        public double BadgeDiameter => BadgeSize;

        /// <summary>当前弹层对应的批注；弹层未打开时为 null。</summary>
        public WrittenBookComment OpenComment => popupState.OpenComment;

        public bool IsPopupOpen => CommentPopup.IsOpen;

        /// <summary>当前弹层的作者标题（与批注卡片显示一致）。</summary>
        public string CardHeader => CommentCardHeader.Text;

        /// <summary>当前弹层的批注正文（与批注卡片显示一致）。</summary>
        public string CardBody => CommentCardText.Text;

        public WrittenBookCommentMarkers()
        {
            InitializeComponent();
            Loaded += WrittenBookCommentMarkers_Loaded;
            Unloaded += WrittenBookCommentMarkers_Unloaded;
            SizeChanged += (_, _) => ScheduleRecompute();
            IsVisibleChanged += (_, _) =>
            {
                if (IsVisible)
                {
                    ScheduleRecompute();
                }
                else
                {
                    ResetPopup();
                }
            };
        }

        /// <summary>把角标层对齐到承载正文的编辑框，按该编辑框的排版结果计算角标位置。</summary>
        public void AttachEditor(RichTextBox editor)
        {
            if (ReferenceEquals(attachedEditor, editor))
            {
                ScheduleRecompute();
                return;
            }
            if (attachedEditor is not null)
            {
                attachedEditor.LayoutUpdated -= Editor_LayoutUpdated;
                attachedEditor.RemoveHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(Editor_ScrollChanged));
            }
            ResetPopup();
            attachedEditor = editor;
            if (attachedEditor is not null)
            {
                attachedEditor.LayoutUpdated += Editor_LayoutUpdated;
                attachedEditor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(Editor_ScrollChanged));
            }
            ScheduleRecompute();
        }

        public void UpdateMarkers(IReadOnlyList<WrittenBookComment> comments)
        {
            ResetPopup();
            MarkerCanvas.Children.Clear();
            badges.Clear();
            if (comments is not null)
            {
                foreach (WrittenBookComment comment in comments)
                {
                    if (comment is null || comment.IsOrphaned) continue;
                    Border badge = CreateBadge(comment);
                    BadgeEntry entry = new() { Badge = badge, Comment = comment };
                    badges.Add(entry);
                    MarkerCanvas.Children.Add(badge);
                }
            }
            RecomputePositions();
            ScheduleRecompute();
        }

        /// <summary>悬停指定批注的角标：弹出该批注的作者与正文（探针与真实鼠标共用）。</summary>
        public void HoverBadge(WrittenBookComment comment)
        {
            HoverBadgeCore(comment);
        }

        /// <summary>鼠标移出指定批注的角标：除非该批注已被点击固定，否则收起弹层。</summary>
        public void LeaveBadge(WrittenBookComment comment)
        {
            LeaveBadgeCore(comment);
        }

        private Border CreateBadge(WrittenBookComment comment)
        {
            SolidColorBrush background = new(Color.FromArgb(0xCC, 0x9B, 0x3A, 0x22));
            background.Freeze();
            // 统一对话气泡图标，不再显示序号。
            System.Windows.Shapes.Path icon = new()
            {
                Data = (Geometry)Resources["CommentBubbleGeometry"],
                Fill = Brushes.White,
                Width = 10,
                Height = 10,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            Border badge = new()
            {
                Width = BadgeSize,
                Height = BadgeSize,
                Background = background,
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(BadgeSize / 2),
                Cursor = Cursors.Hand,
                Tag = comment,
                Visibility = Visibility.Collapsed,
                Child = icon
            };
            badge.MouseEnter += Marker_MouseEnter;
            badge.MouseLeave += Marker_MouseLeave;
            badge.MouseLeftButtonDown += Marker_MouseLeftButtonDown;
            Canvas.SetLeft(badge, 0);
            Canvas.SetTop(badge, 0);
            return badge;
        }

        private void WrittenBookCommentMarkers_Loaded(object sender, RoutedEventArgs e)
        {
            attachedWindow = Window.GetWindow(this);
            if (attachedWindow is not null)
            {
                attachedWindow.PreviewMouseDown -= Window_PreviewMouseDown;
                attachedWindow.PreviewMouseDown += Window_PreviewMouseDown;
            }
            ScheduleRecompute();
        }

        private void WrittenBookCommentMarkers_Unloaded(object sender, RoutedEventArgs e)
        {
            if (attachedWindow is not null)
            {
                attachedWindow.PreviewMouseDown -= Window_PreviewMouseDown;
                attachedWindow = null;
            }
            ResetPopup();
        }

        private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!CommentPopup.IsOpen || e.OriginalSource is not DependencyObject source)
            {
                return;
            }
            if (CommentPopup.Child is DependencyObject card && IsDescendantOf(source, card))
            {
                return;
            }
            foreach (BadgeEntry entry in badges)
            {
                if (IsDescendantOf(source, entry.Badge))
                {
                    return;
                }
            }
            ResetPopup();
        }

        private static bool IsDescendantOf(DependencyObject source, DependencyObject ancestor) => CBHK.Utility.VisualTreeSearch.IsDescendantOf(source, ancestor);

        private void Editor_LayoutUpdated(object sender, EventArgs e)
        {
            ScheduleRecompute();
        }

        private void Editor_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            RecomputePositions();
        }

        private void ScheduleRecompute()
        {
            if (recomputeQueued) return;
            recomputeQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                recomputeQueued = false;
                RecomputePositions();
            }));
        }

        private void RecomputePositions()
        {
            if (badges.Count == 0 || attachedEditor?.Document is null || !IsVisible)
            {
                return;
            }
            if (!attachedEditor.IsArrangeValid || !IsArrangeValid)
            {
                return;
            }
            FlowDocument document = attachedEditor.Document;
            foreach (BadgeEntry entry in badges)
            {
                if (!TryGetAnchor(document, entry.Comment, out Point anchor))
                {
                    if (entry.Badge.Visibility != Visibility.Collapsed) entry.Badge.Visibility = Visibility.Collapsed;
                    continue;
                }
                double radius = BadgeSize / 2;
                // 角标圆心落在文本包围盒右上角；仅按整页/卡片边界收敛，允许角标探入上边距。
                FrameworkElement boundsHost = CBHK.Utility.VisualTreeSearch.FindAncestor<WrittenBookPageSurface>(this)
                    ?? (FrameworkElement)CBHK.Utility.VisualTreeSearch.FindAncestor<WrittenBookRichPageView>(this);
                double minX = radius;
                double minY = radius;
                double maxX = Math.Max(radius, ActualWidth - radius);
                double maxY = Math.Max(radius, ActualHeight - radius);
                if (boundsHost is not null && boundsHost.IsArrangeValid)
                {
                    Point hostOrigin = boundsHost.TranslatePoint(new Point(0, 0), this);
                    minX = hostOrigin.X + radius;
                    minY = hostOrigin.Y + radius;
                    maxX = Math.Max(minX, hostOrigin.X + boundsHost.ActualWidth - radius);
                    maxY = Math.Max(minY, hostOrigin.Y + boundsHost.ActualHeight - radius);
                }
                double left = Math.Clamp(anchor.X, minX, maxX) - radius;
                double top = Math.Clamp(anchor.Y, minY, maxY) - radius;
                if (double.IsNaN(entry.Left) || Math.Abs(entry.Left - left) > HorizontalTolerance)
                {
                    entry.Left = left;
                    Canvas.SetLeft(entry.Badge, left);
                }
                if (double.IsNaN(entry.Top) || Math.Abs(entry.Top - top) > HorizontalTolerance)
                {
                    entry.Top = top;
                    Canvas.SetTop(entry.Badge, top);
                }
                if (entry.Badge.Visibility != Visibility.Visible) entry.Badge.Visibility = Visibility.Visible;
            }
        }

        /// <summary>锚点取批注文本块（批注范围内所有可见字符的外接矩形）的右上角；多行批注取整块的右边界与顶边。</summary>
        private bool TryGetAnchor(FlowDocument document, WrittenBookComment comment, out Point anchor)
        {
            anchor = default;
            if (comment is null || comment.Length <= 0 || comment.Start < 0) return false;
            int begin = comment.DisplayStart;
            int end = comment.DisplayEnd;
            TextPointer startPointer = WrittenBookDocumentCodec.FindPointer(document, begin);
            TextPointer endPointer = WrittenBookDocumentCodec.FindPointer(document, end);
            if (startPointer is null || endPointer is null) return false;
            Rect block = Rect.Empty;
            TextPointer cursor = startPointer;
            int guard = 0;
            while (cursor is not null && cursor.CompareTo(endPointer) < 0 && guard++ < MaxAnchorCharacters)
            {
                Rect charRect = cursor.GetCharacterRect(LogicalDirection.Forward);
                if (!charRect.IsEmpty) block.Union(charRect);
                TextPointer next = cursor.GetNextInsertionPosition(LogicalDirection.Forward);
                if (next is null || next.CompareTo(cursor) <= 0) break;
                cursor = next;
            }
            if (block.IsEmpty)
            {
                return false;
            }
            // GetCharacterRect 相对 RichTextBox 的排版内容区，需换算到角标画布坐标。
            anchor = attachedEditor is not null ? attachedEditor.TranslatePoint(new Point(block.Right, block.Top), this) : new Point(block.Right, block.Top);
            return true;
        }

        private void Marker_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is FrameworkElement { Tag: WrittenBookComment comment })
            {
                HoverBadgeCore(comment);
            }
        }

        private void Marker_MouseLeave(object sender, MouseEventArgs e)
        {
            if (sender is FrameworkElement { Tag: WrittenBookComment comment })
            {
                LeaveBadgeCore(comment);
            }
        }

        private void HoverBadgeCore(WrittenBookComment comment)
        {
            if (comment is null || !popupState.Hover(comment)) return;
            CommentHovered?.Invoke(comment);
            Border badge = FindBadge(comment);
            if (badge is null) return;
            ShowPopup(comment, badge);
        }

        private void LeaveBadgeCore(WrittenBookComment comment)
        {
            if (popupState.Leave(comment))
            {
                ClosePopup();
            }
        }

        private Border FindBadge(WrittenBookComment comment)
        {
            foreach (BadgeEntry entry in badges)
            {
                if (ReferenceEquals(entry.Comment, comment))
                {
                    return entry.Badge;
                }
            }
            return null;
        }

        private void Marker_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { Tag: WrittenBookComment comment } badge)
            {
                CommentInvoked?.Invoke(comment);
                if (popupState.TogglePin(comment))
                {
                    ClosePopup();
                }
                else
                {
                    ShowPopup(comment, badge);
                }
                e.Handled = true;
            }
        }

        private void ShowPopup(WrittenBookComment comment, FrameworkElement target)
        {
            popupState.MarkOpen(comment);
            CommentCardHeader.Text = string.IsNullOrWhiteSpace(comment.Author) ? "批注" : comment.Author;
            CommentCardText.Text = comment.Text ?? string.Empty;
            CommentPopup.PlacementTarget = target;
            CommentPopup.Placement = PlacementMode.Bottom;
            CommentPopup.HorizontalOffset = 0;
            CommentPopup.VerticalOffset = 2;
            CommentPopup.IsOpen = true;
        }

        private void ClosePopup()
        {
            if (CommentPopup.IsOpen) CommentPopup.IsOpen = false;
            popupState.MarkClosed();
        }

        private void ResetPopup()
        {
            popupState.Reset();
            ClosePopup();
        }

        private void CommentPopup_Closed(object sender, EventArgs e)
        {
            popupState.Reset();
        }
    }
}
