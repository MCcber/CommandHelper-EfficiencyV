using CBHK.Model.Constant;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media.Media3D;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>预设组节点模板（值对象，可重复实例化）。</summary>
public sealed class DisplayEntitiesPresetNodeTemplate
{
    public string Name { get; init; } = string.Empty;
    public DisplayEntitiesAnimationNodeKind Kind { get; init; }
    public DisplayEntitiesTransform Transform { get; init; } = DisplayEntitiesTransform.Identity;
    public Vector3D Pivot { get; init; }
    public DisplayEntitiesDisplayData Display { get; init; } = new();
    public IReadOnlyList<DisplayEntitiesPresetNodeTemplate> Children { get; init; } = Array.Empty<DisplayEntitiesPresetNodeTemplate>();
}

/// <summary>单个原版方块/物品预设成员：点击后实例化为对应的 <see cref="DisplayEntitiesAnimationNodeKind"/>。</summary>
public sealed class DisplayEntitiesPresetMember
{
    private readonly DisplayEntitiesDisplayData displayTemplate;

    private DisplayEntitiesPresetMember(string bareId, DisplayEntitiesAnimationNodeKind kind, DisplayEntitiesDisplayData display)
    {
        BareId = bareId;
        Id = "minecraft:" + bareId;
        Kind = kind;
        displayTemplate = display;
        DefaultTransform = new DisplayEntitiesTransform(new Vector3D(0, 0.5, 0), new Quaternion(0, 0, 0, 1), new Vector3D(1, 1, 1), new Quaternion(0, 0, 0, 1));
        Pivot = default;
    }

    /// <summary>完整命名空间 id（例如 <c>minecraft:stone</c>）。</summary>
    public string Id { get; }

    /// <summary>去掉命名空间的原版 id（例如 <c>stone</c>）。</summary>
    public string BareId { get; }

    public string DisplayName => BareId;

    public DisplayEntitiesAnimationNodeKind Kind { get; }

    public DisplayEntitiesTransform DefaultTransform { get; }

    public Vector3D Pivot { get; }

    public bool IsBlock => Kind == DisplayEntitiesAnimationNodeKind.BlockDisplayer;

    public DisplayEntitiesDisplayData CreateDisplay() => displayTemplate.Clone();

    public DisplayEntitiesPresetNodeTemplate CreateNodeTemplate()
    {
        return new DisplayEntitiesPresetNodeTemplate
        {
            Name = DisplayName,
            Kind = Kind,
            Transform = DefaultTransform,
            Pivot = Pivot,
            Display = CreateDisplay(),
        };
    }

    public static DisplayEntitiesPresetMember CreateBlock(string bareId)
    {
        string id = NormalizeBareId(bareId);
        return new DisplayEntitiesPresetMember(id, DisplayEntitiesAnimationNodeKind.BlockDisplayer, new DisplayEntitiesDisplayData
        {
            BlockStateName = "minecraft:" + id,
            Billboard = "fixed",
        });
    }

    public static DisplayEntitiesPresetMember CreateItem(string bareId)
    {
        string id = NormalizeBareId(bareId);
        return new DisplayEntitiesPresetMember(id, DisplayEntitiesAnimationNodeKind.ItemDisplayer, new DisplayEntitiesDisplayData
        {
            Item = "minecraft:" + id,
            ItemTransform = DisplayEntitiesDisplayData.DefaultItemTransform,
            Billboard = "fixed",
        });
    }

    private static string NormalizeBareId(string id)
    {
        string value = (id ?? string.Empty).Trim();
        if (value.StartsWith("minecraft:", StringComparison.OrdinalIgnoreCase))
        {
            value = value.Substring("minecraft:".Length);
        }
        return value;
    }
}

/// <summary>一组预设成员（当前为原版全部方块组与原版全部物品组）。</summary>
public sealed class DisplayEntitiesPresetGroup
{
    public string Id { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string IconKey { get; init; } = string.Empty;
    public DisplayEntitiesSceneKind SceneKind { get; init; }
    public DisplayEntitiesAnimationNodeKind NodeKind { get; init; }
    public IReadOnlyList<DisplayEntitiesPresetMember> Members { get; init; } = Array.Empty<DisplayEntitiesPresetMember>();
}

/// <summary>按版本加载的预设目录：包含方块组与物品组及其全部原版成员。</summary>
public sealed class DisplayEntitiesPresetCatalog
{
    public static DisplayEntitiesPresetCatalog Empty { get; } = new(string.Empty, []);

    public DisplayEntitiesPresetCatalog(string version, IReadOnlyList<DisplayEntitiesPresetGroup> groups)
    {
        Version = version ?? string.Empty;
        Groups = groups ?? [];
    }

    public string Version { get; }

    public IReadOnlyList<DisplayEntitiesPresetGroup> Groups { get; }

