using System;
using System.Collections.Generic;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>补全列表中的一条候选及其当前匹配高亮。</summary>
    public sealed class McFunctionCompletionEntry
    {
        public McFunctionCompletionCandidate Candidate { get; }

        public int SourceIndex { get; }

        public McFunctionCompletionHighlight Highlight { get; internal set; }

        internal McFunctionCompletionEntry(McFunctionCompletionCandidate candidate, int sourceIndex)
        {
            Candidate = candidate;
            SourceIndex = sourceIndex;
            Highlight = new McFunctionCompletionHighlight(-1, 0);
        }
    }

    /// <summary>
    /// 纯补全会话状态：持有全部候选、当前可见候选与选中索引，不依赖 WPF 或编辑控件。
    /// </summary>
    public sealed class McFunctionCompletionPresenter
    {
        private readonly McFunctionCompletionMatcher matcher;
        private readonly List<McFunctionCompletionEntry> allItems;
        private readonly List<McFunctionCompletionEntry> visibleItems = [];

        public McFunctionCompletionPresenter(McFunctionCompletionResult result, int documentLength, McFunctionCompletionMatcher matcher = null)
        {
            this.matcher = matcher ?? new McFunctionCompletionMatcher();
            int safeLength = Math.Max(0, documentLength);
            StartOffset = result != null ? Math.Clamp(result.TypingStartOffset, 0, safeLength) : 0;
            allItems = [];
            if (result != null && result.Items != null)
            {
                for (int index = 0; index < result.Items.Count; index++)
                {
                    McFunctionCompletionCandidate candidate = result.Items[index] ?? new McFunctionCompletionCandidate();
                    allItems.Add(new McFunctionCompletionEntry(candidate, index));
                }
            }
            foreach (McFunctionCompletionEntry entry in allItems)
            {
                visibleItems.Add(entry);
            }
            SelectedIndex = visibleItems.Count > 0 ? 0 : -1;
        }

        public int StartOffset { get; }

        public IReadOnlyList<McFunctionCompletionEntry> AllItems
        {
            get
            {
                return allItems;
            }
        }

        public IReadOnlyList<McFunctionCompletionEntry> VisibleItems
        {
            get
            {
                return visibleItems;
            }
        }

        public int SelectedIndex { get; private set; }

        public McFunctionCompletionEntry SelectedEntry
        {
            get
            {
                if (SelectedIndex < 0 || SelectedIndex >= visibleItems.Count)
                {
                    return null;
                }
                return visibleItems[SelectedIndex];
            }
        }

        public bool SetQuery(string query)
        {
            visibleItems.Clear();
            foreach (McFunctionCompletionEntry entry in allItems)
            {
                if (matcher.TryMatch(entry.Candidate, query, out McFunctionCompletionHighlight highlight))
                {
                    entry.Highlight = highlight;
                    visibleItems.Add(entry);
                }
            }
            SelectedIndex = visibleItems.Count > 0 ? 0 : -1;
            return visibleItems.Count > 0;
        }

        public void Select(int index)
        {
            if (visibleItems.Count == 0)
            {
                SelectedIndex = -1;
                return;
            }
            if (index < 0)
            {
                SelectedIndex = -1;
                return;
            }
            SelectedIndex = Math.Min(index, visibleItems.Count - 1);
        }

        public void MoveSelection(int delta)
        {
            if (visibleItems.Count == 0)
            {
                SelectedIndex = -1;
                return;
            }
            if (SelectedIndex < 0)
            {
                SelectedIndex = delta >= 0 ? 0 : visibleItems.Count - 1;
                return;
            }
            int next = (SelectedIndex + delta) % visibleItems.Count;
            if (next < 0)
            {
                next += visibleItems.Count;
            }
            SelectedIndex = next;
        }
    }
}

