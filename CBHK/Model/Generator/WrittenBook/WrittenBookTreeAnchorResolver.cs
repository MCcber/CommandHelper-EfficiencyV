using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>成书树文本节点批注锚点解析结果（相对整页平面文本的区间）。</summary>
    public readonly record struct WrittenBookTreeAnchorResult(bool Success, int Start, int End, string SelectedText, string Error);

    /// <summary>把成书树中的 Entry 节点与其内部文本节点解析为页内平面文本区间，不依赖界面控件。</summary>
    public static class WrittenBookTreeAnchorResolver
    {
        private const string NoCommentTextError = "所选节点没有可添加批注的文字";
        private const string ModelMismatchError = "所选节点文字与当前页面模型不一致，无法新建批注";

        /// <summary>解析 Entry 内文本节点的批注区间；selectionProvider 接收节点纯文本并返回相对该文本的选区（无选区返回长度 0）。</summary>
        public static WrittenBookTreeAnchorResult Resolve(string jsonText, string pageText, int pageIndex, int entryIndex, string entryPath, string nodePath, Func<string, (int Start, int Length)> selectionProvider = null)
        {
            if (pageText is null) return Fail(NoCommentTextError);
            JObject root;
            try
            {
                root = JToken.Parse(jsonText ?? string.Empty) as JObject;
            }
            catch (Newtonsoft.Json.JsonException)
            {
                return Fail("成书 JSON 解析失败，无法新建批注");
            }
            if (root is null || root.GetValue("pages", StringComparison.OrdinalIgnoreCase) is not JArray pageArray || pageIndex < 0 || pageIndex >= pageArray.Count)
            {
                return Fail("所选节点没有对应的成书页面数据");
            }
            JToken rawPage = pageArray[pageIndex];
            if (rawPage is JObject filtered && filtered.GetValue("raw", StringComparison.OrdinalIgnoreCase) is JToken rawToken)
            {
                rawPage = rawToken;
            }
            if (rawPage is not JArray entries || entryIndex < 0 || entryIndex >= entries.Count)
            {
                return Fail("所选节点没有对应的 Entry 文本");
            }
            int entryOffset = 0;
            for (int i = 0; i < entryIndex; i++)
            {
                entryOffset += WrittenBookBookJsonCodec.GetEntryPlainText(entries[i]).Length;
            }
            JToken entryToken = entries[entryIndex];
            string entryText = WrittenBookBookJsonCodec.GetEntryPlainText(entryToken);
            if (string.IsNullOrEmpty(entryText)) return Fail(NoCommentTextError);
            if (entryOffset + entryText.Length > pageText.Length || !string.Equals(pageText.Substring(entryOffset, entryText.Length), entryText, StringComparison.Ordinal))
            {
                int found = pageText.IndexOf(entryText, StringComparison.Ordinal);
                if (found < 0) return Fail(ModelMismatchError);
                entryOffset = found;
            }
            string resolvedEntryPath = entryPath ?? string.Empty;
            string resolvedNodePath = nodePath ?? string.Empty;
            string relativePath = string.Empty;
            if (!string.Equals(resolvedNodePath, resolvedEntryPath, StringComparison.Ordinal))
            {
                if (!resolvedNodePath.StartsWith(resolvedEntryPath, StringComparison.Ordinal)) return Fail(ModelMismatchError);
                relativePath = resolvedNodePath.Substring(resolvedEntryPath.Length);
            }
            if (!TryResolveComponentTextOffset(entryToken, relativePath, out int componentOffset, out string nodeText) || string.IsNullOrEmpty(nodeText))
            {
                return Fail(NoCommentTextError);
            }
            if (componentOffset < 0 || componentOffset + nodeText.Length > entryText.Length
                || !string.Equals(entryText.Substring(componentOffset, nodeText.Length), nodeText, StringComparison.Ordinal))
            {
                return Fail(ModelMismatchError);
            }
            int selectionStart = 0;
            int selectionLength = 0;
            if (selectionProvider is not null)
            {
                (int providedStart, int providedLength) = selectionProvider(nodeText);
                if (providedLength > 0)
                {
                    selectionStart = Math.Clamp(providedStart, 0, nodeText.Length);
                    selectionLength = Math.Min(providedLength, nodeText.Length - selectionStart);
                }
            }
            if (selectionLength <= 0)
            {
                selectionStart = 0;
                selectionLength = nodeText.Length;
            }
            int start = Math.Clamp(entryOffset + componentOffset + selectionStart, 0, pageText.Length);
            int end = Math.Clamp(start + selectionLength, start, pageText.Length);
            string selectedText = nodeText.Substring(selectionStart, selectionLength);
            if (end <= start || string.IsNullOrEmpty(selectedText)) return Fail(NoCommentTextError);
            return new WrittenBookTreeAnchorResult(true, start, end, selectedText, null);
        }

        private static WrittenBookTreeAnchorResult Fail(string error) => new(false, 0, 0, null, error);

        /// <summary>按 .字段 / [下标] 路径在 Entry 的 JSON 中定位文本节点，并算出它相对 Entry 纯文本起点的偏移。</summary>
        internal static bool TryResolveComponentTextOffset(JToken entryToken, string relativePath, out int offset, out string nodeText)
        {
            offset = 0;
            nodeText = null;
            if (entryToken is null) return false;
            if (string.IsNullOrEmpty(relativePath))
            {
                offset = 0;
                nodeText = WrittenBookBookJsonCodec.GetEntryPlainText(entryToken);
                return true;
            }
            List<(bool IsIndex, string Name, int Index)> segments = ParseRelativeJsonPath(relativePath);
            if (segments is null || segments.Count == 0) return false;
            JToken current = entryToken;
            int accumulated = 0;
            for (int i = 0; i < segments.Count; i++)
            {
                bool isLast = i == segments.Count - 1;
                if (segments[i].IsIndex)
                {
                    if (current is not JArray array || segments[i].Index < 0 || segments[i].Index >= array.Count) return false;
                    for (int j = 0; j < segments[i].Index; j++) accumulated += WrittenBookBookJsonCodec.GetEntryPlainText(array[j]).Length;
                    current = array[segments[i].Index];
                    if (isLast)
                    {
                        offset = accumulated;
                        nodeText = WrittenBookBookJsonCodec.GetEntryPlainText(current);
                        return true;
                    }
                    continue;
                }
                if (current is not JObject obj) return false;
                string name = segments[i].Name;
                if (string.Equals(name, "text", StringComparison.OrdinalIgnoreCase))
                {
                    JToken value = obj.GetValue(name, StringComparison.OrdinalIgnoreCase);
                    if (value is not JValue { Type: JTokenType.String } stringValue) return false;
                    offset = accumulated;
                    nodeText = (string)stringValue;
                    return isLast;
                }
                if (string.Equals(name, "extra", StringComparison.OrdinalIgnoreCase))
                {
                    if (obj.GetValue(name, StringComparison.OrdinalIgnoreCase) is not JArray extra) return false;
                    // extra 子项紧跟在入口自身文字之后：先累加去掉 extra 后入口的纯文本长度。
                    JObject shallow = obj.DeepClone() as JObject;
                    JProperty extraProperty = shallow?.Properties().FirstOrDefault(property => string.Equals(property.Name, "extra", StringComparison.OrdinalIgnoreCase));
                    if (shallow is null || extraProperty is null) return false;
                    extraProperty.Remove();
                    accumulated += WrittenBookBookJsonCodec.GetEntryPlainText(shallow).Length;
                    current = extra;
                    if (isLast)
                    {
                        offset = accumulated;
                        nodeText = WrittenBookBookJsonCodec.GetEntryPlainText(current);
                        return true;
                    }
                    continue;
                }
                return false;
            }
            return false;
        }

        private static List<(bool IsIndex, string Name, int Index)> ParseRelativeJsonPath(string relativePath)
        {
            List<(bool IsIndex, string Name, int Index)> segments = new();
            int position = 0;
            while (position < relativePath.Length)
            {
                char marker = relativePath[position];
                if (marker == '.')
                {
                    int start = position + 1;
                    int end = start;
                    while (end < relativePath.Length && relativePath[end] != '.' && relativePath[end] != '[') end++;
                    if (end <= start) return null;
                    segments.Add((false, relativePath.Substring(start, end - start), -1));
                    position = end;
                }
                else if (marker == '[')
                {
                    int close = relativePath.IndexOf(']', position + 1);
                    if (close < 0 || !int.TryParse(relativePath.Substring(position + 1, close - position - 1), out int index)) return null;
                    segments.Add((true, string.Empty, index));
                    position = close + 1;
                }
                else
                {
                    return null;
                }
            }
            return segments;
        }
    }
}