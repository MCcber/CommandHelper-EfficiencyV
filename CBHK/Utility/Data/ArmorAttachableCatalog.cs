using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using Newtonsoft.Json.Linq;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 一件盔甲在预览里长什么样：用哪个几何、哪张贴图。
    /// <para>
    /// 这两个名字来自 attachable 定义（Bedrock 资源包），不是本程序编的；
    /// 场景一变（换上别的盔甲），这里只跟着换名字，渲染层不认识具体是哪件盔甲。
    /// </para>
    /// </summary>
    public sealed record ArmorAttachable(string ItemId, string GeometryId, string TexturePath, bool IsPlayerShape);

    /// <summary>
    /// 把 <c>armor_stand_equipment_renderer/attachables/*.json</c> 读成"物品 → 几何 + 贴图"的目录。
    /// <para>
    /// 同一件盔甲通常有两份定义：玩家形态（<c>*.player.json</c>，几何是 <c>geometry.player.armor.*</c>）
    /// 与实体形态（<c>geometry.humanoid.armor.*</c>）。盔甲架的身形与玩家一致，所以玩家形态优先，
    /// 并且允许把实体形态的几何名映射到玩家形态上。
    /// </para>
    /// </summary>
    public sealed class ArmorAttachableCatalog
    {
        #region Field
        private const string PlayerSuffix = ".player";
        private const string HumanoidArmorPrefix = "geometry.humanoid.armor.";
        private const string PlayerArmorPrefix = "geometry.player.armor.";

        private readonly Dictionary<string, ArmorAttachable> byItem = new(StringComparer.OrdinalIgnoreCase);
        #endregion

        #region Property
        public ImmutableArray<ArmorAttachable> Entries { get; private set; } = ImmutableArray<ArmorAttachable>.Empty;

        /// <summary>读目录时跳过的文件与原因。界面要显示出来，不能悄悄少几件盔甲。</summary>
        public ImmutableArray<string> Notes { get; private set; } = ImmutableArray<string>.Empty;

        public int Count => byItem.Count;
        #endregion

        #region 方法
        public bool TryGet(string itemId, out ArmorAttachable attachable)
        {
            attachable = null;
            return !string.IsNullOrEmpty(itemId) && byItem.TryGetValue(itemId, out attachable);
        }

        /// <summary>几何名归一化：实体形态的名字映射到玩家形态，其余原样。</summary>
        public static string NormalizeGeometry(string geometryId)
        {
            if (string.IsNullOrEmpty(geometryId))
            {
                return "";
            }
            return geometryId.StartsWith(HumanoidArmorPrefix, StringComparison.Ordinal)
                ? PlayerArmorPrefix + geometryId[HumanoidArmorPrefix.Length..]
                : geometryId;
        }

        public static bool TryLoad(string directory, out ArmorAttachableCatalog catalog, out string error)
        {
            catalog = new ArmorAttachableCatalog();
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                error = "缺少盔甲定义目录：" + directory;
                return false;
            }

            List<string> notes = [];
            List<ArmorAttachable> loaded = [];
            foreach (string file in Directory.EnumerateFiles(directory, "*.json"))
            {
                if (!TryRead(file, out ArmorAttachable attachable, out string reason))
                {
                    notes.Add(Path.GetFileName(file) + "：" + reason);
                    continue;
                }
                loaded.Add(attachable);
            }

            if (loaded.Count == 0)
            {
                error = "盔甲定义目录里没有可用的 attachable：" + directory;
                return false;
            }

            catalog.Merge(loaded, notes);
            error = "";
            return true;
        }

        private void Merge(List<ArmorAttachable> loaded, List<string> notes)
        {
            List<ArmorAttachable> entries = [];
            foreach (ArmorAttachable attachable in loaded)
            {
                if (byItem.TryGetValue(attachable.ItemId, out ArmorAttachable existing))
                {
                    // 玩家形态优先：架体与玩家的身形一致，用它贴图才不会被压扁。
                    if (existing.IsPlayerShape && !attachable.IsPlayerShape)
                    {
                        continue;
                    }

                    // 同一件盔甲的 humanoid 版与 .player 版成对出现是资源的正常布局，不算重复定义；
                    // 只有两份都是同一形态（真的写重了）才值得报出来。
                    if (existing.IsPlayerShape == attachable.IsPlayerShape)
                    {
                        notes.Add("物品「" + attachable.ItemId + "」有重复定义，采用「" + attachable.GeometryId + "」");
                    }
                    entries.Remove(existing);
                }
                byItem[attachable.ItemId] = attachable;
                entries.Add(attachable);
            }

            Entries = [.. entries];
            Notes = [.. notes];
        }

        private static bool TryRead(string path, out ArmorAttachable attachable, out string reason)
        {
            attachable = null;
            reason = "";
            try
            {
                JObject root = JObject.Parse(File.ReadAllText(path));
                JObject description = root.SelectToken("minecraft:attachable.description") as JObject;
                if (description is null)
                {
                    reason = "没有 minecraft:attachable.description";
                    return false;
                }

                string geometry = (string)description.SelectToken("geometry.default") ?? "";
                string texture = (string)description.SelectToken("textures.default") ?? "";
                if (geometry.Length == 0 || texture.Length == 0)
                {
                    reason = "缺 geometry.default 或 textures.default";
                    return false;
                }

                string identifier = (string)description["identifier"] ?? "";
                string itemId = ReadItemId(description, identifier);
                if (itemId.Length == 0)
                {
                    reason = "认不出是哪件物品";
                    return false;
                }

                bool playerShape = identifier.EndsWith(PlayerSuffix, StringComparison.Ordinal)
                    || geometry.StartsWith(PlayerArmorPrefix, StringComparison.Ordinal);
                attachable = new ArmorAttachable(itemId, NormalizeGeometry(geometry), texture, playerShape);
                return true;
            }
            catch (Exception exception)
            {
                reason = exception.Message;
                return false;
            }
        }

        /// <summary>物品 id 优先取 <c>item</c> 的键名（玩家形态只有这一处写着归属）；没有就把标识去掉后缀。</summary>
        private static string ReadItemId(JObject description, string identifier)
        {
            if (description["item"] is JObject items)
            {
                foreach (JProperty property in items.Properties()) return property.Name;
            }

            return identifier.EndsWith(PlayerSuffix, StringComparison.Ordinal)
                ? identifier[..^PlayerSuffix.Length]
                : identifier;
        }
        #endregion
    }
}
