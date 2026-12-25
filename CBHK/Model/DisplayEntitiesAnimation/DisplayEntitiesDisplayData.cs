using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>
/// 节点展示内容的编辑器规范结构。字段按节点类型分组；写回时基于原 <c>display</c> 对象深拷贝覆盖已知键，
/// 未知键与嵌套未知键原样保留。
/// </summary>
public sealed class DisplayEntitiesDisplayData
{
    public const string DefaultItemTransform = "fixed";

    // 通用展示属性
    public string Billboard { get; set; } = string.Empty;
    public int? BrightnessSky { get; set; }
    public int? BrightnessBlock { get; set; }
    public double? Width { get; set; }
    public double? Height { get; set; }
    public double? ViewRange { get; set; }
    public double? ShadowRadius { get; set; }
    public double? ShadowStrength { get; set; }
    public int? GlowColorOverride { get; set; }
    public int? StartInterpolation { get; set; }
    public int? InterpolationDuration { get; set; }
    public int? TeleportDuration { get; set; }

    // ItemDisplayer
    public string Item { get; set; } = string.Empty;
    public string ItemTransform { get; set; } = DefaultItemTransform;

    // BlockDisplayer
    public string BlockStateName { get; set; } = string.Empty;
    public Dictionary<string, string> BlockStateProperties { get; } = new(StringComparer.Ordinal);

    // TextDisplayer
    public string Text { get; set; } = string.Empty;
    public bool TextAsComponent { get; set; }
    public string TextComponentJson { get; set; } = string.Empty;
    public int? LineWidth { get; set; }
    public string TextAlignment { get; set; } = string.Empty;
    public int? Background { get; set; }
    public bool? Shadow { get; set; }
    public bool? SeeThrough { get; set; }
    public bool? DefaultBackground { get; set; }

    public DisplayEntitiesDisplayData Clone()
    {
        DisplayEntitiesDisplayData clone = new()
        {
            Billboard = Billboard,
            BrightnessSky = BrightnessSky,
            BrightnessBlock = BrightnessBlock,
            Width = Width,
            Height = Height,
            ViewRange = ViewRange,
            ShadowRadius = ShadowRadius,
            ShadowStrength = ShadowStrength,
            GlowColorOverride = GlowColorOverride,
            StartInterpolation = StartInterpolation,
            InterpolationDuration = InterpolationDuration,
            TeleportDuration = TeleportDuration,
            Item = Item,
            ItemTransform = ItemTransform,
            BlockStateName = BlockStateName,
            Text = Text,
            TextAsComponent = TextAsComponent,
            TextComponentJson = TextComponentJson,
            LineWidth = LineWidth,
            TextAlignment = TextAlignment,
            Background = Background,
            Shadow = Shadow,
            SeeThrough = SeeThrough,
            DefaultBackground = DefaultBackground,
        };
        foreach (KeyValuePair<string, string> pair in BlockStateProperties)
        {
            clone.BlockStateProperties[pair.Key] = pair.Value;
        }
        return clone;
    }