    public DisplayEntitiesPresetGroup Find(string groupId)
    {
        if (string.IsNullOrEmpty(groupId))
        {
            return null;
        }
        foreach (DisplayEntitiesPresetGroup group in Groups)
        {
            if (string.Equals(group.Id, groupId, StringComparison.Ordinal))
            {
                return group;
            }
        }
        return null;
    }

    public DisplayEntitiesPresetMember FindMember(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }
        string bare = id.StartsWith("minecraft:", StringComparison.OrdinalIgnoreCase) ? id.Substring("minecraft:".Length) : id;
        foreach (DisplayEntitiesPresetGroup group in Groups)
        {
            foreach (DisplayEntitiesPresetMember member in group.Members)
            {
                if (string.Equals(member.BareId, bare, StringComparison.OrdinalIgnoreCase))
                {
                    return member;
                }
            }
        }
        return null;
    }
}

/// <summary>原版预设目录的加载入口：全部方块/物品成员来自指定版本的注册表（缺失时读取注册表文件）。</summary>
public static class DisplayEntitiesPresetGroupCatalog
{
    public const string BlockGroupId = "block-group";
    public const string ItemGroupId = "item-group";

    public static DisplayEntitiesPresetCatalog Load(Resource resource, string version)
    {
        string target = string.IsNullOrWhiteSpace(version) ? DisplayEntitiesSceneSettings.DefaultTargetVersion : version.Trim();
        IReadOnlyList<string> blocks = ReadRegistryIds(resource, "block", target);
        IReadOnlyList<string> items = ReadRegistryIds(resource, "item", target);
        if (blocks.Count == 0 && items.Count == 0)
        {
            blocks = ReadRegistryFileArray(target, "block");
            items = ReadRegistryFileArray(target, "item");
        }
        return LoadFromIds(blocks, items, target);
    }

    public static DisplayEntitiesPresetCatalog LoadFromIds(IEnumerable<string> blockIds, IEnumerable<string> itemIds, string version = "")
    {
        List<DisplayEntitiesPresetMember> blocks = NormalizeIds(blockIds).Select(DisplayEntitiesPresetMember.CreateBlock).ToList();
        List<DisplayEntitiesPresetMember> items = NormalizeIds(itemIds).Select(DisplayEntitiesPresetMember.CreateItem).ToList();
        List<DisplayEntitiesPresetGroup> groups =
        [
            new DisplayEntitiesPresetGroup
            {
                Id = BlockGroupId,
                DisplayName = "方块展示实体组",
                IconKey = DisplayEntitiesTypeTable.BlockIconKey,
                SceneKind = DisplayEntitiesSceneKind.Block,
                NodeKind = DisplayEntitiesAnimationNodeKind.BlockDisplayer,
                Members = blocks,
            },
            new DisplayEntitiesPresetGroup
            {
                Id = ItemGroupId,
                DisplayName = "物品展示实体组",
                IconKey = DisplayEntitiesTypeTable.ItemIconKey,
                SceneKind = DisplayEntitiesSceneKind.Item,
                NodeKind = DisplayEntitiesAnimationNodeKind.ItemDisplayer,
                Members = items,
            },
        ];
        return new DisplayEntitiesPresetCatalog(version ?? string.Empty, groups);
    }

    public static DisplayEntitiesPresetCatalog LoadFromRegistryFile(string filePath, string version)
    {
        List<string> blocks = [];
        List<string> items = [];
        try
        {
            if (!File.Exists(filePath))
            {
                return LoadFromIds(blocks, items, version);
            }
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(filePath));
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                blocks = ReadArray(document.RootElement, "block");
                items = ReadArray(document.RootElement, "item");
            }
        }
        catch (Exception)
        {
        }
        return LoadFromIds(blocks, items, version);
    }

    private static IReadOnlyList<string> ReadRegistryIds(Resource resource, string registry, string version)
    {
        try
        {
            return resource?.GetIds(registry, version) ?? [];
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static IReadOnlyList<string> ReadRegistryFileArray(string version, string registry)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "Resource", "Registries");
        string file = Path.Combine(directory, version + ".json");
        if (!File.Exists(file) && Directory.Exists(directory))
        {
            file = Directory.GetFiles(directory, "*.json")
                .OrderBy(path => Path.GetFileNameWithoutExtension(path), StringComparer.OrdinalIgnoreCase)
                .LastOrDefault() ?? file;
        }
        if (!File.Exists(file))
        {
            return [];
        }
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? ReadArray(document.RootElement, registry)
                : [];
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static List<string> ReadArray(JsonElement root, string name)
    {
        List<string> result = [];
        if (!root.TryGetProperty(name, out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            return result;
        }
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                string value = item.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    result.Add(value);
                }
            }
        }
        return result;
    }

    private static List<string> NormalizeIds(IEnumerable<string> ids)
    {
        if (ids is null)
        {
            return [];
        }
        return ids
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim().StartsWith("minecraft:", StringComparison.OrdinalIgnoreCase) ? id.Trim().Substring("minecraft:".Length) : id.Trim())
            .Where(id => id.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
