using CBHK.CustomControl.Input;
using CBHK.CustomControl.TextElement;
using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Common;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        #region 加载与颜色
        /// <summary>载入拾色器（正文选区颜色逻辑保持重构前实现）。</summary>
        public void ColorPickerLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is VectorColorPicker picker)
            {
                // 拖动过程中就要把颜色刷到选区：SelectedColor 是 TwoWay 实时变的，
                // 只挂"交互结束"那条通知，表现就是"松手才见颜色"。
                picker.UpdateSelectedColorCallBack = _ => SetSelectionColor();
                picker.SelectedColorChanged -= SetSelectionColor;
                picker.SelectedColorChanged += SetSelectionColor;
            }
        }

        /// <summary>设置被选择文本的字体颜色。</summary>
        public void SetSelectionColor()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null)
            {
                return;
            }
            TextPointer currentStart;
            TextPointer currentEnd;
            if (editor.Selection.Start == editor.Selection.End)
            {
                currentStart = selectionStartCache;
                currentEnd = selectionEndCache;
            }
            else
            {
                currentStart = editor.Selection.Start;
                currentEnd = editor.Selection.End;
            }
            if (currentStart is null || currentEnd is null)
            {
                return;
            }
            editor.Selection.Select(currentStart, currentEnd);
            if (IsTrackChangesEnabled)
            {
                Color color = SelectionColor;
                AddStyleRevisionFromSelection(run => run.Foreground = new SolidColorBrush(color));
                return;
            }
            PushUndoPoint("设置文字颜色");
            TextRange textRange = new(editor.Selection.Start, editor.Selection.End);
            textRange.ApplyPropertyValue(TextBlock.ForegroundProperty, new SolidColorBrush(SelectionColor));
            RefreshStableState();
        }

        /// <summary>鼠标移出编辑区时缓存选区，供空选区拾色沿用旧逻辑。</summary>
        public void PageEditor_MouseLeave(object sender, MouseEventArgs e)
        {
            if (sender is RichTextBox editor && (activeEditor is null || ReferenceEquals(editor, activeEditor)))
            {
                selectionStartCache = editor.Selection.Start;
                selectionEndCache = editor.Selection.End;
            }
        }
        #endregion

        #region 文本样式命令
        private RichTextBox GetEditableEditor()
        {
            if (activeEditor is null || activeEditor.IsReadOnly)
            {
                return null;
            }
            return activeEditor;
        }

        /// <summary>统一的选中文本样式切换：普通模式压撤销点并应用，修订跟踪模式写入样式修订。</summary>
        private void ExecuteSelectionStyle(string undoLabel, Func<TextRange, bool> isApplied, Action<TextRange, bool> apply, Action<WrittenBookRunSnapshot, bool> trackRevision)
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null || editor.Selection is null || editor.Selection.Text.Length == 0)
            {
                return;
            }
            TextRange textRange = new(editor.Selection.Start, editor.Selection.End);
            bool next = !isApplied(textRange);
            if (IsTrackChangesEnabled)
            {
                AddStyleRevisionFromSelection(run => trackRevision(run, next));
                return;
            }
            PushUndoPoint(undoLabel);
            apply(textRange, next);
            RefreshStableState();
        }

        [RelayCommand]
        /// <summary>选中文本切换粗体。</summary>
        private void BoldText()
        {
            ExecuteSelectionStyle(
                "切换粗体",
                range => !Equals(range.GetPropertyValue(TextBlock.FontWeightProperty), FontWeights.Normal),
                (range, bold) => range.ApplyPropertyValue(TextBlock.FontWeightProperty, bold ? FontWeights.Bold : FontWeights.Normal),
                (run, bold) => run.FontWeight = bold ? FontWeights.Bold : FontWeights.Normal);
        }

        [RelayCommand]
        /// <summary>选中文本切换斜体。</summary>
        private void ItalicText()
        {
            ExecuteSelectionStyle(
                "切换斜体",
                range => !Equals(range.GetPropertyValue(TextBlock.FontStyleProperty), FontStyles.Normal),
                (range, italic) => range.ApplyPropertyValue(TextBlock.FontStyleProperty, italic ? FontStyles.Italic : FontStyles.Normal),
                (run, italic) => run.FontStyle = italic ? FontStyles.Italic : FontStyles.Normal);
        }

        [RelayCommand]
        /// <summary>选中文本切换下划线。</summary>
        private void UnderlinedText()
        {
            ExecuteSelectionStyle(
                "切换下划线",
                range => range.GetPropertyValue(TextBlock.TextDecorationsProperty) is TextDecorationCollection decorations && decorations.Contains(TextDecorations.Baseline.First()),
                (range, underlined) => ApplyDecoration(range, TextDecorations.Baseline[0], underlined),
                (run, underlined) => run.TextDecorations = ToggleDecorationRun(run.TextDecorations, TextDecorations.Baseline[0], underlined));
        }

        [RelayCommand]
        /// <summary>选中文本切换删除线。</summary>
        private void StrikethroughText()
        {
            ExecuteSelectionStyle(
                "切换删除线",
                range => range.GetPropertyValue(TextBlock.TextDecorationsProperty) is TextDecorationCollection decorations && decorations.Contains(TextDecorations.Strikethrough.First()),
                (range, struck) => ApplyDecoration(range, TextDecorations.Strikethrough[0], struck),
                (run, struck) => run.TextDecorations = ToggleDecorationRun(run.TextDecorations, TextDecorations.Strikethrough[0], struck));
        }

        /// <summary>在富文本选区上切换指定装饰线，并保留另一种装饰线。</summary>
        private static void ApplyDecoration(TextRange range, TextDecoration decoration, bool enabled)
        {
            TextDecoration other = ReferenceEquals(decoration, TextDecorations.Strikethrough[0]) ? TextDecorations.Baseline[0] : TextDecorations.Strikethrough[0];
            bool keepOther = range.GetPropertyValue(TextBlock.TextDecorationsProperty) is TextDecorationCollection current && current.Contains(other);
            TextDecorationCollection adjusted = keepOther ? [other] : [];
            if (enabled)
            {
                adjusted.Add(decoration);
            }
            range.ApplyPropertyValue(TextBlock.TextDecorationsProperty, adjusted);
        }

        [RelayCommand]
        /// <summary>选中文本切换混淆文字。</summary>
        private void ObfuscateText()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null || editor.Selection is null || editor.Selection.Text.Length == 0)
            {
                return;
            }
            if (editor.Selection.Start.Paragraph is not RichParagraph || editor.Selection.End.Paragraph is not RichParagraph)
            {
                return;
            }
            if (IsTrackChangesEnabled)
            {
                WrittenBookPage page = FindPageForEditor(editor);
                if (page is null)
                {
                    return;
                }
                int offset = WrittenBookDocumentCodec.GetFlatOffset(page.Document, editor.Selection.Start);
                WrittenBookRunSnapshot current = FindRunAtOffset(WrittenBookDocumentCodec.Flatten(page.Document), offset);
                bool nextObfuscated = !(current?.IsObfuscated ?? false);
                AddStyleRevisionFromSelection(run => run.IsObfuscated = nextObfuscated);
                return;
            }
            PushUndoPoint("切换混淆");
            ObfuscateRunHelper.Run(ref editor);
            RefreshStableState();
        }

        [RelayCommand]
        /// <summary>重置选中文本的所有属性。</summary>
        private void ResetText()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null || editor.Selection.End.Parent is not RichRun endRun || editor.Selection.Start.Parent is not RichRun startRun)
            {
                return;
            }
            if (IsTrackChangesEnabled)
            {
                AddStyleRevisionFromSelection(run =>
                {
                    run.FontWeight = FontWeights.Normal;
                    run.FontStyle = FontStyles.Normal;
                    run.TextDecorations = [];
                    run.Foreground = new SolidColorBrush(Color.FromRgb(0, 0, 0));
                    run.IsObfuscated = false;
                });
                return;
            }
            RichParagraph startParagraph = startRun.Parent as RichParagraph;
            RichParagraph endParagraph = endRun.Parent as RichParagraph;
            if (startParagraph is null || endParagraph is null)
            {
                return;
            }
            PushUndoPoint("重置文字样式");
            List<RichRun> startRuns = startParagraph.Inlines.ToList().ConvertAll(item => item as RichRun);
            int startRunIndex = startRuns.IndexOf(startRun);
            if (startRunIndex > 0)
            {
                startRuns.RemoveRange(0, startRunIndex);
            }
            if (!Equals(startParagraph, endParagraph))
            {
                FlowDocument page = startParagraph.Parent as FlowDocument;
                List<RichParagraph> paragraphs = page.Blocks.ToList().ConvertAll(item => item as RichParagraph);
                int startParagraphIndex = paragraphs.IndexOf(startParagraph);
                int endParagraphIndex = paragraphs.IndexOf(endParagraph);
                if (endParagraphIndex - startParagraphIndex == 1)
                {
                    startRuns.AddRange(endParagraph.Inlines.ToList().ConvertAll(item => item as RichRun));
                }
                else
                {
                    for (int i = startParagraphIndex + 1; i <= endParagraphIndex; i++)
                    {
                        List<RichRun> endRuns = paragraphs[i].Inlines.ToList().ConvertAll(item => item as RichRun);
                        if (i == endParagraphIndex)
                        {
                            int endRunIndex = endRuns.IndexOf(endRun);
                            endRuns.RemoveRange(endRunIndex + 1, endRuns.Count - (endRunIndex + 1));
                        }
                        startRuns.AddRange(endRuns);
                    }
                }
            }
            else
            {
                int endRunIndex = startRuns.IndexOf(endRun);
                if (endRunIndex >= 0 && endRunIndex + 1 < startRuns.Count)
                {
                    startRuns.RemoveRange(endRunIndex + 1, startRuns.Count - (endRunIndex + 1));
                }
            }
            foreach (RichRun item in startRuns)
            {
                if (item is null)
                {
                    continue;
                }
                item.FontWeight = FontWeights.Normal;
                item.FontStyle = FontStyles.Normal;
                item.TextDecorations = [];
                item.Foreground = new SolidColorBrush(Color.FromRgb(0, 0, 0));
                item.IsObfuscated = false;
                item.ObfuscateTimer.IsEnabled = false;
                if (item.UID.Trim() != "")
                {
                    item.Text = item.UID;
                }
            }
            RefreshStableState();
        }

        private static TextDecorationCollection ToggleDecorationRun(TextDecorationCollection current, TextDecoration decoration, bool enabled)
        {
            TextDecorationCollection result = new();
            bool alreadyPresent = false;
            if (current is not null)
            {
                foreach (TextDecoration item in current)
                {
                    if (item.Location == decoration.Location)
                    {
                        if (enabled)
                        {
                            result.Add(item);
                            alreadyPresent = true;
                        }
                        continue;
                    }
                    result.Add(item);
                }
            }
            if (enabled && !alreadyPresent)
            {
                result.Add(decoration);
            }
            return result;
        }
        #endregion

        #region 键盘编辑（沿用重构前 Enter / Ctrl+V 逻辑，目标改为活动页编辑器）
        /// <summary>检测按回车键换行和粘贴。</summary>
        public void PageEditor_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not RichTextBox editor || editor.IsReadOnly)
            {
                return;
            }
            if (TryHandleTrackedKey(editor, e))
            {
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Back && TryDeleteEmptyPageOnBackspace(editor))
            {
                e.Handled = true;
                return;
            }
            #region 处理粘贴的数据,合并为RichRun以适配混淆效果
            if (e.KeyboardDevice.Modifiers == ModifierKeys.Control && e.Key == Key.V)
            {
                PasteClipboardTextInto(editor);
                e.Handled = true;
                return;
            }
            #endregion

            #region 处理换行
            if (e.Key == Key.Enter)
            {
                InsertParagraphBreak(editor);
                e.Handled = true;
                return;
            }
            #endregion
        }

        /// <summary>抬起按键后保证编辑框仍有合法段落块。</summary>
        public void PageEditor_KeyUp(object sender, KeyEventArgs e)
        {
            if (sender is not RichTextBox editor)
            {
                return;
            }
            EnsureDocumentNotEmpty(editor.Document);
        }

        private void EnsureDocumentNotEmpty(FlowDocument document)
        {
            if (document is null || document.Blocks.Count > 0)
            {
                return;
            }
            isReflowing = true;
            try
            {
                RichParagraph paragraph = new();
                document.Blocks.Add(paragraph);
            }
            finally
            {
                isReflowing = false;
            }
        }
        #endregion
    }
}
