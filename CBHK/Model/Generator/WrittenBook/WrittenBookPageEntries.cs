using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>结构编辑的临时副本。原文、过滤文本与工程元数据一起分段，绝不按颜色推断样式。</summary>
    internal sealed class WrittenBookPageEntries
    {
        private sealed record Entry(JToken Raw, JToken Filtered, Guid? Style, int Gap)
        {
            public string Text => WrittenBookBookJsonCodec.GetEntryPlainText(Raw);

            public Entry Slice(int start, int end)
            {
                int length = Text.Length;
                if (start == 0 && end == length) return this;
                if (Filtered != null && WrittenBookBookJsonCodec.GetEntryPlainText(Filtered).Length != length)
                    throw new InvalidOperationException("过滤文本与原文的拆分位置无法对应");
                JToken Trim(JToken token)
                {
                    if (token == null) return null;
                    JToken copy = token.DeepClone();
                    if ((end < length && !WrittenBookRevisionEntryEditor.TryRewriteEntryText(copy, end, length, ""))
                        || (start > 0 && !WrittenBookRevisionEntryEditor.TryRewriteEntryText(copy, 0, start, "")))
                        throw new InvalidOperationException("无法安全拆分该文本组件");
                    return copy;
                }
                return new(Trim(Raw), Trim(Filtered), Style, end == length ? Gap : 0);
            }
        }

        private readonly List<Entry> entries = [];
        private readonly JObject wrapper;

        private WrittenBookPageEntries(JObject wrapper)
        {
            this.wrapper = wrapper;
        }

        public static WrittenBookPageEntries Read(WrittenBookBookJsonParseResult book, WrittenBookPage page,
            WrittenBookEntryMetadataStore metadata)
        {
            if (book == null || !book.PageTokens.TryGetValue(page.Id, out JToken token)) return null;
            WrittenBookPageTokenParts parts = WrittenBookPageTokens.Unpack(token);
            JObject wrapper = parts.Wrapper;
            JToken raw = parts.Raw;
            JToken filtered = parts.Filtered;
            if (filtered != null && ((filtered is JArray) != (raw is JArray)
                || (filtered is JArray mirror && mirror.Count != ((JArray)raw).Count)))
                throw new InvalidOperationException("过滤文本与原文的 Entry 无法对应");

            WrittenBookPageEntries result = new(wrapper);
            JArray originals = raw as JArray ?? new JArray(raw.DeepClone());
            for (int i = 0; i < originals.Count; i++)
                result.entries.Add(new(originals[i].DeepClone(), filtered is JArray list ? list[i] : filtered,
                    metadata.StyleAt(page.Id, i), metadata.SpacingAt(page.Id, i)));

            if (book.PageSignatures.TryGetValue(page.Id, out string signature)
                && signature == WrittenBookBookJsonCodec.ComputeModelSignature(page)) return result;
            // 编辑器输入触发自动分页时，JSON 可能还停留在本轮输入之前；纯文本页也必须同步输入文本，
            // 否则合并/拆分该页时迁移会读到过期文本。
            if (wrapper == null && result.entries.Count == 0) return null;
            result.UpdateText(WrittenBookSnapshotText.GetFlatText(WrittenBookDocumentCodec.Flatten(page.Document)));
            return result;
        }

        private void UpdateText(string current)
        {
            string old = string.Concat(entries.Select(e => e.Text));
            if (old == current) return;
            int start = 0, suffix = 0;
            int common = Math.Min(old.Length, current.Length);
            while (start < common && old[start] == current[start]) start++;
            while (suffix < common - start && old[^(suffix + 1)] == current[^(suffix + 1)]) suffix++;
            int offset = 0;
            foreach (Entry entry in entries)
            {
                int end = offset + entry.Text.Length;
                if (start >= offset && old.Length - suffix <= end)
                {
                    if (entry.Filtered != null || !WrittenBookRevisionEntryEditor.TryRewriteEntryText(entry.Raw,
                        start - offset, old.Length - suffix - offset, current[start..^suffix])) break;
                    return;
                }
                offset = end;
            }
            throw new InvalidOperationException("无法将输入安全定位到原 Entry");
        }

        public WrittenBookPageEntries Split(int leftEnd, int rightStart)
        {
            WrittenBookPageEntries right = new(wrapper);
            List<Entry> left = [];
            int offset = 0;
            foreach (Entry entry in entries)
            {
                int length = entry.Text.Length;
                int end = offset + length;
                if (end <= leftEnd) left.Add(entry);
                else if (offset >= rightStart) right.entries.Add(entry);
                else
                {
                    if (offset < leftEnd) left.Add(entry.Slice(0, leftEnd - offset));
                    if (end > rightStart) right.entries.Add(entry.Slice(rightStart - offset, length));
                }
                offset = end;
            }
            entries.Clear();
            entries.AddRange(left);
            return right;
        }

        public void Append(WrittenBookPageEntries next)
        {
            entries.Add(new(new JValue("\n"), null, null, 0));
            entries.AddRange(next.entries);
        }

        public IReadOnlyList<(Guid? Style, int Gap)> SnapshotEntries()
        {
            return entries.Select(entry => (entry.Style, entry.Gap)).ToArray();
        }

        public void Write(WrittenBookBookJsonParseResult book, WrittenBookPage page, WrittenBookEntryMetadataStore metadata)
        {
            string text = WrittenBookSnapshotText.GetFlatText(WrittenBookDocumentCodec.Flatten(page.Document));
            if (text != string.Concat(entries.Select(entry => entry.Text)))
                throw new InvalidOperationException("拆合页后的文本与原 Entry 不一致");
            JArray raw = new(entries.Select(e => e.Raw.DeepClone()));
            JToken token = raw;
            if (wrapper != null || entries.Any(e => e.Filtered != null))
            {
                JObject copy = wrapper == null ? new JObject() : (JObject)wrapper.DeepClone();
                copy["raw"] = raw;
                if (entries.Any(e => e.Filtered != null))
                    copy["filtered"] = new JArray(entries.Select(e => (e.Filtered ?? e.Raw).DeepClone()));
                token = copy;
            }
            book.SetPageIndex(page.Id, token, WrittenBookBookJsonCodec.ComputeModelSignature(page));
            book.PagesPrepared = true;
            metadata.ReplacePage(page.Id, entries.Select(e => (e.Style, e.Gap)).ToArray());
        }
    }
}
