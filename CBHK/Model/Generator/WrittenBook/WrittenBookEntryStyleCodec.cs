using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>Entry 顶层自身的文本属性（与 JSON 组件字段一一对应，用于样式匹配与读取）。</summary>
    public readonly record struct WrittenBookEntryAttributes(bool Bold, bool Italic, bool Underlined, bool Strikethrough, bool Obfuscated, Color Color);

    /// <summary>把样式分栏的样式成员写入成书 JSON 的某一个 Entry（$.pages[i][j]），并按 Entry 顶层字段做样式匹配。</summary>
    public static class WrittenBookEntryStyleCodec
    {
        /// <summary>页面本身也显示为 Entry。仅在编辑事务的 JSON 副本上展开该页，保留开头的空字符串基底。</summary>
        internal static bool TryApplyPageStyle(JObject root, int pageIndex, WrittenBookVersionProfile schema,
            WrittenBookTextStyle style, List<WrittenBookEntryTarget> applied, out string error)
        {
            error = "该页没有可应用样式的 Entry";
            if (root.GetValue("pages", StringComparison.OrdinalIgnoreCase) is not JArray pages
                || pageIndex < 0 || pageIndex >= pages.Count) return false;

            JToken page = pages[pageIndex];
            if (!schema.UsesStructuredTextPages)
                page = WrittenBookBookJsonCodec.NormalizePageTokenForEditor(page);

            WrittenBookPageTokenParts parts = WrittenBookPageTokens.Unpack(page);
            JProperty raw = parts.RawProperty;
            JProperty filtered = parts.Wrapper?.Property("filtered", StringComparison.OrdinalIgnoreCase);
            JArray entries = AsEntries(parts.Raw);
            if (entries is null || entries.Count == 0) return false;
            JArray mirror = AsEntries(filtered?.Value);
            if (filtered is not null && mirror?.Count != entries.Count)
            {
                error = "过滤文本与原文的 Entry 无法对应";
                return false;
            }

            int start = entries.Count > 1 && entries[0].Type == JTokenType.String && entries[0].Value<string>() == "" ? 1 : 0;
            for (int index = start; index < entries.Count; index++)
            {
                if (!TryApplyStyleToEntryArray(entries, index, style, out error)
                    || (mirror is not null && !TryApplyStyleToEntryArray(mirror, index, style, out error))) return false;
                if (schema.UsesStructuredTextPages)
                    applied.Add(new(pageIndex, index, WrittenBookNodePath.EntryPath(pageIndex, index, raw is not null)));
            }

            if (raw is null) page = entries;
            else
            {
                raw.Value = entries;
                if (filtered is not null) filtered.Value = mirror;
            }
            pages[pageIndex] = schema.UsesStructuredTextPages ? page : WrittenBookBookJsonCodec.ConvertPageTokenForSchema(page, schema);
            return true;

            static JArray AsEntries(JToken token)
            {
                return token switch
                {
                    JArray array => array,
                    JObject or JValue { Type: JTokenType.String } => new JArray(token),
                    _ => null
                };
            }
        }

        public static bool TrySetEntryStyle(JObject root, int pageIndex, int entryIndex, WrittenBookTextStyle style, out string error)
        {
            error = string.Empty;
            if (root is null)
            {
                error = "成书 JSON 无效";
                return false;
            }
            if (style is null)
            {
                error = "样式为空";
                return false;
            }
            return WrittenBookEntryMirror.TryEdit(root, pageIndex, entryIndex, "样式",
                (JArray target, out string reason) => TryApplyStyleToEntryArray(target, entryIndex, style, out reason), out error);
        }

        private static bool TryApplyStyleToEntryArray(JArray entries, int entryIndex, WrittenBookTextStyle style, out string error)
        {
            error = string.Empty;
            if (entries is null || entryIndex < 0 || entryIndex >= entries.Count)
            {
                error = "该页面不是组件数组，无法应用样式";
                return false;
            }
            JToken entry = entries[entryIndex];
            JObject target;
            if (entry is JValue value && value.Type == JTokenType.String)
            {
                target = new JObject { ["text"] = value.Value<string>() ?? string.Empty };
                entries[entryIndex] = target;
            }
            else if (entry is JObject obj)
            {
                target = obj;
            }
            else
            {
                error = "该 Entry 不是文本组件，无法应用样式";
                return false;
            }
            WrittenBookComponentStyleJson.Apply(target, style);
            return true;
        }

        public static WrittenBookEntryAttributes ReadEntryStyle(JToken entry)
        {
            return WrittenBookComponentStyleJson.Read(entry);
        }

        public static bool Matches(WrittenBookTextStyle style, WrittenBookEntryAttributes attributes)
        {
            if (style is null) return false;
            return style.Bold == attributes.Bold
                && style.Italic == attributes.Italic
                && style.Underlined == attributes.Underlined
                && style.Strikethrough == attributes.Strikethrough
                && style.Obfuscated == attributes.Obfuscated
                && style.Color.R == attributes.Color.R
                && style.Color.G == attributes.Color.G
                && style.Color.B == attributes.Color.B;
        }
    }
}
