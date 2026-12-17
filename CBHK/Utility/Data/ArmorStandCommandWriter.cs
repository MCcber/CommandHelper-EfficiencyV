using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using CBHK.Model.Generator.ArmorStand;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 把一份 <see cref="ArmorStandState"/> 写成命令字符串。
    /// <para>
    /// 它是版本差异的唯一出口：状态模型不认识版本，版本 → 书写形态与纹饰写法由
    /// <see cref="ArmorStandOutputProfile.ForVersion"/> 决定，这里只按档案拼字符串。
    /// 拼接顺序沿用旧实现（CustomName → 布尔 NBT → 装备 → DisabledSlots → CustomNameVisible
    /// → Tags → Pose），这样重构前后的输出可以逐字对照。
    /// </para>
    /// <para>
    /// 所有数字一律走 <see cref="CultureInfo.InvariantCulture"/>：小数分隔符跟着系统区域走的话，
    /// 德语区会写出 `12,5f`，命令当场坏掉。
    /// </para>
    /// </summary>
    public static class ArmorStandCommandWriter
    {
        /// <summary>装备槽在命令里的键名，与 <see cref="EquipmentSlot"/> 的声明序一一对应。</summary>
        private static readonly (EquipmentSlot Slot, string Key)[] EquipmentKeys =
        [
            (EquipmentSlot.Head, "head"),
            (EquipmentSlot.Chest, "chest"),
            (EquipmentSlot.Legs, "legs"),
            (EquipmentSlot.Feet, "feet"),
            (EquipmentSlot.MainHand, "mainhand"),
            (EquipmentSlot.OffHand, "offhand"),
        ];

        /// <summary>ArmorItems 的固定四项顺序：头、胸、腿、脚。</summary>
        private static readonly EquipmentSlot[] ArmorOrder =
        [
            EquipmentSlot.Head,
            EquipmentSlot.Chest,
            EquipmentSlot.Legs,
            EquipmentSlot.Feet,
        ];

        /// <summary>HandItems 的固定两项顺序：主手、副手。</summary>
        private static readonly EquipmentSlot[] HandOrder =
        [
            EquipmentSlot.MainHand,
            EquipmentSlot.OffHand,
        ];

        /// <summary>写出一条完整命令。没有 NBT 时也照常写出裸 `summon`。</summary>
        public static string Write(ArmorStandState state, ArmorStandOutputProfile profile)
        {
            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }
            if (profile is null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            string rootTag = BuildRootTag(state, profile);
            if (profile.Format == ArmorStandOutputFormat.LegacySignCommandBlock)
            {
                return BuildSignCommand(rootTag);
            }
            return "summon armor_stand ~ ~ ~" + (rootTag.Length > 0 ? " {" + rootTag + "}" : "");
        }

        /// <summary>拼根 NBT 的各个片段，顺序即输出顺序。</summary>
        private static string BuildRootTag(ArmorStandState state, ArmorStandOutputProfile profile)
        {
            List<string> fragments = [];

            string name = BuildCustomName(state.Name, profile);
            if (name.Length > 0)
            {
                fragments.Add(name);
            }

            string flags = BuildFlags(state.Flags);
            if (flags.Length > 0)
            {
                fragments.Add(flags);
            }

            string equipment = BuildEquipment(state.Equipment, state.Trims, profile);
            if (equipment.Length > 0)
            {
                fragments.Add(equipment);
            }

            if (state.Disabled != DisabledSlotsMask.None)
            {
                fragments.Add("DisabledSlots:" + ((int)state.Disabled).ToString(CultureInfo.InvariantCulture));
            }

            if (state.Name.HasName && state.Name.Visible)
            {
                fragments.Add("CustomNameVisible:1b");
            }

            string tags = BuildTags(state.Tags);
            if (tags.Length > 0)
            {
                fragments.Add(tags);
            }

            string pose = BuildPose(state.Pose);
            if (pose.Length > 0)
            {
                fragments.Add(pose);
            }

            return string.Join(",", fragments);
        }

        #region 各片段

        /// <summary>
        /// 自定义名称。1.13 起写成 JSON 文本组件数组；1.12 及更早写成普通 NBT 字符串——
        /// 那个版本只认纯文本，这里不假装它支持花体名。
        /// <para>
        /// 现代分支一律用 <see cref="QuoteNbt"/> 包双引号并把 <c>\</c> 与 <c>"</c> 转义：
        /// 之前只在数组里出现单引号时才转义，结果 JSON 自带的双引号会把 NBT 字符串提前截断。
        /// </para>
        /// </summary>
        private static string BuildCustomName(NameState name, ArmorStandOutputProfile profile)
        {
            if (!name.HasName)
            {
                return "";
            }

            string json = name.CustomName.Replace("\r", "").Replace("\n", "");
            if (profile.Format == ArmorStandOutputFormat.LegacySignCommandBlock)
            {
                return "CustomName:" + QuoteNbt(json);
            }
            if (profile.UsesInlineTextComponent)
            {
                string snbt = ToSnbtTextComponent(json);
                if (snbt.Length > 0)
                {
                    return "CustomName:" + snbt;
                }
            }

            return "CustomName:" + QuoteNbt("[" + json + "]");
        }

        /// <summary>把名称 JSON 片段（多个对象以逗号连接，无外层方括号）转成 1.21.5+ 的 SNBT 文本组件。</summary>
        private static string ToSnbtTextComponent(string json)
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse("[" + json + "]");
                return JsonToSnbt(document.RootElement);
            }
            catch (JsonException)
            {
                return "";
            }
        }

        private static string JsonToSnbt(JsonElement element)
        {
            return element.ValueKind switch
            {
                JsonValueKind.String => QuoteNbt(element.GetString() ?? ""),
                JsonValueKind.Number => element.GetRawText(),
                JsonValueKind.True => "1b",
                JsonValueKind.False => "0b",
                JsonValueKind.Null => "\"\"",
                JsonValueKind.Array => "[" + string.Join(",", element.EnumerateArray().Select(JsonToSnbt)) + "]",
                JsonValueKind.Object => "{" + string.Join(",", element.EnumerateObject().Select(p => SnbtKey(p.Name) + ":" + JsonToSnbt(p.Value))) + "}",
                _ => "\"\"",
            };
        }

        private static string SnbtKey(string key)
        {
            bool simple = key.Length > 0 && key.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.' or '+');
            return simple ? key : QuoteNbt(key);
        }

        /// <summary>布尔开关按 <see cref="EntityFlags.Names"/> 的顺序逐个写出，只写打开的那些。</summary>
        private static string BuildFlags(EntityFlags flags)
        {
            List<string> parts = [];
            foreach (string name in EntityFlags.Names)
            {
                if (flags.IsOn(name))
                {
                    parts.Add(name + ":1b");
                }
            }
            return string.Join(",", parts);
        }

        /// <summary>
        /// 装备。1.21.5 起是一个 `equipment` 复合标签，空槽直接缺席；
        /// 更早是两个定长数组，空槽必须写 `{}` 占位——旧实现用 `Trim(',')` 收缩数组，
        /// 只填靴子时会变成只有一项，位置整体错位。
        /// <para>
        /// 纹饰不从物品数据读，只认状态里的 <see cref="TrimState"/>；
        /// 写进物品时按档案里的 <see cref="ArmorStandOutputProfile.TrimSyntax"/> 写一份，
        /// <see cref="TrimSyntax.None"/>（1.20 之前）一个纹饰键都不写。
        /// </para>
        /// </summary>
        private static string BuildEquipment(EquipmentState equipment, TrimState trims,
            ArmorStandOutputProfile profile)
        {
            if (profile.WritesEquipmentSection)
            {
                List<string> parts = [];
                foreach ((EquipmentSlot slot, string key) in EquipmentKeys)
                {
                    ItemStack item = equipment.Get(slot);
                    if (item is not null)
                    {
                        parts.Add(key + ":" + BuildItem(item, trims.Get(slot), profile));
                    }
                }
                return parts.Count > 0 ? "equipment:{" + string.Join(",", parts) + "}" : "";
            }

            List<string> fragments = [];

            if (HasAny(equipment, ArmorOrder))
            {
                fragments.Add("ArmorItems:[" + BuildItemArray(equipment, trims, ArmorOrder, profile) + "]");
            }
            if (HasAny(equipment, HandOrder))
            {
                fragments.Add("HandItems:[" + BuildItemArray(equipment, trims, HandOrder, profile) + "]");
            }
            return string.Join(",", fragments);
        }

        private static bool HasAny(EquipmentState equipment, EquipmentSlot[] slots)
        {
            foreach (EquipmentSlot slot in slots)
            {
                if (equipment.Get(slot) is not null)
                {
                    return true;
                }
            }
            return false;
        }

        private static string BuildItemArray(EquipmentState equipment, TrimState trims, EquipmentSlot[] slots,
            ArmorStandOutputProfile profile)
        {
            List<string> items = [];
            foreach (EquipmentSlot slot in slots)
            {
                ItemStack item = equipment.Get(slot);
                items.Add(item is null ? "{}" : BuildItem(item, trims.Get(slot), profile));
            }
            return string.Join(",", items);
        }

        /// <summary>
        /// 一件物品的 SNBT。1.20.5 起字段是 `count`/`components`，之前是 `Count`/`tag`。
        /// `Components` 必须已经不含项目内部的 `oldID`——它是"这是哪个物品"的备忘，不是物品数据。
        /// <para>
        /// 纹饰单一真相在状态的 <see cref="TrimState"/> 里：物品数据上残留的任何一版纹饰文本先一律抹掉，
        /// 再由 <paramref name="trim"/> 按档案里的 <see cref="TrimSyntax"/> 写一份；
        /// <see cref="TrimSyntax.None"/>（1.20 之前）只抹不写，老版本不会收到不认识的 <c>Trim</c>。
        /// 这样切过版本的物品既不会留着旧写法，也不会累积两套键名。
        /// </para>
        /// </summary>
        private static string BuildItem(ItemStack item, ArmorTrim trim, ArmorStandOutputProfile profile)
        {
            bool components = profile.UsesComponents;
            int count = item.Count < 1 ? 1 : item.Count;

            ItemStack written = ArmorTrimCodec.Remove(item);
            if (profile.TrimSyntax != TrimSyntax.None)
            {
                written = ArmorTrimCodec.Apply(written, trim, profile.TrimSyntax);
            }

            StringBuilder builder = new();
            builder.Append("{id:").Append(QuoteNbt(MinecraftId.NormalizeItemId(written.ItemId)));

            if (components)
            {
                builder.Append(",count:").Append(count.ToString(CultureInfo.InvariantCulture));
                if (written.HasComponents)
                {
                    builder.Append(",components:{").Append(TrimBraces(written.Components)).Append('}');
                }
            }
            else
            {
                builder.Append(",Count:").Append(count.ToString(CultureInfo.InvariantCulture)).Append('b');
                if (written.HasComponents)
                {
                    builder.Append(",tag:{").Append(TrimBraces(written.Components)).Append('}');
                }
            }

            return builder.Append('}').ToString();
        }

        private static string BuildTags(System.Collections.Immutable.ImmutableArray<string> tags)
        {
            if (tags.IsDefaultOrEmpty)
            {
                return "";
            }
            List<string> quoted = [];
            foreach (string tag in tags)
            {
                if (!string.IsNullOrEmpty(tag))
                {
                    quoted.Add(QuoteNbt(tag));
                }
            }
            return quoted.Count > 0 ? "Tags:[" + string.Join(",", quoted) + "]" : "";
        }

        /// <summary>只写非零部位，与旧实现一致。</summary>
        private static string BuildPose(PoseState pose)
        {
            if (pose.IsDefault)
            {
                return "";
            }

            List<string> parts = [];
            Append(parts, "Head", pose.Head);
            Append(parts, "Body", pose.Body);
            Append(parts, "LeftArm", pose.LeftArm);
            Append(parts, "RightArm", pose.RightArm);
            Append(parts, "LeftLeg", pose.LeftLeg);
            Append(parts, "RightLeg", pose.RightLeg);
            return parts.Count > 0 ? "Pose:{" + string.Join(",", parts) + "}" : "";

            static void Append(List<string> parts, string name, EulerAngles angles)
            {
                if (angles.IsZero)
                {
                    return;
                }
                parts.Add(name + ":[" + Angle(angles.X) + "," + Angle(angles.Y) + "," + Angle(angles.Z) + "]");
            }
        }

        #endregion

        #region 1.12 及更早的告示牌通道

        /// <summary>
        /// ≤1.12 只能在命令方块里转一手：give 一张告示牌，右键触发 clickEvent，
        /// clickEvent 里 setblock 命令方块，命令方块里才是 summon。
        /// </summary>
        private static string BuildSignCommand(string rootTag)
        {
            string summon = "summon armor_stand ~ ~ ~" + (rootTag.Length > 0 ? " {" + rootTag + "}" : "");
            string setblock = "/setblock ~ ~ ~ minecraft:command_block 0 replace {Command:" + QuoteNbt(summon) + "}";
            string text = "{\"text\":\"右击执行\",\"clickEvent\":{\"action\":\"run_command\",\"value\":" + QuoteNbt(setblock) + "}}";
            return "give @p minecraft:sign 1 0 {BlockEntityTag:{Text1:" + QuoteNbt(text) + "}}";
        }

        #endregion

        #region 文本工具

        /// <summary>NBT / JSON 都只认这两个转义，其余字符原样保留。</summary>
        private static string QuoteNbt(string value)
        {
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        /// <summary>去掉值外面可能带着的一层花括号，只留内部内容。</summary>
        private static string TrimBraces(string value)
        {
            string text = value.Trim();
            if (text.Length >= 2 && text[0] == '{' && text[^1] == '}')
            {
                return text[1..^1];
            }
            return text;
        }

        /// <summary>角度：度、带 `f` 后缀、三位小数、不走区域设置。</summary>
        private static string Angle(double value)
        {
            if (value == 0)
            {
                return "0f";
            }
            string text = value.ToString("0.###", CultureInfo.InvariantCulture);
            return (text == "-0" ? "0" : text) + "f";
        }

        #endregion
    }
}
