using CBHK.Utility.Data.Mcdoc;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>仅工程侧保留关联。树编辑按 JSON 节点身份匹配，整段 JSON 重载按内容匹配。</summary>
    internal sealed class WrittenBookEntryMetadataStore
    {
        private readonly Dictionary<(Guid PageId, int EntryIndex), int> spacings = [];
        private readonly Dictionary<(Guid PageId, int EntryIndex), Guid> bindings = [];

        public Guid? StyleAt(Guid pageId, int index)
        {
            return bindings.TryGetValue((pageId, index), out Guid id) ? id : null;
        }

        public int SpacingAt(Guid pageId, int index)
        {
            return spacings.GetValueOrDefault((pageId, index));
        }

        public void SetStyle(Guid pageId, int index, Guid? style)
        {
            if (index >= 0 && style is Guid id && id != Guid.Empty)
                bindings[(pageId, index)] = id;
            else
                bindings.Remove((pageId, index));
        }

        public void SetSpacing(Guid pageId, int index, int count)
        {
            if (index >= 0 && count > 0)
                spacings[(pageId, index)] = Math.Min(count, WrittenBookLimits.MaxEntryGap);
            else
                spacings.Remove((pageId, index));
        }

        public IReadOnlyList<(Guid PageId, int EntryIndex)> Instances(Guid style)
        {
            return bindings.Where(pair => pair.Value == style).Select(pair => pair.Key).ToArray();
        }

        public int CountBindings(Guid style)
        {
            return bindings.Count(pair => pair.Value == style);
        }

        public IReadOnlyDictionary<(Guid PageId, int EntryIndex), int> GetSpacingsSnapshot()
        {
            return new Dictionary<(Guid PageId, int EntryIndex), int>(spacings);
        }

        public IReadOnlyDictionary<(Guid PageId, int EntryIndex), Guid> GetBindingsSnapshot()
        {
            return new Dictionary<(Guid PageId, int EntryIndex), Guid>(bindings);
        }

        public IReadOnlyDictionary<int, int> GetPageSpacings(Guid pageId)
        {
            Dictionary<int, int> result = [];
            foreach (KeyValuePair<(Guid PageId, int EntryIndex), int> item in spacings)
            {
                if (item.Key.PageId == pageId && item.Value > 0) result[item.Key.EntryIndex] = item.Value;
            }
            return result;
        }

        public void WriteTo(WrittenBookProjectState state)
        {
            state.StyleBindings = bindings.OrderBy(item => item.Key.PageId).ThenBy(item => item.Key.EntryIndex)
                .Select(item => new WrittenBookStyleBindingDto { PageId = item.Key.PageId, EntryIndex = item.Key.EntryIndex, StyleId = item.Value }).ToList();
            state.EntrySpacings = spacings.OrderBy(item => item.Key.PageId).ThenBy(item => item.Key.EntryIndex)
                .Select(item => new WrittenBookEntrySpacingDto { PageId = item.Key.PageId, EntryIndex = item.Key.EntryIndex, Count = item.Value }).ToList();
        }

        public void ReplacePage(Guid pageId, IReadOnlyList<(Guid? Style, int Gap)> entries)
        {
            foreach ((Guid PageId, int EntryIndex) key in bindings.Keys.Where(k => k.PageId == pageId).ToArray()) bindings.Remove(key);
            foreach ((Guid PageId, int EntryIndex) key in spacings.Keys.Where(k => k.PageId == pageId).ToArray()) spacings.Remove(key);
            for (int i = 0; i < entries.Count; i++)
            {
                SetStyle(pageId, i, entries[i].Style);
                if (i + 1 < entries.Count) SetSpacing(pageId, i, entries[i].Gap);
            }
        }

        public void RemoveStyle(Guid style)
        {
            foreach ((Guid PageId, int EntryIndex) key in Instances(style).ToArray()) bindings.Remove(key);
        }

        public void Restore(WrittenBookProjectState state)
        {
            bindings.Clear();
            spacings.Clear();
            foreach (WrittenBookStyleBindingDto binding in state.StyleBindings ?? [])
                if (binding != null) SetStyle(binding.PageId, binding.EntryIndex, binding.StyleId);
            foreach (WrittenBookEntrySpacingDto gap in state.EntrySpacings ?? [])
                if (gap != null) SetSpacing(gap.PageId, gap.EntryIndex, gap.Count);
        }

        public void Prune(IReadOnlyDictionary<Guid, int> sizes, HashSet<Guid> styles)
        {
            foreach ((Guid PageId, int EntryIndex) key in bindings.Keys.ToArray())
                if (key.EntryIndex >= sizes.GetValueOrDefault(key.PageId) || !styles.Contains(bindings[key]))
                    bindings.Remove(key);
            foreach ((Guid PageId, int EntryIndex) key in spacings.Keys.ToArray())
                if (key.EntryIndex >= sizes.GetValueOrDefault(key.PageId) - 1)
                    spacings.Remove(key);
        }

        // 剪切已知下标时直接迁移，内容相同的兄弟节点也能保留各自的关联。
        public void RemoveEntry(Guid pageId, int index)
        {
            Shift(bindings);
            Shift(spacings);

            void Shift<T>(Dictionary<(Guid PageId, int EntryIndex), T> table)
            {
                table.Remove((pageId, index));
                (Guid PageId, int EntryIndex)[] following = table.Keys.Where(key => key.PageId == pageId && key.EntryIndex > index)
                    .OrderBy(key => key.EntryIndex).ToArray();
                foreach ((Guid PageId, int EntryIndex) key in following)
                {
                    table[(pageId, key.EntryIndex - 1)] = table[key];
                    table.Remove(key);
                }
            }
        }

        /// <summary>按内容匹配结果迁移关联；无法确认归属的条目解除关联并报告。</summary>
        internal bool RemapFrom(WrittenBookBookJsonParseResult before, WrittenBookBookJsonParseResult after,
            Dictionary<Guid, Dictionary<int, int>> entries, Dictionary<int, int> pages,
            bool pageOrderSupplied = false, IReadOnlySet<int> ambiguousOldPages = null)
        {
            JArray old = before.Root.GetValue("pages", StringComparison.OrdinalIgnoreCase) as JArray;
            JArray next = after.Root.GetValue("pages", StringComparison.OrdinalIgnoreCase) as JArray;
            bool unresolved = false;
            Migrate(bindings);
            Migrate(spacings);
            return unresolved;

            void Migrate<T>(Dictionary<(Guid PageId, int EntryIndex), T> table)
            {
                KeyValuePair<(Guid PageId, int EntryIndex), T>[] items = table.ToArray();
                table.Clear();
                foreach (KeyValuePair<(Guid PageId, int EntryIndex), T> item in items)
                {
                    (Guid PageId, int EntryIndex) key = item.Key;
                    if (entries.TryGetValue(key.PageId, out Dictionary<int, int> map) && map.TryGetValue(key.EntryIndex, out int index))
                        table[(key.PageId, index)] = item.Value;
                    else if (before.Pages.Any(p => p.Id == key.PageId))
                    {
                        int page = -1;
                        for (int i = 0; i < before.Pages.Count; i++)
                        {
                            if (before.Pages[i].Id == key.PageId) { page = i; break; }
                        }
                        if (WrittenBookBookJsonCodec.TryGetPageEntries(before.Root, page, out JArray values)
                            && key.EntryIndex < values.Count && key.EntryIndex >= 0)
                        {
                            JToken token = values[key.EntryIndex];
                            if (pages.TryGetValue(page, out int destination))
                            {
                                if (!pageOrderSupplied)
                                {
                                    unresolved |= (WrittenBookBookJsonCodec.TryGetPageEntries(after.Root, destination, out JArray updated)
                                        && updated.Count >= values.Count)
                                        || values.Count(v => JToken.DeepEquals(v, token)) > 1
                                        || next.Any(p => (p as JArray ?? (p as JObject)?["raw"] as JArray)?.Any(v => JToken.DeepEquals(v, token)) == true);
                                }
                            }
                            else
                            {
                                // 旧页已不再对应任何新页：只有手工输入且新旧两侧均有未匹配页时才属于归属歧义；单纯删页不报告。
                                unresolved |= !pageOrderSupplied && ambiguousOldPages is not null && ambiguousOldPages.Contains(page);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>原子应用元数据更新：全部校验通过后才写入；任一非法项拒绝整批。</summary>
        internal bool TryApplyPatch(WrittenBookEntryMetadataPatch patch, out string error)
        {
            error = string.Empty;
            if (patch is null) return true;
            if (!patch.Validate(out error)) return false;
            patch.Apply(this);
            return true;
        }
    }
}
