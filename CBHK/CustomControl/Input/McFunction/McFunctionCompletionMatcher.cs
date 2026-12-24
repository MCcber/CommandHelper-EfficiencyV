using System;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>补全列表中一段命中的显示区间；无命中时 Start 为 -1、Length 为 0。</summary>
    public readonly record struct McFunctionCompletionHighlight(int Start, int Length);

    /// <summary>
    /// 补全候选的匹配与高亮区间策略：统一处理宏前缀剥离、名称空间尾段和忽略大小写匹配。
    /// </summary>
    public sealed class McFunctionCompletionMatcher
    {
        public bool TryMatch(McFunctionCompletionCandidate candidate, string query, out McFunctionCompletionHighlight highlight)
        {
            highlight = new McFunctionCompletionHighlight(-1, 0);
            candidate ??= new McFunctionCompletionCandidate();
            string queryText = query ?? string.Empty;
            if (queryText.Length > 0 && string.Equals(candidate.InsertText ?? string.Empty, queryText, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string normalized = StripMacroPrefix(queryText);
            string displayText = candidate.DisplayText ?? string.Empty;
            if (normalized.Length > 0)
            {
                int highlightIndex = displayText.IndexOf(normalized, StringComparison.OrdinalIgnoreCase);
                if (highlightIndex >= 0)
                {
                    highlight = new McFunctionCompletionHighlight(highlightIndex, normalized.Length);
                }
            }
            if (string.IsNullOrEmpty(query))
            {
                return true;
            }
            string filter = candidate.FilterText ?? candidate.DisplayText ?? candidate.InsertText ?? string.Empty;
            string display = candidate.DisplayText ?? candidate.InsertText ?? string.Empty;
            if (Contains(filter, query) || Contains(display, query))
            {
                return true;
            }
            if (normalized.Length > 0 && !string.Equals(normalized, query, StringComparison.Ordinal)
                && (Contains(filter, normalized) || Contains(display, normalized)))
            {
                return true;
            }
            if (query.IndexOf(':') < 0)
            {
                string filterTail = LastSegment(filter);
                string displayTail = LastSegment(display);
                if (Contains(filterTail, query) || Contains(displayTail, query))
                {
                    return true;
                }
            }
            return false;
        }

        private static string StripMacroPrefix(string query)
        {
            string normalized = query ?? string.Empty;
            if (normalized.StartsWith("$(", StringComparison.Ordinal))
            {
                return normalized.Substring(2);
            }
            if (normalized.StartsWith("$", StringComparison.Ordinal))
            {
                return normalized.Substring(1);
            }
            return normalized;
        }

        private static bool Contains(string text, string value)
        {
            return text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string LastSegment(string text)
        {
            int index = text.LastIndexOf(':');
            if (index >= 0 && index + 1 < text.Length)
            {
                return text.Substring(index + 1);
            }
            return text;
        }
    }
}

