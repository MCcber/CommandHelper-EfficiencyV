using CBHK.CustomControl.TextElement;
using CBHK.Utility.Data;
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
    /// <summary>
    /// 把成书页面写成目标正式版可执行的命令。
    /// 版本差异全部来自 WrittenBookVersionProfile；本地审阅数据、书签与交叉引用元数据不写入命令。
    /// </summary>
    public static class WrittenBookCommandBuilder
    {
        private static readonly (string Name, Color Color)[] NamedColors =
        [
            ("black", Color.FromRgb(0, 0, 0)),
            ("dark_blue", Color.FromRgb(0, 0, 170)),
            ("dark_green", Color.FromRgb(0, 170, 0)),
            ("dark_aqua", Color.FromRgb(0, 170, 170)),
            ("dark_red", Color.FromRgb(170, 0, 0)),
            ("dark_purple", Color.FromRgb(170, 0, 170)),
            ("gold", Color.FromRgb(255, 170, 0)),
            ("gray", Color.FromRgb(170, 170, 170)),
            ("dark_gray", Color.FromRgb(85, 85, 85)),
            ("blue", Color.FromRgb(85, 85, 255)),
            ("green", Color.FromRgb(85, 255, 85)),
            ("aqua", Color.FromRgb(85, 255, 255)),
            ("red", Color.FromRgb(255, 85, 85)),
            ("light_purple", Color.FromRgb(255, 85, 255)),
            ("yellow", Color.FromRgb(255, 255, 85)),
            ("white", Color.FromRgb(255, 255, 255))
        ];

        public static string BuildNormal(IReadOnlyList<WrittenBookPage> pages, string titleJson, string authorJson, string versionText)
        {
            WrittenBookVersionProfile profile = WrittenBookVersionProfile.Parse(versionText);
            string titlePlain = ExtractPlainText(titleJson);
            string authorPlain = ExtractPlainText(authorJson);
            return BuildCommand(pages, titlePlain, authorPlain, profile, skipEmptyPages: true);
        }

        /// <summary>
        /// 把任意 JSON 颜色文本映射到目标版本可写出的颜色：支持 hex 的版本原样返回；旧版本按最近命名色降级，
        /// 黑色返回空串（默认色，不写 color）。与 WrittenBookPrecheck 的版本兼容告警共用同一映射。
        /// </summary>
        public static string MapColorForProfile(string colorText, WrittenBookVersionProfile profile)
        {
            if (string.IsNullOrWhiteSpace(colorText))
            {
                return string.Empty;
            }
            string value = colorText.Trim();
            if (!value.StartsWith("#", StringComparison.Ordinal) || profile?.SupportsHexColor == true)
            {
                return value;
            }
            string hex = value[1..];
            if ((hex.Length == 6 || hex.Length == 8)
                && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint parsed))
            {
                byte r = (byte)((parsed >> 16) & 0xFF);
                byte g = (byte)((parsed >> 8) & 0xFF);
                byte b = (byte)(parsed & 0xFF);
                return NearestNamedColor(Color.FromRgb(r, g, b));
            }
            return value;
        }

        /// <summary>
        /// 按成书 JSON 的 title/author/pages 生成命令；保留 JSON 中明确写出的空页。
        /// </summary>
        public static string BuildFromBookJson(JObject root, IReadOnlyList<WrittenBookPage> pages, string versionText)
        {
            WrittenBookVersionProfile profile = WrittenBookVersionProfile.Parse(versionText);
            string titlePlain = ExtractBookPlainField(root, "title");
            string authorPlain = ExtractBookPlainField(root, "author");
            List<string> pageComponents = [];
            if (pages is not null)
            {
                List<WrittenBookPage> bodyPages = pages.Where(page => page is not null && page.Document is not null && !page.IsManagedToc).ToList();
                List<WrittenBookPage> tocPages = pages.Where(page => page is not null && page.Document is not null && page.IsManagedToc).ToList();
                foreach (WrittenBookPage tocPage in tocPages)
                {
                    List<WrittenBookParagraphSnapshot> tocSnapshots = WrittenBookDocumentCodec.Flatten(tocPage.Document);
                    pageComponents.Add(BuildPageComponent(tocSnapshots, profile));
                }
                JArray jsonPages = root?.GetValue("pages", StringComparison.OrdinalIgnoreCase) as JArray;
                if (jsonPages is not null)
                {
                    int count = Math.Min(jsonPages.Count, bodyPages.Count);
                    for (int i = 0; i < count; i++)
                    {
                        // Q13：正文页按 JSON 页 token（解包 Filterable 取 raw）转换到目标档案写出，
                        // 保住 keybind/translate/score/selector/extra 等非普通文本组件；
                        // 生成前检查按同一转换规则报告会被忽略的字段/事件。
                        string component = BuildPageComponentFromToken(jsonPages[i], profile);
                        if (string.IsNullOrEmpty(component))
                        {
                            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(bodyPages[i].Document);
                            component = BuildPageComponent(snapshots, profile);
                        }
                        pageComponents.Add(component);
                    }
                }
                else
                {
                    foreach (WrittenBookPage bodyPage in bodyPages.Where(page => !IsEmptyPage(WrittenBookDocumentCodec.Flatten(page.Document))))
                    {
                        List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(bodyPage.Document);
                        pageComponents.Add(BuildPageComponent(snapshots, profile));
                    }
                }
            }
            return BuildCommandFromPageComponents(pageComponents, titlePlain, authorPlain, profile);
        }

        private static string BuildCommand(IReadOnlyList<WrittenBookPage> pages, string titlePlain, string authorPlain, WrittenBookVersionProfile profile, bool skipEmptyPages)
        {
            List<string> pageComponents = [];
            if (pages is not null)
            {
                foreach (WrittenBookPage page in pages)
                {
                    if (page?.Document is null)
                    {
                        continue;
                    }
                    List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
                    if (skipEmptyPages && IsEmptyPage(snapshots))
                    {
                        continue;
                    }
                    pageComponents.Add(BuildPageComponent(snapshots, profile));
                }
            }

            return BuildCommandFromPageComponents(pageComponents, titlePlain, authorPlain, profile);
        }

        private static string BuildPageComponentFromToken(JToken pageToken, WrittenBookVersionProfile profile)
        {
            JToken converted = WrittenBookBookJsonCodec.ConvertPageTokenForGeneration(pageToken, profile);
            if (converted is null || converted.Type == JTokenType.Null)
            {
                return null;
            }
            if (profile.UsesStructuredTextPages)
            {
                return ConvertJsonComponentToSnbt(converted.ToString(Formatting.None));
            }
            if (converted.Type == JTokenType.String)
            {
                return converted.Value<string>() ?? string.Empty;
            }
            return converted.ToString(Formatting.None);
        }

        private static string BuildCommandFromPageComponents(List<string> pageComponents, string titlePlain, string authorPlain, WrittenBookVersionProfile profile)
        {
            string pagesSegment = "";
            if (pageComponents.Count > 0)
            {
                if (profile.UsesStructuredTextPages)
                {
                    pagesSegment = ",pages:[" + string.Join(",", pageComponents) + "]";
                }
                else
                {
                    pagesSegment = ",pages:[" + string.Join(",", pageComponents.Select(item => QuoteNbtString(item, true))) + "]";
                }
            }

            if (profile.IsLegacyGive)
            {
                string title = QuoteNbtString(titlePlain, false);
                string author = QuoteNbtString(authorPlain, false);
                return "give @p written_book 1 0 {title:" + title + ",author:" + author + pagesSegment + "}";
            }

            if (profile.UsesDataComponentSchema)
            {
                if (profile.UsesStructuredTextPages)
                {
                    // written_book_content.title 是纯字符串（可为 raw/filtered 包装），不是文本组件；
                    // 1.21.5+ 的文本组件只适用于 pages。
                    string component = "written_book_content={title:" + QuoteSnbtString(titlePlain) + ",author:" + QuoteSnbtString(authorPlain) + pagesSegment + "}";
                    return "give @p written_book[" + component + "]";
                }
                string title = QuoteNbtString(titlePlain, true);
                string author = QuoteNbtString(authorPlain, true);
                string componentBody = "written_book_content={title:" + title + ",author:" + author + pagesSegment + "}";
                return "give @p written_book[" + componentBody + "]";
            }

            // 1.13-1.20.4：物品 NBT
            string nbtTitle = QuoteNbtString(titlePlain, true);
            string nbtAuthor = QuoteNbtString(authorPlain, false);
            return "give @p written_book{title:" + nbtTitle + ",author:" + nbtAuthor + pagesSegment + "}";
        }

        /// <summary>
        /// 从成书 JSON 的 title/author 字段提取纯文本，兼容 Filterable({raw, filtered}) 与文本组件对象。
        /// </summary>
        public static string ExtractBookPlainField(JObject root, string propertyName)
        {
            JToken token = root?.GetValue(propertyName, StringComparison.OrdinalIgnoreCase);
            if (token is JObject obj && obj.GetValue("raw", StringComparison.OrdinalIgnoreCase) is JToken rawToken)
            {
                token = rawToken;
            }
            return ExtractPlainTextFromToken(token);
        }

        private static string ExtractPlainTextFromToken(JToken token)
        {
            if (token is null)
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
                    builder.Append(ExtractPlainTextFromToken(child));
                }
                return builder.ToString();
            }
            if (token is JObject obj)
            {
                StringBuilder builder = new();
                if (obj["text"] is not null)
                {
                    builder.Append(ExtractPlainTextFromToken(obj["text"]));
                }
                else if (obj["translate"] is not null)
                {
                    builder.Append(ExtractPlainTextFromToken(obj["fallback"] ?? obj["translate"]));
                }
                if (obj["extra"] is JArray extra)
                {
                    foreach (JToken child in extra)
                    {
                        builder.Append(ExtractPlainTextFromToken(child));
                    }
                }
                return builder.ToString();
            }
            return token.Type == JTokenType.Null ? string.Empty : token.ToString();
        }

        public static (string PageJson, string ObjectResult) BuildInternalToolPage(IReadOnlyList<WrittenBookPage> pages)
        {
            if (pages is null || pages.Count == 0)
            {
                return (string.Empty, string.Empty);
            }
            WrittenBookVersionProfile profile = WrittenBookVersionProfile.Parse("1.20.5");
            List<WrittenBookParagraphSnapshot> snapshots = pages[0].DisplaySnapshots
                ?? (pages[0].Document is null ? [] : WrittenBookDocumentCodec.Flatten(pages[0].Document));
            string pageText = BuildPageComponent(snapshots, profile);
            string objectResult = BuildPageComponent(snapshots.Count > 0 ? [snapshots[0]] : [], profile);
            return (pageText, objectResult);
        }

        public static string BuildPageComponent(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs, WrittenBookVersionProfile profile)
        {
            if (profile.UsesStructuredTextPages)
            {
                return BuildPageComponentSnbt(paragraphs, profile);
            }
            return BuildPageComponentJson(paragraphs, profile);
        }

        public static string BuildPageComponentJson(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs, WrittenBookVersionProfile profile)
        {
            List<string> components = BuildRunComponents(paragraphs, profile);
            if (components.Count == 0)
            {
                return "[\"\",{\"text\":\"\"}]";
            }
            return "[\"\"," + string.Join(",", components) + "]";
        }

        private static string BuildPageComponentSnbt(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs, WrittenBookVersionProfile profile)
        {
            List<string> components = BuildRunComponents(paragraphs, profile);
            if (components.Count == 0)
            {
                return "[\"\",{text:\"\"}]";
            }
            return "[\"\"," + string.Join(",", components) + "]";
        }

        public static string BuildRunComponent(WrittenBookRunSnapshot run, WrittenBookVersionProfile profile)
        {
            return BuildRun(run, profile);
        }

        private static string BuildRun(WrittenBookRunSnapshot run, WrittenBookVersionProfile profile, bool appendNewline = false)
        {
            return profile.UsesStructuredTextPages
                ? BuildRunSnbt(run, profile, appendNewline)
                : BuildRunJson(run, profile, appendNewline);
        }

        private static List<string> BuildRunComponents(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs, WrittenBookVersionProfile profile)
        {
            List<string> components = [];
            if (paragraphs is null)
            {
                return components;
            }
            List<WrittenBookParagraphSnapshot> nonEmptyParagraphs = paragraphs.ToList();
            for (int paragraphIndex = 0; paragraphIndex < nonEmptyParagraphs.Count; paragraphIndex++)
            {
                WrittenBookParagraphSnapshot paragraph = nonEmptyParagraphs[paragraphIndex];
                bool appendNewline = paragraphIndex < nonEmptyParagraphs.Count - 1;
                List<WrittenBookRunSnapshot> runs = paragraph.Runs.Where(run => !string.IsNullOrEmpty(run.Text)).ToList();
                if (runs.Count == 0)
                {
                    if (appendNewline)
                    {
                        WrittenBookRunSnapshot newlineRun = new() { Text = "\n", Foreground = Brushes.Black };
                        components.Add(BuildRun(newlineRun, profile));
                    }
                    continue;
                }
                for (int runIndex = 0; runIndex < runs.Count; runIndex++)
                {
                    WrittenBookRunSnapshot run = runs[runIndex];
                    bool addNewline = appendNewline && runIndex == runs.Count - 1;
                    components.Add(BuildRun(run, profile, addNewline));
                }
            }
            return components;
        }

        private static string BuildRunJson(WrittenBookRunSnapshot run, WrittenBookVersionProfile profile, bool appendNewline = false)
        {
            StringBuilder builder = new();
            builder.Append("{\"text\":\"").Append(EscapeJson(run.Text ?? string.Empty));
            if (appendNewline)
            {
                builder.Append("\\n");
            }
            builder.Append('"');
            AppendStyleJson(builder, run, profile);
            AppendEventsJson(builder, run, profile);
            builder.Append('}');
            return builder.ToString();
        }

        private static string BuildRunSnbt(WrittenBookRunSnapshot run, WrittenBookVersionProfile profile, bool appendNewline = false)
        {
            StringBuilder builder = new();
            builder.Append("{text:\"").Append(EscapeSnbt(run.Text ?? string.Empty, appendNewline ? "\\n" : null)).Append('"');
            AppendStyleSnbt(builder, run, profile);
            AppendEventsSnbt(builder, run, profile);
            builder.Append('}');
            return builder.ToString();
        }

        private static void AppendStyleJson(StringBuilder builder, WrittenBookRunSnapshot run, WrittenBookVersionProfile profile)
        {
            string color = GetColorText(run.Foreground, profile);
            if (!string.IsNullOrEmpty(color))
            {
                builder.Append(",\"color\":\"").Append(color).Append('"');
            }
            WrittenBookTextStyleData style = run.StyleData;
            AppendBoolField(builder, "bold", style.Bold, true);
            AppendBoolField(builder, "italic", style.Italic, true);
            AppendBoolField(builder, "underlined", style.Underlined, true);
            AppendBoolField(builder, "strikethrough", style.Strikethrough, true);
            AppendBoolField(builder, "obfuscated", style.Obfuscated, true);
        }

        private static void AppendStyleSnbt(StringBuilder builder, WrittenBookRunSnapshot run, WrittenBookVersionProfile profile)
        {
            string color = GetColorText(run.Foreground, profile);
            if (!string.IsNullOrEmpty(color))
            {
                builder.Append(",color:\"").Append(color).Append('"');
            }
            WrittenBookTextStyleData style = run.StyleData;
            AppendBoolField(builder, "bold", style.Bold, false);
            AppendBoolField(builder, "italic", style.Italic, false);
            AppendBoolField(builder, "underlined", style.Underlined, false);
            AppendBoolField(builder, "strikethrough", style.Strikethrough, false);
            AppendBoolField(builder, "obfuscated", style.Obfuscated, false);
        }

        private static void AppendBoolField(StringBuilder builder, string name, bool value, bool quotedName)
        {
            if (!value)
            {
                return;
            }
            builder.Append(',');
            if (quotedName)
            {
                builder.Append('"').Append(name).Append("\":");
            }
            else
            {
                builder.Append(name).Append(':');
            }
            builder.Append("true");
        }

        private static void AppendEventsJson(StringBuilder builder, WrittenBookRunSnapshot run, WrittenBookVersionProfile profile)
        {
            if (run.HasClickEvent)
            {
                string action = NormalizeClickAction(run.ClickEventActionItem);
                if (action.Length > 0 && profile.SupportsClickAction(action))
                {
                    builder.Append(",\"clickEvent\":{\"action\":\"").Append(action).Append("\",\"value\":\"")
                        .Append(EscapeJson(run.ClickEventValue ?? string.Empty)).Append("\"}");
                }
            }
            if (run.HasHoverEvent)
            {
                string action = NormalizeHoverAction(run.HoverEventActionItem);
                if (action.Length > 0)
                {
                    builder.Append(",\"hoverEvent\":{");
                    builder.Append("\"action\":\"").Append(action).Append('"');
                    AppendHoverPayloadJson(builder, action, run.HoverEventValue ?? string.Empty, profile);
                    builder.Append('}');
                }
            }
            if (run.HasInsertion && !string.IsNullOrEmpty(run.InsertionValue))
            {
                builder.Append(",\"insertion\":\"").Append(EscapeJson(run.InsertionValue)).Append('"');
            }
        }

        private static void AppendEventsSnbt(StringBuilder builder, WrittenBookRunSnapshot run, WrittenBookVersionProfile profile)
        {
            if (run.HasClickEvent)
            {
                string action = NormalizeClickAction(run.ClickEventActionItem);
                if (action.Length > 0 && profile.SupportsClickAction(action))
                {
                    builder.Append(",click_event:{action:\"").Append(action).Append('"');
                    string value = run.ClickEventValue ?? string.Empty;
                    switch (action)
                    {
                        case "open_url":
                            builder.Append(",url:\"").Append(EscapeSnbt(value)).Append('"');
                            break;
                        case "run_command":
                        case "suggest_command":
                            builder.Append(",command:\"").Append(EscapeSnbt(value)).Append('"');
                            break;
                        case "change_page":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int page))
                            {
                                builder.Append(",page:").Append(page.ToString(CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                builder.Append(",page:1");
                            }
                            break;
                        case "copy_to_clipboard":
                            builder.Append(",value:\"").Append(EscapeSnbt(value)).Append('"');
                            break;
                    }
                    builder.Append('}');
                }
            }
            if (run.HasHoverEvent)
            {
                string action = NormalizeHoverAction(run.HoverEventActionItem);
                if (action.Length > 0)
                {
                    string value = run.HoverEventValue ?? string.Empty;
                    builder.Append(",hover_event:{action:\"").Append(action).Append('"');
                    switch (action)
                    {
                        case "show_text":
                            builder.Append(",value:{text:\"").Append(EscapeSnbt(value)).Append("\"}");
                            break;
                        case "show_item":
                            if (value.TrimStart().StartsWith("{", StringComparison.Ordinal))
                            {
                                AppendRawSnbtFields(builder, value);
                            }
                            else
                            {
                                builder.Append(",id:\"").Append(EscapeSnbt(value)).Append("\",count:1");
                            }
                            break;
                        case "show_entity":
                            if (value.TrimStart().StartsWith("{", StringComparison.Ordinal))
                            {
                                AppendRawSnbtFields(builder, value);
                            }
                            else
                            {
                                builder.Append(",type:\"").Append(EscapeSnbt(value)).Append('"');
                            }
                            break;
                    }
                    builder.Append('}');
                }
            }
            if (run.HasInsertion && !string.IsNullOrEmpty(run.InsertionValue))
            {
                builder.Append(",insertion:\"").Append(EscapeSnbt(run.InsertionValue)).Append('"');
            }
        }

        private static void AppendHoverPayloadJson(StringBuilder builder, string action, string value, WrittenBookVersionProfile profile)
        {
            bool useContents = profile.SupportsHoverField("contents");
            string field = useContents ? "contents" : "value";
            if (action == "show_text")
            {
                builder.Append(",\"").Append(field).Append("\":{\"text\":\"").Append(EscapeJson(value)).Append("\"}");
                return;
            }
            if (action == "show_item")
            {
                if (value.TrimStart().StartsWith("{", StringComparison.Ordinal))
                {
                    builder.Append(",\"").Append(field).Append("\":").Append(value.Trim());
                }
                else
                {
                    builder.Append(",\"").Append(field).Append("\":{\"id\":\"").Append(EscapeJson(value)).Append("\",\"count\":1}");
                }
                return;
            }
            if (action == "show_entity")
            {
                if (value.TrimStart().StartsWith("{", StringComparison.Ordinal))
                {
                    builder.Append(",\"").Append(field).Append("\":").Append(value.Trim());
                }
                else
                {
                    builder.Append(",\"").Append(field).Append("\":{\"type\":\"").Append(EscapeJson(value)).Append("\"}");
                }
            }
        }

        private static void AppendRawSnbtFields(StringBuilder builder, string raw)
        {
            string trimmed = raw.Trim();
            if (trimmed.StartsWith("{", StringComparison.Ordinal) && trimmed.EndsWith("}", StringComparison.Ordinal))
            {
                trimmed = trimmed[1..^1];
            }
            if (!string.IsNullOrEmpty(trimmed))
            {
                builder.Append(',').Append(trimmed);
            }
        }

        private static string GetColorText(Brush brush, WrittenBookVersionProfile profile)
        {
            if (brush is not SolidColorBrush solid)
            {
                return string.Empty;
            }
            Color color = solid.Color;
            if (color.R == 0 && color.G == 0 && color.B == 0)
            {
                return string.Empty;
            }
            if (profile.SupportsHexColor)
            {
                return "#" + color.R.ToString("X2", CultureInfo.InvariantCulture)
                    + color.G.ToString("X2", CultureInfo.InvariantCulture)
                    + color.B.ToString("X2", CultureInfo.InvariantCulture);
            }
            return NearestNamedColor(color);
        }

        private static string NearestNamedColor(Color color)
        {
            string best = "white";
            int bestDistance = int.MaxValue;
            foreach ((string name, Color candidate) in NamedColors)
            {
                int dr = color.R - candidate.R;
                int dg = color.G - candidate.G;
                int db = color.B - candidate.B;
                int distance = dr * dr + dg * dg + db * db;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = name;
                }
            }
            return best == "black" ? string.Empty : best;
        }

        private static bool ContainsDecoration(TextDecorationCollection decorations, TextDecorationLocation location)
        {
            if (decorations is null)
            {
                return false;
            }
            foreach (TextDecoration decoration in decorations)
            {
                if (decoration.Location == location)
                {
                    return true;
                }
            }
            return false;
        }

        public static string NormalizeClickAction(string actionItem)
            => WrittenBookTextActionCatalog.NormalizeClickAction(actionItem);

        public static string NormalizeHoverAction(string actionItem)
            => WrittenBookTextActionCatalog.NormalizeHoverAction(actionItem);

        public static string ExtractPlainText(string jsonOrRaw)
        {
            if (string.IsNullOrEmpty(jsonOrRaw))
            {
                return string.Empty;
            }
            string trimmed = jsonOrRaw.Trim();
            if (trimmed.StartsWith("{", StringComparison.Ordinal) || trimmed.StartsWith("[", StringComparison.Ordinal))
            {
                try
                {
                    JToken token = JToken.Parse(trimmed);
                    string extracted = ExtractPlainTextFromToken(token);
                    if (extracted.Length > 0)
                    {
                        return extracted;
                    }
                }
                catch (Exception)
                {
                    // 不是合法 JSON 时按原文本处理。
                }
            }
            return trimmed;
        }

        private static string ConvertJsonComponentToSnbt(string json)
        {
            try
            {
                JToken token = JToken.Parse(json);
                return JsonTokenToSnbt(token);
            }
            catch (Exception)
            {
                return "{text:\"" + EscapeSnbt(json ?? string.Empty) + "\"}";
            }
        }

        private static string JsonTokenToSnbt(JToken token)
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
                return "[" + string.Join(",", array.Select(JsonTokenToSnbt)) + "]";
            }
            if (token is JObject obj)
            {
                List<string> parts = [];
                foreach (JProperty property in obj.Properties())
                {
                    parts.Add(property.Name + ":" + JsonTokenToSnbt(property.Value));
                }
                return "{" + string.Join(",", parts) + "}";
            }
            return "\"\"";
        }

        private static bool IsEmptyPage(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs)
        {
            foreach (WrittenBookParagraphSnapshot paragraph in paragraphs)
            {
                foreach (WrittenBookRunSnapshot run in paragraph.Runs)
                {
                    if (!string.IsNullOrEmpty(run.Text))
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private static string QuoteNbtString(string value, bool preferSingle)
        {
            string text = value ?? string.Empty;
            if (preferSingle)
            {
                string escaped = text.Replace("\\", "\\\\").Replace("'", "\\'");
                return "'" + escaped + "'";
            }
            string doubleEscaped = text.Replace("\\", "\\\\").Replace("\"", "\\\"");
            return "\"" + doubleEscaped + "\"";
        }

        public static string QuoteSnbtString(string value)
        {
            return "\"" + EscapeSnbt(value ?? string.Empty) + "\"";
        }

        public static string EscapeJson(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            StringBuilder builder = new(text.Length + 8);
            foreach (char c in text)
            {
                switch (c)
                {
                    case '\\': builder.Append("\\\\"); break;
                    case '\"': builder.Append("\\\""); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < ' ')
                        {
                            builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(c);
                        }
                        break;
                }
            }
            return builder.ToString();
        }

        public static string EscapeSnbt(string text, string trailingNewlineEscape = null)
        {
            if (string.IsNullOrEmpty(text) && string.IsNullOrEmpty(trailingNewlineEscape))
            {
                return string.Empty;
            }
            StringBuilder builder = new((text?.Length ?? 0) + 8);
            if (!string.IsNullOrEmpty(text))
            {
                foreach (char c in text)
                {
                    switch (c)
                    {
                        case '\\': builder.Append("\\\\"); break;
                        case '\"': builder.Append("\\\""); break;
                        case '\n': builder.Append("\\n"); break;
                        case '\r': break;
                        case '\t': builder.Append("\\t"); break;
                        default:
                            builder.Append(c);
                            break;
                    }
                }
            }
            if (!string.IsNullOrEmpty(trailingNewlineEscape))
            {
                builder.Append(trailingNewlineEscape);
            }
            return builder.ToString();
        }
    }
}
