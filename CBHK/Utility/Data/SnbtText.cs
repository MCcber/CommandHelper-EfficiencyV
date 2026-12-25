using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using Newtonsoft.Json.Linq;

namespace CBHK.Utility.Data
{
    /// <summary>SNBT 字符串转义方言：基础只转义斜杠与引号；多行额外转义控制字符；成书方言丢弃回车。</summary>
    public enum SnbtEscapeMode
    {
        Basic,
        Multiline,
        Book,
    }

    /// <summary>SNBT 书写公共助手：字符串转义、键引号、不同 JSON 载体的递归转换。</summary>
    public static class SnbtText
    {
        #region 字符串转义
        public static string Escape(string text, SnbtEscapeMode mode)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            StringBuilder builder = new(text.Length + 8);
            foreach (char symbol in text)
            {
                switch (symbol)
                {
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\n':
                        builder.Append(mode == SnbtEscapeMode.Basic ? "\n" : "\\n");
                        break;
                    case '\r':
                        if (mode == SnbtEscapeMode.Multiline)
                        {
                            builder.Append("\\r");
                        }
                        break;
                    case '\t':
                        builder.Append(mode == SnbtEscapeMode.Basic ? "\t" : "\\t");
                        break;
                    default:
                        builder.Append(symbol);
                        break;
                }
            }
            return builder.ToString();
        }

        public static string Quote(string text, SnbtEscapeMode mode)
        {
            return "\"" + Escape(text, mode) + "\"";
        }

        public static string EscapeSnbt(string text, string trailingNewlineEscape = null)
        {
            string escaped = Escape(text, SnbtEscapeMode.Book);
            if (string.IsNullOrEmpty(escaped) && string.IsNullOrEmpty(trailingNewlineEscape))
            {
                return string.Empty;
            }
            return escaped + (trailingNewlineEscape ?? string.Empty);
        }

        public static string QuoteSnbtString(string value)
        {
            return "\"" + EscapeSnbt(value ?? string.Empty) + "\"";
        }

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

        /// <summary>仅允许字母、数字与 _- .+ 的裸键；其余键加引号（盔甲架名称字段沿用此口径）。</summary>
        public static string QuoteStrictKey(string key)
        {
            bool simple = key.Length > 0 && key.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.' or '+');
            return simple ? key : Quote(key, SnbtEscapeMode.Basic);
        }
        #endregion

        #region JSON → SNBT
        /// <summary>成书组件的 JSON 文本组件转 SNBT：布尔写成 true/false，键保持裸写。</summary>
        public static string FromJsonToken(JToken token)
        {
            if (token is JValue value)
            {
                if (value.Type == JTokenType.String)
                {
                    return QuoteSnbtString(value.Value<string>() ?? string.Empty);
                }
                if (value.Type == JTokenType.Boolean)
                {
                    return value.Value<bool>() ? "true" : "false";
                }
                if (value.Type == JTokenType.Integer || value.Type == JTokenType.Float)
                {
                    return Convert.ToString(value.Value, CultureInfo.InvariantCulture) ?? "0";
                }
                return QuoteSnbtString(value.ToString());
            }
            if (token is JArray array)
            {
                return "[" + string.Join(",", array.Select(FromJsonToken)) + "]";
            }
            if (token is JObject obj)
            {
                List<string> parts = [];
                foreach (JProperty property in obj.Properties())
                {
                    parts.Add(property.Name + ":" + FromJsonToken(property.Value));
                }
                return "{" + string.Join(",", parts) + "}";
            }
            return "\"\"";
        }

        /// <summary>System.Text.Json 元素的 SNBT：布尔写成 1b/0b，键按严格裸键规则加引号（盔甲架 1.21.5+ 文本组件）。</summary>
        public static string FromJsonElement(JsonElement element)
        {
            return element.ValueKind switch
            {
                JsonValueKind.String => Quote(element.GetString() ?? "", SnbtEscapeMode.Basic),
                JsonValueKind.Number => element.GetRawText(),
                JsonValueKind.True => "1b",
                JsonValueKind.False => "0b",
                JsonValueKind.Null => "\"\"",
                JsonValueKind.Array => "[" + string.Join(",", element.EnumerateArray().Select(FromJsonElement)) + "]",
                JsonValueKind.Object => "{" + string.Join(",", element.EnumerateObject().Select(p => QuoteStrictKey(p.Name) + ":" + FromJsonElement(p.Value))) + "}",
                _ => "\"\"",
            };
        }
        #endregion
    }
}
