using Newtonsoft.Json.Linq;
using System;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>成书 JSON 的剪切板校验与 JSONPath 定位工具。</summary>
    public static class WrittenBookJsonPath
    {
        public static bool TryParseClipboardJson(string clipboardText, out JToken token)
        {
            token = null;
            if (string.IsNullOrWhiteSpace(clipboardText)) return false;
            try
            {
                // 严格 JSON 语法校验：注释、尾逗号、未加引号的键等都不算合法 JSON，回退为原文粘贴。
                using (System.Text.Json.JsonDocument.Parse(clipboardText))
                {
                }
                token = JToken.Parse(clipboardText);
                return true;
            }
            catch (System.Text.Json.JsonException) { return false; }
            catch (Newtonsoft.Json.JsonException) { return false; }
            catch (ArgumentException) { return false; }
        }

        /// <summary>按 mcdoc 生成的 JSONPath（$、.字段、[下标]）定位 JSON 里的对应值。</summary>
        public static JToken Resolve(JToken root, string jsonPath)
        {
            if (root is null || string.IsNullOrEmpty(jsonPath)) return null;
            int index = jsonPath[0] == '$' ? 1 : 0;
            JToken current = root;
            while (index < jsonPath.Length && current is not null)
            {
                if (jsonPath[index] == '.')
                {
                    index++;
                    int start = index;
                    while (index < jsonPath.Length && jsonPath[index] != '.' && jsonPath[index] != '[') index++;
                    string name = jsonPath.Substring(start, index - start);
                    if (current is not JObject obj || name.Length == 0) return null;
                    JProperty property = obj.Property(name, StringComparison.Ordinal)
                        ?? obj.Property(name, StringComparison.OrdinalIgnoreCase);
                    current = property?.Value;
                }
                else if (jsonPath[index] == '[')
                {
                    int end = jsonPath.IndexOf(']', index);
                    if (end < 0 || current is not JArray array
                        || !int.TryParse(jsonPath.Substring(index + 1, end - index - 1), out int itemIndex)
                        || itemIndex < 0 || itemIndex >= array.Count)
                    {
                        return null;
                    }
                    current = array[itemIndex];
                    index = end + 1;
                }
                else
                {
                    index++;
                }
            }
            return current;
        }
    }
}
