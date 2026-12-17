using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Text;

namespace CBHK.Utility.Data
{
    /// <summary>SNBT 文本里的一个顶层键值对。值保持原始文本，类型后缀（<c>1b</c>、<c>1.0f</c>）原样不动。</summary>
    public readonly record struct SnbtEntry(string Key, string ValueText);

    /// <summary>
    /// 文本级的 SNBT 对象编辑：拆顶层键值对、读一个键、增删一个键。
    /// <para>
    /// 为什么不用 JSON 库：物品数据是 SNBT，<c>Count:1b</c>、<c>1.0f</c>、裸键、单引号字符串都不合法 JSON。
    /// 转成 JSON 再转回去，字节与长整型的类型后缀会丢——NBT 里那是两种不同的数据类型，游戏会认错。
    /// 所以这里只做"按位置切文本"：值一律原样保留，改的只有键的增删。
    /// </para>
    /// <para>
    /// 只认顶层：嵌套的 <c>{}</c> 与 <c>[]</c> 靠括号深度跳过，字符串里的逗号、冒号、括号靠引号状态跳过。
    /// 解析不了（不是 <c>{...}</c>）时一律返回 false，调用方保持原文不动。
    /// </para>
    /// </summary>
    public static class SnbtEditor
    {
        /// <summary>拆出顶层键值对。</summary>
        public static bool TryParseObject(string text, out ImmutableArray<SnbtEntry> entries)
        {
            entries = ImmutableArray<SnbtEntry>.Empty;
            if (text is null)
            {
                return false;
            }

            string trimmed = text.Trim();
            if (trimmed.Length < 2 || trimmed[0] != '{' || trimmed[^1] != '}')
            {
                return false;
            }

            string inner = trimmed[1..^1];
            List<SnbtEntry> result = [];
            int depth = 0;
            int start = 0;
            char quote = '\0';

            for (int index = 0; index <= inner.Length; index++)
            {
                // 末尾补一个分隔符收尾，省掉循环外的重复代码
                char symbol = index < inner.Length ? inner[index] : ',';

                if (quote != '\0')
                {
                    if (symbol == '\\')
                    {
                        index++;
                        continue;
                    }
                    if (symbol == quote)
                    {
                        quote = '\0';
                    }
                    continue;
                }

                switch (symbol)
                {
                    case '"':
                    case '\'':
                        quote = symbol;
                        break;
                    case '{':
                    case '[':
                        depth++;
                        break;
                    case '}':
                    case ']':
                        depth--;
                        break;
                    case ',' when depth == 0:
                        AddEntry(inner[start..index], result);
                        start = index + 1;
                        break;
                }
            }

            entries = [.. result];
            return true;
        }

        /// <summary>读一个键的值文本；没有返回 false。</summary>
        public static bool TryGet(string text, string key, out string valueText)
        {
            valueText = null;
            if (string.IsNullOrEmpty(key) || !TryParseObject(text, out ImmutableArray<SnbtEntry> entries))
            {
                return false;
            }

            foreach (SnbtEntry entry in entries)
            {
                if (entry.Key == key)
                {
                    valueText = entry.ValueText;
                    return true;
                }
            }
            return false;
        }

        /// <summary>写入一个键：已有就换值，没有就追加。文本不是对象时原样返回。</summary>
        public static string Set(string text, string key, string valueText)
        {
            if (string.IsNullOrEmpty(key))
            {
                return text;
            }

            // 空文本与空对象都算"一件还没有任何物品数据的装备"：写第一个组件是最常见的一次调用，
            // 不能因为原来那段是空串就原样返回——那样纹饰页点了"应用"什么也不会发生。
            if (string.IsNullOrWhiteSpace(text) || text.Trim() == "{}")
            {
                return FormatObject([new SnbtEntry(key, valueText)]);
            }

            if (!TryParseObject(text, out ImmutableArray<SnbtEntry> entries))
            {
                return text;
            }

            List<SnbtEntry> result = [];
            bool replaced = false;
            foreach (SnbtEntry entry in entries)
            {
                if (entry.Key == key)
                {
                    result.Add(entry with { ValueText = valueText });
                    replaced = true;
                }
                else
                {
                    result.Add(entry);
                }
            }
            if (!replaced)
            {
                result.Add(new SnbtEntry(key, valueText));
            }

            return FormatObject(result);
        }

