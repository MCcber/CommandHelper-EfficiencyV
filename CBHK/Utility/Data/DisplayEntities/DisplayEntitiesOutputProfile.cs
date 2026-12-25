using System;
using System.Collections.Generic;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Utility.Data.Mcdoc;

namespace CBHK.Utility.Data.DisplayEntities;

/// <summary>
/// 展示实体输出档案：支持的 Minecraft 版本范围（1.19.4 至最新）与版本差异字段/形态集中于此。
/// 低于 1.19.4 明确提示不支持；transformation 统一输出 canonical 分解对象。
/// </summary>
public sealed class DisplayEntitiesOutputProfile
{
    public const string MinimumVersion = "1.19.4";

    private static readonly string[] KnownVersions =
    [
        "1.19.4", "1.20", "1.20.1", "1.20.2", "1.20.3", "1.20.4", "1.20.5", "1.20.6",
        "1.21", "1.21.1", "1.21.2", "1.21.3", "1.21.4", "1.21.5", "1.21.6", "1.21.7",
        "1.21.8", "1.21.9", "1.21.10", "1.21.11", "26.1", "26.1.1", "26.1.2", "26.2", "26.3",
    ];

    private DisplayEntitiesOutputProfile(string version)
    {
        Version = version;
        PackFormat = ResolvePackFormat(version);
        UsesItemComponents = CompareVersions(version, "1.20.5") >= 0;
        UsesTextComponent = CompareVersions(version, "1.21.5") >= 0;
        AlignmentRequired = CompareVersions(version, "1.21.5") < 0;
        FunctionDirectoryName = CompareVersions(version, "1.21") >= 0 ? "function" : "functions";
    }

    private static int ResolvePackFormat(string version)
    {
        if (CompareVersions(version, "1.20") < 0 && CompareVersions(version, "1.19.4") >= 0)
        {
            return 12;
        }
        return McdocHelpers.ResolvePackFormat(version);
    }

    public string Version { get; }

    public int PackFormat { get; }

    public bool UsesItemComponents { get; }

    public bool UsesTextComponent { get; }

    public bool AlignmentRequired { get; }

    /// <summary>1.21 起数据包函数目录改名为 function，之前为 functions。</summary>
    public string FunctionDirectoryName { get; }

    public string ItemDisplayEntityId => "minecraft:item_display";

    public string BlockDisplayEntityId => "minecraft:block_display";

    public string TextDisplayEntityId => "minecraft:text_display";

    public string TransformationKey => "transformation";

    public string InterpolationDurationKey => "interpolation_duration";

    public string StartInterpolationKey => "start_interpolation";

    public string ItemDisplayContextKey => "item_display";

    public string BlockStateKey => "block_state";

    public string TextKey => "text";

    public string AlignmentKey => "alignment";

    public string GetEntityId(DisplayEntitiesAnimationNodeKind kind)
    {
        return kind switch
        {
            DisplayEntitiesAnimationNodeKind.ItemDisplayer => ItemDisplayEntityId,
            DisplayEntitiesAnimationNodeKind.BlockDisplayer => BlockDisplayEntityId,
            DisplayEntitiesAnimationNodeKind.TextDisplayer => TextDisplayEntityId,
            _ => null,
        };
    }

    /// <summary>是否为展示实体支持的版本（1.19.4 及以后）。</summary>
    public static bool IsSupported(string version)
    {
        return !string.IsNullOrWhiteSpace(version) && CompareVersions(version.Trim(), MinimumVersion) >= 0;
    }

    /// <summary>按目标版本创建档案；空版本用已知最高版本；低于 1.19.4 返回 null 并给出中文原因。</summary>
    public static DisplayEntitiesOutputProfile TryCreate(string version, out string error)
    {
        error = string.Empty;
        string target = string.IsNullOrWhiteSpace(version) ? KnownVersions[KnownVersions.Length - 1] : version.Trim();
        if (!IsSupported(target))
        {
            error = $"目标版本 {target} 不支持展示实体（最低支持 {MinimumVersion}）";
            return null;
        }
        return new DisplayEntitiesOutputProfile(target);
    }

    public static IReadOnlyList<string> SupportedVersions => KnownVersions;

    /// <summary>比较两个版本号（支持 1.20 / 1.20.5 / 26.3 形式）：a&lt;b 返回负数，相等返回 0。</summary>
    public static int CompareVersions(string left, string right)
    {
        return VersionRangeChecker.CompareLooseNumeric(left, right);
    }
}
