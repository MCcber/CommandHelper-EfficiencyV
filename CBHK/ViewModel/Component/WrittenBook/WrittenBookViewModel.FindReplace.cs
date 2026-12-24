using CBHK.CustomControl.TextElement;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Model.Generator.WrittenBook;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CBHK.Utility.Data.Mcdoc;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        public ObservableCollection<VectorTextComboBoxItem> StyleFilters { get; } =
        [
            new VectorTextComboBoxItem { ItemID = "任意", Text = "任意" },
            new VectorTextComboBoxItem { ItemID = "粗体", Text = "粗体" },
            new VectorTextComboBoxItem { ItemID = "斜体", Text = "斜体" },
            new VectorTextComboBoxItem { ItemID = "下划线", Text = "下划线" },
            new VectorTextComboBoxItem { ItemID = "删除线", Text = "删除线" },
            new VectorTextComboBoxItem { ItemID = "混淆", Text = "混淆" },
            new VectorTextComboBoxItem { ItemID = "有色", Text = "有色" }
        ];

        public ObservableCollection<VectorTextComboBoxItem> EventFilters { get; } =
        [
            new VectorTextComboBoxItem { ItemID = "任意", Text = "任意" },
            new VectorTextComboBoxItem { ItemID = "有点击事件", Text = "有点击事件" },
            new VectorTextComboBoxItem { ItemID = "有悬浮事件", Text = "有悬浮事件" },
            new VectorTextComboBoxItem { ItemID = "有插入文本", Text = "有插入文本" }
        ];

        [ObservableProperty]
        private bool isFindPanelOpen;

        [ObservableProperty]
        private string findText = string.Empty;

        [ObservableProperty]
        private string replaceText = string.Empty;

        [ObservableProperty]
        private bool useRegex;

        [ObservableProperty]
        private bool findMatchCase;

        [ObservableProperty]
        private VectorTextComboBoxItem selectedStyleFilter = new() { ItemID = "任意", Text = "任意" };

        [ObservableProperty]
        private VectorTextComboBoxItem selectedEventFilter = new() { ItemID = "任意", Text = "任意" };

        [ObservableProperty]
        private string findStatus = "输入查找内容后点击“查找下一个”";



        [RelayCommand]
        private void ToggleFindPanel() => IsFindPanelOpen = !IsFindPanelOpen;

        [RelayCommand]
        private void ShowFind()
        {
            IsFindPanelOpen = true;
            FindStatus = "查找：支持正则与样式/事件筛选";
        }

        [RelayCommand]
        private void ShowReplace()
        {
            IsFindPanelOpen = true;
            FindStatus = "替换：支持正则与样式/事件筛选";
        }

        private sealed class FindMatchInfo
        {
            public WrittenBookPage Page;
            public int PageIndex;
            public int Start;
            public int Length;
            public string Value;
            public Match RegexMatch;
        }

        private List<FindMatchInfo> CollectMatches(out string error)
        {
            List<FindMatchInfo> matches = [];
            error = null;
            if (string.IsNullOrEmpty(FindText))
            {
                return matches;
            }
            Regex regex = null;
            if (UseRegex)
            {
                RegexOptions options = RegexOptions.CultureInvariant;
                if (!FindMatchCase)
                {
                    options |= RegexOptions.IgnoreCase;
                }
                try
                {
                    regex = new Regex(FindText, options, TimeSpan.FromMilliseconds(200));
                }
                catch (ArgumentException exception)
                {
                    error = "正则表达式错误：" + exception.Message;
                    return matches;
                }
            }
            for (int pageIndex = 0; pageIndex < WrittenBookPages.Count; pageIndex++)
            {
                WrittenBookPage page = WrittenBookPages[pageIndex];
                if (page.IsManagedToc)
                {
                    continue;
                }
                List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
                string flat = WrittenBookSnapshotText.GetFlatText(snapshots);
                if (flat.Length == 0)
                {
                    continue;
                }
                if (UseRegex)
                {
                    try
                    {
                        foreach (Match match in regex.Matches(flat))
                        {
                            if (match.Length == 0)
                            {
                                continue;
                            }
                            if (!MatchPassesFilters(snapshots, match.Index, match.Index + match.Length))
                            {
                                continue;
                            }
                            matches.Add(new FindMatchInfo
                            {
                                Page = page,
                                PageIndex = pageIndex,
                                Start = match.Index,
                                Length = match.Length,
                                Value = match.Value,
                                RegexMatch = match
                            });
                        }
                    }
                    catch (RegexMatchTimeoutException)
                    {
                        error = "正则匹配超时（第 " + (pageIndex + 1).ToString() + " 页），已停止查找";
                        return matches;
                    }
                }
                else
                {
                    StringComparison comparison = FindMatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                    int searchFrom = 0;
                    while (searchFrom < flat.Length)
                    {
                        int index = flat.IndexOf(FindText, searchFrom, comparison);
                        if (index < 0)
                        {
                            break;
                        }
                        if (MatchPassesFilters(snapshots, index, index + FindText.Length))
                        {
                            matches.Add(new FindMatchInfo
                            {
                                Page = page,
                                PageIndex = pageIndex,
                                Start = index,
                                Length = FindText.Length,
                                Value = flat.Substring(index, FindText.Length)
                            });
                        }
                        searchFrom = index + Math.Max(1, FindText.Length);
                    }
                }
            }
            return matches;
        }

        // 查找/替换前先把待处理输入同步并采用到当前树与页面列表，保证命中收集与写入针对同一版页面。
        private void FlushPendingEditsBeforeSearch()
        {
            FlushPendingSourceEdit();
            FlushEditBurst();
        }

        private bool MatchPassesFilters(List<WrittenBookParagraphSnapshot> snapshots, int start, int end)
        {
            string styleFilter = string.IsNullOrWhiteSpace(SelectedStyleFilter?.Text) ? "任意" : SelectedStyleFilter.Text;
            string eventFilter = string.IsNullOrWhiteSpace(SelectedEventFilter?.Text) ? "任意" : SelectedEventFilter.Text;
            if (styleFilter == "任意" && eventFilter == "任意")
            {
                return true;
            }
            bool stylePass = styleFilter == "任意";
            bool eventPass = eventFilter == "任意";
            foreach (WrittenBookRunSnapshot run in GetRunsInRange(snapshots, start, end))
            {
                if (!stylePass)
                {
                    stylePass = styleFilter switch
                    {
                        "粗体" => run.FontWeight == FontWeights.Bold,
                        "斜体" => run.FontStyle == FontStyles.Italic,
                        "下划线" => WrittenBookRunDto.ContainsDecoration(run.TextDecorations, TextDecorationLocation.Underline),
                        "删除线" => WrittenBookRunDto.ContainsDecoration(run.TextDecorations, TextDecorationLocation.Strikethrough),
                        "混淆" => run.IsObfuscated,
                        "有色" => run.Foreground is SolidColorBrush brush && !(brush.Color.R == 0 && brush.Color.G == 0 && brush.Color.B == 0),
                        _ => true
                    };
                }
                if (!eventPass)
                {
                    eventPass = eventFilter switch
                    {
                        "有点击事件" => run.HasClickEvent,
                        "有悬浮事件" => run.HasHoverEvent,
                        "有插入文本" => run.HasInsertion,
                        _ => true
                    };
                }
                if (stylePass && eventPass)
                {
                    return true;
                }
            }
            return false;
        }

        private static List<WrittenBookRunSnapshot> GetRunsInRange(List<WrittenBookParagraphSnapshot> snapshots, int start, int end)
        {
            List<WrittenBookRunSnapshot> result = [];
            int baseOffset = 0;
            foreach (WrittenBookParagraphSnapshot paragraph in snapshots)
            {
                string text = paragraph.GetText();
                int paragraphStart = baseOffset;
                int paragraphEnd = baseOffset + text.Length;
                if (paragraphEnd >= start && paragraphStart < end)
                {
                    int runOffset = paragraphStart;
                    foreach (WrittenBookRunSnapshot run in paragraph.Runs)
                    {
                        int runLength = (run.Text ?? string.Empty).Length;
                        int runEnd = runOffset + runLength;
                        if (runEnd > start && runOffset < end)
                        {
                            result.Add(run);
                        }
                        runOffset = runEnd;
                    }
                }
                baseOffset += text.Length + 1;
            }
            return result;
        }

        [RelayCommand]
        private void FindNext()
        {
            FlushPendingEditsBeforeSearch();
            List<FindMatchInfo> matches = CollectMatches(out string error);
            if (error is not null)
            {
                FindStatus = error;
                return;
            }
            if (matches.Count == 0)
            {
                FindStatus = string.IsNullOrEmpty(FindText) ? "请输入查找内容" : "未找到匹配项";
                return;
            }
            int currentPageIndex = CurrentPageIndex;
            int cursorOffset = 0;
            RichTextBox editor = GetEditableEditor();
            if (editor is not null)
            {
                WrittenBookPage activePage = FindPageForEditor(editor);
                if (activePage is not null)
                {
                    currentPageIndex = WrittenBookPages.IndexOf(activePage);
                    cursorOffset = WrittenBookDocumentCodec.GetFlatOffset(activePage.Document, editor.Selection.End);
                }
            }
            FindMatchInfo target = SelectTargetMatch(matches, currentPageIndex, cursorOffset);
            SelectRangeOnPage(target.Page, target.Start, target.Length);
            int number = matches.IndexOf(target) + 1;
            FindStatus = "匹配 " + number.ToString() + "/" + matches.Count.ToString() + "（第 " + (target.PageIndex + 1).ToString() + " 页）";
        }

        private static FindMatchInfo SelectTargetMatch(List<FindMatchInfo> matches, int currentPageIndex, int cursorOffset)
        {
            return matches.FirstOrDefault(match => match.PageIndex == currentPageIndex && match.Start >= cursorOffset)
                ?? matches.FirstOrDefault(match => match.PageIndex > currentPageIndex)
                ?? matches[0];
        }

        private string ExpandReplacement(FindMatchInfo match)
        {
            if (UseRegex && match.RegexMatch is not null)
            {
                try
                {
                    return match.RegexMatch.Result(ReplaceText ?? string.Empty);
                }
                catch (Exception)
                {
                    return ReplaceText ?? string.Empty;
                }
            }
            return ReplaceText ?? string.Empty;
        }

        [RelayCommand]
        private void ReplaceCurrent()
        {
            FlushPendingEditsBeforeSearch();
            List<FindMatchInfo> matches = CollectMatches(out string error);
            if (error is not null)
            {
                FindStatus = error;
                return;
            }
            if (matches.Count == 0)
            {
                FindStatus = string.IsNullOrEmpty(FindText) ? "请输入查找内容" : "未找到匹配项";
                return;
            }
            int currentPageIndex = CurrentPageIndex;
            int selectionStart = 0;
            int selectionEnd = 0;
            bool hasSelection = false;
            RichTextBox editor = GetEditableEditor();
            if (editor is not null)
            {
                WrittenBookPage activePage = FindPageForEditor(editor);
                if (activePage is not null)
                {
                    currentPageIndex = WrittenBookPages.IndexOf(activePage);
                    selectionStart = WrittenBookDocumentCodec.GetFlatOffset(activePage.Document, editor.Selection.Start);
                    selectionEnd = WrittenBookDocumentCodec.GetFlatOffset(activePage.Document, editor.Selection.End);
                    hasSelection = selectionEnd > selectionStart;
                }
            }
            // 当前选区仍是某个命中时优先替换它；没有有效选区再按选区起点向后查找。
            FindMatchInfo target = hasSelection
                ? matches.FirstOrDefault(match => match.PageIndex == currentPageIndex && match.Start == selectionStart && match.Length == selectionEnd - selectionStart)
                : null;
            target ??= SelectTargetMatch(matches, currentPageIndex, selectionStart);
            string replacement = ExpandReplacement(target);
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(target.Page.Document);
            List<WrittenBookParagraphSnapshot> replaced = WrittenBookSnapshotText.ReplaceRange(
                snapshots, target.Start, target.Length, replacement, GetRunStyleAtOffset(snapshots, target.Start));
            if (!RunEdit("替换", () =>
            {
                WrittenBookPage livePage = WrittenBookPages.FirstOrDefault(page => page.Id == target.Page.Id);
                if (!ReferenceEquals(livePage, target.Page))
                {
                    throw new InvalidOperationException("页面已刷新，替换已取消");
                }
                ReplacePageDocument(livePage, replaced, target.Start + replacement.Length);
                return true;
            }))
            {
                FindStatus = "替换失败，已恢复页面与历史";
                return;
            }
            FindStatus = "已替换 " + target.Value + " → " + replacement;
            FindNext();
        }

        [RelayCommand]
        private void ReplaceAll()
        {
            FlushPendingEditsBeforeSearch();
            List<FindMatchInfo> matches = CollectMatches(out string error);
            if (error is not null)
            {
                FindStatus = error;
                return;
            }
            if (matches.Count == 0)
            {
                FindStatus = string.IsNullOrEmpty(FindText) ? "请输入查找内容" : "未找到匹配项";
                return;
            }
            int replacedCount = 0;
            List<(WrittenBookPage Page, List<WrittenBookParagraphSnapshot> Snapshots, int Caret)> prepared = [];
            foreach (IGrouping<WrittenBookPage, FindMatchInfo> group in matches.GroupBy(match => match.Page))
            {
                WrittenBookPage page = group.Key;
                List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
                List<(FindMatchInfo Match, string Replacement)> replacements = group.Select(item => (item, ExpandReplacement(item))).ToList();
                (List<WrittenBookParagraphSnapshot> finalSnapshots, int caret) = PrepareReplacements(snapshots, replacements);
                prepared.Add((page, finalSnapshots, caret));
                replacedCount += replacements.Count;
            }
            // 所有页的候选修改先准备完成，再由外层 RunEdit 统一提交；任一页失败整体恢复。
            if (!RunEdit("全部替换", () =>
            {
                foreach ((WrittenBookPage page, List<WrittenBookParagraphSnapshot> snapshots, int caret) in prepared)
                {
                    WrittenBookPage livePage = WrittenBookPages.FirstOrDefault(item => item.Id == page.Id);
                    if (!ReferenceEquals(livePage, page))
                    {
                        throw new InvalidOperationException("页面已刷新，全部替换已取消");
                    }
                    ReplacePageDocument(livePage, snapshots, caret);
                }
                return true;
            }))
            {
                FindStatus = "全部替换失败，已恢复页面与历史";
                return;
            }
            FindStatus = "已全部替换 " + replacedCount.ToString() + " 处";
            Log("查找替换：已全部替换 " + replacedCount.ToString() + " 处");
        }

        private (List<WrittenBookParagraphSnapshot> Snapshots, int Caret) PrepareReplacements(
            List<WrittenBookParagraphSnapshot> snapshots,
            List<(FindMatchInfo Match, string Replacement)> replacements)
        {
            foreach ((FindMatchInfo match, string replacement) in replacements.OrderByDescending(item => item.Match.Start).ToList())
            {
                snapshots = WrittenBookSnapshotText.ReplaceRange(
                    snapshots, match.Start, match.Length, replacement, GetRunStyleAtOffset(snapshots, match.Start));
            }
            int caret = 0;
            if (replacements.Count > 0)
            {
                List<(FindMatchInfo Match, string Replacement)> ascending = replacements.OrderBy(item => item.Match.Start).ToList();
                (FindMatchInfo lastMatch, string lastReplacement) = ascending[^1];
                int shift = 0;
                for (int index = 0; index < ascending.Count - 1; index++)
                {
                    shift += ascending[index].Replacement.Length - ascending[index].Match.Length;
                }
                int finalLength = WrittenBookDocumentCodec.GetFlatLength(snapshots);
                caret = Math.Clamp(lastMatch.Start + shift + lastReplacement.Length, 0, finalLength);
            }
            return (snapshots, caret);
        }

        private static WrittenBookRunSnapshot GetRunStyleAtOffset(List<WrittenBookParagraphSnapshot> snapshots, int offset)
        {
            List<WrittenBookRunSpan> spans = WrittenBookSnapshotText.GetRunSpans(snapshots);
            if (spans.Count == 0)
            {
                return snapshots?.LastOrDefault()?.Runs?.LastOrDefault();
            }
            WrittenBookRunSnapshot last = spans[0].Run;
            foreach (WrittenBookRunSpan span in spans)
            {
                if (offset <= span.Start + span.Length)
                {
                    return span.Run;
                }
                if (offset < span.Start)
                {
                    return last;
                }
                last = span.Run;
            }
            return last ?? snapshots.LastOrDefault()?.Runs.LastOrDefault();
        }


    }
}
