using CBHK.Domain;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace CBHK.CustomControl.Input.McFunction
{
    public sealed class McFunctionCompletionSnippet
    {
        public string Key { get; init; } = "";

        public string Value { get; init; } = "";
    }

    /// <summary>
    /// 一次性复制 DataService 列表得到的不可变补全目录快照。
    /// </summary>
    public sealed class McFunctionCatalogSnapshot
    {
        public static McFunctionCatalogSnapshot Empty { get; } = new();

        public IReadOnlyList<string> ItemIds { get; init; } = [];

        public IReadOnlyList<string> BlockIds { get; init; } = [];

        public IReadOnlyList<string> EntityIds { get; init; } = [];

        public IReadOnlyList<string> ParticleIds { get; init; } = [];

        public IReadOnlyList<string> Effects { get; init; } = [];

        public IReadOnlyList<string> Advancements { get; init; } = [];

        public IReadOnlyList<string> LootTools { get; init; } = [];

        public IReadOnlyList<string> ItemSlots { get; init; } = [];

        public IReadOnlyList<string> Dimensions { get; init; } = [];

        public IReadOnlyList<string> DamageTypes { get; init; } = [];

        public IReadOnlyList<string> MobAttributes { get; init; } = [];

        public IReadOnlyList<string> TeamColors { get; init; } = [];

        public IReadOnlyList<string> BossbarColors { get; init; } = [];

        public IReadOnlyList<string> BossbarStyles { get; init; } = [];

        public IReadOnlyList<string> ScoreboardTypes { get; init; } = [];

        public IReadOnlyList<string> ScoreboardCustomIds { get; init; } = [];

        public IReadOnlyList<string> GameRules { get; init; } = [];

        public IReadOnlyList<string> Sounds { get; init; } = [];

        public IReadOnlyList<string> Enchantments { get; init; } = [];

        public IReadOnlyList<string> SelectorParameters { get; init; } = [];

        public IReadOnlyList<string> Selectors { get; init; } = [];

        public IReadOnlyList<string> SingleSelectors { get; init; } = [];

        public IReadOnlyDictionary<string, IReadOnlyList<string>> SelectorParameterValues { get; init; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<McFunctionCompletionSnippet> Snippets { get; init; } = [];
    }

    /// <summary>
    /// 线程安全的补全目录；Load 在后台线程构建新快照，读取始终看到完整旧快照或完整新快照。
    /// </summary>
    public sealed class McFunctionCompletionCatalog
    {
        private McFunctionCatalogSnapshot snapshot = McFunctionCatalogSnapshot.Empty;

        public McFunctionCatalogSnapshot Snapshot
        {
            get
            {
                return Volatile.Read(ref snapshot);
            }
        }

        public void Load(DataService dataService)
        {
            if (dataService == null)
            {
                return;
            }
            try
            {
                McFunctionCatalogSnapshot loaded = BuildSnapshot(dataService);
                Volatile.Write(ref snapshot, loaded);
            }
            catch (Exception)
            {
                // 保持旧快照：数据目录加载失败不应破坏编辑器可用性。
            }
        }

        private static McFunctionCatalogSnapshot BuildSnapshot(DataService dataService)
        {
            List<string> enchantments = [];
            foreach (Dictionary<string, string> versionMap in dataService.GetEnchantmentIDAndNameGroupByVersionMap().Values)
            {
                enchantments.AddRange(versionMap.Keys);
            }

            Dictionary<string, IReadOnlyList<string>> selectorParameterValues = new(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> pair in dataService.GetSelectorParameterValueList())
            {
                string[] values = (pair.Value ?? string.Empty).Split('|')
                    .Select(value => value.Trim())
                    .Where(value => value.Length > 0)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                selectorParameterValues[pair.Key] = values;
            }

            return new McFunctionCatalogSnapshot
            {
                ItemIds = Copy(dataService.GetItemIDList()),
                BlockIds = Copy(dataService.GetBlockIDList()),
                EntityIds = Copy(dataService.GetEntityIDList()),
                ParticleIds = Copy(dataService.GetParticleIDList()),
                Effects = Copy(dataService.GetMobEffectIDList()),
                Advancements = Copy(dataService.GetAdvancementList()),
                LootTools = Copy(dataService.GetLootToolList()),
                ItemSlots = Copy(dataService.GetItemSlotList()),
                Dimensions = Copy(dataService.GetDimensionList()),
                DamageTypes = Copy(dataService.GetDamageTypeList()),
                MobAttributes = Copy(dataService.GetMobAttributeIDList()),
                TeamColors = Copy(dataService.GetTeamColorList()),
                BossbarColors = Copy(dataService.GetBossbarColorList()),
                BossbarStyles = Copy(dataService.GetBossbarStyleList()),
                ScoreboardTypes = Copy(dataService.GetScoreboardTypeList()),
                ScoreboardCustomIds = Copy(dataService.GetScoreboardCustomIDList()),
                GameRules = Copy(dataService.GetGameRuleMap().Keys),
                Sounds = Copy(dataService.SoundIDAndNameMap().Keys),
                Enchantments = Copy(enchantments),
                SelectorParameters = Copy(dataService.GetSelectorParameterList()),
                Selectors = ["@a", "@e", "@p", "@r", "@s"],
                SingleSelectors = ["@a[limit=1]", "@e[limit=1]", "@p", "@r", "@s"],
                SelectorParameterValues = selectorParameterValues,
                Snippets = CreateSnippets()
            };
        }

        private static IReadOnlyList<string> Copy(IEnumerable<string> source)
        {
            if (source == null)
            {
                return [];
            }
            return source.Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }

        private static IReadOnlyList<McFunctionCompletionSnippet> CreateSnippets()
        {
            return
            [
                new McFunctionCompletionSnippet { Key = "dataModifyStorageFromSelf", Value = "data modify storage oldID path set from entity @s path" },
                new McFunctionCompletionSnippet { Key = "executeIfScoreSet", Value = "execute if score score_holder objective = score_holder objective" },
                new McFunctionCompletionSnippet { Key = "scoreboardPlayersOperation", Value = "scoreboard players operation target_score_holder target_objective += source_score_holder source_objective" },
                new McFunctionCompletionSnippet { Key = "scoreboardPlayersSet", Value = "scoreboard players set score_holder objective 0" },
                new McFunctionCompletionSnippet { Key = "summonAec", Value = "summon minecraft:area_effect_cloud ~ ~ ~ {Age: -2147483648, Duration: -1, WaitTime: -2147483648, Tags: [\"tag\"]}" },
                new McFunctionCompletionSnippet { Key = "summonMarker", Value = "summon minecraft:marker ~ ~ ~ {data:{}}" },
                new McFunctionCompletionSnippet { Key = "tagAdd", Value = "tag target add tag" },
                new McFunctionCompletionSnippet { Key = "tagRemove", Value = "tag target remove tag" },
                new McFunctionCompletionSnippet { Key = "param", Value = "### <param name=\"sender\"></param>" }
            ];
        }
    }
}
