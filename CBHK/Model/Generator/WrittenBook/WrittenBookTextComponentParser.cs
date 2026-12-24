using CBHK.CustomControl.TextElement;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    internal static class WrittenBookTextComponentParser
    {
        private static readonly Dictionary<string, Color> NamedColors = new(StringComparer.OrdinalIgnoreCase)
        {
            ["black"] = Color.FromRgb(0, 0, 0),
            ["dark_blue"] = Color.FromRgb(0, 0, 170),
            ["dark_green"] = Color.FromRgb(0, 170, 0),
            ["dark_aqua"] = Color.FromRgb(0, 170, 170),
            ["dark_red"] = Color.FromRgb(170, 0, 0),
            ["dark_purple"] = Color.FromRgb(170, 0, 170),
            ["gold"] = Color.FromRgb(255, 170, 0),
            ["gray"] = Color.FromRgb(170, 170, 170),
            ["dark_gray"] = Color.FromRgb(85, 85, 85),
            ["blue"] = Color.FromRgb(85, 85, 255),
            ["green"] = Color.FromRgb(85, 255, 85),
            ["aqua"] = Color.FromRgb(85, 255, 255),
            ["red"] = Color.FromRgb(255, 85, 85),
            ["light_purple"] = Color.FromRgb(255, 85, 255),
            ["yellow"] = Color.FromRgb(255, 255, 85),
            ["white"] = Color.FromRgb(255, 255, 255)
        };

        private sealed class TextStyle
        {
            public Color Color { get; set; } = Colors.Black;
            public bool Bold { get; set; }
            public bool Italic { get; set; }
            public bool Underline { get; set; }
            public bool Strike { get; set; }
            public bool Obfuscated { get; set; }
            public string Insertion { get; set; }
            public TextClick Click { get; set; }
            public TextHover Hover { get; set; }

            public TextStyle Clone()
            {
                return new()
                {
                    Color = Color,
                    Bold = Bold,
                    Italic = Italic,
                    Underline = Underline,
                    Strike = Strike,
                    Obfuscated = Obfuscated,
                    Insertion = Insertion,
                    Click = Click,
                    Hover = Hover
                };
            }
        }

        private sealed class TextClick
        {
            public string Action { get; set; } = string.Empty;
            public string DisplayAction { get; set; } = "运行命令";
            public string Value { get; set; } = string.Empty;
        }

        private sealed class TextHover
        {
            public string Action { get; set; } = string.Empty;
            public string DisplayAction { get; set; } = "显示文本";
            public string Value { get; set; } = string.Empty;
        }

        private sealed class ParagraphBuilder
        {
            private readonly List<WrittenBookRunSnapshot> runs = [];
            private bool pendingParagraph;

            public List<WrittenBookParagraphSnapshot> Paragraphs { get; } = [];

            public void AppendText(string text, TextStyle style)
            {
                if (string.IsNullOrEmpty(text))
                {
                    return;
                }
                StringBuilder segment = new();
                foreach (char ch in text)
                {
                    if (ch == '\r')
                    {
                        continue;
                    }
                    if (ch == '\n')
                    {
                        Flush(segment, style);
                        EndParagraph();
                        pendingParagraph = true;
                    }
                    else
                    {
                        segment.Append(ch);
                        pendingParagraph = false;
                    }
                }
                Flush(segment, style);
                if (segment.Length > 0)
                {
                    pendingParagraph = false;
                }
            }

            private void Flush(StringBuilder segment, TextStyle style)
            {
                if (segment.Length == 0)
                {
                    return;
                }
                runs.Add(CreateRun(segment.ToString(), style));
                segment.Clear();
            }

            private void EndParagraph()
            {
                if (runs.Count == 0)
                {
                    runs.Add(CreateRun(string.Empty, new TextStyle()));
                }
                Paragraphs.Add(new WrittenBookParagraphSnapshot { Runs = runs.ToList() });
                runs.Clear();
            }

            public List<WrittenBookParagraphSnapshot> Complete()
            {
                if (runs.Count > 0 || pendingParagraph || Paragraphs.Count == 0)
                {
                    EndParagraph();
                }
                return Paragraphs;
            }
        }

        internal static WrittenBookBookJsonParseResult Parse(string json, string versionText, IReadOnlyList<WrittenBookPage> existingPages = null)
        {
            WrittenBookBookJsonParseResult result = new();
            string effectiveVersion = string.IsNullOrWhiteSpace(versionText) ? "26.3" : versionText;
            WrittenBookVersionProfile profile = WrittenBookVersionProfile.Parse(effectiveVersion);
            JToken parsed;
            try
            {
                parsed = JToken.Parse(json ?? string.Empty);
            }
            catch (JsonException ex)
            {
                result.Warnings.Add("JSON 解析失败：" + ex.Message);
                result.IsValid = false;
                return result;
            }
            if (parsed is not JObject root)
            {
                result.Warnings.Add("成书 JSON 根节点必须是对象");
                result.IsValid = false;
                return result;
            }
            result.IsValid = true;
            result.Root = root;
            result.TitlePlain = WrittenBookCommandBuilder.ExtractBookPlainField(root, "title");
            result.AuthorPlain = WrittenBookCommandBuilder.ExtractBookPlainField(root, "author");
            JToken pagesToken = root.GetValue("pages", StringComparison.OrdinalIgnoreCase);
            JArray pageArray = pagesToken as JArray;
            result.HasPagesArray = pageArray is not null;
            // 只有页数与模型页序一致时才信任模型页序；手工输入导致页数变化时按引用/唯一内容匹配身份。
            bool pageOrderSupplied = existingPages is not null && pageArray is not null && pageArray.Count > 0
                && pageArray.Count == existingPages.Count;
            result.PageOrderSupplied = pageOrderSupplied;
            if (pagesToken is not null && pageArray is null)
            {
                result.Warnings.Add("pages 字段不是数组，已按空页处理");
            }
            if (pageArray is null || pageArray.Count == 0)
            {
                Guid id = pageOrderSupplied && existingPages.Count > 0 ? existingPages[0].Id : Guid.NewGuid();
                EnabledFlowDocument emptyDocument = WrittenBookDocumentCodec.CreateEmptyDocument();
                ApplyDocumentDefaults(emptyDocument);
                result.MutablePages.Add(new WrittenBookPage { Id = id, Document = emptyDocument });
                return result;
            }
            for (int i = 0; i < pageArray.Count; i++)
            {
                Guid id = pageOrderSupplied ? existingPages[i].Id : Guid.NewGuid();
                JToken itemToken = pageArray[i];
                result.SetPageIndex(id, itemToken.DeepClone(), null);
                JToken raw = itemToken;
                if (itemToken is JObject filteredObject && filteredObject.GetValue("raw", StringComparison.OrdinalIgnoreCase) is JToken rawToken)
                {
                    raw = rawToken;
                }
                ParagraphBuilder builder = new();
                ParsePageToken(raw, profile, builder, result.Warnings, i + 1);
                List<WrittenBookParagraphSnapshot> paragraphs = builder.Complete();
                EnabledFlowDocument document = WrittenBookDocumentCodec.BuildDocument(paragraphs);
                ApplyDocumentDefaults(document);
                result.MutablePages.Add(new WrittenBookPage { Id = id, Document = document });
                result.SetPageIndex(id, result.PageTokens[id], WrittenBookJsonSchemaConverter.ComputeModelSignature(WrittenBookDocumentCodec.Flatten(document)));
            }
            return result;
        }

        /// <summary>按与页面解析一致的规则，取单个页内 Entry 实际写出的纯文字。</summary>
        internal static string GetEntryPlainText(JToken entryToken)
        {
            ParagraphBuilder builder = new();
            ParseTextToken(entryToken, new TextStyle(), builder, new List<string>());
            return WrittenBookSnapshotText.GetFlatText(builder.Complete());
        }

        private static void ParsePageToken(JToken raw, WrittenBookVersionProfile profile, ParagraphBuilder builder, List<string> warnings, int pageNumber)
        {
            if (raw is null || raw.Type == JTokenType.Null)
            {
                return;
            }
            if (raw is JValue value)
            {
                string text = value.Value<string>() ?? value.ToString();
                if (profile.UsesStructuredTextPages)
                {
                    builder.AppendText(text ?? string.Empty, new TextStyle());
                    return;
                }
                JToken legacyComponent = TryParseLegacyComponentToken(text);
                if (legacyComponent is not null)
                {
                    ParseTextToken(legacyComponent, new TextStyle(), builder, warnings);
                    return;
                }
                if (!string.IsNullOrWhiteSpace(text) && (text.TrimStart().StartsWith("{", StringComparison.Ordinal) || text.TrimStart().StartsWith("[", StringComparison.Ordinal)))
                {
                    warnings.Add("第 " + pageNumber + " 页不是合法的 JSON 文本组件，已按纯文本显示");
                }
                builder.AppendText(text ?? string.Empty, new TextStyle());
                return;
            }
            if (raw is JObject || raw is JArray)
            {
                ParseTextToken(raw, new TextStyle(), builder, warnings);
            }
        }

        internal static JToken TryParseLegacyComponentToken(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }
            string trimmed = text.TrimStart();
            if (trimmed.Length == 0 || (trimmed[0] != '{' && trimmed[0] != '[' && trimmed[0] != '"'))
            {
                return null;
            }
            try
            {
                JToken token = JToken.Parse(text);
                if (token is JObject || token is JArray || token.Type == JTokenType.String)
                {
                    return token;
                }
            }
            catch (JsonException)
            {
            }
            return null;
        }

        private static void ParseTextToken(JToken token, TextStyle inherited, ParagraphBuilder builder, List<string> warnings)
        {
            if (token is null || token.Type == JTokenType.Null)
            {
                return;
            }
            if (token.Type == JTokenType.String)
            {
                builder.AppendText(token.Value<string>() ?? string.Empty, inherited);
                return;
            }
            if (token is JArray array)
            {
                foreach (JToken child in array)
                {
                    ParseTextToken(child, inherited, builder, warnings);
                }
                return;
            }
            if (token is not JObject obj)
            {
                builder.AppendText(token.ToString(), inherited);
                return;
            }

            TextStyle style = inherited.Clone();
            ApplyStyleFields(obj, style, warnings);
            bool emitted = false;
            if (obj.GetValue("text", StringComparison.OrdinalIgnoreCase) is JToken textToken)
            {
                builder.AppendText(textToken.Type == JTokenType.String ? textToken.Value<string>() ?? string.Empty : textToken.ToString(), style);
                emitted = true;
            }
            else if (obj.GetValue("translate", StringComparison.OrdinalIgnoreCase) is JToken translateToken)
            {
                string key = translateToken.Type == JTokenType.String ? translateToken.Value<string>() ?? string.Empty : translateToken.ToString();
                string fallback = obj.GetValue("fallback", StringComparison.OrdinalIgnoreCase)?.Value<string>();
                string template = fallback ?? key;
                string formatted = template;
                JArray withArgs = obj.GetValue("with", StringComparison.OrdinalIgnoreCase) as JArray;
                if (withArgs is not null)
                {
                    bool usedPlaceholder = false;
                    for (int i = 0; i < withArgs.Count; i++)
                    {
                        string argText = PlainTextOfComponent(withArgs[i]);
                        string indexed = "%" + (i + 1).ToString(CultureInfo.InvariantCulture) + "$s";
                        if (formatted.Contains(indexed, StringComparison.Ordinal))
                        {
                            formatted = formatted.Replace(indexed, argText, StringComparison.Ordinal);
                            usedPlaceholder = true;
                        }
                    }
                    for (int i = 0; i < withArgs.Count && formatted.Contains("%s", StringComparison.Ordinal); i++)
                    {
                        string argText = PlainTextOfComponent(withArgs[i]);
                        int at = formatted.IndexOf("%s", StringComparison.Ordinal);
                        formatted = formatted.Remove(at, 2).Insert(at, argText);
                        usedPlaceholder = true;
                    }
                    if (!usedPlaceholder && withArgs.Count > 0)
                    {
                        formatted = formatted + " " + string.Join(" ", withArgs.Select(PlainTextOfComponent));
                    }
                }
                warnings.Add("translate 文本已按 fallback/翻译键显示：" + key);
                builder.AppendText(formatted, style);
                emitted = true;
            }
            else if (obj.GetValue("score", StringComparison.OrdinalIgnoreCase) is JObject scoreObject)
            {
                string name = scoreObject.GetValue("name", StringComparison.OrdinalIgnoreCase)?.ToString() ?? "?";
                string objective = scoreObject.GetValue("objective", StringComparison.OrdinalIgnoreCase)?.ToString() ?? "?";
                warnings.Add("score 文本只读预览为 name=objective");
                builder.AppendText(name + "=" + objective, style);
                emitted = true;
            }
            else if (obj.GetValue("selector", StringComparison.OrdinalIgnoreCase) is JToken selectorToken)
            {
                warnings.Add("selector 文本按选择器字面量显示");
                builder.AppendText(selectorToken.ToString(), style);
                emitted = true;
            }
            else if (obj.GetValue("keybind", StringComparison.OrdinalIgnoreCase) is JToken keybindToken)
            {
                warnings.Add("keybind 文本按按键标识显示");
                builder.AppendText(keybindToken.ToString(), style);
                emitted = true;
            }
            else if (obj.GetValue("nbt", StringComparison.OrdinalIgnoreCase) is JToken nbtToken)
            {
                warnings.Add("NBT 文本按路径字面量显示");
                builder.AppendText(nbtToken.ToString(), style);
                emitted = true;
            }
            if (obj.GetValue("extra", StringComparison.OrdinalIgnoreCase) is JArray extra)
            {
                foreach (JToken child in extra)
                {
                    ParseTextToken(child, style, builder, warnings);
                }
                emitted = true;
            }
            if (!emitted)
            {
                string type = obj.GetValue("type", StringComparison.OrdinalIgnoreCase)?.ToString();
                warnings.Add("无法预览的文本组件" + (string.IsNullOrEmpty(type) ? string.Empty : "（type=" + type + "）"));
            }
        }

        private static void ApplyStyleFields(JObject obj, TextStyle style, List<string> warnings)
        {
            JToken colorToken = obj.GetValue("color", StringComparison.OrdinalIgnoreCase);
            if (colorToken is not null && colorToken.Type != JTokenType.Null)
            {
                if (WrittenBookComponentStyleJson.TryParseColor(colorToken.ToString(), out Color color))
                {
                    style.Color = color;
                }
                else
                {
                    warnings.Add("无法识别的文本颜色：" + colorToken);
                }
            }
            WrittenBookEntryAttributes attributes = WrittenBookComponentStyleJson.Read(obj);
            style.Bold = attributes.Bold;
            style.Italic = attributes.Italic;
            style.Underline = attributes.Underlined;
            style.Strike = attributes.Strikethrough;
            style.Obfuscated = attributes.Obfuscated;
            JToken insertionToken = obj.GetValue("insertion", StringComparison.OrdinalIgnoreCase);
            if (insertionToken is not null && insertionToken.Type != JTokenType.Null)
            {
                style.Insertion = insertionToken.ToString();
            }
            JToken clickToken = obj.GetValue("clickEvent", StringComparison.OrdinalIgnoreCase) ?? obj.GetValue("click_event", StringComparison.OrdinalIgnoreCase);
            if (clickToken is JObject clickObject)
            {
                style.Click = ParseClick(clickObject, warnings) ?? style.Click;
            }
            JToken hoverToken = obj.GetValue("hoverEvent", StringComparison.OrdinalIgnoreCase) ?? obj.GetValue("hover_event", StringComparison.OrdinalIgnoreCase);
            if (hoverToken is JObject hoverObject)
            {
                style.Hover = ParseHover(hoverObject, warnings) ?? style.Hover;
            }
        }

        private static TextClick ParseClick(JObject obj, List<string> warnings)
        {
            string actionRaw = obj.GetValue("action", StringComparison.OrdinalIgnoreCase)?.ToString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(actionRaw))
            {
                warnings.Add("clickEvent 缺少 action，已忽略");
                return null;
            }
            string canonical = WrittenBookTextActionCatalog.NormalizeClickAction(actionRaw);
            JToken payload = null;
            if (WrittenBookTextActionCatalog.TryGetClick(canonical, out WrittenBookTextActionSpec spec))
            {
                foreach (string key in spec.PayloadKeys)
                {
                    payload = obj.GetValue(key, StringComparison.OrdinalIgnoreCase);
                    if (payload is not null) break;
                }
            }
            if (payload is null)
            {
                foreach (string key in new[] { "value", "url", "command", "page" })
                {
                    payload = obj.GetValue(key, StringComparison.OrdinalIgnoreCase);
                    if (payload is not null) break;
                }
            }
            string display = WrittenBookTextActionCatalog.TryGetClick(canonical, out WrittenBookTextActionSpec clickSpec) ? clickSpec.Label : actionRaw;
            return new TextClick { Action = canonical, DisplayAction = display, Value = TokenToEventValue(payload) };
        }

        private static TextHover ParseHover(JObject obj, List<string> warnings)
        {
            string actionRaw = obj.GetValue("action", StringComparison.OrdinalIgnoreCase)?.ToString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(actionRaw))
            {
                warnings.Add("hoverEvent 缺少 action，已忽略");
                return null;
            }
            string canonical = WrittenBookTextActionCatalog.NormalizeHoverAction(actionRaw);
            JToken payload = null;
            if (WrittenBookTextActionCatalog.TryGetHover(canonical, out WrittenBookTextActionSpec hoverSpec))
            {
                foreach (string key in hoverSpec.PayloadKeys)
                {
                    payload = obj.GetValue(key, StringComparison.OrdinalIgnoreCase);
                    if (payload is not null) break;
                }
            }
            string value;
            if (canonical == "show_text")
            {
                value = PlainTextOfComponent(payload);
            }
            else if (payload is JObject || payload is JArray)
            {
                value = payload.ToString(Formatting.None);
            }
            else
            {
                value = payload is null || payload.Type == JTokenType.Null ? string.Empty : payload.ToString();
            }
            string display = WrittenBookTextActionCatalog.TryGetHover(canonical, out WrittenBookTextActionSpec spec) ? spec.Label : actionRaw;
            return new TextHover { Action = canonical, DisplayAction = display, Value = value };
        }

        private static string TokenToEventValue(JToken token)
        {
            if (token is null || token.Type == JTokenType.Null)
            {
                return string.Empty;
            }
            if (token.Type == JTokenType.String)
            {
                return token.Value<string>() ?? string.Empty;
            }
            if (token is JObject || token is JArray)
            {
                return token.ToString(Formatting.None);
            }
            return token.ToString();
        }

        private static string PlainTextOfComponent(JToken token)
        {
            if (token is null || token.Type == JTokenType.Null)
            {
                return string.Empty;
            }
            if (token.Type == JTokenType.String)
            {
                return token.Value<string>() ?? string.Empty;
            }
            if (token is JArray array)
            {
                StringBuilder builder = new();
                foreach (JToken child in array)
                {
                    builder.Append(PlainTextOfComponent(child));
                }
                return builder.ToString();
            }
            if (token is JObject obj)
            {
                StringBuilder builder = new();
                JToken text = obj.GetValue("text", StringComparison.OrdinalIgnoreCase);
                if (text is not null)
                {
                    builder.Append(PlainTextOfComponent(text));
                }
                else if (obj.GetValue("translate", StringComparison.OrdinalIgnoreCase) is JToken translate)
                {
                    builder.Append(PlainTextOfComponent(obj.GetValue("fallback", StringComparison.OrdinalIgnoreCase) ?? translate));
                }
                if (obj.GetValue("extra", StringComparison.OrdinalIgnoreCase) is JArray extra)
                {
                    foreach (JToken child in extra)
                    {
                        builder.Append(PlainTextOfComponent(child));
                    }
                }
                return builder.ToString();
            }
            return token.ToString();
        }

        private static WrittenBookRunSnapshot CreateRun(string text, TextStyle style)
        {
            TextDecorationCollection decorations = new();
            if (style.Underline)
            {
                foreach (TextDecoration decoration in TextDecorations.Underline)
                {
                    decorations.Add(decoration);
                }
            }
            if (style.Strike)
            {
                foreach (TextDecoration decoration in TextDecorations.Strikethrough)
                {
                    decorations.Add(decoration);
                }
            }
            SolidColorBrush brush = new(style.Color);
            brush.Freeze();
            return new WrittenBookRunSnapshot
            {
                Text = text,
                UID = text,
                Foreground = brush,
                FontWeight = style.Bold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = style.Italic ? FontStyles.Italic : FontStyles.Normal,
                TextDecorations = decorations,
                CurrentVersion = 1202,
                IsObfuscated = style.Obfuscated,
                HasClickEvent = style.Click is not null,
                ClickEventActionItem = style.Click?.DisplayAction ?? "运行命令",
                ClickEventValue = style.Click?.Value ?? string.Empty,
                HasHoverEvent = style.Hover is not null,
                HoverEventActionItem = style.Hover?.DisplayAction ?? "显示文本",
                HoverEventValue = style.Hover?.Value ?? string.Empty,
                HasInsertion = !string.IsNullOrEmpty(style.Insertion),
                InsertionValue = style.Insertion ?? string.Empty
            };
        }

        private static void ApplyDocumentDefaults(EnabledFlowDocument document)
        {
            document.FontFamily = new FontFamily("Bitstream Vera Sans Mono");
        }

    }
}