    public override bool Equals(object obj)
    {
        if (obj is not DisplayEntitiesDisplayData other)
        {
            return false;
        }
        return string.Equals(Billboard, other.Billboard, StringComparison.Ordinal)
            && BrightnessSky == other.BrightnessSky
            && BrightnessBlock == other.BrightnessBlock
            && Nullable.Equals(Width, other.Width)
            && Nullable.Equals(Height, other.Height)
            && Nullable.Equals(ViewRange, other.ViewRange)
            && Nullable.Equals(ShadowRadius, other.ShadowRadius)
            && Nullable.Equals(ShadowStrength, other.ShadowStrength)
            && GlowColorOverride == other.GlowColorOverride
            && StartInterpolation == other.StartInterpolation
            && InterpolationDuration == other.InterpolationDuration
            && TeleportDuration == other.TeleportDuration
            && string.Equals(Item, other.Item, StringComparison.Ordinal)
            && string.Equals(ItemTransform, other.ItemTransform, StringComparison.Ordinal)
            && string.Equals(BlockStateName, other.BlockStateName, StringComparison.Ordinal)
            && string.Equals(Text, other.Text, StringComparison.Ordinal)
            && TextAsComponent == other.TextAsComponent
            && string.Equals(TextComponentJson, other.TextComponentJson, StringComparison.Ordinal)
            && LineWidth == other.LineWidth
            && string.Equals(TextAlignment, other.TextAlignment, StringComparison.Ordinal)
            && Background == other.Background
            && Shadow == other.Shadow
            && SeeThrough == other.SeeThrough
            && DefaultBackground == other.DefaultBackground
            && PropertiesEqual(BlockStateProperties, other.BlockStateProperties);
    }

    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(Billboard, StringComparer.Ordinal);
        hash.Add(BrightnessSky);
        hash.Add(BrightnessBlock);
        hash.Add(Width);
        hash.Add(Height);
        hash.Add(ViewRange);
        hash.Add(ShadowRadius);
        hash.Add(ShadowStrength);
        hash.Add(GlowColorOverride);
        hash.Add(StartInterpolation);
        hash.Add(InterpolationDuration);
        hash.Add(TeleportDuration);
        hash.Add(Item, StringComparer.Ordinal);
        hash.Add(ItemTransform, StringComparer.Ordinal);
        hash.Add(BlockStateName, StringComparer.Ordinal);
        hash.Add(Text, StringComparer.Ordinal);
        hash.Add(TextAsComponent);
        hash.Add(TextComponentJson, StringComparer.Ordinal);
        hash.Add(LineWidth);
        hash.Add(TextAlignment, StringComparer.Ordinal);
        hash.Add(Background);
        hash.Add(Shadow);
        hash.Add(SeeThrough);
        hash.Add(DefaultBackground);
        return hash.ToHashCode();
    }

    private static bool PropertiesEqual(Dictionary<string, string> left, Dictionary<string, string> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }
        foreach (KeyValuePair<string, string> pair in left)
        {
            if (!right.TryGetValue(pair.Key, out string value) || !string.Equals(pair.Value, value, StringComparison.Ordinal))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>读取 <c>display</c> 对象；缺省字段留空，已知字段类型错误返回中文原因。</summary>
    public static bool TryRead(JsonNode node, string context, out DisplayEntitiesDisplayData data, out string error)
    {
        data = new DisplayEntitiesDisplayData();
        error = string.Empty;
        if (node is null)
        {
            return true;
        }
        if (node is not JsonObject obj)
        {
            error = $"{context}：display 必须是对象";
            return false;
        }

        if (obj.TryGetPropertyValue("billboard", out JsonNode billboardNode))
        {
            if (!TryReadString(billboardNode, "display.billboard", context, out string billboard, out error))
            {
                return false;
            }
            data.Billboard = billboard;
        }

        if (obj.TryGetPropertyValue("brightness", out JsonNode brightnessNode) && brightnessNode is not null)
        {
            if (brightnessNode is not JsonObject brightness)
            {
                error = $"{context}：display.brightness 必须是对象";
                return false;
            }
            if (brightness.TryGetPropertyValue("sky", out JsonNode skyNode) && skyNode is not null)
            {
                if (!TryReadInt(skyNode, "display.brightness.sky", context, out int sky, out error))
                {
                    return false;
                }
                data.BrightnessSky = sky;
            }
            if (brightness.TryGetPropertyValue("block", out JsonNode blockNode) && blockNode is not null)
            {
                if (!TryReadInt(blockNode, "display.brightness.block", context, out int block, out error))
                {
                    return false;
                }
                data.BrightnessBlock = block;
            }
        }

        if (!TryReadOptionalDouble(obj, "width", "display.width", context, out double? width, out error)
            || !TryReadOptionalDouble(obj, "height", "display.height", context, out double? height, out error)
            || !TryReadOptionalDouble(obj, "view_range", "display.view_range", context, out double? viewRange, out error)
            || !TryReadOptionalDouble(obj, "shadow_radius", "display.shadow_radius", context, out double? shadowRadius, out error)
            || !TryReadOptionalDouble(obj, "shadow_strength", "display.shadow_strength", context, out double? shadowStrength, out error))
        {
            return false;
        }
        data.Width = width;
        data.Height = height;
        data.ViewRange = viewRange;
        data.ShadowRadius = shadowRadius;
        data.ShadowStrength = shadowStrength;

        if (!TryReadOptionalInt(obj, "start_interpolation", "display.start_interpolation", context, out int? startInterpolation, out error)
            || !TryReadOptionalInt(obj, "interpolation_duration", "display.interpolation_duration", context, out int? interpolationDuration, out error)
            || !TryReadOptionalInt(obj, "teleport_duration", "display.teleport_duration", context, out int? teleportDuration, out error))
        {
            return false;
        }
        data.StartInterpolation = startInterpolation;
        data.InterpolationDuration = interpolationDuration;
        data.TeleportDuration = teleportDuration;

        if (obj.TryGetPropertyValue("glow_color_override", out JsonNode glowNode) && glowNode is not null)
        {
            if (!TryReadInt(glowNode, "display.glow_color_override", context, out int glow, out error))
            {
                return false;
            }
            data.GlowColorOverride = glow;
        }

        if (obj.TryGetPropertyValue("item", out JsonNode itemNode) && itemNode is not null)
        {
            if (!TryReadString(itemNode, "display.item", context, out string item, out error))
            {
                return false;
            }
            data.Item = item;
        }

        if (obj.TryGetPropertyValue("item_transform", out JsonNode itemTransformNode) && itemTransformNode is not null)
        {
            if (!TryReadString(itemTransformNode, "display.item_transform", context, out string itemTransform, out error))
            {
                return false;
            }
            data.ItemTransform = itemTransform;
        }

        if (obj.TryGetPropertyValue("block_state", out JsonNode blockStateNode) && blockStateNode is not null)
        {
            if (!TryReadBlockState(blockStateNode, context, data, out error))
            {
                return false;
            }
        }

        if (obj.TryGetPropertyValue("text", out JsonNode textNode) && textNode is not null)
        {
            if (!TryReadText(textNode, context, data, out error))
            {
                return false;
            }
        }

        if (!TryReadOptionalInt(obj, "line_width", "display.line_width", context, out int? lineWidth, out error))
        {
            return false;
        }
        data.LineWidth = lineWidth;

        if (obj.TryGetPropertyValue("alignment", out JsonNode alignmentNode) && alignmentNode is not null)
        {
            if (!TryReadString(alignmentNode, "display.alignment", context, out string alignment, out error))
            {
                return false;
            }
            data.TextAlignment = alignment;
        }

        if (obj.TryGetPropertyValue("background", out JsonNode backgroundNode) && backgroundNode is not null)
        {
            if (!TryReadInt(backgroundNode, "display.background", context, out int background, out error))
            {
                return false;
            }
            data.Background = background;
        }

        if (!TryReadOptionalBool(obj, "shadow", "display.shadow", context, out bool? shadow, out error)
            || !TryReadOptionalBool(obj, "see_through", "display.see_through", context, out bool? seeThrough, out error)
            || !TryReadOptionalBool(obj, "default_background", "display.default_background", context, out bool? defaultBackground, out error))
        {
            return false;
        }
        data.Shadow = shadow;
        data.SeeThrough = seeThrough;
        data.DefaultBackground = defaultBackground;

        return true;
    }

    /// <summary>
    /// 把已知键覆盖写入 <paramref name="display"/>。调用方应传入从节点原 JSON 深拷贝出的 display 对象，
    /// 这样未知键与嵌套未知键都会保留。
    /// </summary>
    public void WriteTo(JsonObject display, DisplayEntitiesAnimationNodeKind kind)
    {
        WriteOptional(display, "billboard", Billboard);
        WriteBrightness(display);
        WriteOptional(display, "width", Width);
        WriteOptional(display, "height", Height);
        WriteOptional(display, "view_range", ViewRange);
        WriteOptional(display, "shadow_radius", ShadowRadius);
        WriteOptional(display, "shadow_strength", ShadowStrength);
        WriteOptional(display, "glow_color_override", GlowColorOverride);
        WriteOptional(display, "start_interpolation", StartInterpolation);
        WriteOptional(display, "interpolation_duration", InterpolationDuration);
        WriteOptional(display, "teleport_duration", TeleportDuration);

        WriteOptional(display, "item", Item);
        WriteOptional(display, "item_transform", string.IsNullOrEmpty(ItemTransform) ? (kind == DisplayEntitiesAnimationNodeKind.ItemDisplayer ? DefaultItemTransform : string.Empty) : ItemTransform);

        WriteBlockState(display);

        WriteText(display);
        WriteOptional(display, "line_width", LineWidth);
        WriteOptional(display, "alignment", TextAlignment);
        WriteOptional(display, "background", Background);
        WriteOptional(display, "shadow", Shadow);
        WriteOptional(display, "see_through", SeeThrough);
        WriteOptional(display, "default_background", DefaultBackground);
    }

    /// <summary>写入可选字段：null 或空字符串移除键，其余写入对应 JSON 值。</summary>
    private static void WriteOptional<T>(JsonObject target, string key, T value)
    {
        if (value is null || (value is string text && text.Length == 0))
        {
            target.Remove(key);
            return;
        }
        target[key] = JsonValue.Create(value);
    }

    private void WriteBrightness(JsonObject target)
    {
        if (!BrightnessSky.HasValue && !BrightnessBlock.HasValue)
        {
            target.Remove("brightness");
            return;
        }
        JsonObject brightness = target["brightness"] as JsonObject ?? new JsonObject();
        if (BrightnessSky.HasValue)
        {
            brightness["sky"] = BrightnessSky.Value;
        }
        else
        {
            brightness.Remove("sky");
        }
        if (BrightnessBlock.HasValue)
        {
            brightness["block"] = BrightnessBlock.Value;
        }
        else
        {
            brightness.Remove("block");
        }
        target["brightness"] = brightness;
    }

    private void WriteBlockState(JsonObject display)
    {
        if (string.IsNullOrEmpty(BlockStateName) && BlockStateProperties.Count == 0)
        {
            display.Remove("block_state");
            return;
        }
        JsonObject blockState = display["block_state"] as JsonObject ?? new JsonObject();
        if (!string.IsNullOrEmpty(BlockStateName))
        {
            blockState["name"] = BlockStateName;
        }
        else
        {
            blockState.Remove("name");
        }
        if (BlockStateProperties.Count == 0)
        {
            blockState.Remove("properties");
        }
        else
        {
            JsonObject properties = blockState["properties"] as JsonObject ?? new JsonObject();
            foreach (KeyValuePair<string, string> pair in BlockStateProperties)
            {
                properties[pair.Key] = pair.Value;
            }
            blockState["properties"] = properties;
        }
        display["block_state"] = blockState;
    }

    private void WriteText(JsonObject display)
    {
        if (TextAsComponent && !string.IsNullOrWhiteSpace(TextComponentJson))
        {
            try
            {
                display["text"] = JsonNode.Parse(TextComponentJson);
                return;
            }
            catch (System.Text.Json.JsonException)
            {
            }
        }
        if (string.IsNullOrEmpty(Text))
        {
            display.Remove("text");
        }
        else
        {
            display["text"] = Text;
        }
    }

    private static bool TryReadBlockState(JsonNode node, string context, DisplayEntitiesDisplayData data, out string error)
    {
        error = string.Empty;
        if (node is JsonValue value && value.TryGetValue(out string name))
        {
            data.BlockStateName = name;
            return true;
        }
        if (node is not JsonObject blockState)
        {
            error = $"{context}：display.block_state 必须是字符串或对象";
            return false;
        }
        if (blockState.TryGetPropertyValue("name", out JsonNode nameNode) && nameNode is not null)
        {
            if (!TryReadString(nameNode, "display.block_state.name", context, out string nameText, out error))
            {
                return false;
            }
            data.BlockStateName = nameText;
        }
        if (blockState.TryGetPropertyValue("properties", out JsonNode propertiesNode) && propertiesNode is not null)
        {
            if (propertiesNode is not JsonObject properties)
            {
                error = $"{context}：display.block_state.properties 必须是对象";
                return false;
            }
            foreach (KeyValuePair<string, JsonNode> pair in properties)
            {
                if (pair.Value is JsonValue propertyValue)
                {
                    if (propertyValue.TryGetValue(out string textValue))
                    {
                        data.BlockStateProperties[pair.Key] = textValue;
                        continue;
                    }
                    if (propertyValue.TryGetValue(out bool boolValue))
                    {
                        data.BlockStateProperties[pair.Key] = boolValue ? "true" : "false";
                        continue;
                    }
                    if (propertyValue.TryGetValue(out double numberValue) && DisplayEntitiesTransform.IsFinite(numberValue))
                    {
                        data.BlockStateProperties[pair.Key] = numberValue.ToString(CultureInfo.InvariantCulture);
                        continue;
                    }
                }
                error = $"{context}：display.block_state.properties.{pair.Key} 必须是字符串、数字或布尔值";
                return false;
            }
        }
        return true;
    }

    private static bool TryReadText(JsonNode node, string context, DisplayEntitiesDisplayData data, out string error)
    {
        error = string.Empty;
        if (node is JsonValue value && value.TryGetValue(out string text))
        {
            data.Text = text;
            data.TextAsComponent = false;
            data.TextComponentJson = string.Empty;
            return true;
        }
        if (node is JsonObject || node is JsonArray)
        {
            data.TextAsComponent = true;
            data.TextComponentJson = node.ToJsonString();
            data.Text = data.TextComponentJson;
            return true;
        }
        error = $"{context}：display.text 必须是字符串或文本组件结构";
        return false;
    }

    private static bool TryReadOptionalDouble(JsonObject obj, string key, string field, string context, out double? value, out string error)
    {
        value = null;
        error = string.Empty;
        if (!obj.TryGetPropertyValue(key, out JsonNode node) || node is null)
        {
            return true;
        }
        if (node is not JsonValue jsonValue || !jsonValue.TryGetValue(out double number) || !DisplayEntitiesTransform.IsFinite(number))
        {
            error = $"{context}：{field} 必须是有限数字";
            return false;
        }
        value = number;
        return true;
    }

    private static bool TryReadOptionalInt(JsonObject obj, string key, string field, string context, out int? value, out string error)
    {
        value = null;
        error = string.Empty;
        if (!obj.TryGetPropertyValue(key, out JsonNode node) || node is null)
        {
            return true;
        }
        if (!TryReadInt(node, field, context, out int number, out error))
        {
            return false;
        }
        value = number;
        return true;
    }

    private static bool TryReadOptionalBool(JsonObject obj, string key, string field, string context, out bool? value, out string error)
    {
        value = null;
        error = string.Empty;
        if (!obj.TryGetPropertyValue(key, out JsonNode node) || node is null)
        {
            return true;
        }
        if (node is not JsonValue jsonValue || !jsonValue.TryGetValue(out bool flag))
        {
            error = $"{context}：{field} 必须是布尔值";
            return false;
        }
        value = flag;
        return true;
    }

    private static bool TryReadString(JsonNode node, string field, string context, out string result, out string error)
    {
        result = string.Empty;
        error = string.Empty;
        if (node is not JsonValue value || !value.TryGetValue(out string text))
        {
            error = $"{context}：{field} 必须是字符串";
            return false;
        }
        result = text;
        return true;
    }

    private static bool TryReadInt(JsonNode node, string field, string context, out int result, out string error)
    {
        result = 0;
        error = string.Empty;
        if (node is not JsonValue value || !value.TryGetValue(out int number))
        {
            error = $"{context}：{field} 必须是整数";
            return false;
        }
        result = number;
        return true;
    }
}
