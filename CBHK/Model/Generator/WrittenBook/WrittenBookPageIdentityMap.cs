using CBHK.Utility.Data.Mcdoc;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CBHK.Model.Generator.WrittenBook
{
    internal readonly record struct WrittenBookPageRemapResult(WrittenBookBookJsonParseResult Book, bool Ambiguous);

    /// <summary>页/条目身份索引的唯一所有者：持有树节点快照并执行重排匹配，只输出新的页身份与元数据迁移。</summary>
    internal sealed class WrittenBookPageIdentityMap
    {
        private sealed record PageNodes(McdocJsonValue Page, McdocJsonValue[] Entries);
        private PageNodes[] previous = [];

        public void Remember(McdocJsonValue root)
        {
            previous = Snapshot(root);
        }

        public WrittenBookPageRemapResult Remap(WrittenBookBookJsonParseResult before, WrittenBookBookJsonParseResult after,
            McdocJsonValue root, WrittenBookEntryMetadataStore metadata)
        {
            if (after is null) return new WrittenBookPageRemapResult(before, false);
            if (after.PagesPrepared || before?.PagesPrepared == true || before?.Root?.GetValue("pages", StringComparison.OrdinalIgnoreCase) is not JArray old
                || after.Root?.GetValue("pages", StringComparison.OrdinalIgnoreCase) is not JArray next)
            {
                return new WrittenBookPageRemapResult(after, false);
            }
            if (before.Pages.Count != old.Count || after.Pages.Count != next.Count)
                return new WrittenBookPageRemapResult(after, false);

            PageNodes[] current = Snapshot(root);
            Dictionary<Guid, Dictionary<int, int>> entries = [];
            Guid[] ids = new Guid[next.Count];
            Dictionary<int, int> pages = [];
            if (after.PageOrderSupplied)
            {
                // 解析器按模型页序分配页身份：保留的页沿用原 ID，新页携带自己的新 ID；内容改写不影响身份。
                for (int to = 0; to < next.Count; to++)
                {
                    Guid id = after.Pages[to].Id;
                    ids[to] = id == Guid.Empty ? Guid.NewGuid() : id;
                    int from = -1;
                    for (int i = 0; i < before.Pages.Count; i++)
                    {
                        if (before.Pages[i].Id == ids[to]) { from = i; break; }
                    }
                    if (from < 0) continue;
                    pages[from] = to;
                    if (!WrittenBookBookJsonCodec.TryGetPageEntries(before.Root, from, out JArray a)
                        || !WrittenBookBookJsonCodec.TryGetPageEntries(after.Root, to, out JArray b)) continue;
                    entries[ids[to]] = Match(a, b, previous.ElementAtOrDefault(from)?.Entries ?? [], current.ElementAtOrDefault(to)?.Entries ?? []);
                }
            }
            else
            {
                pages = Match(old, next, previous.Select(p => p.Page).ToArray(), current.Select(p => p.Page).ToArray());
                foreach ((int from, int to) in pages)
                {
                    Guid id = before.Pages[from].Id;
                    ids[to] = id;
                    if (!WrittenBookBookJsonCodec.TryGetPageEntries(before.Root, from, out JArray a)
                        || !WrittenBookBookJsonCodec.TryGetPageEntries(after.Root, to, out JArray b)) continue;
                    entries[id] = Match(a, b, previous.ElementAtOrDefault(from)?.Entries ?? [], current.ElementAtOrDefault(to)?.Entries ?? []);
                }
            }
            string[] signatures = after.Pages.Select(p => after.PageSignatures.GetValueOrDefault(p.Id)).ToArray();
            JToken[] tokens = new JToken[next.Count];
            List<WrittenBookPage> newPages = [];
            for (int i = 0; i < next.Count; i++)
            {
                Guid id = ids[i] == Guid.Empty ? Guid.NewGuid() : ids[i];
                ids[i] = id;
                tokens[i] = next[i].DeepClone();
                newPages.Add(new WrittenBookPage { Id = id, Document = after.Pages[i].Document });
            }
            after.MutablePages.Clear();
            after.MutablePages.AddRange(newPages);
            after.ReplacePageIndex(ids, tokens, signatures);
            HashSet<int> ambiguousOldPages = [];
            if (!after.PageOrderSupplied)
            {
                // 手工输入：两侧都存在无法唯一对应的页时，未对应的旧页关联归属无法确认；
                // 单纯删页（新侧没有未匹配页）则直接解除关联，不提示歧义。
                bool hasUnmatchedOld = pages.Keys.Count < old.Count;
                bool hasUnmatchedNew = pages.Values.Count < next.Count;
                if (hasUnmatchedOld && hasUnmatchedNew)
                {
                    for (int i = 0; i < old.Count; i++)
                    {
                        if (!pages.ContainsKey(i)) ambiguousOldPages.Add(i);
                    }
                }
            }
            bool unresolved = metadata.RemapFrom(before, after, entries, pages, after.PageOrderSupplied, ambiguousOldPages);
            return new WrittenBookPageRemapResult(after, unresolved);
        }

        private static PageNodes[] Snapshot(McdocJsonValue root)
        {
            return root?.Get("pages")?.Items?.Select(page =>
                new PageNodes(page, (page.Get("raw") ?? page).Items?.ToArray() ?? [])).ToArray() ?? [];
        }

        private static Dictionary<int, int> Match(JArray old, JArray next, McdocJsonValue[] prior, McdocJsonValue[] current)
        {
            Dictionary<int, int> matched = [];
            if (prior.Length == old.Count && current.Length == next.Count)
            {
                Dictionary<McdocJsonValue, int> positions = new(ReferenceEqualityComparer.Instance);
                for (int j = 0; j < current.Length; j++)
                {
                    if (current[j] != null && !positions.TryAdd(current[j], j)) positions[current[j]] = -1;
                }
                for (int i = 0; i < prior.Length; i++)
                {
                    if (prior[i] != null && positions.TryGetValue(prior[i], out int index) && index >= 0)
                        matched[i] = index;
                }
            }
            if (JToken.DeepEquals(old, next) && matched.All(item => item.Key == item.Value))
                return Enumerable.Range(0, old.Count).ToDictionary(i => i);
            HashSet<int> available = Enumerable.Range(0, next.Count).Except(matched.Values).ToHashSet();
            IEnumerable<int> missing = Enumerable.Range(0, old.Count).Except(matched.Keys);
            ILookup<JToken, int> candidates = available.ToLookup(i => next[i], JToken.EqualityComparer);
            foreach (IGrouping<JToken, int> group in missing.GroupBy(i => old[i], JToken.EqualityComparer))
            {
                IEnumerable<int> matches = candidates[group.Key];
                if (group.Count() != 1 || matches.Count() != 1) continue;
                int index = matches.Single();
                matched.Add(group.Single(), index);
                available.Remove(index);
            }
            // 唯一原位内容修改，其他条目和顺序均已确认。
            if (old.Count == next.Count && available.Count == 1 && matched.All(pair => pair.Key == pair.Value))
                matched[available.Single()] = available.Single();
            return matched;
        }
    }
}
