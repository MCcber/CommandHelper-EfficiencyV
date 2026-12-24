using CBHK.CustomControl.TextElement;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Model.Generator.WrittenBook;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        public ObservableCollection<VectorTextComboBoxItem> ClickEventActions { get; } =
        [
            new VectorTextComboBoxItem { ItemID = "运行命令", Text = "运行命令" },
            new VectorTextComboBoxItem { ItemID = "建议命令", Text = "建议命令" },
            new VectorTextComboBoxItem { ItemID = "打开链接", Text = "打开链接" },
            new VectorTextComboBoxItem { ItemID = "换页", Text = "换页" },
            new VectorTextComboBoxItem { ItemID = "复制到剪贴板", Text = "复制到剪贴板" }
        ];

        public ObservableCollection<VectorTextComboBoxItem> HoverEventActions { get; } =
        [
            new VectorTextComboBoxItem { ItemID = "显示文本", Text = "显示文本" },
            new VectorTextComboBoxItem { ItemID = "显示物品", Text = "显示物品" },
            new VectorTextComboBoxItem { ItemID = "显示实体", Text = "显示实体" }
        ];

        [ObservableProperty]
        private VectorTextComboBoxItem selectedClickEventAction = new() { ItemID = "运行命令", Text = "运行命令" };

        [ObservableProperty]
        private string clickEventValueInput = string.Empty;

        [ObservableProperty]
        private VectorTextComboBoxItem selectedHoverEventAction = new() { ItemID = "显示文本", Text = "显示文本" };

        [ObservableProperty]
        private string hoverEventValueInput = string.Empty;

        [ObservableProperty]
        private string insertionValueInput = string.Empty;

        public void PageEditor_SelectionChanged(object sender, RoutedEventArgs e)
        {
            if (isReflowing || sender is not RichTextBox editor || editor.IsReadOnly)
            {
                return;
            }
            if (editor.Selection.IsEmpty)
            {
                return;
            }
            LoadEventFieldsFromSelection(editor);
        }

        [RelayCommand]
        private void LoadEventsFromSelection()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null)
            {
                return;
            }
            LoadEventFieldsFromSelection(editor);
        }

        private void LoadEventFieldsFromSelection(RichTextBox editor)
        {
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null)
            {
                return;
            }
            int offset = WrittenBookDocumentCodec.GetFlatOffset(page.Document, editor.Selection.Start);
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
            WrittenBookRunSnapshot run = FindRunAtOffset(snapshots, offset);
            if (run is null)
            {
                return;
            }
            if (run.HasClickEvent)
            {
                SelectedClickEventAction = ResolveComboItem(ClickEventActions, run.ClickEventActionItem, "运行命令");
                ClickEventValueInput = run.ClickEventValue ?? string.Empty;
            }
            else
            {
                ClickEventValueInput = string.Empty;
            }
            if (run.HasHoverEvent)
            {
                SelectedHoverEventAction = ResolveComboItem(HoverEventActions, run.HoverEventActionItem, "显示文本");
                HoverEventValueInput = run.HoverEventValue ?? string.Empty;
            }
            else
            {
                HoverEventValueInput = string.Empty;
            }
            InsertionValueInput = run.HasInsertion ? run.InsertionValue ?? string.Empty : string.Empty;
        }

        private static VectorTextComboBoxItem ResolveComboItem(ObservableCollection<VectorTextComboBoxItem> items, string value, string fallback)
        {
            string target = string.IsNullOrWhiteSpace(value) ? fallback : value;
            return items.FirstOrDefault(item => string.Equals(item.Text, target, StringComparison.Ordinal))
                ?? items.FirstOrDefault(item => string.Equals(item.Text, fallback, StringComparison.Ordinal))
                ?? items.FirstOrDefault();
        }

        private static WrittenBookRunSnapshot FindRunAtOffset(List<WrittenBookParagraphSnapshot> paragraphs, int offset)
        {
            int baseOffset = 0;
            foreach (WrittenBookParagraphSnapshot paragraph in paragraphs)
            {
                string text = paragraph.GetText();
                if (offset <= baseOffset + text.Length)
                {
                    int within = Math.Max(0, offset - baseOffset);
                    int cursor = 0;
                    foreach (WrittenBookRunSnapshot run in paragraph.Runs)
                    {
                        int length = (run.Text ?? string.Empty).Length;
                        if (within <= cursor + length)
                        {
                            return run;
                        }
                        cursor += length;
                    }
                    return paragraph.Runs.FirstOrDefault();
                }
                baseOffset += text.Length + 1;
            }
            return paragraphs.LastOrDefault()?.Runs.LastOrDefault();
        }

        [RelayCommand]
        private void ApplyClickEventToSelection()
        {
            ApplyEventMutation("设置点击事件", run =>
            {
                run.HasClickEvent = true;
                run.ClickEventActionItem = SelectedClickEventAction?.Text ?? "运行命令";
                run.ClickEventValue = ClickEventValueInput ?? string.Empty;
            });
        }

        [RelayCommand]
        private void ApplyHoverEventToSelection()
        {
            ApplyEventMutation("设置悬浮事件", run =>
            {
                run.HasHoverEvent = true;
                run.HoverEventActionItem = SelectedHoverEventAction?.Text ?? "显示文本";
                run.HoverEventValue = HoverEventValueInput ?? string.Empty;
            });
        }

        [RelayCommand]
        private void ApplyInsertionToSelection()
        {
            if (string.IsNullOrEmpty(InsertionValueInput))
            {
                Log("插入文本为空，未应用");
                return;
            }
            ApplyEventMutation("设置插入文本", run =>
            {
                run.HasInsertion = true;
                run.InsertionValue = InsertionValueInput ?? string.Empty;
            });
        }

        [RelayCommand]
        private void ClearEventsFromSelection()
        {
            ApplyEventMutation("清除文字事件", run =>
            {
                run.HasClickEvent = false;
                run.ClickEventActionItem = "运行命令";
                run.ClickEventValue = string.Empty;
                run.HasHoverEvent = false;
                run.HoverEventActionItem = "显示文本";
                run.HoverEventValue = string.Empty;
                run.HasInsertion = false;
                run.InsertionValue = string.Empty;
            });
        }

        private void ApplyEventMutation(string undoLabel, Action<WrittenBookRunSnapshot> mutate)
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null)
            {
                return;
            }
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null || page.IsManagedToc)
            {
                Log("目录页不能编辑文字事件");
                return;
            }
            (int start, int end, string text) = GetActiveSelectionOffsets();
            if (end <= start || string.IsNullOrEmpty(text))
            {
                Log("请先选中要应用事件的文字");
                return;
            }
            if (SelectedClickEventAction?.Text == "换页" && undoLabel == "设置点击事件")
            {
                if (!int.TryParse((ClickEventValueInput ?? string.Empty).Trim(), out int pageNumber)
                    || pageNumber < 1 || pageNumber > WrittenBookPages.Count)
                {
                    Log("换页目标必须是当前成书范围内的有效页码");
                    return;
                }
            }
            if (IsTrackChangesEnabled)
            {
                AddEventRevisionFromSelection(mutate);
                return;
            }
            PushUndoPoint(undoLabel);
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
            List<WrittenBookParagraphSnapshot> transformed = WrittenBookSnapshotText.TransformRange(snapshots, start, end, mutate);
            ReplacePageDocument(page, transformed, end);
            RefreshStableState();
            Log(undoLabel + "已应用到选区全部文字片段");
        }
    }
}
