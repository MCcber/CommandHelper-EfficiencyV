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
    internal static class WrittenBookJsonSchemaConverter
    {
        internal static string ComputeSignature(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs, WrittenBookVersionProfile profile)
        {
            return WrittenBookCommandBuilder.BuildPageComponentJson(paragraphs, profile);
        }

        internal static string ComputeSignature(WrittenBookPage page, string versionText)
        {
            WrittenBookVersionProfile profile = WrittenBookVersionProfile.Parse(string.IsNullOrWhiteSpace(versionText) ? "26.3" : versionText);
            return WrittenBookJsonSchemaConverter.ComputeSignature(WrittenBookDocumentCodec.Flatten(page.Document), profile);
        }

        /// <summary>
        /// 页面模型指纹必须与目标版本档案无关：编辑器固定使用 26.3 现代档案，模型回写时用它判断“页面在富文本模型里是否真的改过”，
        /// 未改过就复用原 JSON token，而不是按降级后的富文本模型重编码（否则 keybind/translate/score/selector 会坍缩成 NormalText）。
        /// </summary>
        private static readonly WrittenBookVersionProfile ModelSignatureProfile = WrittenBookVersionProfile.EditorProfile;

        internal static string ComputeModelSignature(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs)
        {
            return WrittenBookJsonSchemaConverter.ComputeSignature(paragraphs, ModelSignatureProfile);
        }

        internal static string ComputeModelSignature(WrittenBookPage page)
        {
            if (page?.Document is null)
            {
                return string.Empty;
            }
            return WrittenBookJsonSchemaConverter.ComputeModelSignature(WrittenBookDocumentCodec.Flatten(page.Document));
        }
        internal static JObject CreateSeedRoot(string title, string author)
        {
            return new JObject
            {
                ["title"] = title ?? string.Empty,
                ["author"] = author ?? string.Empty,
                ["pages"] = new JArray()
            };
        }

        /// <summary>
        /// 把页面模型编码回成书 JSON，保留源 JSON 的未知字段/版本字段/迭代字段；
        /// versionText 现在是当前编辑器 schema 版本（不随目标生成版本变化）：
        /// 未改页直接复用原页 token；改动过的页先按固定现代档案重编码，再无损转换到当前 schema 写法
        /// （结构化 Text ↔ 旧版 JSON 文本组件字符串），不改 Filterable 包装的 filtered，也不剔除字段。
        /// </summary>
        private static void SetProperty(JObject obj, string canonicalName, JToken value)
        {
            JProperty property = obj.Property(canonicalName, StringComparison.OrdinalIgnoreCase);
            if (property is not null)
            {
                property.Value = value;
            }
            else
            {
                obj[canonicalName] = value;
            }
        }

        internal static JObject EncodeBook(
            JObject sourceRoot,
            IReadOnlyList<WrittenBookPage> pages,
            string versionText,
            string titlePlain,
            string authorPlain,
            IReadOnlyDictionary<Guid, JToken> pageTokens = null,
            IReadOnlyDictionary<Guid, string> pageSignatures = null)
        {
            WrittenBookVersionProfile schemaProfile = WrittenBookVersionProfile.ParseSchemaVersion(versionText);
            JObject root = sourceRoot is null ? new JObject() : (JObject)sourceRoot.DeepClone();
            JToken existingTitle = root.GetValue("title", StringComparison.OrdinalIgnoreCase);
            if (existingTitle is JObject titleFiltered && titleFiltered.GetValue("raw", StringComparison.OrdinalIgnoreCase) is not null)
            {
                JProperty rawProperty = titleFiltered.Property("raw", StringComparison.OrdinalIgnoreCase);
                if (rawProperty is not null)
                {
                    rawProperty.Value = new JValue(titlePlain ?? string.Empty);
                }
                else
                {
                    titleFiltered["raw"] = new JValue(titlePlain ?? string.Empty);
                }
            }
            else
            {
                SetProperty(root, "title", new JValue(titlePlain ?? string.Empty));
            }
            SetProperty(root, "author", new JValue(authorPlain ?? string.Empty));

            List<WrittenBookPage> bodyPages = pages is null
                ? []
                : pages.Where(page => page?.Document is not null && !page.IsManagedToc).ToList();
            bool hadPages = sourceRoot is not null && sourceRoot.GetValue("pages", StringComparison.OrdinalIgnoreCase) is not null;
            bool anyContent = bodyPages.Any(page => !IsEmptyBookPage(page));
            if (hadPages || anyContent || bodyPages.Count > 1)
            {
                JArray array = [];
                foreach (WrittenBookPage page in bodyPages)
                {
                    List<WrittenBookParagraphSnapshot> flattened = WrittenBookDocumentCodec.Flatten(page.Document);
                    string signature = WrittenBookJsonSchemaConverter.ComputeModelSignature(flattened);
                    JToken existingToken = null;
                    pageTokens?.TryGetValue(page.Id, out existingToken);
                    bool modelUnchanged = existingToken is not null
                        && pageSignatures is not null
                        && pageSignatures.TryGetValue(page.Id, out string oldSignature)
                        && string.Equals(oldSignature, signature, StringComparison.Ordinal);
                    if (modelUnchanged)
                    {
                        // 未改页原样复用 token（包装、filtered、旧字段全保留）。
                        array.Add(existingToken.DeepClone());
                        continue;
                    }
                    string pageJson = WrittenBookCommandBuilder.BuildPageComponentJson(flattened, WrittenBookVersionProfile.EditorProfile);
                    JToken rawToken;
                    try
                    {
                        JToken parsed = JToken.Parse(pageJson);
                        // BuildPageComponentJson 输出旧版 JSON 组件字段（clickEvent/hoverEvent/value），
                        // 编辑器档案的结构化 Text 需要 click_event/hover_event 等新版写法。
                        rawToken = ConvertLegacyJsonToModern(parsed);
                    }
                    catch (JsonException)
                    {
                        rawToken = new JValue(pageJson);
                    }
                    JToken schemaRawToken = ConvertPageTokenForSchema(rawToken, schemaProfile);
                    if (existingToken is JObject filtered && filtered.GetValue("raw", StringComparison.OrdinalIgnoreCase) is not null)
                    {
                        JObject clone = (JObject)filtered.DeepClone();
                        JProperty rawProperty = clone.Property("raw", StringComparison.OrdinalIgnoreCase);
                        rawProperty.Value = schemaRawToken;
                        array.Add(clone);
                    }
                    else
                    {
                        array.Add(schemaRawToken);
                    }
                }
                SetProperty(root, "pages", array);
            }
            return root;
        }

        /// <summary>
        /// 归一化编辑器页面 token 到现代写法（26.3）：旧版 JSON 文本组件字符串解析为结构化 Text；
        /// Filterable 包装保持包装，只转换 raw/filtered。只用于载入旧工程，不剔除任何字段。
        /// </summary>
        internal static JToken NormalizePageTokenForEditor(JToken token)
        {
            return ConvertPageTokenForSchema(token, WrittenBookVersionProfile.EditorProfile);
        }

        /// <summary>
        /// 无损 schema 转换：把页面 token 改成目标 mcdoc schema 的页写法（不剔除字段/事件，不做生成清洗）。
        /// 目标 &gt;=1.21.5 为结构化 Text（Filterable 包装保留，旧 JSON 字符串解析并转现代字段）；
        /// 目标 &lt;1.21.5（含 1.20.5-1.21.4 的 data_component）为旧版 JSON 文本组件字符串：
        /// 仅 raw 的 Filterable 包装解包为字符串，带 filtered 的包装保留并分别转换 raw/filtered。
        /// </summary>
        internal static JToken ConvertPageTokenForSchema(JToken token, WrittenBookVersionProfile schemaProfile)
        {
            if (token is null || token.Type == JTokenType.Null)
            {
                return token?.DeepClone();
            }
            schemaProfile ??= WrittenBookVersionProfile.EditorProfile;
            if (token is JObject wrapper && TryGetFilterableRaw(wrapper, out JProperty rawProperty, out JToken raw))
            {
                JToken convertedRaw = ConvertPageValueForSchema(raw, schemaProfile);
                if (!schemaProfile.UsesStructuredTextPages && IsRawOnlyFilterableWrapper(wrapper))
                {
                    return convertedRaw;
                }
                JObject clone = (JObject)wrapper.DeepClone();
                clone.Property(rawProperty.Name, StringComparison.OrdinalIgnoreCase).Value = convertedRaw;
                JProperty filteredProperty = clone.Property("filtered", StringComparison.OrdinalIgnoreCase);
                if (filteredProperty is not null)
                {
                    filteredProperty.Value = ConvertPageValueForSchema(filteredProperty.Value, schemaProfile);
                }
                return clone;
            }
            return ConvertPageValueForSchema(token, schemaProfile);
        }

        /// <summary>把成书 JSON 的 pages 数组逐项无损转换到目标 schema；JSON 无效时原样返回（由调用方报告）。</summary>
        internal static string NormalizeBookJsonForSchema(string json, WrittenBookVersionProfile schemaProfile)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return json;
            }
            try
            {
                JToken parsed = JToken.Parse(json);
                if (parsed is JObject root && root.Property("pages", StringComparison.OrdinalIgnoreCase) is JProperty pagesProperty && pagesProperty.Value is JArray pages)
                {
                    JArray converted = [];
                    foreach (JToken page in pages)
                    {
                        converted.Add(ConvertPageTokenForSchema(page, schemaProfile ?? WrittenBookVersionProfile.EditorProfile));
                    }
                    pagesProperty.Value = converted;
                    return root.ToString(Formatting.Indented);
                }
            }
            catch (JsonException)
            {
            }
            return json;
        }

        private static JToken ConvertPageValueForSchema(JToken value, WrittenBookVersionProfile schemaProfile)
        {
            if (value is null || value.Type == JTokenType.Null)
            {
                return value?.DeepClone();
            }
            if (schemaProfile.UsesStructuredTextPages)
            {
                return NormalizePageValueForEditor(value);
            }
            if (value is JValue stringValue && stringValue.Type == JTokenType.String)
            {
                string text = stringValue.Value<string>() ?? string.Empty;
                JToken parsed = WrittenBookTextComponentParser.TryParseLegacyComponentToken(text);
                if (parsed is JObject or JArray)
                {
                    return ModernComponentToLegacyPageString(parsed, schemaProfile);
                }
                if (parsed is JValue parsedString && parsedString.Type == JTokenType.String)
                {
                    // 已经是 JSON 字符串字面量形式的文本组件，保留引号写法。
                    return new JValue(parsedString.ToString(Formatting.None));
                }
                return new JValue(new JValue(text).ToString(Formatting.None));
            }
            if (value is JObject || value is JArray)
            {
                return ModernComponentToLegacyPageString(value, schemaProfile);
            }
            return new JValue(new JValue(value?.ToString() ?? string.Empty).ToString(Formatting.None));
        }

        private static JValue ModernComponentToLegacyPageString(JToken token, WrittenBookVersionProfile schemaProfile)
        {
            JToken modern = ConvertLegacyJsonToModern(token);
            JToken legacy = ConvertModernJsonToLegacy(modern, schemaProfile);
            if (legacy is JObject)
            {
                legacy = new JArray(new JValue(string.Empty), legacy);
            }
            return new JValue(legacy.ToString(Formatting.None));
        }

        private static JToken NormalizePageValueForEditor(JToken value)
        {
            if (value is null || value.Type == JTokenType.Null)
            {
                return value?.DeepClone();
            }
            if (value.Type == JTokenType.String)
            {
                string text = value.Value<string>() ?? string.Empty;
                JToken parsed = WrittenBookTextComponentParser.TryParseLegacyComponentToken(text);
                if (parsed is JObject or JArray)
                {
                    return ConvertLegacyJsonToModern(parsed);
                }
                if (parsed is JValue parsedString && parsedString.Type == JTokenType.String)
                {
                    return new JValue(parsedString.Value<string>() ?? string.Empty);
                }
                return new JValue(text);
            }
            if (value is JObject || value is JArray)
            {
                return ConvertLegacyJsonToModern(value);
            }
            return value.DeepClone();
        }

        /// <summary>
        /// 生成命令时把页 token（解包 Filterable 包装取 raw）转换为目标版本档案的页面内容：
        /// 目标 &gt;=1.21.5 返回现代结构化 Text（供 SNBT 写出）；目标 &lt;1.21.5 返回 JValue 字符串（legacy JSON 文本组件）；
        /// 转换前剔除目标不支持的字段/事件（与 WrittenBookPrecheck 的版本兼容告警一一对应）。
        /// </summary>
        internal static JToken ConvertPageTokenForGeneration(JToken pageToken, WrittenBookVersionProfile profile)
        {
            if (pageToken is null || pageToken.Type == JTokenType.Null)
            {
                return pageToken?.DeepClone();
            }
            if (pageToken is JObject wrapper && TryGetFilterableRaw(wrapper, out JProperty _, out JToken raw))
            {
                return ConvertPageValueForGeneration(raw, profile);
            }
            return ConvertPageValueForGeneration(pageToken, profile);
        }

        private static JToken ConvertPageValueForGeneration(JToken value, WrittenBookVersionProfile profile)
        {
            if (value is null || value.Type == JTokenType.Null)
            {
                return value?.DeepClone();
            }
            if (profile.UsesStructuredTextPages)
            {
                JToken modern = NormalizePageValueForEditor(value);
                if (modern is JObject || modern is JArray)
                {
                    modern = ConvertLegacyJsonToModern(modern);
                    return SanitizeModernTokenForTarget(modern, profile);
                }
                return modern;
            }
            JToken modernToken;
            if (value is JObject || value is JArray)
            {
                modernToken = ConvertLegacyJsonToModern(value);
            }
            else if (value is JValue stringValue && stringValue.Type == JTokenType.String)
            {
                string text = stringValue.Value<string>() ?? string.Empty;
                JToken parsed = WrittenBookTextComponentParser.TryParseLegacyComponentToken(text);
                if (parsed is JObject or JArray)
                {
                    modernToken = ConvertLegacyJsonToModern(parsed);
                }
                else if (parsed is JValue parsedString && parsedString.Type == JTokenType.String)
                {
                    modernToken = new JObject { ["text"] = parsedString.Value<string>() ?? string.Empty };
                }
                else
                {
                    modernToken = new JObject { ["text"] = text };
                }
            }
            else
            {
                modernToken = new JObject { ["text"] = value.ToString() ?? string.Empty };
            }
            JToken sanitized = SanitizeModernTokenForTarget(modernToken, profile);
            JToken legacy = ConvertModernJsonToLegacy(sanitized, profile);
            if (legacy is JObject)
            {
                legacy = new JArray(new JValue(string.Empty), legacy);
            }
            return new JValue(legacy.ToString(Formatting.None));
        }

        private static bool TryGetFilterableRaw(JObject wrapper, out JProperty rawProperty, out JToken raw)
        {
            rawProperty = null;
            raw = null;
            if (wrapper is null)
            {
                return false;
            }
            rawProperty = wrapper.Property("raw", StringComparison.OrdinalIgnoreCase);
            if (rawProperty?.Value is null || rawProperty.Value.Type == JTokenType.Null)
            {
                return false;
            }
            raw = rawProperty.Value;
            return true;
        }

        private static bool IsRawOnlyFilterableWrapper(JObject wrapper)
        {
            if (wrapper is null || wrapper.Count != 1)
            {
                return false;
            }
            return wrapper.Property("raw", StringComparison.OrdinalIgnoreCase) is not null;
        }

        private static JToken SanitizeModernTokenForTarget(JToken token, WrittenBookVersionProfile profile)
        {
            if (token is JArray array)
            {
                JArray result = [];
                foreach (JToken item in array)
                {
                    JToken sanitizedItem = SanitizeModernTokenForTarget(item, profile);
                    if (sanitizedItem is not null)
                    {
                        result.Add(sanitizedItem);
                    }
                }
                return result;
            }
            if (token is JObject obj)
            {
                string componentType = obj.GetValue("type", StringComparison.OrdinalIgnoreCase)?.ToString() ?? string.Empty;
                bool isSpriteOrPlayer = obj.GetValue("sprite", StringComparison.OrdinalIgnoreCase) is not null
                    || obj.GetValue("player", StringComparison.OrdinalIgnoreCase) is not null
                    || string.Equals(componentType, "sprite", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(componentType, "player", StringComparison.OrdinalIgnoreCase);
                if (isSpriteOrPlayer && !profile.SupportsSpritePlayerText)
                {
                    return new JValue(string.Empty);
                }
                JObject result = new();
                foreach (JProperty property in obj.Properties())
                {
                    string name = property.Name;
                    JToken value = property.Value;
                    if (name == "shadow_color" && !profile.SupportsShadowColor)
                    {
                        continue;
                    }
                    if (name == "font" && !profile.SupportsFont)
                    {
                        continue;
                    }
                    if (name == "fallback" && !profile.SupportsTranslateFallback)
                    {
                        continue;
                    }
                    if (name == "type"
                        && string.Equals(value.ToString(), "text", StringComparison.OrdinalIgnoreCase)
                        && !profile.SupportsTextTypeField
                        && obj.GetValue("text", StringComparison.OrdinalIgnoreCase) is not null)
                    {
                        continue;
                    }
                    if (name == "color" && value.Type == JTokenType.String && !profile.SupportsHexColor)
                    {
                        string colorText = value.Value<string>() ?? string.Empty;
                        if (colorText.TrimStart().StartsWith("#", StringComparison.Ordinal))
                        {
                            string mapped = WrittenBookCommandBuilder.MapColorForProfile(colorText, profile);
                            if (!string.IsNullOrEmpty(mapped))
                            {
                                result[name] = new JValue(mapped);
                            }
                            continue;
                        }
                    }
                    if (name == "click_event" || name == "clickEvent")
                    {
                        if (value is JObject clickPayload)
                        {
                            string clickAction = clickPayload.GetValue("action", StringComparison.OrdinalIgnoreCase)?.ToString() ?? string.Empty;
                            if (!profile.SupportsClickAction(clickAction))
                            {
                                continue;
                            }
                            result["click_event"] = clickPayload.DeepClone();
                            continue;
                        }
                        result["click_event"] = SanitizeModernTokenForTarget(value, profile);
                        continue;
                    }
                    if (name == "hover_event" || name == "hoverEvent")
                    {
                        if (value is JObject hoverPayload)
                        {
                            result["hover_event"] = SanitizeModernHoverEventForTarget(hoverPayload, profile);
                            continue;
                        }
                        result["hover_event"] = SanitizeModernTokenForTarget(value, profile);
                        continue;
                    }
                    if (name == "extra" || name == "with")
                    {
                        result[name] = SanitizeModernTokenForTarget(value, profile);
                        continue;
                    }
                    if (value is JObject || value is JArray)
                    {
                        result[name] = SanitizeModernTokenForTarget(value, profile);
                        continue;
                    }
                    result[name] = value.DeepClone();
                }
                return result;
            }
            return token.DeepClone();
        }

        private static JToken SanitizeModernHoverEventForTarget(JObject hover, WrittenBookVersionProfile profile)
        {
            string action = hover.GetValue("action", StringComparison.OrdinalIgnoreCase)?.ToString() ?? string.Empty;
            if (action == "show_text")
            {
                JObject result = new();
                foreach (JProperty property in hover.Properties())
                {
                    string name = property.Name;
                    if (name == "value" || name == "contents")
                    {
                        result["value"] = SanitizeModernTokenForTarget(property.Value, profile);
                        continue;
                    }
                    result[name] = property.Value.DeepClone();
                }
                return result;
            }
            if (action == "show_item")
            {
                JObject result = (JObject)hover.DeepClone();
                if (!profile.SupportsHoverField("tag"))
                {
                    RemoveJsonProperty(result, "tag");
                    if (result.GetValue("contents", StringComparison.OrdinalIgnoreCase) is JObject nestedContents)
                    {
                        RemoveJsonProperty(nestedContents, "tag");
                    }
                }
                else
                {
                    RemoveJsonProperty(result, "components");
                    if (result.GetValue("contents", StringComparison.OrdinalIgnoreCase) is JObject nestedContents)
                    {
                        RemoveJsonProperty(nestedContents, "components");
                    }
                }
                return result;
            }
            if (action == "show_entity")
            {
                JObject result = (JObject)hover.DeepClone();
                JProperty nameProperty = result.Property("name", StringComparison.OrdinalIgnoreCase);
                if (nameProperty is not null)
                {
                    nameProperty.Value = SanitizeModernTokenForTarget(nameProperty.Value, profile);
                }
                return result;
            }
            return (JObject)hover.DeepClone();
        }

        private static void RemoveJsonProperty(JObject obj, string name)
        {
            obj?.Property(name, StringComparison.OrdinalIgnoreCase)?.Remove();
        }

        private static JToken ConvertLegacyJsonToModern(JToken token)
        {
            if (token is JArray array)
            {
                JArray result = [];
                foreach (JToken item in array)
                {
                    result.Add(ConvertLegacyJsonToModern(item));
                }
                return result;
            }
            if (token is JObject obj)
            {
                JObject result = new();
                foreach (JProperty property in obj.Properties())
                {
                    string name = property.Name;
                    if (string.Equals(name, "clickEvent", StringComparison.OrdinalIgnoreCase))
                    {
                        result["click_event"] = ConvertLegacyClickEventToModern(property.Value);
                    }
                    else if (string.Equals(name, "hoverEvent", StringComparison.OrdinalIgnoreCase))
                    {
                        result["hover_event"] = ConvertLegacyHoverEventToModern(property.Value);
                    }
                    else if (name == "extra" && property.Value is JArray extraArray)
                    {
                        result[name] = new JArray(extraArray.Select(ConvertLegacyJsonToModern));
                    }
                    else if (name == "with" && property.Value is JArray withArray)
                    {
                        result[name] = new JArray(withArray.Select(item => item is JObject || item is JArray ? ConvertLegacyJsonToModern(item) : item.DeepClone()));
                    }
                    else
                    {
                        result[name] = property.Value.DeepClone();
                    }
                }
                return result;
            }
            return token.DeepClone();
        }

        private static JToken ConvertLegacyClickEventToModern(JToken payload)
        {
            if (payload is not JObject obj)
            {
                return payload?.DeepClone();
            }
            JObject result = new();
            foreach (JProperty property in obj.Properties())
            {
                result[property.Name] = property.Value.DeepClone();
            }
            string action = obj.GetValue("action", StringComparison.OrdinalIgnoreCase)?.ToString() ?? string.Empty;
            switch (action)
            {
                case "open_url":
                    RenameJsonProperty(result, "value", "url");
                    break;
                case "run_command":
                case "suggest_command":
                    RenameJsonProperty(result, "value", "command");
                    break;
                case "change_page":
                    if (result.Property("value", StringComparison.OrdinalIgnoreCase) is JProperty pageProperty)
                    {
                        string rawPage = pageProperty.Value.ToString();
                        pageProperty.Remove();
                        result["page"] = int.TryParse(rawPage, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pageNumber)
                            ? new JValue(pageNumber)
                            : new JValue(1);
                    }
                    break;
            }
            return result;
        }

        private static JToken ConvertLegacyHoverEventToModern(JToken payload)
        {
            if (payload is not JObject obj)
            {
                return payload?.DeepClone();
            }
            string action = obj.GetValue("action", StringComparison.OrdinalIgnoreCase)?.ToString() ?? string.Empty;
            if (action == "show_text")
            {
                JObject result = new();
                foreach (JProperty property in obj.Properties())
                {
                    if (string.Equals(property.Name, "contents", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(property.Name, "value", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    result[property.Name] = property.Value.DeepClone();
                }
                JToken text = obj.GetValue("contents", StringComparison.OrdinalIgnoreCase)
                    ?? obj.GetValue("value", StringComparison.OrdinalIgnoreCase);
                if (text is not null)
                {
                    result["value"] = text is JObject || text is JArray ? ConvertLegacyJsonToModern(text) : text.DeepClone();
                }
                return result;
            }
            if (action == "show_item")
            {
                if (obj.GetValue("contents", StringComparison.OrdinalIgnoreCase) is JObject contents)
                {
                    JObject result = new();
                    foreach (JProperty property in obj.Properties())
                    {
                        if (string.Equals(property.Name, "contents", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(property.Name, "value", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        result[property.Name] = property.Value.DeepClone();
                    }
                    foreach (JProperty property in contents.Properties())
                    {
                        result[property.Name] = property.Value.DeepClone();
                    }
                    return result;
                }
                return obj.DeepClone();
            }
            if (action == "show_entity")
            {
                if (obj.GetValue("contents", StringComparison.OrdinalIgnoreCase) is JObject contents)
                {
                    JObject result = new();
                    foreach (JProperty property in obj.Properties())
                    {
                        if (string.Equals(property.Name, "contents", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        result[property.Name] = property.Value.DeepClone();
                    }
                    if (contents.GetValue("type", StringComparison.OrdinalIgnoreCase) is JToken entityType)
                    {
                        result["id"] = entityType.DeepClone();
                    }
                    if (contents.GetValue("id", StringComparison.OrdinalIgnoreCase) is JToken entityUuid)
                    {
                        result["uuid"] = entityUuid.DeepClone();
                    }
                    else if (contents.GetValue("uuid", StringComparison.OrdinalIgnoreCase) is JToken directUuid)
                    {
                        result["uuid"] = directUuid.DeepClone();
                    }
                    if (contents.GetValue("name", StringComparison.OrdinalIgnoreCase) is JToken entityName)
                    {
                        result["name"] = entityName is JObject || entityName is JArray ? ConvertLegacyJsonToModern(entityName) : entityName.DeepClone();
                    }
                    return result;
                }
                return obj.DeepClone();
            }
            return obj.DeepClone();
        }

        private static JToken ConvertModernJsonToLegacy(JToken token, WrittenBookVersionProfile profile)
        {
            if (token is JArray array)
            {
                JArray result = [];
                foreach (JToken item in array)
                {
                    result.Add(ConvertModernJsonToLegacy(item, profile));
                }
                return result;
            }
            if (token is JObject obj)
            {
                JObject result = new();
                foreach (JProperty property in obj.Properties())
                {
                    string name = property.Name;
                    if (string.Equals(name, "click_event", StringComparison.OrdinalIgnoreCase))
                    {
                        result["clickEvent"] = ConvertModernClickEventToLegacy(property.Value);
                    }
                    else if (string.Equals(name, "hover_event", StringComparison.OrdinalIgnoreCase))
                    {
                        result["hoverEvent"] = ConvertModernHoverEventToLegacy(property.Value, profile);
                    }
                    else if (name == "extra" && property.Value is JArray extraArray)
                    {
                        result[name] = new JArray(extraArray.Select(item => ConvertModernJsonToLegacy(item, profile)));
                    }
                    else if (name == "with" && property.Value is JArray withArray)
                    {
                        result[name] = new JArray(withArray.Select(item => item is JObject || item is JArray ? ConvertModernJsonToLegacy(item, profile) : item.DeepClone()));
                    }
                    else
                    {
                        result[name] = property.Value.DeepClone();
                    }
                }
                return result;
            }
            return token.DeepClone();
        }

        private static JToken ConvertModernClickEventToLegacy(JToken payload)
        {
            if (payload is not JObject obj)
            {
                return payload?.DeepClone();
            }
            JObject result = new();
            foreach (JProperty property in obj.Properties())
            {
                result[property.Name] = property.Value.DeepClone();
            }
            string action = obj.GetValue("action", StringComparison.OrdinalIgnoreCase)?.ToString() ?? string.Empty;
            switch (action)
            {
                case "open_url":
                    RenameJsonProperty(result, "url", "value");
                    break;
                case "run_command":
                case "suggest_command":
                    RenameJsonProperty(result, "command", "value");
                    break;
                case "change_page":
                    if (result.Property("page", StringComparison.OrdinalIgnoreCase) is JProperty pageProperty)
                    {
                        string pageText = pageProperty.Value.ToString();
                        pageProperty.Remove();
                        result["value"] = pageText;
                    }
                    break;
            }
            return result;
        }

        private static JToken ConvertModernHoverEventToLegacy(JToken payload, WrittenBookVersionProfile profile)
        {
            if (payload is not JObject obj)
            {
                return payload?.DeepClone();
            }
            string action = obj.GetValue("action", StringComparison.OrdinalIgnoreCase)?.ToString() ?? string.Empty;
            if (action == "show_text")
            {
                JObject result = new();
                JToken text = null;
                foreach (JProperty property in obj.Properties())
                {
                    if (string.Equals(property.Name, "value", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(property.Name, "contents", StringComparison.OrdinalIgnoreCase))
                    {
                        text ??= property.Value;
                        continue;
                    }
                    result[property.Name] = property.Value.DeepClone();
                }
                if (text is not null)
                {
                    JToken convertedText = text is JObject || text is JArray ? ConvertModernJsonToLegacy(text, profile) : text.DeepClone();
                    result[profile.SupportsHoverField("contents") ? "contents" : "value"] = convertedText;
                }
                return result;
            }
            if (action == "show_item")
            {
                if (!profile.SupportsHoverField("contents"))
                {
                    // 1.16 之前 hoverEvent.value 是物品 NBT 字符串（<1.16 没有 contents 槽位）。
                    string itemId = obj.GetValue("id", StringComparison.OrdinalIgnoreCase)?.ToString();
                    if (string.IsNullOrEmpty(itemId)
                        && obj.GetValue("contents", StringComparison.OrdinalIgnoreCase) is JObject legacyContents)
                    {
                        itemId = legacyContents.GetValue("id", StringComparison.OrdinalIgnoreCase)?.ToString();
                    }
                    JObject legacyResult = new();
                    foreach (JProperty property in obj.Properties())
                    {
                        if (string.Equals(property.Name, "action", StringComparison.OrdinalIgnoreCase))
                        {
                            legacyResult[property.Name] = property.Value.DeepClone();
                        }
                    }
                    if (!string.IsNullOrEmpty(itemId))
                    {
                        legacyResult["value"] = "{id:\"" + itemId.Replace("\"", "\\\"") + "\",Count:1b}";
                    }
                    return legacyResult;
                }
                if (obj.GetValue("contents", StringComparison.OrdinalIgnoreCase) is JObject)
                {
                    return obj.DeepClone();
                }
                JObject result = new();
                JObject contents = new();
                foreach (JProperty property in obj.Properties())
                {
                    string name = property.Name;
                    if (string.Equals(name, "action", StringComparison.OrdinalIgnoreCase))
                    {
                        result[name] = property.Value.DeepClone();
                    }
                    else
                    {
                        contents[name] = property.Value.DeepClone();
                    }
                }
                result["contents"] = contents;
                return result;
            }
            if (action == "show_entity")
            {
                if (!profile.SupportsHoverField("contents"))
                {
                    // 1.16 之前 hoverEvent.value 是 {type,id,name} 对象。
                    JObject legacyResult = new();
                    JObject legacyValue = new();
                    foreach (JProperty property in obj.Properties())
                    {
                        string name = property.Name;
                        if (string.Equals(name, "action", StringComparison.OrdinalIgnoreCase))
                        {
                            legacyResult[name] = property.Value.DeepClone();
                        }
                        else if (string.Equals(name, "id", StringComparison.OrdinalIgnoreCase))
                        {
                            legacyValue["type"] = property.Value.DeepClone();
                        }
                        else if (string.Equals(name, "uuid", StringComparison.OrdinalIgnoreCase))
                        {
                            legacyValue["id"] = property.Value.DeepClone();
                        }
                        else if (string.Equals(name, "name", StringComparison.OrdinalIgnoreCase))
                        {
                            legacyValue["name"] = ConvertLegacyNameToken(property.Value);
                        }
                        else if (string.Equals(name, "contents", StringComparison.OrdinalIgnoreCase) && property.Value is JObject legacyContents)
                        {
                            if (legacyContents.GetValue("type", StringComparison.OrdinalIgnoreCase) is JToken legacyType)
                            {
                                legacyValue["type"] = legacyType.DeepClone();
                            }
                            if (legacyContents.GetValue("id", StringComparison.OrdinalIgnoreCase) is JToken legacyId)
                            {
                                legacyValue["id"] = legacyId.DeepClone();
                            }
                            if (legacyContents.GetValue("name", StringComparison.OrdinalIgnoreCase) is JToken legacyName)
                            {
                                legacyValue["name"] = ConvertLegacyNameToken(legacyName);
                            }
                        }
                    }
                    legacyResult["value"] = legacyValue;
                    return legacyResult;
                }
                if (obj.GetValue("contents", StringComparison.OrdinalIgnoreCase) is JObject)
                {
                    return obj.DeepClone();
                }
                JObject result = new();
                JObject contents = new();
                foreach (JProperty property in obj.Properties())
                {
                    string name = property.Name;
                    if (string.Equals(name, "action", StringComparison.OrdinalIgnoreCase))
                    {
                        result[name] = property.Value.DeepClone();
                    }
                    else if (string.Equals(name, "id", StringComparison.OrdinalIgnoreCase))
                    {
                        contents["type"] = property.Value.DeepClone();
                    }
                    else if (string.Equals(name, "uuid", StringComparison.OrdinalIgnoreCase))
                    {
                        contents["id"] = property.Value.DeepClone();
                    }
                    else if (string.Equals(name, "name", StringComparison.OrdinalIgnoreCase))
                    {
                        contents["name"] = property.Value is JObject || property.Value is JArray
                            ? ConvertModernJsonToLegacy(property.Value, profile)
                            : property.Value.DeepClone();
                    }
                    else
                    {
                        contents[name] = property.Value.DeepClone();
                    }
                }
                result["contents"] = contents;
                return result;
            }
            return obj.DeepClone();
        }

        private static JToken ConvertLegacyNameToken(JToken token)
        {
            if (token is JValue value)
            {
                return new JValue(value.Value?.ToString() ?? string.Empty);
            }
            if (token is JObject obj)
            {
                JToken text = obj.GetValue("text", StringComparison.OrdinalIgnoreCase);
                if (text is not null)
                {
                    return ConvertLegacyNameToken(text);
                }
                JToken translate = obj.GetValue("translate", StringComparison.OrdinalIgnoreCase);
                if (translate is not null)
                {
                    return new JValue(translate.ToString());
                }
            }
            return new JValue(token?.ToString() ?? string.Empty);
        }

        private static void RenameJsonProperty(JObject obj, string oldName, string newName)
        {
            JProperty property = obj.Property(oldName, StringComparison.OrdinalIgnoreCase);
            if (property is null || obj.Property(newName, StringComparison.OrdinalIgnoreCase) is not null)
            {
                return;
            }
            JToken value = property.Value.DeepClone();
            property.Remove();
            obj[newName] = value;
        }

        private static bool IsEmptyBookPage(WrittenBookPage page)
        {
            List<WrittenBookParagraphSnapshot> paragraphs = WrittenBookDocumentCodec.Flatten(page.Document);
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
    }
}
