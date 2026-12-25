using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CBHK.Utility.Common
{
    /// <summary>
    /// 命名占位符模板格式化骨架（Template Method）：
    /// 固定「扫描模板 → 定位 {name} → 解析参数 → 重建文本」的流程，子类只决定参数从哪里来、如何转字符串。
    /// 不依赖 string.Format 的参数顺序，因此译文可以自由调整占位符顺序。
    /// </summary>
    public abstract class NamedPlaceholderTemplateFormatterBase
    {
        #region Method
        public string Format(string template, IReadOnlyDictionary<string, string> arguments)
        {
            if (string.IsNullOrEmpty(template))
            {
                return template ?? string.Empty;
            }

            StringBuilder builder = new(template.Length);
            int index = 0;
            while (index < template.Length)
            {
                char current = template[index];
                if (current == '{' && index + 1 < template.Length && template[index + 1] == '{')
                {
                    // {{ 作为字面量左花括号输出
                    builder.Append('{');
                    index += 2;
                    continue;
                }
                if (current == '}' && index + 1 < template.Length && template[index + 1] == '}')
                {
                    builder.Append('}');
                    index += 2;
                    continue;
                }
                if (current == '{' && TryReadPlaceholder(template, index, out string name, out int endIndex))
                {
                    if (TryGetArgument(arguments, name, out string value))
                    {
                        builder.Append(value ?? string.Empty);
                    }
                    else
                    {
                        // 缺少命名参数时保留占位符原文，便于定位缺失参数，也不破坏其余文本
                        builder.Append(template, index, endIndex - index + 1);
                    }
                    index = endIndex + 1;
                    continue;
                }
                builder.Append(current);
                index++;
            }
            return builder.ToString();
        }

        protected abstract bool TryGetArgument(IReadOnlyDictionary<string, string> arguments, string name, out string value);

        private static bool TryReadPlaceholder(string template, int startIndex, out string name, out int endIndex)
        {
            name = null;
            endIndex = -1;
            if (startIndex < 0 || startIndex >= template.Length || template[startIndex] != '{')
            {
                return false;
            }

            int cursor = startIndex + 1;
            if (cursor >= template.Length || !IsNameStart(template[cursor]))
            {
                return false;
            }

            cursor++;
            while (cursor < template.Length && IsNamePart(template[cursor]))
            {
                cursor++;
            }
            if (cursor >= template.Length || template[cursor] != '}')
            {
                return false;
            }

            name = template.Substring(startIndex + 1, cursor - startIndex - 1);
            endIndex = cursor;
            return true;
        }

        private static bool IsNameStart(char value)
        {
            return (value >= 'a' && value <= 'z') || (value >= 'A' && value <= 'Z') || value == '_';
        }

        private static bool IsNamePart(char value)
        {
            return IsNameStart(value) || (value >= '0' && value <= '9');
        }
        #endregion
    }

    /// <summary>
    /// 拼接消息使用的命名占位符格式化器：字符串参数直接替换，数值等按 culture-invariant 转换。
    /// </summary>
    public sealed class LocalizationTemplateFormatter : NamedPlaceholderTemplateFormatterBase
    {
        #region Property
        public static LocalizationTemplateFormatter Instance { get; } = new();
        #endregion

        #region Method
        protected override bool TryGetArgument(IReadOnlyDictionary<string, string> arguments, string name, out string value)
        {
            value = null;
            return arguments is not null && arguments.TryGetValue(name, out value);
        }

        public string Format(string template, params (string Name, object Value)[] arguments)
        {
            return Format(template, CreateArguments(arguments));
        }

        /// <summary>把命名参数元组转换为 culture-invariant 字符串字典。</summary>
        public static Dictionary<string, string> CreateArguments(params (string Name, object Value)[] arguments)
        {
            Dictionary<string, string> result = new(StringComparer.Ordinal);
            if (arguments is null)
            {
                return result;
            }

            foreach (var (name, value) in arguments)
            {
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }
                result[name] = ConvertToInvariantString(value);
            }
            return result;
        }

        public static string ConvertToInvariantString(object value)
        {
            return value switch
            {
                null => string.Empty,
                string text => text,
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString() ?? string.Empty
            };
        }
        #endregion
    }
}