        /// <summary>删掉一个键；没有这个键时原样返回。</summary>
        public static string Remove(string text, string key)
        {
            if (string.IsNullOrEmpty(key) || !TryParseObject(text, out ImmutableArray<SnbtEntry> entries))
            {
                return text;
            }

            List<SnbtEntry> result = [];
            foreach (SnbtEntry entry in entries)
            {
                if (entry.Key != key)
                {
                    result.Add(entry);
                }
            }

            return result.Count == entries.Length ? text : FormatObject(result);
        }

        /// <summary>把键值对拼回 <c>{k:v,k:v}</c>。空表给空串——调用方据此决定写不写这一段。</summary>
        public static string FormatObject(IReadOnlyList<SnbtEntry> entries)
        {
            if (entries is null || entries.Count == 0)
            {
                return "";
            }

            StringBuilder builder = new();
            builder.Append('{');
            for (int index = 0; index < entries.Count; index++)
            {
                if (index > 0)
                {
                    builder.Append(',');
                }
                builder.Append(QuoteKey(entries[index].Key)).Append(':').Append(entries[index].ValueText);
            }
            return builder.Append('}').ToString();
        }

        /// <summary>
        /// 键名该不该加引号。NBT 的不带引号键在第一个冒号处就结束，所以 <c>minecraft:trim</c>
        /// 这种带命名空间的键不加引号会被读成"键 minecraft、值 trim:{…}"，整条数据当场坏掉。
        /// 空字符串、含分隔符或空白的键同样要加引号。
        /// </summary>
        public static string QuoteKey(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return "\"\"";
            }

            bool needQuote = false;
            foreach (char symbol in key)
            {
                if (symbol is ':' or '{' or '}' or '[' or ']' or ',' or '"' or '\'' or '\\' || char.IsWhiteSpace(symbol))
                {
                    needQuote = true;
                    break;
                }
            }
            return needQuote ? "\"" + key.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"" : key;
        }

        /// <summary>去掉键或字符串两端的引号。</summary>
        public static string Unquote(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length < 2)
            {
                return text ?? "";
            }

            char first = text[0];
            if ((first == '"' || first == '\'') && text[^1] == first)
            {
                return text[1..^1];
            }
            return text;
        }

        private static void AddEntry(string part, List<SnbtEntry> result)
        {
            string entry = part.Trim();
            if (entry.Length == 0)
            {
                return;
            }

            int colon = IndexOfTopLevelColon(entry);
            if (colon <= 0)
            {
                return;
            }

            string key = Unquote(entry[..colon].Trim());
            if (key.Length == 0)
            {
                return;
            }

            result.Add(new SnbtEntry(key, entry[(colon + 1)..].Trim()));
        }

        private static int IndexOfTopLevelColon(string entry)
        {
            int depth = 0;
            char quote = '\0';

            for (int index = 0; index < entry.Length; index++)
            {
                char symbol = entry[index];

                if (quote != '\0')
                {
                    if (symbol == '\\')
                    {
                        index++;
                        continue;
                    }
                    if (symbol == quote)
                    {
                        quote = '\0';
                    }
                    continue;
                }

                switch (symbol)
                {
                    case '"':
                    case '\'':
                        quote = symbol;
                        break;
                    case '{':
                    case '[':
                        depth++;
                        break;
                    case '}':
                    case ']':
                        depth--;
                        break;
                    case ':' when depth == 0:
                        return index;
                }
            }
            return -1;
        }
    }
}
