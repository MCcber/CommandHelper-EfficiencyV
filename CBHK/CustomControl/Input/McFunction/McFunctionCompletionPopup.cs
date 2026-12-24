using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>
    /// AvalonEdit 补全窗口适配器：只负责窗口生命周期、列表绑定与事件转发。
    /// 过滤与选中由 McFunctionCompletionPresenter 决定，匹配由 Matcher 决定，渲染由 Renderer 负责，插入由 Insertion 执行。
    /// </summary>
    public sealed class McFunctionCompletionPopup
    {
        private readonly TextArea textArea;
        private readonly McFunctionEditorPalette palette;
        private readonly McFunctionCompletionMatcher matcher = new();
        private readonly McFunctionCompletionRenderer renderer;
        private CompletionWindow window;
        private McFunctionCompletionPresenter presenter;
        private List<McFunctionCompletionItem> allItems = [];
        private bool completing;

        public McFunctionCompletionPopup(TextArea textArea, McFunctionEditorPalette palette = null)
        {
            this.textArea = textArea;
            this.palette = palette ?? McFunctionEditorPalette.Default;
            renderer = new McFunctionCompletionRenderer(this.palette);
            textArea.PreviewKeyDown += TextArea_PreviewKeyDown;
        }

        public int StartOffset
        {
            get
            {
                return presenter != null ? presenter.StartOffset : 0;
            }
        }

        public bool IsVisible
        {
            get
            {
                return window != null && window.IsVisible;
            }
        }

        /// <summary>插入前触发一次，供编辑器抑制插入引发的 TextChanged 重入。</summary>
        public event EventHandler BeforeInsert;

        public void Show(McFunctionCompletionResult result)
        {
            if (result == null || result.Items == null || result.Items.Count == 0)
            {
                Close();
                return;
            }
            Close();
            if (textArea == null || textArea.Document == null)
            {
                return;
            }
            TextDocument document = textArea.Document;
            presenter = new McFunctionCompletionPresenter(result, document.TextLength, matcher);
            if (presenter.AllItems.Count == 0)
            {
                presenter = null;
                return;
            }
            allItems = new List<McFunctionCompletionItem>(presenter.AllItems.Count);
            foreach (McFunctionCompletionEntry entry in presenter.AllItems)
            {
                allItems.Add(new McFunctionCompletionItem(entry.Candidate, CompleteCandidate));
            }

            CompletionWindow completionWindow = new(textArea);
            window = completionWindow;
            // 内置过滤会从 completionData 重建 ItemsSource 并覆盖本类的过滤结果；候选过滤完全由 Presenter 负责。
            completionWindow.CompletionList.IsFiltering = false;
            completionWindow.Background = this.palette.GrayBrush;
            completionWindow.WindowStyle = WindowStyle.None;
            completionWindow.Style = null;
            completionWindow.ResizeMode = ResizeMode.NoResize;
            completionWindow.MaxHeight = 250;
            completionWindow.SizeToContent = SizeToContent.WidthAndHeight;
            completionWindow.CloseWhenCaretAtBeginning = true;
            completionWindow.CloseAutomatically = false;
            completionWindow.StartOffset = presenter.StartOffset;
            completionWindow.EndOffset = textArea.Caret.Offset;
            completionWindow.PreviewKeyDown += Window_PreviewKeyDown;
            completionWindow.Closed += Window_Closed;
            ListBox listBox = completionWindow.CompletionList.ListBox;
            ScrollViewer.SetHorizontalScrollBarVisibility(listBox, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(listBox, ScrollBarVisibility.Auto);
            listBox.Foreground = this.palette.WhiteBrush;
            listBox.Background = this.palette.TransparentBrush;
            VirtualizingPanel.SetIsVirtualizing(listBox, true);
            VirtualizingPanel.SetVirtualizationMode(listBox, VirtualizationMode.Recycling);
            if (document != null)
            {
                document.TextChanged += Document_TextChanged;
            }
            // 必须在内置 CompletionWindow 之后订阅：内置处理器先把选中项清空，本类随后恢复过滤列表与首项选中。
            textArea.Caret.PositionChanged += Caret_PositionChanged;
            listBox.MouseDoubleClick += ListBox_MouseDoubleClick;
            completionWindow.Show();
            ApplyFilter();
        }

        public void Close()
        {
            CompletionWindow completionWindow = window;
            presenter = null;
            allItems = [];
            completing = false;
            if (completionWindow == null)
            {
                return;
            }
            window = null;
            if (textArea != null)
            {
                if (textArea.Document != null)
                {
                    textArea.Document.TextChanged -= Document_TextChanged;
                }
                textArea.Caret.PositionChanged -= Caret_PositionChanged;
            }
            completionWindow.PreviewKeyDown -= Window_PreviewKeyDown;
            completionWindow.Closed -= Window_Closed;
            completionWindow.CompletionList.ListBox.MouseDoubleClick -= ListBox_MouseDoubleClick;
            try
            {
                completionWindow.Close();
            }
            catch (Exception)
            {
            }
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            if (object.ReferenceEquals(window, sender))
            {
                Close();
            }
        }

        private void ListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            HandleDoubleClick();
        }

        private void HandleDoubleClick()
        {
            if (window == null || !window.IsVisible)
            {
                return;
            }
            CommitSelected();
        }

        private void Document_TextChanged(object sender, EventArgs e)
        {
            if (window == null || completing)
            {
                return;
            }
            ApplyFilter();
        }

        private void Caret_PositionChanged(object sender, EventArgs e)
        {
            if (window == null || completing)
            {
                return;
            }
            ApplyFilter();
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Handled)
            {
                return;
            }
            HandleKey(e);
        }

        private void TextArea_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Handled)
            {
                return;
            }
            HandleKey(e);
        }

        private void HandleKey(KeyEventArgs e)
        {
            if (window == null || !window.IsVisible || presenter == null)
            {
                return;
            }
            ListBox listBox = window.CompletionList.ListBox;
            int count = presenter.VisibleItems.Count;
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
                return;
            }
            if (count == 0)
            {
                return;
            }
            if (e.Key == Key.Down)
            {
                e.Handled = true;
                presenter.Select(listBox.SelectedIndex);
                presenter.MoveSelection(1);
                SyncSelection(listBox);
            }
            else if (e.Key == Key.Up)
            {
                e.Handled = true;
                presenter.Select(listBox.SelectedIndex);
                presenter.MoveSelection(-1);
                SyncSelection(listBox);
            }
            else if (e.Key == Key.Enter || e.Key == Key.Tab)
            {
                e.Handled = true;
                CommitSelected();
            }
        }

        private void SyncSelection(ListBox listBox)
        {
            int index = presenter != null ? presenter.SelectedIndex : -1;
            if (index >= 0 && index < listBox.Items.Count)
            {
                listBox.SelectedIndex = index;
                listBox.ScrollIntoView(listBox.SelectedItem);
            }
        }

        private void CommitSelected()
        {
            if (window == null || presenter == null)
            {
                return;
            }
            ListBox listBox = window.CompletionList.ListBox;
            McFunctionCompletionItem selected = listBox.SelectedItem as McFunctionCompletionItem;
            if (selected == null && listBox.Items.Count > 0)
            {
                selected = listBox.Items[0] as McFunctionCompletionItem;
            }
            if (selected == null)
            {
                Close();
                return;
            }
            int caret = textArea.Caret.Offset;
            TextSegment segment = new()
            {
                StartOffset = presenter.StartOffset,
                EndOffset = Math.Max(presenter.StartOffset, caret)
            };
            selected.Complete(textArea, segment, EventArgs.Empty);
        }

        private void CompleteCandidate(TextArea area, ISegment completionSegment, McFunctionCompletionCandidate candidate)
        {
            if (window == null || completing || area == null || area.Document == null || candidate == null)
            {
                return;
            }
            completing = true;
            try
            {
                BeforeInsert?.Invoke(this, EventArgs.Empty);
                TextDocument document = area.Document;
                int caret = area.Caret.Offset;
                int start = completionSegment != null ? completionSegment.Offset : caret;
                McFunctionCompletionEdit edit = McFunctionCompletionInsertion.Create(
                    candidate,
                    start,
                    caret,
                    document.TextLength,
                    index => document.GetText(index, 1)[0]);
                McFunctionCompletionInsertion.Apply(document, area, edit);
            }
            finally
            {
                Close();
            }
        }

        private void ApplyFilter()
        {
            if (window == null || presenter == null)
            {
                return;
            }
            TextDocument document = textArea.Document;
            int caret = textArea.Caret.Offset;
            int startOffset = presenter.StartOffset;
            if (caret < startOffset || caret > document.TextLength || startOffset > document.TextLength)
            {
                Close();
                return;
            }
            window.EndOffset = caret;
            string query = document.GetText(startOffset, caret - startOffset);
            if (!presenter.SetQuery(query))
            {
                Close();
                return;
            }
            ListBox listBox = window.CompletionList.ListBox;
            List<McFunctionCompletionItem> visible = new(presenter.VisibleItems.Count);
            foreach (McFunctionCompletionEntry entry in presenter.VisibleItems)
            {
                if (entry.SourceIndex >= 0 && entry.SourceIndex < allItems.Count)
                {
                    McFunctionCompletionItem item = allItems[entry.SourceIndex];
                    item.Content = renderer.Render(entry.Candidate, entry.Highlight);
                    visible.Add(item);
                }
            }
            if (visible.Count == 0)
            {
                Close();
                return;
            }
            listBox.ItemsSource = visible;
            listBox.SelectedIndex = presenter.SelectedIndex;
            listBox.ScrollIntoView(listBox.SelectedItem);
        }
    }
}

