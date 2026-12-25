using CBHK.Utility.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>场景根对象上的全局设置：时长、循环、目标版本，以及场景标识、父场景与依赖项等元数据。</summary>
public sealed class DisplayEntitiesSceneSettings
{
    public const int DefaultDuration = 100;

    /// <summary>缺省目标版本取程序支持的最高版本（`GameVersionList` 倒序清单的首项）。</summary>
    public static string DefaultTargetVersion =>
        GameVersionList.Fallback.Length > 0 ? GameVersionList.Fallback[0] : "1.21.5";

    public int Duration { get; set; } = DefaultDuration;

    public bool Loop { get; set; }

    public string TargetVersion { get; set; } = DefaultTargetVersion;

    /// <summary>场景稳定标识（用于复制 UID 与依赖/继承关联）。</summary>
    public string Uid { get; set; } = string.Empty;

    /// <summary>继承的父场景相对路径；为空表示不是继承场景。</summary>
    public string ParentScene { get; set; } = string.Empty;

    /// <summary>被实例化或声明依赖的场景相对路径列表。</summary>
    public List<string> Dependencies { get; internal set; } = [];

    /// <summary>缺少 UID 时生成一个稳定标识。</summary>
    public string EnsureUid()
    {
        if (string.IsNullOrWhiteSpace(Uid))
        {
            Uid = DisplayEntitiesIdentity.NewUid();
        }
        return Uid;
    }

    public DisplayEntitiesSceneSettings Clone()
    {
        DisplayEntitiesSceneSettings copy = new()
        {
            Duration = Duration,
            Loop = Loop,
            TargetVersion = TargetVersion,
            Uid = Uid,
            ParentScene = ParentScene,
        };
        copy.Dependencies.AddRange(Dependencies);
        return copy;
    }

    public override bool Equals(object obj)
    {
        if (obj is not DisplayEntitiesSceneSettings other
            || Duration != other.Duration
            || Loop != other.Loop
            || !string.Equals(TargetVersion, other.TargetVersion, StringComparison.Ordinal)
            || !string.Equals(Uid, other.Uid, StringComparison.Ordinal)
            || !string.Equals(ParentScene, other.ParentScene, StringComparison.Ordinal))
        {
            return false;
        }
        return DisplayEntitiesListEquality.ListsEqual(Dependencies, other.Dependencies);
    }

    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(Duration);
        hash.Add(Loop);
        hash.Add(TargetVersion ?? string.Empty, StringComparer.Ordinal);
        hash.Add(Uid ?? string.Empty, StringComparer.Ordinal);
        hash.Add(ParentScene ?? string.Empty, StringComparer.Ordinal);
        foreach (string dependency in Dependencies)
        {
            hash.Add(dependency ?? string.Empty, StringComparer.Ordinal);
        }
        return hash.ToHashCode();
    }

    /// <summary>从场景根对象读取设置；缺省字段补默认值，已知字段类型/范围错误返回中文原因。</summary>
    public static DisplayEntitiesSceneSettings Read(JsonObject root, string filePath, out string error)
    {
        error = string.Empty;
        DisplayEntitiesSceneSettings settings = new();
        if (root is null)
        {
            return settings;
        }

        if (root.TryGetPropertyValue("duration", out JsonNode durationNode) && durationNode is not null)
        {
            if (durationNode is not JsonValue durationValue || !durationValue.TryGetValue(out int duration))
            {
                error = $"{filePath}：duration 必须是整数";
                return null;
            }
            if (duration <= 0)
            {
                error = $"{filePath}：duration 必须大于 0";
                return null;
            }
            settings.Duration = duration;
        }

        if (root.TryGetPropertyValue("loop", out JsonNode loopNode) && loopNode is not null)
        {
            if (loopNode is not JsonValue loopValue || !loopValue.TryGetValue(out bool loop))
            {
                error = $"{filePath}：loop 必须是布尔值";
                return null;
            }
            settings.Loop = loop;
        }

        if (root.TryGetPropertyValue("target_version", out JsonNode versionNode) && versionNode is not null)
        {
            if (versionNode is not JsonValue versionValue || !versionValue.TryGetValue(out string version))
            {
                error = $"{filePath}：target_version 必须是字符串";
                return null;
            }
            if (!string.IsNullOrWhiteSpace(version))
            {
                settings.TargetVersion = version.Trim();
            }
        }

        if (root.TryGetPropertyValue("uid", out JsonNode uidNode) && uidNode is not null)
        {
            if (uidNode is not JsonValue uidValue || !uidValue.TryGetValue(out string uid))
            {
                error = $"{filePath}：uid 必须是字符串";
                return null;
            }
            settings.Uid = uid?.Trim() ?? string.Empty;
        }

        if (root.TryGetPropertyValue("parent_scene", out JsonNode parentNode) && parentNode is not null)
        {
            if (parentNode is not JsonValue parentValue || !parentValue.TryGetValue(out string parent))
            {
                error = $"{filePath}：parent_scene 必须是字符串";
                return null;
            }
            settings.ParentScene = parent?.Trim() ?? string.Empty;
        }

        if (root.TryGetPropertyValue("dependencies", out JsonNode dependenciesNode) && dependenciesNode is not null)
        {
            if (dependenciesNode is not JsonArray dependencyArray)
            {
                error = $"{filePath}：dependencies 必须是字符串数组";
                return null;
            }
            List<string> dependencies = [];
            foreach (JsonNode item in dependencyArray)
            {
                if (item is not JsonValue itemValue || !itemValue.TryGetValue(out string dependency))
                {
                    error = $"{filePath}：dependencies 必须是字符串数组";
                    return null;
                }
                string trimmed = dependency?.Trim() ?? string.Empty;
                if (trimmed.Length == 0)
                {
                    continue;
                }
                if (!dependencies.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
                {
                    dependencies.Add(trimmed);
                }
            }
            settings.Dependencies = dependencies;
        }

        return settings;
    }

    /// <summary>把设置写回根对象（保留根对象未知键）。</summary>
    public void WriteTo(JsonObject root)
    {
        root["duration"] = Duration;
        root["loop"] = Loop;
        if (!string.IsNullOrWhiteSpace(TargetVersion))
        {
            root["target_version"] = TargetVersion;
        }
        else
        {
            root.Remove("target_version");
        }
        if (!string.IsNullOrWhiteSpace(Uid))
        {
            root["uid"] = Uid;
        }
        else
        {
            root.Remove("uid");
        }
        if (!string.IsNullOrWhiteSpace(ParentScene))
        {
            root["parent_scene"] = ParentScene;
        }
        else
        {
            root.Remove("parent_scene");
        }
        if (Dependencies.Count > 0)
        {
            JsonArray array = [];
            foreach (string dependency in Dependencies)
            {
                if (!string.IsNullOrWhiteSpace(dependency))
                {
                    array.Add(dependency);
                }
            }
            if (array.Count > 0)
            {
                root["dependencies"] = array;
            }
            else
            {
                root.Remove("dependencies");
            }
        }
        else
        {
            root.Remove("dependencies");
        }
    }
}

/// <summary>场景节点 Id 与场景 UID 的统一生成入口。</summary>
internal static class DisplayEntitiesIdentity
{
    public static string NewId()
    {
        return Guid.NewGuid().ToString("N");
    }

    public static string NewUid()
    {
        return Guid.NewGuid().ToString("N");
    }

    public static string EnsureId(string id)
    {
        return string.IsNullOrEmpty(id) ? NewId() : id;
    }
}
