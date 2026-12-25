using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using CBHK.Model.DisplayEntitiesAnimation;

namespace CBHK.Utility.Data.DisplayEntities;

public enum DisplayEntitiesCommandMode
{
    CurrentTime,
    FullAnimation,
}

public sealed class DisplayEntitiesCommandResult
{
    public bool Success { get; init; }
    public string Error { get; init; } = string.Empty;
    public IReadOnlyList<string> Commands { get; init; } = Array.Empty<string>();
    public string Text => string.Join("\n", Commands);
}

/// <summary>
/// 展示实体命令写出器：输入场景快照 + 输出档案，输出当前时刻静态 summon 或按 tick 分组的完整动画命令。
/// 层级在世界中拍平：每个展示实体世界矩阵经 Decompose 折成 canonical transformation；轴心不写入命令。
/// </summary>
public static class DisplayEntitiesCommandWriter
{
    private sealed class DisplayerInfo
    {
        public DisplayEntitiesNodeSnapshot Node;
        public bool AncestorAnimated;
        public string EntityId;
        public string Tag;
    }

    public static DisplayEntitiesCommandResult Generate(
        DisplayEntitiesSceneSnapshot snapshot,
        string targetVersion,
        DisplayEntitiesCommandMode mode,
        double currentTick = 0,
        string namespaceHint = null)
    {
        if (snapshot is null)
        {
            return Fail("场景快照为空");
        }
        DisplayEntitiesOutputProfile profile = DisplayEntitiesOutputProfile.TryCreate(targetVersion, out string profileError);
        if (profile is null)
        {
            return Fail(profileError);
        }

        List<DisplayerInfo> displayers = [];
        foreach (DisplayEntitiesNodeSnapshot node in snapshot.Nodes ?? [])
        {
            CollectDisplayers(node, false, profile, displayers);
        }
        if (displayers.Count == 0)
        {
            return Fail("场景中没有可召唤的展示实体节点");
        }
        AssignTags(displayers, namespaceHint);

        Dictionary<int, DisplayEntitiesEvaluationResult> cache = [];
        DisplayEntitiesEvaluationResult EvaluateAt(int tick)
        {
            if (!cache.TryGetValue(tick, out DisplayEntitiesEvaluationResult result))
            {
                result = DisplayEntitiesSceneEvaluator.Evaluate(snapshot, tick);
                cache[tick] = result;
            }
            return result;
        }

        try
        {
            List<string> lines = [];
            if (mode == DisplayEntitiesCommandMode.CurrentTime)
            {
                DisplayEntitiesEvaluationResult evaluation = DisplayEntitiesSceneEvaluator.Evaluate(snapshot, currentTick);
                string tickText = FormatTick(currentTick);
                lines.Add($"# t={tickText}");
                foreach (DisplayerInfo info in displayers)
                {
                    DisplayEntitiesTransform world = GetWorldTransform(evaluation, info.Node.Id);
                    lines.Add(BuildSummonCommand(profile, info, world));
                }
                return new DisplayEntitiesCommandResult { Success = true, Commands = lines };
            }

            Dictionary<int, List<string>> byTick = [];
            void AddCommand(int tick, string command)
            {
                if (!byTick.TryGetValue(tick, out List<string> list))
                {
                    list = [];
                    byTick[tick] = list;
                }
                list.Add(command);
            }

            DisplayEntitiesEvaluationResult first = EvaluateAt(0);
            foreach (DisplayerInfo info in displayers)
            {
                DisplayEntitiesTransform world = GetWorldTransform(first, info.Node.Id);
                AddCommand(0, BuildSummonCommand(profile, info, world));
            }

            int duration = Math.Max(1, snapshot.Settings?.Duration ?? DisplayEntitiesSceneSettings.DefaultDuration);
            foreach (DisplayerInfo info in displayers)
            {
                if (info.AncestorAnimated)
                {
                    for (int tick = 0; tick < duration; tick++)
                    {
                        DisplayEntitiesEvaluationResult evaluation = EvaluateAt(tick + 1);
                        DisplayEntitiesTransform world = GetWorldTransform(evaluation, info.Node.Id);
                        AddCommand(tick, BuildMergeCommand(profile, info, world, 1));
                    }
                    continue;
                }
                List<DisplayEntitiesKeyframe> frames = info.Node.Keyframes?.ToList() ?? [];
                frames.Sort((left, right) => left.Tick.CompareTo(right.Tick));
                if (frames.Count <= 1)
                {
                    continue;
                }
                for (int index = 1; index < frames.Count; index++)
                {
                    DisplayEntitiesKeyframe previous = frames[index - 1];
                    DisplayEntitiesKeyframe current = frames[index];
                    if (current.Tick <= previous.Tick)
                    {
                        continue;
                    }
                    DisplayEntitiesEvaluationResult evaluation = EvaluateAt(current.Tick);
                    DisplayEntitiesTransform world = GetWorldTransform(evaluation, info.Node.Id);
                    if (current.Interpolation == DisplayEntitiesKeyframeInterpolation.Step)
                    {
                        AddCommand(current.Tick, BuildMergeCommand(profile, info, world, 0));
                    }
                    else
                    {
                        int interpolationDuration = current.Tick - previous.Tick;
                        AddCommand(previous.Tick, BuildMergeCommand(profile, info, world, interpolationDuration));
                    }
                }
            }

            if (snapshot.Settings?.Loop == true)
            {
                lines.Add("# loop=true：纯命令序列仅生成一周期");
            }
            foreach (int tick in byTick.Keys.OrderBy(key => key))
            {
                List<string> commands = byTick[tick];
                if (commands.Count == 0)
                {
                    continue;
                }
                lines.Add($"# t={tick.ToString(CultureInfo.InvariantCulture)}");
                lines.AddRange(commands);
            }
            return new DisplayEntitiesCommandResult { Success = true, Commands = lines };
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or FormatException)
        {
            return Fail(exception.Message);
        }
    }

