using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>
    /// 接受修订时就地改写修订锚点所在 Entry 的 JSON 节点：
    /// 文本修订直接改 Entry 的文本叶子，样式修订写 Entry 顶层样式字段，事件修订写 Entry 顶层事件字段；
    /// Entry 数量与其它 Entry 保持原样，不再因页面重编码而在前后新增 Entry。
    /// 遇到无法安全就地表达的结构（translate/score 等合成文本、非数组页面）返回 applied=false 由调用方回退旧快照管线。
    /// </summary>
    public static class WrittenBookRevisionEntryEditor
    {
        private sealed class TextLeaf
        {
            public string Text { get; set; }
            public Action<string> Setter { get; set; }
        }

        public static bool TryApply(JObject root, int pageIndex, WrittenBookRevision revision, WrittenBookVersionProfile profile, out bool applied, out string error)
        {
            applied = false;
            error = null;
            if (root is null || revision is null)
            {
                return false;
            }
            if (root.GetValue("pages", StringComparison.OrdinalIgnoreCase) is not JArray pages || pageIndex < 0 || pageIndex >= pages.Count)
            {
                error = "修订锚点所在的页面不存在";
                return false;
            }
            JToken pageToken = pages[pageIndex];
            if (pageToken is not JArray entries && !(pageToken is JObject wrapper && wrapper.GetValue("raw", StringComparison.OrdinalIgnoreCase) is JArray))
            {
                if (pageToken is JObject filteredPage && filteredPage.GetValue("filtered", StringComparison.OrdinalIgnoreCase) != null)
                {
                    error = "过滤页面缺少可对应的原文 Entry 列表";
                    return false;
                }
                return true;
            }
            JArray rawEntries = pageToken as JArray ?? (JArray)((JObject)pageToken).GetValue("raw", StringComparison.OrdinalIgnoreCase);
            JToken filtered = (pageToken as JObject)?.GetValue("filtered", StringComparison.OrdinalIgnoreCase);
            if (filtered == null) return TryApplyToEntries(rawEntries, revision, profile, out applied, out error);
            if (filtered is not JArray mirror || mirror.Count != rawEntries.Count ||
                !TryMapRevision(rawEntries, mirror, revision, out WrittenBookRevision mapped))
            {
                error = "过滤文本与原文的 Entry 或选区无法安全对应";
                return false;
            }
            JArray rawCopy = (JArray)rawEntries.DeepClone();
            JArray filteredCopy = (JArray)mirror.DeepClone();
            if (!TryApplyToEntries(rawCopy, revision, profile, out bool rawApplied, out error) || !rawApplied
                || !TryApplyToEntries(filteredCopy, mapped, profile, out bool mirrorApplied, out error) || !mirrorApplied)
            {
                error ??= "无法同时改写原文与过滤文本";
                return false;
            }
            rawEntries.Replace(rawCopy);
            mirror.Replace(filteredCopy);
            applied = true;
            return true;
        }

        private static bool TryMapRevision(JArray raw, JArray mirror, WrittenBookRevision revision, out WrittenBookRevision mapped)
        {
            mapped = null;
            int[] starts = MeasureEntries(raw, out int total, out int[] lengths);
            int[] destination = MeasureEntries(mirror, out _, out int[] sizes);
            if (revision.Start < 0 || revision.Length < 0 || revision.Start > total - revision.Length) return false;
            int first = ResolveAnchorEntryIndex(starts, lengths, revision.Start, revision.Length);
            if (first < 0) return false;
            int last = revision.Length == 0 ? first :
                ResolveAnchorEntryIndex(starts, lengths, revision.Start + revision.Length - 1, 1);
            if (last < first) return false;
            int begin = revision.Start - starts[first];
            int end = revision.Start + revision.Length - starts[last];
            // 只有整个条目被替换时才能跨不同长度的文本，局部选区不能猜测偏移。
            if ((begin != 0 && lengths[first] != sizes[first])
                || (end != lengths[last] && lengths[last] != sizes[last])) return false;
            if (end == lengths[last] && revision.Length > 0) end = sizes[last];
            int mappedStart = destination[first] + begin;
            int mappedLength = destination[last] + end - mappedStart;
            if (sizes[first] == 0 || mappedLength < 0 ||
                ResolveAnchorEntryIndex(destination, sizes, mappedStart, mappedLength) != first) return false;
            mapped = revision.AtRange(mappedStart, mappedLength);
            return true;
        }

        private static bool TryApplyToEntries(JArray entries, WrittenBookRevision revision, WrittenBookVersionProfile profile, out bool applied, out string error)
        {
            applied = false;
            error = null;
            if (entries is null || entries.Count == 0)
            {
                return true;
            }
            switch (revision.Kind)
            {
                case WrittenBookRevisionKind.Insert:
                case WrittenBookRevisionKind.Delete:
                case WrittenBookRevisionKind.Replace:
                    return TryApplyTextRevision(entries, revision, out applied, out error);
                case WrittenBookRevisionKind.Style:
                    return TryApplyStyleRevision(entries, revision, out applied, out error);
                case WrittenBookRevisionKind.Event:
                    return TryApplyEventRevision(entries, revision, profile, out applied, out error);
                default:
                    return true;
            }
        }

        private static int ResolveAnchorEntryIndex(int[] starts, int[] lengths, int start, int length)
        {
            // 锚点必须落在真正承载文字的 Entry 上：页面条目里可能有长度为 0 的前缀/占位 Entry，
            // 若把它们当作锚点，样式/事件会写到空 Entry，文本修订也会改错条目。
            for (int i = 0; i < starts.Length; i++)
            {
                if (lengths[i] > 0 && start >= starts[i] && start < starts[i] + lengths[i])
                {
                    return i;
                }
            }
            if (length == 0)
            {
                // 末尾插入优先留在前一个非空 Entry 内。
                for (int i = starts.Length - 1; i >= 0; i--)
                {
                    if (lengths[i] > 0 && start == starts[i] + lengths[i])
                    {
                        return i;
                    }
                }
            }
            // 选区恰好从某个非空 Entry 的起点开始（例如跨 Entry 替换的起点）：归该 Entry。
            for (int i = 0; i < starts.Length; i++)
            {
                if (lengths[i] > 0 && starts[i] == start)
                {
                    return i;
                }
            }
            for (int i = starts.Length - 1; i >= 0; i--)
            {
                if (lengths[i] > 0)
                {
                    return i;
                }
            }
            return starts.Length > 0 ? 0 : -1;
        }

        private static int[] MeasureEntries(JArray entries, out int total, out int[] lengths)
        {
            int[] starts = new int[entries.Count];
            lengths = new int[entries.Count];
            int offset = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                string plain = WrittenBookBookJsonCodec.GetEntryPlainText(entries[i]) ?? string.Empty;
                starts[i] = offset;
                lengths[i] = plain.Length;
                offset += plain.Length;
            }
            total = offset;
            return starts;
        }

        private static bool TryApplyTextRevision(JArray entries, WrittenBookRevision revision, out bool applied, out string error)
        {
            applied = false;
            error = null;
            int start = revision.Start;
            int length = revision.Length;
            if (start < 0 || length < 0)
            {
                error = "修订锚点超出页面文本范围";
                return false;
            }
            int[] starts = MeasureEntries(entries, out int total, out int[] lengths);
            if (start + length > total)
            {
                error = "修订锚点超出页面文本范围";
                return false;
            }
            int targetIndex = ResolveAnchorEntryIndex(starts, lengths, start, length);
            string replacement = revision.NewText ?? string.Empty;
            JToken[] clones = new JToken[entries.Count];
            for (int i = 0; i < entries.Count; i++)
            {
                clones[i] = entries[i].DeepClone();
            }
            bool any = false;
            for (int i = 0; i < clones.Length; i++)
            {
                // 重新量当前克隆条目的长度（与原始一致，使用 starts 的区间）
                int entryStart = starts[i];
                int plainLength = GetLengthOfClone(clones[i]);
                int entryEnd = entryStart + plainLength;
                int overlapStart = Math.Max(start, entryStart);
                int overlapEnd = Math.Min(start + length, entryEnd);
                bool isTarget = i == targetIndex;
                if (!isTarget && overlapStart >= overlapEnd)
                {
                    continue;
                }
                int localStart = Math.Clamp(start - entryStart, 0, plainLength);
                int localEnd = Math.Clamp(start + length - entryStart, 0, plainLength);
                if (!isTarget && localStart >= localEnd)
                {
                    continue;
                }
                string piece = isTarget ? replacement : string.Empty;
                if (localStart == localEnd && piece.Length == 0)
                {
                    continue;
                }
                if (!TryRewriteEntryText(clones[i], localStart, localEnd, piece))
                {
                    // 无法安全就地改写（如由 translate 合成的文本）：回退旧管线。
                    applied = false;
                    return true;
                }
                any = true;
            }
            if (!any && replacement.Length > 0)
            {
                applied = false;
                return true;
            }
            for (int i = 0; i < clones.Length; i++)
            {
                if (!JToken.DeepEquals(clones[i], entries[i]))
                {
                    entries[i] = clones[i];
                }
            }
            applied = true;
            return true;
        }

        private static int GetLengthOfClone(JToken token)
            => (WrittenBookBookJsonCodec.GetEntryPlainText(token) ?? string.Empty).Length;

        private static bool TryApplyStyleRevision(JArray entries, WrittenBookRevision revision, out bool applied, out string error)
        {
            applied = false;
            error = null;
            int[] starts = MeasureEntries(entries, out _, out int[] lengths);
            if (revision.Start < 0)
            {
                error = "修订锚点超出页面文本范围";
                return false;
            }
            int index = ResolveAnchorEntryIndex(starts, lengths, revision.Start, revision.Length);
            JObject target = EnsureEntryObject(entries, index);
            if (target is null)
            {
                return true;
            }
            if (!WrittenBookComponentStyleJson.TryParseColor(revision.NewColor ?? "#FF000000", out System.Windows.Media.Color color))
            {
                color = System.Windows.Media.Colors.Black;
            }
            WrittenBookComponentStyleJson.Apply(target, revision.NewBold, revision.NewItalic, revision.NewUnderlined,
                revision.NewStrikethrough, revision.NewObfuscated, color);
            applied = true;
            return true;
        }

        private static JObject EnsureEntryObject(JArray entries, int index)
        {
            JToken entry = entries[index];
            if (entry is JObject obj)
            {
                return obj;
            }
            if (entry is JValue value && value.Type == JTokenType.String)
            {
                JObject created = new() { ["text"] = value.Value<string>() ?? string.Empty };
                entries[index] = created;
                return created;
            }
            return null;
        }

        private static bool TryApplyEventRevision(JArray entries, WrittenBookRevision revision, WrittenBookVersionProfile profile, out bool applied, out string error)
        {
            applied = false;
            error = null;
            int[] starts = MeasureEntries(entries, out _, out int[] lengths);
            if (revision.Start < 0)
            {
                error = "修订锚点超出页面文本范围";
                return false;
            }
            int index = ResolveAnchorEntryIndex(starts, lengths, revision.Start, revision.Length);
            JObject target = EnsureEntryObject(entries, index);
            if (target is null)
            {
                return true;
            }
            RemoveProperty(target, "click_event");
            RemoveProperty(target, "clickEvent");
            RemoveProperty(target, "hover_event");
            RemoveProperty(target, "hoverEvent");
            RemoveProperty(target, "insertion");
            bool modern = profile is null || profile.UsesStructuredTextPages;
            if (revision.NewHasClickEvent && !string.IsNullOrWhiteSpace(revision.NewClickEventActionItem))
            {
                string action = WrittenBookTextActionCatalog.NormalizeClickAction(revision.NewClickEventActionItem);
                string value = revision.NewClickEventValue ?? string.Empty;
                if (action.Length > 0)
                {
                    if (modern)
                    {
                        JObject click = new() { ["action"] = action };
                        switch (action)
                        {
                            case "run_command":
                            case "suggest_command":
                                click["command"] = value;
                                break;
                            case "open_url":
                                click["url"] = value;
                                break;
                            case "change_page":
                                click["page"] = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pageNumber) ? pageNumber : 1;
                                break;
                            default:
                                click["value"] = value;
                                break;
                        }
                        target["click_event"] = click;
                    }
                    else
                    {
                        target["clickEvent"] = new JObject { ["action"] = action, ["value"] = value };
                    }
                }
            }
            if (revision.NewHasHoverEvent && !string.IsNullOrWhiteSpace(revision.NewHoverEventActionItem))
            {
                string action = WrittenBookTextActionCatalog.NormalizeHoverAction(revision.NewHoverEventActionItem);
                string value = revision.NewHoverEventValue ?? string.Empty;
                if (action.Length > 0)
                {
                    JObject hover = new() { ["action"] = action };
                    string field = modern ? (action == "show_text" ? "value" : "contents") : (profile is not null && profile.HoverUsesContents ? "contents" : "value");
                    if (action == "show_text")
                    {
                        hover[field] = new JObject { ["text"] = value };
                    }
                    else if (action == "show_item")
                    {
                        hover[field] = BuildPayload(value, "id", true);
                    }
                    else if (action == "show_entity")
                    {
                        hover[field] = BuildPayload(value, "type", false);
                    }
                    else
                    {
                        hover["value"] = value;
                    }
                    target[modern ? "hover_event" : "hoverEvent"] = hover;
                }
            }
            if (revision.NewHasInsertion && !string.IsNullOrEmpty(revision.NewInsertionValue))
            {
                target["insertion"] = revision.NewInsertionValue;
            }
            applied = true;
            return true;
        }

        private static JObject BuildPayload(string value, string idKey, bool withCount)
        {
            string trimmed = (value ?? string.Empty).TrimStart();
            if (trimmed.StartsWith("{", StringComparison.Ordinal))
            {
                try
                {
                    JObject parsed = JObject.Parse(trimmed);
                    if (withCount && parsed.GetValue("count", StringComparison.OrdinalIgnoreCase) is null)
                    {
                        parsed["count"] = 1;
                    }
                    return parsed;
                }
                catch (Newtonsoft.Json.JsonException)
                {
                    // 非 JSON 文本按 id/type 原样写入。
                }
            }
            JObject payload = new() { [idKey] = value ?? string.Empty };
            if (withCount)
            {
                payload["count"] = 1;
            }
            return payload;
        }

        private static void RemoveProperty(JObject obj, string name)
        {
            foreach (JProperty property in obj.Properties().Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                property.Remove();
            }
        }

        internal static bool TryRewriteEntryText(JToken entry, int start, int end, string replacement)
        {
            string oldPlain = WrittenBookBookJsonCodec.GetEntryPlainText(entry) ?? string.Empty;
            if (start < 0) start = 0;
            if (end < start) end = start;
            if (end > oldPlain.Length) end = oldPlain.Length;
            List<TextLeaf> leaves = [];
            bool unsupported = false;
            CollectLeaves(entry, leaves, ref unsupported);
            if (unsupported)
            {
                return false;
            }
            int concatLength = 0;
            foreach (TextLeaf leaf in leaves)
            {
                concatLength += leaf.Text?.Length ?? 0;
            }
            if (leaves.Count == 0)
            {
                if (oldPlain.Length != 0 || entry is not JObject obj)
                {
                    return false;
                }
                if (start == 0 && end == 0 && !string.IsNullOrEmpty(replacement))
                {
                    obj["text"] = replacement;
                }
                return true;
            }
            if (concatLength != oldPlain.Length)
            {
                return false;
            }
            // 先定位插入/替换的承载叶子：第一个覆盖 start 的叶子；start 等于总长取最后一个。
            int targetLeaf = leaves.Count - 1;
            int cursor = 0;
            for (int i = 0; i < leaves.Count; i++)
            {
                int len = leaves[i].Text?.Length ?? 0;
                if (start < cursor + len)
                {
                    targetLeaf = i;
                    break;
                }
                cursor += len;
            }
            int leafStart = 0;
            bool changed = false;
            for (int i = 0; i < leaves.Count; i++)
            {
                TextLeaf leaf = leaves[i];
                string text = leaf.Text ?? string.Empty;
                int leafEnd = leafStart + text.Length;
                string updated = text;
                if (i == targetLeaf)
                {
                    int localStart = Math.Clamp(start - leafStart, 0, text.Length);
                    int localEnd = Math.Clamp(end - leafStart, localStart, text.Length);
                    updated = text[..localStart] + replacement + text[localEnd..];
                }
                else
                {
                    int overlapStart = Math.Max(start, leafStart);
                    int overlapEnd = Math.Min(end, leafEnd);
                    if (overlapStart < overlapEnd)
                    {
                        updated = text.Remove(overlapStart - leafStart, overlapEnd - overlapStart);
                    }
                }
                if (!string.Equals(updated, text, StringComparison.Ordinal))
                {
                    leaf.Setter(updated);
                    changed = true;
                }
                leafStart = leafEnd;
            }
            return changed || (start == end && string.IsNullOrEmpty(replacement));
        }

        private static void CollectLeaves(JToken token, List<TextLeaf> leaves, ref bool unsupported)
        {
            if (token is null || token.Type == JTokenType.Null || unsupported)
            {
                return;
            }
            if (token is JValue value)
            {
                if (value.Type == JTokenType.String)
                {
                    JValue captured = value;
                    leaves.Add(new TextLeaf { Text = value.Value<string>() ?? string.Empty, Setter = text => captured.Value = text });
                }
                else
                {
                    unsupported = true;
                }
                return;
            }
            if (token is JArray array)
            {
                foreach (JToken child in array)
                {
                    CollectLeaves(child, leaves, ref unsupported);
                }
                return;
            }
            if (token is not JObject obj)
            {
                unsupported = true;
                return;
            }
            JProperty textProperty = obj.Property("text", StringComparison.OrdinalIgnoreCase);
            if (textProperty is not null)
            {
                JProperty captured = textProperty;
                string text = captured.Value.Type == JTokenType.String ? captured.Value.Value<string>() ?? string.Empty : captured.Value.ToString();
                leaves.Add(new TextLeaf { Text = text, Setter = value => captured.Value = value });
            }
            else if (obj.GetValue("translate", StringComparison.OrdinalIgnoreCase) is not null
                || obj.GetValue("score", StringComparison.OrdinalIgnoreCase) is not null
                || obj.GetValue("selector", StringComparison.OrdinalIgnoreCase) is not null
                || obj.GetValue("keybind", StringComparison.OrdinalIgnoreCase) is not null
                || obj.GetValue("nbt", StringComparison.OrdinalIgnoreCase) is not null)
            {
                unsupported = true;
                return;
            }
            if (obj.GetValue("extra", StringComparison.OrdinalIgnoreCase) is JArray extra)
            {
                foreach (JToken child in extra)
                {
                    CollectLeaves(child, leaves, ref unsupported);
                }
            }
        }
    }
}
