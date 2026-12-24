using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>文本组件 JSON 的结构判定：哪些键是交互键、哪些键产生叶子文本，以及首/尾可追加换行的叶子。</summary>
    public static class WrittenBookTextComponentSchema
    {
        public static bool IsInteractiveKey(string name)
            => string.Equals(name, "clickEvent", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "click_event", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "hoverEvent", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "hover_event", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "insertion", StringComparison.OrdinalIgnoreCase);

        public static bool IsNonLeafOutputKey(JProperty property)
        {
            string name = property.Name;
            return string.Equals(name, "translate", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "selector", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "keybind", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "nbt", StringComparison.OrdinalIgnoreCase)
                || (string.Equals(name, "score", StringComparison.OrdinalIgnoreCase) && property.Value is JObject);
        }

        public static bool IsClickEventKey(string name)
            => string.Equals(name, "clickEvent", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "click_event", StringComparison.OrdinalIgnoreCase);

        public static bool IsHoverEventKey(string name)
            => string.Equals(name, "hoverEvent", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "hover_event", StringComparison.OrdinalIgnoreCase);

        public static bool IsInsertionKey(string name)
            => string.Equals(name, "insertion", StringComparison.OrdinalIgnoreCase);

        public static JToken GetEventToken(JObject obj, bool click)
        {
            if (obj is null) return null;
            return click
                ? obj.GetValue("clickEvent", StringComparison.OrdinalIgnoreCase) ?? obj.GetValue("click_event", StringComparison.OrdinalIgnoreCase)
                : obj.GetValue("hoverEvent", StringComparison.OrdinalIgnoreCase) ?? obj.GetValue("hover_event", StringComparison.OrdinalIgnoreCase);
        }

        public static bool HasStructuredText(JToken token)
        {
            bool hasInteractive = false, hasNonLeafOutput = false;
            Analyze(token, [], ref hasInteractive, ref hasNonLeafOutput);
            return hasInteractive || hasNonLeafOutput;
        }

        public static bool IsInteractive(JToken token)
        {
            bool hasInteractive = false, hasNonLeafOutput = false;
            Analyze(token, [], ref hasInteractive, ref hasNonLeafOutput);
            return hasInteractive;
        }

        public static bool HasNonLeafOutput(JToken token)
        {
            bool hasInteractive = false, hasNonLeafOutput = false;
            Analyze(token, [], ref hasInteractive, ref hasNonLeafOutput);
            return hasNonLeafOutput;
        }

        public static void Analyze(JToken token, List<JValue> leaves, ref bool hasInteractive, ref bool hasNonLeafOutput)
        {
            if (token is null || token.Type == JTokenType.Null) return;
            if (token.Type == JTokenType.String)
            {
                leaves.Add((JValue)token);
                return;
            }
            if (token is JArray array)
            {
                foreach (JToken child in array)
                {
                    Analyze(child, leaves, ref hasInteractive, ref hasNonLeafOutput);
                }
                return;
            }
            if (token is not JObject obj)
            {
                hasNonLeafOutput = true;
                return;
            }
            bool hasOwnText = false;
            foreach (JProperty property in obj.Properties())
            {
                if (IsInteractiveKey(property.Name)) hasInteractive = true;
                if (string.Equals(property.Name, "text", StringComparison.OrdinalIgnoreCase))
                {
                    hasOwnText = true;
                    if (property.Value is JValue textValue && textValue.Type == JTokenType.String) leaves.Add(textValue);
                    else hasNonLeafOutput = true;
                }
            }
            if (!hasOwnText)
            {
                foreach (JProperty property in obj.Properties())
                {
                    if (IsNonLeafOutputKey(property))
                    {
                        hasNonLeafOutput = true;
                        break;
                    }
                }
            }
            if (obj.GetValue("extra", StringComparison.OrdinalIgnoreCase) is JArray extra)
            {
                foreach (JToken child in extra)
                {
                    Analyze(child, leaves, ref hasInteractive, ref hasNonLeafOutput);
                }
            }
        }

        public static JValue FindLastTextLeaf(JToken token)
        {
            if (token is null || token.Type == JTokenType.Null) return null;
            if (token.Type == JTokenType.String) return (JValue)token;
            if (token is JArray array) return array.Count == 0 ? null : FindLastTextLeaf(array[array.Count - 1]);
            if (token is not JObject obj) return null;
            if (obj.GetValue("extra", StringComparison.OrdinalIgnoreCase) is JArray extra && extra.Count > 0)
                return FindLastTextLeaf(extra[extra.Count - 1]);
            foreach (JProperty property in obj.Properties())
            {
                if (string.Equals(property.Name, "text", StringComparison.OrdinalIgnoreCase))
                    return property.Value is JValue value && value.Type == JTokenType.String ? value : null;
            }
            return null;
        }

        public static JValue FindFirstTextLeaf(JToken token)
        {
            if (token is null || token.Type == JTokenType.Null) return null;
            if (token.Type == JTokenType.String) return (JValue)token;
            if (token is JArray array) return array.Count == 0 ? null : FindFirstTextLeaf(array[0]);
            if (token is not JObject obj) return null;
            foreach (JProperty property in obj.Properties())
            {
                if (string.Equals(property.Name, "text", StringComparison.OrdinalIgnoreCase))
                    return property.Value is JValue value && value.Type == JTokenType.String ? value : null;
                if (IsNonLeafOutputKey(property)) return null;
            }
            if (obj.GetValue("extra", StringComparison.OrdinalIgnoreCase) is JArray extra && extra.Count > 0)
                return FindFirstTextLeaf(extra[0]);
            return null;
        }
    }
}
