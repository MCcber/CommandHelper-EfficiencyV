using Newtonsoft.Json.Linq;
using System;

namespace CBHK.Model.Generator.WrittenBook
{
    internal static class WrittenBookEntryMirror
    {
        internal delegate bool Edit(JArray entries, out string error);

        internal static bool TryEdit(JObject root, int pageIndex, int entryIndex, string operation, Edit edit, out string error, string missingPageSuffix = "")
        {
            if (root.GetValue("pages", StringComparison.OrdinalIgnoreCase) is not JArray pages || pageIndex < 0 || pageIndex >= pages.Count)
            {
                error = "未找到第 " + (pageIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " 页" + missingPageSuffix;
                return false;
            }
            JToken pageToken = pages[pageIndex];
            WrittenBookPageTokenParts parts = WrittenBookPageTokens.Unpack(pageToken);
            JObject pageWrapper = parts.Wrapper;
            JProperty rawProperty = parts.RawProperty;
            pageToken = parts.Raw;
            if (pageToken is JArray entries)
            {
                return TryApply(entries, pageWrapper, entryIndex,
                    edit, out error);
            }
            // List 外的单 Entry 页（页面为单个文本组件）：该页唯一的 Entry 是 index 0，写回时与样式应用一致展开为一元数组。
            if (entryIndex != 0 || !IsSingleEntryToken(pageToken))
            {
                error = "该页面不是组件数组，无法应用" + operation;
                return false;
            }
            if (!TryApplySingleEntry(pageToken, pageWrapper,
                edit,
                out JArray expanded, out JArray expandedMirror, out error))
            {
                return false;
            }
            if (pageWrapper is null)
            {
                pages[pageIndex] = expanded;
            }
            else
            {
                rawProperty.Value = expanded;
                JProperty filteredProperty = pageWrapper.Property("filtered", StringComparison.OrdinalIgnoreCase);
                if (filteredProperty is not null) filteredProperty.Value = expandedMirror;
            }
            return true;
        }

        /// <summary>List 外的单 Entry 页的组件 token：文本组件对象或纯文本字符串。</summary>
        internal static bool IsSingleEntryToken(JToken token)
        {
            return token is JObject || (token is JValue value && value.Type == JTokenType.String);
        }

        internal static bool TryApply(JArray raw, JObject wrapper, int index, Edit edit, out string error)
        {
            JToken filtered = wrapper?.GetValue("filtered", StringComparison.OrdinalIgnoreCase);
            if (filtered == null) return edit(raw, out error);
            if (filtered is not JArray mirror || mirror.Count != raw.Count || index < 0 || index >= raw.Count)
            {
                error = "过滤文本与原文的 Entry 无法对应";
                return false;
            }
            JArray left = (JArray)raw.DeepClone();
            JArray right = (JArray)mirror.DeepClone();
            if (!edit(left, out error) || !edit(right, out error)) return false;
            raw[index] = left[index];
            mirror[index] = right[index];
            return true;
        }

        /// <summary>
        /// 对 List 外的单 Entry 页（原文为单个文本组件；带 filtered 镜像时也必须是单个文本组件）应用 index 0 的编辑。
        /// 不修改原令牌；成功时以展开后的单元素数组给出原文与镜像，供调用方写回。
        /// </summary>
        internal static bool TryApplySingleEntry(JToken rawPage, JObject wrapper, Edit edit,
            out JArray rawEntries, out JArray mirrorEntries, out string error)
        {
            rawEntries = null;
            mirrorEntries = null;
            error = string.Empty;
            if (!TryEditSingle(rawPage, edit, out JToken rawResult, out error)) return false;
            JToken filtered = wrapper?.GetValue("filtered", StringComparison.OrdinalIgnoreCase);
            JToken mirrorResult = null;
            if (filtered is not null)
            {
                if (!IsSingleEntryToken(filtered))
                {
                    error = "过滤文本与原文的 Entry 无法对应";
                    return false;
                }
                if (!TryEditSingle(filtered, edit, out mirrorResult, out error)) return false;
            }
            rawEntries = new JArray(rawResult);
            mirrorEntries = mirrorResult is null ? null : new JArray(mirrorResult);
            return true;
        }

        private static bool TryEditSingle(JToken token, Edit edit, out JToken result, out string error)
        {
            result = null;
            JArray working = new(token.DeepClone());
            if (!edit(working, out error)) return false;
            result = working[0];
            return true;
        }
    }
}
