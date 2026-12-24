using CBHK.CustomControl.TextElement;
using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Common;
using CBHK.Utility.Data.Mcdoc;
using CBHK.View.Component.WrittenBook;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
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
        #region 剪贴板
        private McdocRow GetClipboardRow(string action)
        {
            if (isRestoringProject || transaction.Active) return null;
            McdocRow initialRow = bookTree?.SelectedItem as McdocRow;
            if (initialRow?.Node is null || initialRow.Kind is McdocRowKind.More or McdocRowKind.AddTail or McdocRowKind.Placeholder)
            {
                Log("请先在左侧树中选中一个节点再" + action + "。");
                return null;
            }
            string selectedPath = initialRow.Node.JsonPath;
            FlushPendingSourceEdit();
            FlushEditBurst();

            McdocRow selectedRow = Rows.FirstOrDefault(item => item.Node?.JsonPath == selectedPath
                && item.Kind is not (McdocRowKind.More or McdocRowKind.AddTail or McdocRowKind.Placeholder));
            if (selectedRow is null) Log("树已更新，请重新选中节点再" + action + "。");
            return selectedRow;
        }

        /// <summary>剪切的 Entry 按目标类型粘贴，外部 JSON 或文本仍追加到最近的列表。</summary>
        [RelayCommand]
        private void PasteWithFormatting()
        {
            McdocRow selectedRow = GetClipboardRow("粘贴");
            if (selectedRow is null) return;

            string clipboardText;
            WrittenBookEntryTransfer entry;
            try
            {
                entry = WrittenBookEntryClipboard.Read(out clipboardText);
            }
            catch (Exception exception)
            {
                Log("无法读取剪贴板：" + exception.Message);
                return;
            }
            if (entry is null && string.IsNullOrEmpty(clipboardText)) return;

            JObject root;
            try
            {
                root = JObject.Parse(JsonText);
            }
            catch (Exception exception)
            {
                Log("当前成书 JSON 无效，无法粘贴：" + exception.Message);
                return;
            }

            if (entry != null)
            {
                PasteEntry(root, selectedRow.Node.JsonPath, entry);
                return;
            }

            bool isJson = WrittenBookJsonPath.TryParseClipboardJson(clipboardText, out JToken pastedToken);
            if (!isJson) pastedToken = new JValue(clipboardText);
            JArray targetArray = null;
            string targetPath = null;
            for (McdocTreeNode current = selectedRow.Node; current is not null; current = current.Parent)
            {
                string path = current.JsonPath;
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }
                if (WrittenBookJsonPath.Resolve(root, path) is JArray candidate)
                {
                    targetArray = candidate;
                    targetPath = path;
                    break;
                }
            }
            if (targetArray is null || string.IsNullOrEmpty(targetPath))
            {
                Log("当前选中的节点上方没有可追加的列表，未粘贴。");
                return;
            }

            bool targetIsPages = targetArray.Parent is JProperty pagesProperty
                && ReferenceEquals(pagesProperty.Parent, root)
                && string.Equals(pagesProperty.Name, "pages", StringComparison.OrdinalIgnoreCase);
            if (targetIsPages && targetArray.Count >= WrittenBookLimits.MaxPages)
            {
                Log("已达到成书页数上限 " + WrittenBookLimits.MaxPages.ToString() + "，无法新增页");
                return;
            }
            if (targetIsPages && pastedToken.Type != JTokenType.Array)
            {
                // pages 的每一项是一页（Entry 数组）：粘贴单个组件/原文时，收进一页里，页面内容与粘贴值对齐。
                pastedToken = new JArray(pastedToken);
            }

            int newIndex = targetArray.Count;
            targetArray.Add(pastedToken);
            string newItemPath = targetPath + "[" + newIndex.ToString() + "]";
            if (!TryCommitTree(root, "格式化粘贴", "格式化粘贴失败：", newItemPath, [targetPath])) return;

            if (isJson)
            {
                Log(targetIsPages
                    ? "已按 JSON 新增页节点：" + newItemPath
                    : "已按 JSON 新增列表项：" + newItemPath);
            }
            else
            {
                Log(targetIsPages
                    ? "剪贴板不是合法 JSON，已按原文新增页节点：" + newItemPath
                    : "剪贴板不是合法 JSON，已按原文新增列表项：" + newItemPath);
            }
        }

        [RelayCommand]
        /// <summary>把剪贴板纯文本粘贴到左侧树中当前选中的文本节点；未选中文本节点时不粘贴。</summary>
        private void PasteFromClipboard()
        {
            if (isRestoringProject)
            {
                return;
            }
            FlushPendingSourceEdit();
            FlushEditBurst();
            string clipboardText;
            try
            {
                clipboardText = Clipboard.GetText();
            }
            catch (Exception exception)
            {
                Log("无法读取剪贴板：" + exception.Message);
                return;
            }
            if (string.IsNullOrEmpty(clipboardText))
            {
                return;
            }
            McdocRow row = bookTree?.SelectedItem as McdocRow;
            McdocTreeNode node = row?.Node;
            if (node is null)
            {
                Log("请先在左侧树中选中一个文本节点再粘贴。");
                return;
            }
            McdocNodeHead head = row.Head;
            bool isTextNode = head.EditorKind == McdocEditorKind.Text
                && !head.IsSelect && !head.IsColorPicker && !head.IsColorEnum && !head.IsIconSelect && !head.IsInlineTuple
                && (node.Type?.Kind != McdocTypeKind.Union || node.Value is string);
            if (!isTextNode)
            {
                Log("当前选中的不是文本节点，未粘贴；请先在左侧树中选中一个文本节点。");
                return;
            }
            if (string.Equals(Convert.ToString(node.Value), clipboardText, StringComparison.Ordinal))
            {
                RequestFocus(WrittenBookFocusTarget.BookTree);
                return;
            }
            node.Value = clipboardText;
            FlushPendingBookJson();
            FlushEditBurst();
            RequestFocus(WrittenBookFocusTarget.BookTree);
        }

        /// <summary>围绕一次编辑器内容修改统一处理撤销点、回流抑制、段落规范化、刷新与日志。</summary>
        private void CommitEditorMutation(string undoLabel, RichTextBox editor, Action<RichTextBox> mutate, bool ensureNotEmpty = false, bool normalizeRuns = true, bool focusTree = true, string log = null)
        {
            PushUndoPoint(undoLabel);
            using (editGuard.Suppress(WrittenBookEditChannel.Reflowing))
            {
                mutate(editor);
            }
            if (ensureNotEmpty)
            {
                EnsureDocumentNotEmpty(editor.Document);
            }
            if (normalizeRuns)
            {
                NormalizePageRuns(editor);
            }
            RefreshVisiblePages();
            RefreshStableState();
            if (!string.IsNullOrEmpty(log))
            {
                Log(log);
            }
            if (focusTree)
            {
                RequestFocus(WrittenBookFocusTarget.BookTree);
            }
        }

        private bool PasteClipboardTextInto(RichTextBox editor)
        {
            if (editor is null || editor.IsReadOnly)
            {
                return false;
            }
            string clipboardText;
            try
            {
                clipboardText = Clipboard.GetText();
            }
            catch (Exception exception)
            {
                Log("无法读取剪贴板：" + exception.Message);
                return false;
            }
            if (string.IsNullOrEmpty(clipboardText))
            {
                return false;
            }
            CommitEditorMutation("粘贴", editor, target => new TextRange(target.Selection.Start, target.Selection.End)
            {
                Text = clipboardText
            });
            return true;
        }

        [RelayCommand]
        /// <summary>复制当前页选中的文本。</summary>
        private void CopySelection()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null || editor.Selection.IsEmpty)
            {
                return;
            }
            try
            {
                Clipboard.SetText(editor.Selection.Text);
            }
            catch (Exception exception)
            {
                Log("无法写入剪贴板：" + exception.Message);
            }
        }

        /// <summary>提交树编辑后再写剪贴板。写入失败时外层事务恢复选区、正文和历史。</summary>
        [RelayCommand]
        private void CutSelection()
        {
            McdocRow row = GetClipboardRow("剪切");
            if (row is null) return;
            string path = row.Node.JsonPath;
            if (!row.IsListChild || string.IsNullOrEmpty(path) || !path.EndsWith(']') || !path.Contains('['))
            {
                Log("请在左侧树中选中要剪切的 Entry。");
                return;
            }
            string parentPath = path[..path.LastIndexOf('[')];
            if (RunEdit("剪切", () =>
            {
                using IDisposable guard = editGuard.Suppress(WrittenBookEditChannel.Reflowing);
                JObject root = JObject.Parse(JsonText);
                WrittenBookEntrySlot slot = WrittenBookEntrySlot.Resolve(root, path);
                List<WrittenBookPage> pages = GetBodyPages();
                Guid? styleId = null;
                int spacing = 0;
                WrittenBookEntryMetadataPatch metadataPatch = null;
                if (slot.IsPage) pages.RemoveAt(slot.PageIndex);
                else if (WrittenBookNodePath.TryParseEntry(path, out int pageIndex, out int index))
                {
                    Guid id = pages[pageIndex].Id;
                    styleId = metadata.StyleAt(id, index);
                    spacing = metadata.SpacingAt(id, index);
                    IReadOnlyList<(Guid? Style, int Gap)> oldEntries = ReadPageEntries(pages[pageIndex])?.SnapshotEntries();
                    if (oldEntries is not null && index >= 0 && index < oldEntries.Count)
                    {
                        // 在采用新树后按已知下标一次性写回迁移结果，避免预删除后被内容匹配再次错位迁移。
                        metadataPatch = new WrittenBookEntryMetadataPatch();
                        int remaining = oldEntries.Count - 1;
                        for (int i = 0; i < remaining; i++)
                        {
                            int source = i < index ? i : i + 1;
                            metadataPatch.SetStyle(id, i, oldEntries[source].Style);
                            metadataPatch.SetSpacing(id, i, i == remaining - 1 ? 0 : oldEntries[source].Gap);
                        }
                    }
                }
                WrittenBookEntryTransfer entry = slot.Cut(styleId, spacing);
                if (!TryCommitTree(root, "剪切", "剪切失败：", parentPath, metadataPatch: metadataPatch is null ? null : () => metadataPatch, pageOrder: pages)) return false;
                WrittenBookEntryClipboard.Write(entry);
                return true;
            })) Log("已剪切 Entry：" + path);
        }

        private void PasteEntry(JObject root, string path, WrittenBookEntryTransfer entry)
        {
            string destination = path;
            bool append = false;
            if (RunEdit("粘贴 Entry", () =>
            {
                using IDisposable guard = editGuard.Suppress(WrittenBookEditChannel.Reflowing);
                IReadOnlyList<(Guid? Style, int Gap)> oldEntries = null;
                int targetPageIndex = -1;
                if (path != "$.pages" && WrittenBookNodePath.TryParsePage(path, out int parsedPage, out _))
                {
                    List<WrittenBookPage> bodyPages = GetBodyPages();
                    if (parsedPage >= 0 && parsedPage < bodyPages.Count)
                    {
                        targetPageIndex = parsedPage;
                        oldEntries = ReadPageEntries(bodyPages[parsedPage])?.SnapshotEntries();
                    }
                }
                if (path == "$.pages" && root["pages"] is JArray pages)
                {
                    if (pages.Count >= WrittenBookLimits.MaxPages)
                        throw new InvalidOperationException("已达到成书页数上限。");
                    destination = WrittenBookNodePath.PagePath(pages.Count);
                    pages.Add(entry.Filtered == null ? entry.Value
                        : new JObject { ["raw"] = entry.Value, ["filtered"] = entry.Filtered });
                    append = true;
                }
                else
                {
                    WrittenBookEntrySlot slot = WrittenBookEntrySlot.Resolve(root, path, entry.Filtered != null);
                    append = slot.IsList;
                    destination = slot.Paste(entry);
                }
                string pastedPath = destination;
                return TryCommitTree(root, "粘贴 Entry", "粘贴失败：", destination, [path], metadataPatch: () =>
                {
                    WrittenBookEntryMetadataPatch patch = new();
                    if (path != "$.pages")
                    {
                        List<WrittenBookPage> pagesAfter = GetBodyPages();
                        bool directEntry = WrittenBookNodePath.TryParseEntry(pastedPath, out int pageIndex, out int index);
                        if (directEntry && pageIndex >= 0 && pageIndex < pagesAfter.Count)
                        {
                            Guid id = pagesAfter[pageIndex].Id;
                            int oldCount = oldEntries?.Count ?? 0;
                            // 明确保留未修改下标的旧关联（内容相同的新增条目会导致内容匹配无法唯一归属）。
                            if (targetPageIndex == pageIndex && oldEntries is not null)
                            {
                                for (int i = 0; i < oldCount; i++)
                                {
                                    if (i == index) continue;
                                    patch.SetStyle(id, i, oldEntries[i].Style);
                                    patch.SetSpacing(id, i, oldEntries[i].Gap);
                                }
                            }
                            patch.SetStyle(id, index, entry.StyleId);
                            patch.SetSpacing(id, index, entry.Spacing);
                        }
                        else if (oldEntries is not null && targetPageIndex >= 0 && targetPageIndex < pagesAfter.Count)
                        {
                            Guid id = pagesAfter[targetPageIndex].Id;
                            for (int i = 0; i < oldEntries.Count; i++)
                            {
                                patch.SetStyle(id, i, oldEntries[i].Style);
                                patch.SetSpacing(id, i, oldEntries[i].Gap);
                            }
                        }
                    }
                    return patch;
                });
            })) Log((append ? "已追加 Entry：" : "已覆盖 Entry：") + destination);
        }
        #endregion

        #region 段落
        [RelayCommand]
        /// <summary>在当前光标处新起一段，与 Enter 键共用同一套逻辑。</summary>
        private void InsertParagraph()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null)
            {
                return;
            }
            InsertParagraphBreak(editor);
        }

        private void InsertParagraphBreak(RichTextBox editor)
        {
            if (editor is null || editor.IsReadOnly)
            {
                return;
            }
            PushUndoPoint("插入段落");
            isReflowing = true;
            try
            {
                RichParagraph richParagraph = new();
                if (editor.CaretPosition.IsEndOfBlock())
                {
                    editor.Document.Blocks.InsertAfter(editor.CaretPosition.Paragraph, richParagraph);
                    editor.CaretPosition = richParagraph.ContentStart;
                }
                else
                {
                    if (editor.CaretPosition.IsAtLineStartPosition)
                    {
                        RichParagraph current = editor.CaretPosition.Paragraph as RichParagraph;
                        editor.Document.Blocks.InsertBefore(editor.CaretPosition.Paragraph, richParagraph);
                        editor.CaretPosition = current.ContentStart;
                    }
                    else
                    {
                        if (editor.CaretPosition.Parent is not RichRun richRun)
                        {
                            richRun = null;
                        }
                        if (richRun is null)
                        {
                            // 光标落在非 RichRun 节点时退回普通换行，避免空引用。
                            editor.CaretPosition.InsertLineBreak();
                        }
                        else
                        {
                            TextRange cutDownStartRange = new(editor.CaretPosition, richRun.ContentStart);
                            TextRange cutDownEndRange = new(editor.CaretPosition, richRun.ContentEnd);
                            string startText = cutDownStartRange.Text;
                            string endText = cutDownEndRange.Text;
                            richRun.Text = richRun.UID = startText;
                            RichRun splitRichRun = new();
                            splitRichRun.UID = splitRichRun.Text = endText;
                            splitRichRun.ObfuscateTimer.IsEnabled = richRun.ObfuscateTimer.IsEnabled;
                            editor.CaretPosition.Paragraph.Inlines.InsertAfter(richRun, splitRichRun);
                            List<RichRun> currentRuns = editor.CaretPosition.Paragraph.Inlines.ToList().ConvertAll(item => item as RichRun);
                            int currentIndex = currentRuns.IndexOf(richRun);
                            for (int i = currentIndex + 1; i < currentRuns.Count; i++)
                            {
                                if (currentRuns[i] is null)
                                {
                                    continue;
                                }
                                richParagraph.Inlines.Add(currentRuns[i]);
                                editor.CaretPosition.Paragraph.Inlines.Remove(currentRuns[i]);
                            }
                            editor.Document.Blocks.InsertAfter(editor.CaretPosition.Paragraph, richParagraph);
                            editor.CaretPosition = richParagraph.ContentStart;
                        }
                    }
                }
                RequestFocus(WrittenBookFocusTarget.BookTree);
            }
            finally
            {
                isReflowing = false;
            }
            sourceModelDirty = true;
            RefreshVisiblePages();
            ScheduleReflow(editor);
            RefreshStableState();
        }

        [RelayCommand]
        /// <summary>删除当前空白页并退回上一页。</summary>
        private void DeleteEmptyPage()
        {
            if (!surfacesAttached)
            {
                return;
            }
            WrittenBookPage page = activeEditor is not null ? FindPageForEditor(activeEditor) : GetActivePage();
            if (page is null || page.IsManagedToc)
            {
                return;
            }
            int index = WrittenBookPages.IndexOf(page);
            if (index <= 0)
            {
                Log("第一页不能删除");
                return;
            }
            if (!string.IsNullOrEmpty(GetPagePlainText(page.Document)))
            {
                Log("当前页不是空白页，未删除");
                return;
            }
            DeleteEmptyPageAt(index);
        }
        #endregion

        #region 样式
        [RelayCommand]
        /// <summary>应用样式预设：正文/粗体/斜体/下划线/删除线/混淆。</summary>
        private void ApplyStylePreset(string preset)
        {
            if (string.IsNullOrEmpty(preset))
            {
                return;
            }
            switch (preset)
            {
                case "Normal":
                    ResetText();
                    break;
                case "Bold":
                    BoldText();
                    break;
                case "Italic":
                    ItalicText();
                    break;
                case "Underline":
                    UnderlinedText();
                    break;
                case "Strikethrough":
                    StrikethroughText();
                    break;
                case "Obfuscated":
                    ObfuscateText();
                    break;
            }
        }
        #endregion

        #region 编辑
        [RelayCommand]
        /// <summary>选中当前页的全部文本。</summary>
        private void SelectAllPage()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null)
            {
                return;
            }
            RequestFocus(WrittenBookFocusTarget.ModelEditor);
            editor.SelectAll();
        }

        [RelayCommand]
        /// <summary>清空当前页内容但保留页面本身。</summary>
        private void ClearCurrentPage()
        {
            RichTextBox editor = GetEditableEditor();
            if (editor is null)
            {
                return;
            }
            WrittenBookPage page = FindPageForEditor(editor);
            if (page is null || page.IsManagedToc)
            {
                return;
            }
            int pageNumber = WrittenBookPages.IndexOf(page) + 1;
            CommitEditorMutation("清空页面", editor, target =>
            {
                EnabledFlowDocument empty = WrittenBookDocumentCodec.CreateEmptyDocument();
                page.Document = empty;
                target.Document = empty;
                target.CaretPosition = WrittenBookDocumentCodec.FindPointer(empty, 0);
                selectionStartCache = target.Selection.Start;
                selectionEndCache = target.Selection.End;
            }, normalizeRuns: false, log: "已清空第 " + pageNumber.ToString() + " 页（空页可退格或点“删空页”移除）");
        }
        #endregion
    }
}