    private static void CollectDisplayers(
        DisplayEntitiesNodeSnapshot node,
        bool ancestorAnimated,
        DisplayEntitiesOutputProfile profile,
        List<DisplayerInfo> displayers)
    {
        if (node is null)
        {
            return;
        }
        string entityId = profile.GetEntityId(node.Kind);
        if (entityId is not null)
        {
            displayers.Add(new DisplayerInfo
            {
                Node = node,
                AncestorAnimated = ancestorAnimated,
                EntityId = entityId,
            });
        }
        bool childAncestorAnimated = ancestorAnimated || (node.Keyframes is not null && node.Keyframes.Count > 0);
        foreach (DisplayEntitiesNodeSnapshot child in node.Children ?? [])
        {
            CollectDisplayers(child, childAncestorAnimated, profile, displayers);
        }
    }

    private static void AssignTags(List<DisplayerInfo> displayers, string namespaceHint)
    {
        string prefix = SanitizeTagPart(string.IsNullOrWhiteSpace(namespaceHint) ? "display" : namespaceHint);
        HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
        int index = 0;
        foreach (DisplayerInfo info in displayers)
        {
            index++;
            string idPart = SanitizeTagPart(string.IsNullOrEmpty(info.Node.Id) ? index.ToString(CultureInfo.InvariantCulture) : info.Node.Id);
            if (string.IsNullOrEmpty(idPart))
            {
                idPart = index.ToString(CultureInfo.InvariantCulture);
            }
            string baseTag = $"{prefix}_{idPart}";
            string tag = baseTag;
            int suffix = 2;
            while (!used.Add(tag))
            {
                tag = $"{baseTag}_{suffix}";
                suffix++;
            }
            info.Tag = tag;
        }
    }

