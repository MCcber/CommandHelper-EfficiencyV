using System;
using System.Text.RegularExpressions;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>成书 mcdoc 树 JSONPath（$.pages[i][j] / $.pages[i].raw[j]）的统一解析与构造。</summary>
    public static class WrittenBookNodePath
    {
        private static readonly Regex PageRegex = new(@"^\$\.pages\[(?<page>\d+)\](?:\.raw)?(?:\[(?<entry>\d+)\])?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex EntryRegex = new(@"^\$\.pages\[(?<page>\d+)\](?:\.raw)?\[(?<entry>\d+)\]$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex PageNodeRegex = new(@"^\$\.pages\[(?<page>\d+)\](?:\.raw)?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static bool TryParseEntry(string path, out int pageIndex, out int entryIndex)
        {
            pageIndex = -1;
            entryIndex = -1;
            if (string.IsNullOrEmpty(path)) return false;
            Match match = EntryRegex.Match(path);
            return match.Success
                && int.TryParse(match.Groups["page"].Value, out pageIndex)
                && int.TryParse(match.Groups["entry"].Value, out entryIndex);
        }

        /// <summary>解析页面路径；entryIndex 在路径仅指向页面时为 -1。</summary>
        public static bool TryParsePage(string path, out int pageIndex, out int entryIndex)
        {
            pageIndex = -1;
            entryIndex = -1;
            if (string.IsNullOrEmpty(path)) return false;
            Match match = PageRegex.Match(path);
            if (!match.Success || !int.TryParse(match.Groups["page"].Value, out pageIndex)) return false;
            if (match.Groups["entry"].Success && !int.TryParse(match.Groups["entry"].Value, out entryIndex)) entryIndex = -1;
            return true;
        }

        public static string PagePath(int pageIndex) => "$.pages[" + pageIndex.ToString() + "]";

        /// <summary>解析仅指向页面节点自身（$.pages[i] 或 $.pages[i].raw，不含 [entry] 与字段子路径）的路径。</summary>
        public static bool TryParsePageNode(string path, out int pageIndex)
        {
            pageIndex = -1;
            if (string.IsNullOrEmpty(path)) return false;
            Match match = PageNodeRegex.Match(path);
            return match.Success && int.TryParse(match.Groups["page"].Value, out pageIndex);
        }

        public static string EntryPath(int pageIndex, int entryIndex, bool raw = false)
            => "$.pages[" + pageIndex.ToString() + "]" + (raw ? ".raw" : string.Empty) + "[" + entryIndex.ToString() + "]";

        public static bool IsUnderPage(string path, int pageIndex)
            => TryParsePage(path, out int parsed, out _) && parsed == pageIndex;
    }
}
