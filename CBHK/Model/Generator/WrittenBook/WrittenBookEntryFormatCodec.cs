using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>
    /// 格式刷的 Entry 级格式复制：只复制文字格式字段（color/bold/italic/underlined/strikethrough/obfuscated），
    /// 以及 extra/with/separator 内嵌子组件按位置对齐的格式；不复制事件、insertion 或其它自定义字段，
    /// 目标 Entry 的文本内容与非格式字段原样保留。只改 Entry 的格式字段，不新增、不拆分、不重排 Entry。
    /// </summary>
    public static class WrittenBookEntryFormatCodec
    {
        // 文字格式字段：这些键（大小写不敏感）才会从源 Entry 复制到目标 Entry。
        private static readonly HashSet<string> FormatKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "color", "bold", "italic", "underlined", "strikethrough", "obfuscated"
        };

        // 内嵌文本组件的键：保留目标的内容结构，只把源对应子组件的格式按索引/位置套到目标子组件上。
        private static readonly HashSet<string> RecursiveKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "extra", "with", "separator"
        };

        /// <summary>捕获源 Entry 的文本组件（深拷贝，后续树重载不影响）。</summary>
        public static JToken CaptureEntry(JToken entry)
        {
            return entry is null || entry.Type == JTokenType.Null ? null : entry.DeepClone();
        }

        /// <summary>把已捕获的源 Entry 格式应用到成书 JSON 的 $.pages[pageIndex][entryIndex]，并按 filtered 镜像。</summary>
        public static bool TryApply(JObject root, int pageIndex, int entryIndex, JToken source, out string error)
        {
            error = string.Empty;
            if (source is null || source.Type == JTokenType.Null)
            {
                error = "格式刷没有可用的源 Entry";
                return false;
            }
            if (root is null)
            {
                error = "成书 JSON 无效";
                return false;
            }
            return WrittenBookEntryMirror.TryEdit(root, pageIndex, entryIndex, "格式刷",
                (JArray target, out string reason) => TryApplyToEntryArray(target, entryIndex, source, out reason), out error, "，无法应用格式刷");
        }

        /// <summary>直接对单个 Entry 令牌应用已捕获的源格式，返回应用后的 Entry（文本与非格式字段保持不变）。</summary>
        private static bool TryApplyToEntry(JToken source, JToken target, out JToken result, out string error)
        {
            result = target;
            error = string.Empty;
            if (source is null || source.Type == JTokenType.Null)
            {
                error = "格式刷没有可用的源 Entry";
                return false;
            }
            if (!WrittenBookEntryMirror.IsSingleEntryToken(target))
            {
                error = "该 Entry 不是文本组件，无法应用格式刷";
                return false;
            }
            if (!WrittenBookEntryMirror.IsSingleEntryToken(source))
            {
                error = "源 Entry 不是文本组件，无法应用格式刷";
                return false;
            }
            result = ApplyComponentFormat(source, target.DeepClone());
            return true;
        }

        private static bool TryApplyToEntryArray(JArray entries, int entryIndex, JToken source, out string error)
        {
            error = string.Empty;
            if (entries is null || entryIndex < 0 || entryIndex >= entries.Count)
            {
                error = "该页面不是组件数组，无法应用格式刷";
                return false;
            }
            if (!TryApplyToEntry(source, entries[entryIndex], out JToken result, out error))
            {
                return false;
            }
            entries[entryIndex] = result;
            return true;
        }

        /// <summary>
        /// 以目标组件的文本内容与非格式字段为底，只套用源组件的文字格式字段：
        /// 先清空目标旧格式，再复制源同类字段；extra/with/separator 保留目标文本结构并按位置递归套用源子组件格式。
        /// </summary>
        private static JToken ApplyComponentFormat(JToken source, JToken target)
        {
            JObject sourceObject = source as JObject;
            if (target is JValue targetValue && targetValue.Type == JTokenType.String)
            {
                string text = targetValue.Value<string>() ?? string.Empty;
                if (sourceObject is null || !HasFormatProperties(sourceObject))
                {
                    return new JValue(text);
                }
                JObject promoted = new() { ["text"] = text };
                ApplyFormatFields(sourceObject, promoted);
                return ReduceIfPlain(promoted);
            }
            if (target is not JObject targetObject)
            {
                return target?.DeepClone() ?? JValue.CreateNull();
            }
            foreach (string name in targetObject.Properties().Select(property => property.Name).ToList())
            {
                if (FormatKeys.Contains(name))
                {
                    targetObject.Remove(name);
                }
            }
            if (sourceObject is not null)
            {
                ApplyFormatFields(sourceObject, targetObject);
            }
            // 目标的 extra/with/separator 是目标的文本内容，不能换成源的文本；
            // 对齐位置的子组件只继承源对应子组件的格式。
            foreach (JProperty targetProperty in targetObject.Properties().Where(property => RecursiveKeys.Contains(property.Name)).ToList())
            {
                JToken sourceContainer = GetProperty(sourceObject, targetProperty.Name);
                if (targetProperty.Value is JArray targetArray)
                {
                    JArray sourceArray = sourceContainer as JArray;
                    for (int i = 0; i < targetArray.Count; i++)
                    {
                        JToken sourceChild = sourceArray is not null && i < sourceArray.Count ? sourceArray[i] : null;
                        targetArray[i] = ApplyComponentFormat(sourceChild, targetArray[i]);
                    }
                }
                else
                {
                    targetProperty.Value = ApplyComponentFormat(sourceContainer, targetProperty.Value);
                }
            }
            return ReduceIfPlain(targetObject);
        }

        private static bool HasFormatProperties(JObject source)
        {
            return source.Properties().Any(property => FormatKeys.Contains(property.Name));
        }

        private static void ApplyFormatFields(JObject source, JObject target)
        {
            foreach (JProperty property in source.Properties())
            {
                if (!FormatKeys.Contains(property.Name))
                {
                    continue;
                }
                SetProperty(target, property.Name, property.Value.DeepClone());
            }
        }

        private static JToken GetProperty(JObject source, string name)
        {
            return source?.Properties().FirstOrDefault(property => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))?.Value;
        }

        private static void SetProperty(JObject target, string name, JToken value)
        {
            foreach (string existing in target.Properties().Where(property => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)).Select(property => property.Name).ToList())
            {
                target.Remove(existing);
            }
            target[name] = value;
        }

        private static JToken ReduceIfPlain(JObject target)
        {
            if (target.Count == 1 && target.Properties().First() is JProperty only
                && string.Equals(only.Name, "text", StringComparison.OrdinalIgnoreCase)
                && only.Value is JValue value && value.Type == JTokenType.String)
            {
                return new JValue(value.Value<string>() ?? string.Empty);
            }
            return target;
        }
    }
}
