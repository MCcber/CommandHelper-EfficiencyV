using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>
    /// 计算与修改同一页内相邻 Entry 之间的换行数量。
    /// 换行只写入普通文本叶子（JSON 字符串本身，或对象 "text" 字段的字符串值），不新增组件、不动事件与其他字段；
    /// 重新编码时模型可能把空行拆成独立的 {"text":"\n"} 条目，渲染结果与读回的换行数保持一致。
    /// 两个 Entry 之间的换行由三部分组成：前一 Entry 末尾文本的尾部换行、夹在两者之间只含换行的兄弟条目、后一 Entry（下一个可见条目）开头文本的前导换行。
    /// 渲染为空（全是空字符串且无交互字段）的条目视为不可见，测量与写入时会被跳过。
    /// </summary>
    public static class WrittenBookEntrySpacing
    {
        private enum EntryKind
        {
            Empty,
            PureNewline,
            Content
        }

        /// <summary>测量 entries[entryIndex] 与它之后下一个可见 Entry 之间的换行符数量；后面没有可见条目时只统计该 Entry 的尾部换行。</summary>
        public static int Measure(JArray entries, int entryIndex)
        {
            ValidateEntries(entries, entryIndex);
            int gap = CountTrailingNewlines(entries[entryIndex]);
            for (int k = entryIndex + 1; k < entries.Count; k++)
            {
                EntryKind kind = Classify(entries[k], out int newlineCount);
                if (kind == EntryKind.PureNewline)
                {
                    gap += newlineCount;
                    continue;
                }
                if (kind == EntryKind.Empty)
                {
                    continue;
                }
                gap += CountLeadingNewlines(entries[k]);
                break;
            }
            return gap;
        }

        /// <summary>
        /// 把 entries[entryIndex] 与下一个可见 Entry 之间的换行数设为 count（0–WrittenBookLimits.MaxEntryGap）。
        /// 前一 Entry 末叶去掉尾部换行后追加 count 个换行；如果前一 Entry 没有可追加的文本叶子（例如只有 translate），
        /// 则在它后面插入一个 {"text":"\n"×count} 兄弟条目。中间只含换行的兄弟条目被删除，后一 Entry 首叶的前导换行被去掉。
        /// </summary>
        public static void SetGap(JArray entries, int entryIndex, int count)
        {
            ValidateEntries(entries, entryIndex);
            if (count < 0 || count > WrittenBookLimits.MaxEntryGap)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }
            List<JToken> removable = [];
            int nextContentIndex = -1;
            for (int k = entryIndex + 1; k < entries.Count; k++)
            {
                EntryKind kind = Classify(entries[k], out _);
                if (kind == EntryKind.PureNewline)
                {
                    removable.Add(entries[k]);
                    continue;
                }
                if (kind == EntryKind.Empty)
                {
                    continue;
                }
                nextContentIndex = k;
                break;
            }
            JToken current = entries[entryIndex];
            JValue lastLeaf = WrittenBookTextComponentSchema.FindLastTextLeaf(current);
            if (lastLeaf is not null)
            {
                lastLeaf.Value = ((string)lastLeaf.Value).TrimEnd('\n');
            }
            if (nextContentIndex >= 0)
            {
                JValue firstLeaf = WrittenBookTextComponentSchema.FindFirstTextLeaf(entries[nextContentIndex]);
                if (firstLeaf is not null)
                {
                    firstLeaf.Value = ((string)firstLeaf.Value).TrimStart('\n');
                }
            }
            foreach (JToken token in removable)
            {
                token.Remove();
            }
            string gapText = new('\n', count);
            if (lastLeaf is not null)
            {
                lastLeaf.Value = ((string)lastLeaf.Value) + gapText;
            }
            else if (count > 0)
            {
                current.AddAfterSelf(new JObject { ["text"] = gapText });
            }
        }

        /// <summary>按工程侧间距表复制并插入换行，返回预览专用快照（不修改传入快照及页面文档）。</summary>
        public static List<WrittenBookParagraphSnapshot> ApplyToSnapshots(
            List<WrittenBookParagraphSnapshot> snapshots,
            JArray entries,
            IReadOnlyDictionary<int, int> spacings)
        {
            if (snapshots is null || entries is null || spacings is null || spacings.Count == 0)
            {
                return snapshots;
            }
            int[] ends = new int[entries.Count];
            int offset = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                offset += (WrittenBookBookJsonCodec.GetEntryPlainText(entries[i]) ?? string.Empty).Length;
                ends[i] = offset;
            }
            List<WrittenBookParagraphSnapshot> result = snapshots;
            for (int i = entries.Count - 2; i >= 0; i--)
            {
                if (!spacings.TryGetValue(i, out int count) || count <= 0)
                {
                    continue;
                }
                count = Math.Min(count, WrittenBookLimits.MaxEntryGap);
                int trailing = CountTrailingNewlines(entries[i]);
                int gapLength = trailing;
                for (int k = i + 1; k < entries.Count; k++)
                {
                    EntryKind kind = Classify(entries[k], out int newlineCount);
                    if (kind == EntryKind.PureNewline)
                    {
                        gapLength += newlineCount;
                        continue;
                    }
                    if (kind == EntryKind.Empty)
                    {
                        continue;
                    }
                    gapLength += CountLeadingNewlines(entries[k]);
                    break;
                }
                int flatLength = WrittenBookSnapshotText.GetFlatLength(result);
                int gapStart = Math.Clamp(ends[i] - trailing, 0, flatLength);
                gapLength = Math.Clamp(gapLength, 0, flatLength - gapStart);
                List<WrittenBookRunSpan> spans = WrittenBookSnapshotText.GetRunSpans(result);
                WrittenBookRunSnapshot prototype = spans.LastOrDefault(span => span.Start <= gapStart).Run
                    ?? spans.FirstOrDefault().Run
                    ?? WrittenBookSnapshotText.CreateDefaultRun();
                result = WrittenBookSnapshotText.ReplaceRange(result, gapStart, gapLength, new string('\n', count), prototype);
            }
            return result;
        }

        /// <summary>把工程侧间距表注入成书根 JSON 的克隆（只在生成时调用，不修改传入 root 与持久化 JSON）。</summary>
        public static JObject ApplyToBookJson(
            JObject root,
            IReadOnlyList<WrittenBookPage> bodyPages,
            IReadOnlyDictionary<(Guid PageId, int EntryIndex), int> spacings)
        {
            if (root is null || bodyPages is null || spacings is null || spacings.Count == 0)
            {
                return root;
            }
            JObject clone = (JObject)root.DeepClone();
            JArray pages = clone.GetValue("pages", StringComparison.OrdinalIgnoreCase) as JArray;
            if (pages is null)
            {
                return clone;
            }
            int count = Math.Min(pages.Count, bodyPages.Count);
            for (int i = 0; i < count; i++)
            {
                WrittenBookPage page = bodyPages[i];
                if (page is null || !spacings.Any(item => item.Key.PageId == page.Id && item.Key.EntryIndex >= 0))
                {
                    continue;
                }
                InjectPageToken(pages[i], page.Id, spacings);
            }
            return clone;
        }

        private static void InjectPageToken(JToken token, Guid pageId, IReadOnlyDictionary<(Guid PageId, int EntryIndex), int> spacings)
        {
            if (token is JArray direct)
            {
                InjectEntries(direct, pageId, spacings);
                return;
            }
            if (token is not JObject wrapper)
            {
                return;
            }
            foreach (string field in new[] { "raw", "filtered" })
            {
                JProperty property = wrapper.Property(field, StringComparison.OrdinalIgnoreCase);
                if (property?.Value is JArray entries)
                {
                    InjectEntries(entries, pageId, spacings);
                }
            }
        }

        private static void InjectEntries(JArray entries, Guid pageId, IReadOnlyDictionary<(Guid PageId, int EntryIndex), int> spacings)
        {
            for (int i = entries.Count - 2; i >= 0; i--)
            {
                if (!spacings.TryGetValue((pageId, i), out int count) || count <= 0)
                {
                    continue;
                }
                count = Math.Min(count, WrittenBookLimits.MaxEntryGap);
                SetGap(entries, i, count);
            }
        }

        private static void ValidateEntries(JArray entries, int entryIndex)
        {
            if (entries is null)
            {
                throw new ArgumentNullException(nameof(entries));
            }
            if (entryIndex < 0 || entryIndex >= entries.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(entryIndex));
            }
        }

        private static EntryKind Classify(JToken token, out int newlineCount)
        {
            newlineCount = 0;
            List<JValue> leaves = [];
            bool hasInteractive = false;
            bool hasNonLeafOutput = false;
            WrittenBookTextComponentSchema.Analyze(token, leaves, ref hasInteractive, ref hasNonLeafOutput);
            if (hasInteractive || hasNonLeafOutput)
            {
                return EntryKind.Content;
            }
            StringBuilder combined = new();
            foreach (JValue leaf in leaves)
            {
                combined.Append((string)leaf.Value ?? string.Empty);
            }
            if (combined.Length == 0)
            {
                return EntryKind.Empty;
            }
            for (int i = 0; i < combined.Length; i++)
            {
                if (combined[i] != '\n')
                {
                    return EntryKind.Content;
                }
            }
            newlineCount = combined.Length;
            return EntryKind.PureNewline;
        }

        private static int CountTrailingNewlines(JToken token)
        {
            JValue leaf = WrittenBookTextComponentSchema.FindLastTextLeaf(token);
            if (leaf is null)
            {
                return 0;
            }
            string text = (string)leaf.Value ?? string.Empty;
            int count = 0;
            for (int i = text.Length - 1; i >= 0 && text[i] == '\n'; i--)
            {
                count++;
            }
            return count;
        }

        private static int CountLeadingNewlines(JToken token)
        {
            JValue leaf = WrittenBookTextComponentSchema.FindFirstTextLeaf(token);
            if (leaf is null)
            {
                return 0;
            }
            string text = (string)leaf.Value ?? string.Empty;
            int count = 0;
            for (int i = 0; i < text.Length && text[i] == '\n'; i++)
            {
                count++;
            }
            return count;
        }
    }
}
