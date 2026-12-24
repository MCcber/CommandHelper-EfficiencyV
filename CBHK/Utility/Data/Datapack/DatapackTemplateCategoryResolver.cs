using CBHK.Model.Datapack;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CBHK.Utility.Data.Datapack
{
    /// <summary>
    /// 把各模板平台返回的原始分类归一并映射为模板页使用的中文功能分类。
    /// Modrinth 与 CurseForge 的分类中混有加载器技术标签，Smithed 使用自有的精选分类，
    /// GitHub 的 topics 则是自由填写的关键词，因此按平台分别维护映射与过滤规则。
    /// </summary>
    public static class DatapackTemplateCategoryResolver
    {
        public const string FallbackCategory = "其他";

        private static readonly HashSet<string> ModrinthNonContentCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "datapack", "fabric", "forge", "neoforge", "quilt", "bukkit", "paper", "purpur", "spigot", "folia",
            "velocity", "bungeecord", "waterfall", "sponge", "mod", "minecraft"
        };

        private static readonly Dictionary<string, string> ModrinthCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            ["adventure"] = "冒险",
            ["cursed"] = "诅咒",
            ["decoration"] = "装饰",
            ["economy"] = "经济",
            ["equipment"] = "装备",
            ["food"] = "食物",
            ["game-mechanics"] = "游戏机制",
            ["library"] = "函数库",
            ["magic"] = "魔法",
            ["management"] = "管理",
            ["minigame"] = "小游戏",
            ["mobs"] = "生物",
            ["optimization"] = "优化",
            ["social"] = "社交",
            ["storage"] = "存储",
            ["technology"] = "科技",
            ["transportation"] = "交通",
            ["utility"] = "实用工具",
            ["worldgen"] = "世界生成"
        };

        private static readonly Dictionary<string, string> CurseForgeCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Miscellaneous"] = "综合",
            ["Fantasy"] = "奇幻",
            ["Horror"] = "恐怖",
            ["Magic"] = "魔法",
            ["Library"] = "函数库",
            ["API"] = "函数库",
            ["Adventure"] = "冒险",
            ["Tech"] = "科技",
            ["Technology"] = "科技",
            ["Utility"] = "实用工具",
            ["Utilities"] = "实用工具",
            ["Mod Support"] = "模组支持",
            ["QoL"] = "便捷优化",
            ["Quality of Life"] = "便捷优化",
            ["Enchantment"] = "附魔",
            ["Enchantments"] = "附魔",
            ["Enchanting"] = "附魔",
            ["Optimization"] = "优化",
            ["Performance"] = "优化",
            ["World Generation"] = "世界生成",
            ["Worldgen"] = "世界生成",
            ["Game Mechanics"] = "游戏机制",
            ["Storage"] = "存储",
            ["Economy"] = "经济",
            ["Exploration"] = "探索",
            ["Minigame"] = "小游戏",
            ["Minigames"] = "小游戏",
            ["Decoration"] = "装饰",
            ["Decorations"] = "装饰",
            ["Cosmetic"] = "装饰",
            ["Mobs"] = "生物",
            ["Combat"] = "战斗",
            ["Equipment"] = "装备",
            ["Food"] = "食物",
            ["Transportation"] = "交通",
            ["Social"] = "社交",
            ["Management"] = "管理"
        };

        private static readonly HashSet<string> SmithedNonContentCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "No Resource Pack"
        };

        private static readonly Dictionary<string, string> SmithedCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Exploration"] = "探索",
            ["Extensive"] = "大型扩展",
            ["Library"] = "函数库",
            ["Lightweight"] = "轻量",
            ["Magic"] = "魔法",
            ["QoL"] = "便捷优化",
            ["Tech"] = "科技",
            ["Vanilla+"] = "原版增强",
            ["World Overhaul"] = "世界重塑",
            ["Combat"] = "战斗",
            ["Enchanting"] = "附魔",
            ["Adventure"] = "冒险",
            ["World Generation"] = "世界生成",
            ["Worldgen"] = "世界生成",
            ["Minigame"] = "小游戏",
            ["Minigames"] = "小游戏",
            ["Economy"] = "经济",
            ["Utility"] = "实用工具",
            ["Technology"] = "科技",
            ["Optimization"] = "优化",
            ["Decoration"] = "装饰",
            ["Storage"] = "存储",
            ["Mobs"] = "生物",
            ["Transportation"] = "交通",
            ["Game Mechanics"] = "游戏机制"
        };

        private static readonly HashSet<string> GitHubIgnoredTokens = new(StringComparer.OrdinalIgnoreCase)
        {
            "minecraft", "datapack", "datapacks", "mcfunction", "mcfunctions", "mc", "pack", "packs", "mod", "mods",
            "fabric", "forge", "neoforge", "quilt", "bukkit", "paper", "spigot", "purpur", "folia", "velocity",
            "hacktoberfest", "opensource", "open", "source", "java", "kotlin", "python", "rust", "typescript",
            "javascript", "resourcepack"
        };

        private static readonly Dictionary<string, string> GitHubTopicCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            ["library"] = "函数库",
            ["libraries"] = "函数库",
            ["lib"] = "函数库",
            ["api"] = "函数库",
            ["framework"] = "函数库",
            ["frameworks"] = "函数库",
            ["dsl"] = "函数库",
            ["sdk"] = "函数库",
            ["utility"] = "实用工具",
            ["utilities"] = "实用工具",
            ["tool"] = "实用工具",
            ["tools"] = "实用工具",
            ["toolkit"] = "实用工具",
            ["editor"] = "实用工具",
            ["ide"] = "实用工具",
            ["manager"] = "实用工具",
            ["generator"] = "实用工具",
            ["compression"] = "实用工具",
            ["converter"] = "实用工具",
            ["helper"] = "实用工具",
            ["helpers"] = "实用工具",
            ["adventure"] = "冒险",
            ["adventures"] = "冒险",
            ["rpg"] = "冒险",
            ["quest"] = "冒险",
            ["quests"] = "冒险",
            ["dungeon"] = "冒险",
            ["dungeons"] = "冒险",
            ["magic"] = "魔法",
            ["spell"] = "魔法",
            ["spells"] = "魔法",
            ["wizard"] = "魔法",
            ["wizardry"] = "魔法",
            ["enchant"] = "附魔",
            ["enchantment"] = "附魔",
            ["enchantments"] = "附魔",
            ["enchanting"] = "附魔",
            ["tech"] = "科技",
            ["technology"] = "科技",
            ["technical"] = "科技",
            ["automation"] = "科技",
            ["machine"] = "科技",
            ["machines"] = "科技",
            ["industrial"] = "科技",
            ["engineer"] = "科技",
            ["engineering"] = "科技",
            ["worldgen"] = "世界生成",
            ["terrain"] = "世界生成",
            ["structure"] = "世界生成",
            ["structures"] = "世界生成",
            ["biome"] = "世界生成",
            ["biomes"] = "世界生成",
            ["generation"] = "世界生成",
            ["mob"] = "生物",
            ["mobs"] = "生物",
            ["entity"] = "生物",
            ["entities"] = "生物",
            ["creature"] = "生物",
            ["creatures"] = "生物",
            ["economy"] = "经济",
            ["economic"] = "经济",
            ["shop"] = "经济",
            ["shops"] = "经济",
            ["trade"] = "经济",
            ["trading"] = "经济",
            ["currency"] = "经济",
            ["market"] = "经济",
            ["storage"] = "存储",
            ["inventory"] = "存储",
            ["inventories"] = "存储",
            ["backpack"] = "存储",
            ["optimization"] = "优化",
            ["optimizations"] = "优化",
            ["performance"] = "优化",
            ["lag"] = "优化",
            ["fps"] = "优化",
            ["decoration"] = "装饰",
            ["decorations"] = "装饰",
            ["decor"] = "装饰",
            ["decorative"] = "装饰",
            ["cosmetic"] = "装饰",
            ["cosmetics"] = "装饰",
            ["furniture"] = "装饰",
            ["minigame"] = "小游戏",
            ["minigames"] = "小游戏",
            ["partygame"] = "小游戏",
            ["partygames"] = "小游戏",
            ["transport"] = "交通",
            ["transportation"] = "交通",
            ["transit"] = "交通",
            ["railway"] = "交通",
            ["rail"] = "交通",
            ["vehicle"] = "交通",
            ["vehicles"] = "交通",
            ["combat"] = "战斗",
            ["pvp"] = "战斗",
            ["battle"] = "战斗",
            ["battles"] = "战斗",
            ["food"] = "食物",
            ["cooking"] = "食物",
            ["equipment"] = "装备",
            ["gear"] = "装备",
            ["armor"] = "装备",
            ["weapon"] = "装备",
            ["weapons"] = "装备",
            ["mechanics"] = "游戏机制",
            ["data"] = "数据类",
            ["social"] = "社交",
            ["management"] = "管理",
            ["admin"] = "管理",
            ["moderation"] = "管理",
            // 常见连字符主题词整体匹配，避免被拆分后丢失语义。
            ["quality-of-life"] = "便捷优化",
            ["game-mechanics"] = "游戏机制",
            ["world-gen"] = "世界生成",
            ["data-driven"] = "数据类",
            ["data-pack"] = "数据类"
        };

        /// <summary>按平台把原始分类归一为去重后的中文分类；没有可用分类时返回“其他”。</summary>
        public static IReadOnlyList<string> Resolve(DatapackTemplatePlatform platform, IEnumerable<string> rawCategories)
        {
            switch (platform)
            {
                case DatapackTemplatePlatform.Modrinth:
                    return ResolveModrinth(rawCategories);
                case DatapackTemplatePlatform.CurseForge:
                    return ResolveCurseForge(rawCategories);
                case DatapackTemplatePlatform.Smithed:
                    return ResolveSmithed(rawCategories);
                case DatapackTemplatePlatform.GitHub:
                    return ResolveGitHub(rawCategories);
                default:
                    return [FallbackCategory];
            }
        }

        public static IReadOnlyList<string> ResolveModrinth(IEnumerable<string> rawCategories)
        {
            return ResolveMapped(rawCategories, ModrinthCategories, ModrinthNonContentCategories);
        }

        public static IReadOnlyList<string> ResolveCurseForge(IEnumerable<string> rawCategories)
        {
            return ResolveMapped(rawCategories, CurseForgeCategories, null);
        }

        public static IReadOnlyList<string> ResolveSmithed(IEnumerable<string> rawCategories)
        {
            return ResolveMapped(rawCategories, SmithedCategories, SmithedNonContentCategories);
        }

        /// <summary>GitHub 没有内容分类，只能按 topics 中的关键词推断功能分类，无法识别时归入“其他”。</summary>
        public static IReadOnlyList<string> ResolveGitHub(IEnumerable<string> rawTopics)
        {
            List<string> categories = [];
            if (rawTopics != null)
            {
                foreach (string rawTopic in rawTopics)
                {
                    if (string.IsNullOrWhiteSpace(rawTopic))
                    {
                        continue;
                    }
                    string topic = rawTopic.Trim().ToLowerInvariant();
                    if (GitHubTopicCategories.TryGetValue(topic, out string wholeLabel))
                    {
                        AddDistinct(categories, wholeLabel);
                        continue;
                    }
                    string[] tokens = topic.Split(['-', '_', '.', '/', ' '], StringSplitOptions.RemoveEmptyEntries);
                    foreach (string token in tokens)
                    {
                        if (GitHubIgnoredTokens.Contains(token))
                        {
                            continue;
                        }
                        if (GitHubTopicCategories.TryGetValue(token, out string label))
                        {
                            AddDistinct(categories, label);
                        }
                    }
                }
            }
            if (categories.Count == 0)
            {
                categories.Add(FallbackCategory);
            }
            return categories;
        }

        private static IReadOnlyList<string> ResolveMapped(IEnumerable<string> rawCategories, Dictionary<string, string> mapping, HashSet<string> ignoredCategories)
        {
            List<string> categories = [];
            if (rawCategories != null)
            {
                foreach (string rawCategory in rawCategories)
                {
                    if (string.IsNullOrWhiteSpace(rawCategory))
                    {
                        continue;
                    }
                    string trimmed = rawCategory.Trim();
                    if (ignoredCategories != null && ignoredCategories.Contains(trimmed))
                    {
                        continue;
                    }
                    string label = mapping.TryGetValue(trimmed, out string mapped) ? mapped : trimmed;
                    AddDistinct(categories, label);
                }
            }
            if (categories.Count == 0)
            {
                categories.Add(FallbackCategory);
            }
            return categories;
        }

        private static void AddDistinct(List<string> categories, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }
            string trimmed = value.Trim();
            if (!categories.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
            {
                categories.Add(trimmed);
            }
        }
    }
}