    private static string SanitizeTagPart(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }
        System.Text.StringBuilder builder = new(text.Length);
        foreach (char c in text)
        {
            if (char.IsLetterOrDigit(c) || c == '_' || c == '-')
            {
                builder.Append(c);
            }
            else
            {
                builder.Append('_');
            }
        }
        return builder.ToString();
    }

    private static DisplayEntitiesTransform GetWorldTransform(DisplayEntitiesEvaluationResult evaluation, string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId) || !evaluation.ById.TryGetValue(nodeId, out DisplayEntitiesEvaluatedNode evaluated))
        {
            return DisplayEntitiesTransform.Identity;
        }
        return DisplayEntitiesTransform.FromMatrix(evaluated.WorldMatrix);
    }

    private static string BuildSummonCommand(DisplayEntitiesOutputProfile profile, DisplayerInfo info, DisplayEntitiesTransform worldTransform)
    {
        List<KeyValuePair<string, string>> fields = BuildDisplayFields(profile, info.Node);
        fields.Add(DisplayEntitiesSnbtWriter.Pair(profile.TransformationKey, DisplayEntitiesSnbtWriter.BuildTransformation(worldTransform)));
        fields.Add(DisplayEntitiesSnbtWriter.Pair("Tags", DisplayEntitiesSnbtWriter.BuildStringList([info.Tag])));
        return $"summon {info.EntityId} ~ ~ ~ {DisplayEntitiesSnbtWriter.BuildCompound(fields)}";
    }

    private static string BuildMergeCommand(DisplayEntitiesOutputProfile profile, DisplayerInfo info, DisplayEntitiesTransform worldTransform, int interpolationDuration)
    {
        List<KeyValuePair<string, string>> fields =
        [
            DisplayEntitiesSnbtWriter.Pair(profile.TransformationKey, DisplayEntitiesSnbtWriter.BuildTransformation(worldTransform)),
            DisplayEntitiesSnbtWriter.Pair(profile.InterpolationDurationKey, DisplayEntitiesSnbtWriter.FormatInt(Math.Max(0, interpolationDuration))),
            DisplayEntitiesSnbtWriter.Pair(profile.StartInterpolationKey, DisplayEntitiesSnbtWriter.FormatInt(0)),
        ];
        string selector = $"@e[type={info.EntityId},tag={info.Tag},limit=1]";
        return $"data merge entity {selector} {DisplayEntitiesSnbtWriter.BuildCompound(fields)}";
    }

    private static List<KeyValuePair<string, string>> BuildDisplayFields(DisplayEntitiesOutputProfile profile, DisplayEntitiesNodeSnapshot node)
    {
        DisplayEntitiesDisplayData display = node.Display ?? new DisplayEntitiesDisplayData();
        List<KeyValuePair<string, string>> fields = [];
        if (!string.IsNullOrEmpty(display.Billboard))
        {
            fields.Add(DisplayEntitiesSnbtWriter.Pair("billboard", DisplayEntitiesSnbtWriter.Quote(display.Billboard)));
        }
        if (display.BrightnessSky.HasValue || display.BrightnessBlock.HasValue)
        {
            List<KeyValuePair<string, string>> brightness = [];
            if (display.BrightnessSky.HasValue)
            {
                brightness.Add(DisplayEntitiesSnbtWriter.Pair("sky", DisplayEntitiesSnbtWriter.FormatInt(display.BrightnessSky.Value)));
            }
            if (display.BrightnessBlock.HasValue)
            {
                brightness.Add(DisplayEntitiesSnbtWriter.Pair("block", DisplayEntitiesSnbtWriter.FormatInt(display.BrightnessBlock.Value)));
            }
            fields.Add(DisplayEntitiesSnbtWriter.Pair("brightness", DisplayEntitiesSnbtWriter.BuildCompound(brightness)));
        }
        AddFloatField(fields, "width", display.Width);
        AddFloatField(fields, "height", display.Height);
        AddFloatField(fields, "view_range", display.ViewRange);
        AddFloatField(fields, "shadow_radius", display.ShadowRadius);
        AddFloatField(fields, "shadow_strength", display.ShadowStrength);
        if (display.GlowColorOverride.HasValue)
        {
            fields.Add(DisplayEntitiesSnbtWriter.Pair("glow_color_override", DisplayEntitiesSnbtWriter.FormatInt(display.GlowColorOverride.Value)));
        }

        switch (node.Kind)
        {
            case DisplayEntitiesAnimationNodeKind.ItemDisplayer:
                if (!string.IsNullOrEmpty(display.Item))
                {
                    string countText = profile.UsesItemComponents ? "count:1" : "Count:1b";
                    fields.Add(DisplayEntitiesSnbtWriter.Pair("item", $"{{id:{DisplayEntitiesSnbtWriter.Quote(display.Item)},{countText}}}"));
                }
                string itemContext = string.IsNullOrEmpty(display.ItemTransform) ? DisplayEntitiesDisplayData.DefaultItemTransform : display.ItemTransform;
                fields.Add(DisplayEntitiesSnbtWriter.Pair(profile.ItemDisplayContextKey, DisplayEntitiesSnbtWriter.Quote(itemContext)));
                break;
            case DisplayEntitiesAnimationNodeKind.BlockDisplayer:
                if (!string.IsNullOrEmpty(display.BlockStateName) || display.BlockStateProperties.Count > 0)
                {
                    List<KeyValuePair<string, string>> blockState = [];
                    if (!string.IsNullOrEmpty(display.BlockStateName))
                    {
                        blockState.Add(DisplayEntitiesSnbtWriter.Pair("Name", DisplayEntitiesSnbtWriter.Quote(display.BlockStateName)));
                    }
                    if (display.BlockStateProperties.Count > 0)
                    {
                        List<KeyValuePair<string, string>> properties = [];
                        foreach (KeyValuePair<string, string> pair in display.BlockStateProperties.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                        {
                            properties.Add(DisplayEntitiesSnbtWriter.Pair(pair.Key, DisplayEntitiesSnbtWriter.Quote(pair.Value)));
                        }
                        blockState.Add(DisplayEntitiesSnbtWriter.Pair("Properties", DisplayEntitiesSnbtWriter.BuildCompound(properties)));
                    }
                    fields.Add(DisplayEntitiesSnbtWriter.Pair(profile.BlockStateKey, DisplayEntitiesSnbtWriter.BuildCompound(blockState)));
                }
                break;
            case DisplayEntitiesAnimationNodeKind.TextDisplayer:
                fields.Add(DisplayEntitiesSnbtWriter.Pair(profile.TextKey, BuildTextValue(profile, display)));
                if (display.LineWidth.HasValue)
                {
                    fields.Add(DisplayEntitiesSnbtWriter.Pair("line_width", DisplayEntitiesSnbtWriter.FormatInt(display.LineWidth.Value)));
                }
                if (!string.IsNullOrEmpty(display.TextAlignment))
                {
                    fields.Add(DisplayEntitiesSnbtWriter.Pair(profile.AlignmentKey, DisplayEntitiesSnbtWriter.Quote(display.TextAlignment)));
                }
                else if (profile.AlignmentRequired)
                {
                    fields.Add(DisplayEntitiesSnbtWriter.Pair(profile.AlignmentKey, DisplayEntitiesSnbtWriter.Quote("center")));
                }
                if (display.Background.HasValue)
                {
                    fields.Add(DisplayEntitiesSnbtWriter.Pair("background", DisplayEntitiesSnbtWriter.FormatInt(display.Background.Value)));
                }
                if (display.DefaultBackground.HasValue)
                {
                    fields.Add(DisplayEntitiesSnbtWriter.Pair("default_background", DisplayEntitiesSnbtWriter.FormatBool(display.DefaultBackground.Value)));
                }
                if (display.Shadow.HasValue)
                {
                    fields.Add(DisplayEntitiesSnbtWriter.Pair("shadow", DisplayEntitiesSnbtWriter.FormatBool(display.Shadow.Value)));
                }
                if (display.SeeThrough.HasValue)
                {
                    fields.Add(DisplayEntitiesSnbtWriter.Pair("see_through", DisplayEntitiesSnbtWriter.FormatBool(display.SeeThrough.Value)));
                }
                break;
        }
        return fields;
    }

    private static void AddFloatField(List<KeyValuePair<string, string>> fields, string key, double? value)
    {
        if (value.HasValue)
        {
            fields.Add(DisplayEntitiesSnbtWriter.Pair(key, DisplayEntitiesSnbtWriter.FormatFloat(value.Value)));
        }
    }

    private static string BuildTextValue(DisplayEntitiesOutputProfile profile, DisplayEntitiesDisplayData display)
    {
        if (profile.UsesTextComponent)
        {
            if (display.TextAsComponent && !string.IsNullOrWhiteSpace(display.TextComponentJson))
            {
                try
                {
                    JsonNode component = JsonNode.Parse(display.TextComponentJson);
                    return JsonToSnbt(component);
                }
                catch (JsonException)
                {
                }
            }
            return DisplayEntitiesSnbtWriter.Quote(display.Text ?? string.Empty);
        }
        if (display.TextAsComponent && !string.IsNullOrWhiteSpace(display.TextComponentJson))
        {
            return DisplayEntitiesSnbtWriter.Quote(display.TextComponentJson);
        }
        string jsonText = JsonSerializer.Serialize(display.Text ?? string.Empty, JsonOptions);
        return DisplayEntitiesSnbtWriter.Quote($"{{\"text\":{jsonText}}}");
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static string JsonToSnbt(JsonNode node)
    {
        switch (node)
        {
            case null:
                return DisplayEntitiesSnbtWriter.Quote(string.Empty);
            case JsonObject obj:
                List<KeyValuePair<string, string>> entries = [];
                foreach (KeyValuePair<string, JsonNode> pair in obj)
                {
                    entries.Add(DisplayEntitiesSnbtWriter.Pair(pair.Key, JsonToSnbt(pair.Value)));
                }
                return DisplayEntitiesSnbtWriter.BuildCompound(entries);
            case JsonArray array:
                List<string> items = [];
                foreach (JsonNode item in array)
                {
                    items.Add(JsonToSnbt(item));
                }
                return DisplayEntitiesSnbtWriter.BuildList(items);
            case JsonValue value:
                if (value.TryGetValue(out bool flag))
                {
                    return DisplayEntitiesSnbtWriter.FormatBool(flag);
                }
                if (value.TryGetValue(out string text))
                {
                    return DisplayEntitiesSnbtWriter.Quote(text);
                }
                if (value.TryGetValue(out int integer))
                {
                    return DisplayEntitiesSnbtWriter.FormatInt(integer);
                }
                if (value.TryGetValue(out double number))
                {
                    return DisplayEntitiesSnbtWriter.FormatDouble(number);
                }
                return DisplayEntitiesSnbtWriter.Quote(value.ToJsonString());
            default:
                return DisplayEntitiesSnbtWriter.Quote(node.ToJsonString());
        }
    }

    private static string FormatTick(double tick)
    {
        if (Math.Abs(tick - Math.Round(tick)) < 1e-9)
        {
            return ((long)Math.Round(tick)).ToString(CultureInfo.InvariantCulture);
        }
        return tick.ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static DisplayEntitiesCommandResult Fail(string error)
    {
        return new DisplayEntitiesCommandResult { Success = false, Error = error ?? "生成命令失败" };
    }
}
