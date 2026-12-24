using CBHK.CustomControl.TextElement;
using CBHK.Model.Generator.WrittenBook;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>
    /// 预览区的事件层：盖在只读预览正文上，负责
    /// 1) 给 open_url 片段加下划线；
    /// 2) 鼠标移到带可展示事件的片段上时弹出只读悬停卡片（show_text / show_item / show_entity 以及可点击动作说明）；
    /// 3) 点击 open_url / change_page / copy_to_clipboard 片段时抛出 ClickInvoked，由视图模型执行。
    /// 本层只读不写：不修改正文文档的文字、不抢焦点、不改变选中范围。
    /// run_command / suggest_command 在预览中不响应（由 WrittenBookPreviewEventResolver 过滤）。
    /// </summary>
    public partial class WrittenBookPreviewEventLayer : UserControl
    {
        private const double HitTolerance = 2.0;

        // 标记该 RichRun 已由本层加过链接下划线：RefreshEvents 会被重复调用（Loaded / 重挂 / 换页），
        // 同一片段只应加一次，避免 TextDecorations 逐次累积。文档重建会产生新的 RichRun 实例，标记随之清零。
        private static readonly DependencyProperty UrlUnderlineAppliedProperty = DependencyProperty.RegisterAttached(
            "UrlUnderlineApplied", typeof(bool), typeof(WrittenBookPreviewEventLayer), new PropertyMetadata(false));

        private sealed class EventRunEntry
        {
            public RichRun Run { get; init; }
            public TextPointer Start { get; init; }
            public TextPointer End { get; init; }
            public WrittenBookPreviewEventInfo Click { get; init; }
            public WrittenBookPreviewEventInfo Hover { get; init; }
        }

        private readonly List<EventRunEntry> eventRuns = [];
        private readonly Dictionary<RichRun, EventRunEntry> entriesByRun = [];
        private RichTextBox attachedEditor;
        private EventRunEntry hoveredEntry;

        /// <summary>点击了预览中可执行的片段（open_url / change_page / copy_to_clipboard）。</summary>
        public event Action<WrittenBookPreviewEventInfo> ClickInvoked;

        public bool IsHoverCardOpen => HoverPopup.IsOpen;

        public string HoverCardHeader => HoverCardHeaderText.Text;

        public string HoverCardBody => HoverCardBodyText.Text;

        /// <summary>悬停卡片左侧贴图；没有贴图或 id 无效时为 null。</summary>
        public ImageSource HoverCardIconSource => HoverCardIcon.Source;

        /// <summary>悬停卡片贴图当前是否显示（无贴图时隐藏并留空，不显示占位图）。</summary>
        public bool IsHoverCardIconVisible => HoverCardIcon.Visibility == Visibility.Visible;

        public WrittenBookPreviewEventLayer()
        {
            InitializeComponent();
            Loaded += (_, _) => RefreshEvents();
            Unloaded += (_, _) => CloseHoverCard();
            IsVisibleChanged += (_, _) =>
            {
                if (!IsVisible)
                {
                    CloseHoverCard();
                }
            };
            LayoutUpdated += (_, _) =>
            {
                if (HoverPopup.IsOpen)
                {
                    PositionHoverCard(hoveredEntry);
                }
            };
            SizeChanged += (_, _) =>
            {
                if (HoverPopup.IsOpen)
                {
                    PositionHoverCard(hoveredEntry);
                }
            };
            MouseMove += Layer_MouseMove;
            MouseLeave += Layer_MouseLeave;
            PreviewMouseLeftButtonUp += Layer_PreviewMouseLeftButtonUp;
        }

        /// <summary>把事件层对齐到承载正文的编辑框，并扫描文档里带可展示事件的片段。</summary>
        public void AttachEditor(RichTextBox editor)
        {
            if (ReferenceEquals(attachedEditor, editor))
            {
                RefreshEvents();
                return;
            }
            if (attachedEditor is not null)
            {
                attachedEditor.RemoveHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(Editor_ScrollChanged));
            }
            CloseHoverCard();
            attachedEditor = editor;
            if (attachedEditor is not null)
            {
                attachedEditor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(Editor_ScrollChanged));
            }
            RefreshEvents();
        }

        /// <summary>重新扫描当前文档：收集可响应事件片段，并给 open_url 片段加下划线。文档重建后必须调用。</summary>
        public void RefreshEvents()
        {
            CloseHoverCard();
            eventRuns.Clear();
            entriesByRun.Clear();
            if (attachedEditor?.Document is null)
            {
                return;
            }
            foreach (Block block in attachedEditor.Document.Blocks)
            {
                if (block is Paragraph paragraph)
                {
                    CollectInlines(paragraph.Inlines);
                }
            }
        }

        /// <summary>当前文档中带可展示事件的片段数量（供探针核对扫描结果）。</summary>
        public int EventRunCount => eventRuns.Count;

        /// <summary>
        /// 以事件层坐标模拟一次鼠标移动：命中可展示事件片段时打开/更新悬停卡片并切换手型光标。
        /// 返回悬停卡片是否处于打开状态。真实鼠标事件与探针共用这一入口。
        /// </summary>
        public bool HandlePointerMove(Point layerPoint)
        {
            if (TryHitRun(layerPoint, out EventRunEntry hit))
            {
                bool activeClick = hit.Click is not null && hit.Click.IsActiveClick;
                Cursor = activeClick ? Cursors.Hand : Cursors.Arrow;
                WrittenBookHoverCard card = WrittenBookPreviewEventResolver.BuildHoverCard(hit.Click, hit.Hover);
                if (card is null)
                {
                    CloseHoverCard();
                    return false;
                }
                bool sameEntry = ReferenceEquals(hoveredEntry, hit);
                hoveredEntry = hit;
                HoverCardHeaderText.Text = card.Header;
                HoverCardBodyText.Text = card.Body;
                ImageSource icon = WrittenBookHoverIconResolver.Resolve(card);
                HoverCardIcon.Source = icon;
                HoverCardIcon.Visibility = icon is null ? Visibility.Collapsed : Visibility.Visible;
                if (!HoverPopup.IsOpen || !sameEntry)
                {
                    PositionHoverCard(hit);
                    HoverPopup.IsOpen = true;
                }
                return true;
            }
            Cursor = Cursors.Arrow;
            CloseHoverCard();
            return false;
        }

        /// <summary>鼠标离开事件层：收起卡片并恢复箭头光标。</summary>
        public void HandlePointerLeave()
        {
            Cursor = Cursors.Arrow;
            CloseHoverCard();
        }

        /// <summary>
        /// 以事件层坐标模拟一次点击：命中可执行点击片段时抛出 ClickInvoked 并返回 true。
        /// 真实鼠标抬起与探针共用这一入口。
        /// </summary>
        public bool HandleClickAt(Point layerPoint)
        {
            if (!TryHitRun(layerPoint, out EventRunEntry hit))
            {
                return false;
            }
            if (hit.Click is null || !hit.Click.IsActiveClick)
            {
                return false;
            }
            ClickInvoked?.Invoke(hit.Click);
            return true;
        }

        private void Layer_MouseMove(object sender, MouseEventArgs e)
        {
            HandlePointerMove(e.GetPosition(this));
        }

        private void Layer_MouseLeave(object sender, MouseEventArgs e)
        {
            HandlePointerLeave();
        }

        private void Layer_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (HandleClickAt(e.GetPosition(this)))
            {
                e.Handled = true;
            }
        }

        private void Editor_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (HoverPopup.IsOpen)
            {
                PositionHoverCard(hoveredEntry);
            }
        }

        private void CollectInlines(InlineCollection inlines)
        {
            foreach (Inline inline in inlines)
            {
                if (inline is RichRun run)
                {
                    if (string.IsNullOrEmpty(run.Text))
                    {
                        continue;
                    }
                    WrittenBookPreviewEventResolver.TryGetClick(run, out WrittenBookPreviewEventInfo click);
                    WrittenBookPreviewEventResolver.TryGetHover(run, out WrittenBookPreviewEventInfo hover);
                    if (click is null && hover is null)
                    {
                        continue;
                    }
                    EventRunEntry entry = new()
                    {
                        Run = run,
                        Start = run.ContentStart,
                        End = run.ContentEnd,
                        Click = click,
                        Hover = hover
                    };
                    eventRuns.Add(entry);
                    entriesByRun[run] = entry;
                    if (click is not null && string.Equals(click.Action, WrittenBookPreviewEventResolver.OpenUrlAction, StringComparison.Ordinal))
                    {
                        ApplyUrlUnderline(run);
                    }
                }
                else if (inline is Span span)
                {
                    CollectInlines(span.Inlines);
                }
            }
        }

        /// <summary>给 open_url 片段加下划线，让它在只读预览里看起来是链接；不改字色与其他样式。</summary>
        private void ApplyUrlUnderline(RichRun run)
        {
            if ((bool)run.GetValue(UrlUnderlineAppliedProperty))
            {
                return;
            }
            run.SetValue(UrlUnderlineAppliedProperty, true);
            Brush brush = run.Foreground ?? Brushes.Black;
            TextDecoration decoration = new(
                TextDecorationLocation.Underline,
                new Pen(brush, 1),
                0,
                TextDecorationUnit.FontRecommended,
                TextDecorationUnit.FontRecommended);
            TextDecorationCollection decorations = new();
            if (run.TextDecorations is not null)
            {
                foreach (TextDecoration existing in run.TextDecorations)
                {
                    decorations.Add(existing);
                }
            }
            decorations.Add(decoration);
            run.TextDecorations = decorations;
        }

        private bool TryHitRun(Point layerPoint, out EventRunEntry hit)
        {
            hit = null;
            if (attachedEditor?.Document is null || eventRuns.Count == 0 || !attachedEditor.IsArrangeValid || !IsArrangeValid)
            {
                return false;
            }
            Point editorPoint = TranslatePoint(layerPoint, attachedEditor);
            // GetPositionFromPoint 会把点吸附到最近的字符边界，此时指针的字符矩形可能退化成零宽插入符矩形，
            // 不能直接拿它判定命中：先看指针落在/紧邻的事件片段，再用片段自身的矩形兜底。
            TextPointer pointer = attachedEditor.GetPositionFromPoint(editorPoint, true);
            if (pointer is not null && TryMatchPointer(pointer, editorPoint, out hit))
            {
                return true;
            }
            return TryMatchGeometry(editorPoint, out hit);
        }

        private bool TryMatchPointer(TextPointer pointer, Point editorPoint, out EventRunEntry hit)
        {
            hit = null;
            if (pointer.Parent is RichRun parentRun
                && entriesByRun.TryGetValue(parentRun, out EventRunEntry parentEntry)
                && IsPointOnEntry(parentEntry, editorPoint))
            {
                hit = parentEntry;
                return true;
            }
            foreach (LogicalDirection direction in new[] { LogicalDirection.Backward, LogicalDirection.Forward })
            {
                if (pointer.GetAdjacentElement(direction) is RichRun adjacentRun
                    && entriesByRun.TryGetValue(adjacentRun, out EventRunEntry adjacentEntry)
                    && IsPointOnEntry(adjacentEntry, editorPoint))
                {
                    hit = adjacentEntry;
                    return true;
                }
            }
            return false;
        }

        private bool TryMatchGeometry(Point editorPoint, out EventRunEntry hit)
        {
            hit = null;
            foreach (EventRunEntry entry in eventRuns)
            {
                if (IsPointOnEntry(entry, editorPoint))
                {
                    hit = entry;
                    return true;
                }
            }
            return false;
        }

        private static bool IsPointOnEntry(EventRunEntry entry, Point editorPoint)
        {
            Rect rect = GetRunAnchorRect(entry);
            if (rect.IsEmpty)
            {
                return false;
            }
            rect.Inflate(HitTolerance, HitTolerance);
            return rect.Contains(editorPoint);
        }

        private static Rect GetRunAnchorRect(EventRunEntry entry)
        {
            if (entry is null)
            {
                return Rect.Empty;
            }
            Rect startRect = entry.Start.GetCharacterRect(LogicalDirection.Forward);
            Rect endRect = entry.End.GetCharacterRect(LogicalDirection.Backward);
            if (startRect.IsEmpty)
            {
                return endRect;
            }
            if (endRect.IsEmpty)
            {
                return startRect;
            }
            return Rect.Union(startRect, endRect);
        }

        private void PositionHoverCard(EventRunEntry entry)
        {
            if (attachedEditor is null || entry is null)
            {
                return;
            }
            Rect rect = GetRunAnchorRect(entry);
            if (rect.IsEmpty)
            {
                return;
            }
            Point anchor = attachedEditor.TranslatePoint(new Point(rect.Left, rect.Bottom + 2), this);
            HoverPopup.PlacementTarget = this;
            HoverPopup.Placement = PlacementMode.Relative;
            HoverPopup.HorizontalOffset = Math.Max(0, anchor.X);
            HoverPopup.VerticalOffset = Math.Max(0, anchor.Y);
        }

        private void CloseHoverCard()
        {
            if (HoverPopup.IsOpen)
            {
                HoverPopup.IsOpen = false;
            }
            hoveredEntry = null;
        }
    }
}
