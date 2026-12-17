using System;
using System.Globalization;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Utility.Data;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 盔甲架命令写出层：版本分区、空槽占位、区域设置、两种物品写法。
        /// 目录约定见 `.scratch/armor-stand-rework/issues/02-command-writer.md`。
        /// </summary>
        public static int ArmorStandWriter()
        {
            Checks checks = new();

            #region 版本 → 形态

            checks.That(ArmorStandOutputProfile.ForVersion("1.12.2").Format == ArmorStandOutputFormat.LegacySignCommandBlock,
                "1.12.2 走告示牌通道", "1.12.2");
            checks.That(ArmorStandOutputProfile.ForVersion("1.13").Format == ArmorStandOutputFormat.SummonLegacyItems,
                "1.13 起走 summon + 旧 NBT 物品", "1.13");
            checks.That(ArmorStandOutputProfile.ForVersion("1.20.4").Format == ArmorStandOutputFormat.SummonLegacyItems,
                "1.20.4 仍是旧 NBT 物品", "1.20.4");
            checks.That(ArmorStandOutputProfile.ForVersion("1.20.5").Format == ArmorStandOutputFormat.SummonComponents,
                "1.20.5 换物品组件但仍是 ArmorItems", "1.20.5");
            checks.That(ArmorStandOutputProfile.ForVersion("1.21.4").Format == ArmorStandOutputFormat.SummonComponents,
                "1.21.4 仍是 ArmorItems", "1.21.4");
            checks.That(ArmorStandOutputProfile.ForVersion("1.21.5").Format == ArmorStandOutputFormat.SummonEquipment,
                "1.21.5 起换成 equipment", "1.21.5");
            checks.That(ArmorStandOutputProfile.ForVersion("1.13").TrimSyntax == TrimSyntax.None
                && ArmorStandOutputProfile.ForVersion("1.19.4").TrimSyntax == TrimSyntax.None,
                "1.13–1.19.4 还没有纹饰：TrimSyntax 为 None，写出层不写 Trim");
            checks.That(ArmorStandOutputProfile.ForVersion("1.20").TrimSyntax == TrimSyntax.Tag
                && ArmorStandOutputProfile.ForVersion("1.20.4").TrimSyntax == TrimSyntax.Tag,
                "1.20–1.20.4 用 Trim 标签");
            checks.That(ArmorStandOutputProfile.ForVersion("1.20.5").TrimSyntax == TrimSyntax.Component
                && ArmorStandOutputProfile.ForVersion("1.20.5").WritesEquipmentSection == false,
                "1.20.5–1.21.4 用组件、仍写 ArmorItems");
            checks.That(ArmorStandOutputProfile.ForVersion("1.21.5").WritesEquipmentSection,
                "1.21.5 起写 equipment 段");

            bool threw = false;
            try
            {
                ArmorStandOutputProfile.ForVersion("不是版本号");
            }
            catch (ArgumentException)
            {
                threw = true;
            }
            checks.That(threw, "认不出的版本号必须抛，不许静默退回 1.12");

            #endregion

            #region 空状态

            string empty = ArmorStandCommandWriter.Write(ArmorStandState.Empty, ArmorStandOutputProfile.ForVersion("1.21.5"));
            checks.That(empty == "summon armor_stand ~ ~ ~", "空状态只写裸 summon", empty);

            #endregion

            #region 只有靴子：四个槽位必须占满，不许塌缩

            ArmorStandState boots = ArmorStandState.Empty with
            {
                Equipment = EquipmentState.Empty.With(EquipmentSlot.Feet, ItemStack.Of("minecraft:diamond_boots")),
            };
            string bootsCommand = ArmorStandCommandWriter.Write(boots, ArmorStandOutputProfile.ForVersion("1.20.5"));
            checks.That(bootsCommand.Contains("ArmorItems:[{},{},{},{}", StringComparison.Ordinal) == false,
                "空槽必须写成 {} 占位而不是被 Trim 掉",
                bootsCommand);
            checks.That(bootsCommand.Contains("ArmorItems:[{},{},{},{id:\"minecraft:diamond_boots\",count:1}]", StringComparison.Ordinal),
                "靴子落在第四项，前三项是占位", bootsCommand);
            checks.That(bootsCommand.Contains("HandItems", StringComparison.Ordinal) == false,
                "两只手都空时不写 HandItems", bootsCommand);

            #endregion

            #region 物品的两种写法

            ArmorStandState helmet = ArmorStandState.Empty with
            {
                Equipment = EquipmentState.Empty.With(EquipmentSlot.Head, new ItemStack("minecraft:iron_helmet", 1, "{\"minecraft:custom_name\":\"x\"}")),
            };
            string componentsForm = ArmorStandCommandWriter.Write(helmet, ArmorStandOutputProfile.ForVersion("1.20.5"));
            checks.That(componentsForm.Contains("HeadItems", StringComparison.Ordinal) == false && componentsForm.Contains(",count:1,components:{\"minecraft:custom_name\":\"x\"}", StringComparison.Ordinal),
                "1.20.5 起物品写 count + components", componentsForm);

            string tagForm = ArmorStandCommandWriter.Write(helmet, ArmorStandOutputProfile.ForVersion("1.20.4"));
            checks.That(tagForm.Contains(",Count:1b,tag:{\"minecraft:custom_name\":\"x\"}", StringComparison.Ordinal),
                "1.20.4 及更早物品写 Count + tag", tagForm);

            string equipmentForm = ArmorStandCommandWriter.Write(helmet, ArmorStandOutputProfile.ForVersion("1.21.5"));
            checks.That(equipmentForm.Contains("equipment:{head:{id:\"minecraft:iron_helmet\",count:1", StringComparison.Ordinal),
                "1.21.5 的装备写成 equipment 复合标签", equipmentForm);

            #endregion

            #region 区域设置

            CultureInfo original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                ArmorStandState posed = ArmorStandState.Empty with
                {
                    Pose = PoseState.Default.With(ArmorStandPart.Head, new EulerAngles(12.5, -0.0, 90)),
                };
                string poseCommand = ArmorStandCommandWriter.Write(posed, ArmorStandOutputProfile.ForVersion("1.20.5"));
                checks.That(poseCommand.Contains("Head:[12.5f,0f,90f]", StringComparison.Ordinal),
                    "德语区下角度仍用点号，且 -0 归一成 0", poseCommand);
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }

            #endregion

            #region 位掩码与标签

            ArmorStandState dis = ArmorStandState.Empty with
            {
                Disabled = DisabledSlotsMask.AddOrChangeHead | DisabledSlotsMask.RemoveOrChangeFeet,
            };
            string disCommand = ArmorStandCommandWriter.Write(dis, ArmorStandOutputProfile.ForVersion("1.20.5"));
            checks.That(disCommand.Contains("DisabledSlots:528", StringComparison.Ordinal),
                "位掩码按位或输出（16 + 512 = 528）", disCommand);

            ArmorStandState tagged = ArmorStandState.Empty with
            {
                Tags = ["alpha", "beta"],
            };
            string tagCommand = ArmorStandCommandWriter.Write(tagged, ArmorStandOutputProfile.ForVersion("1.20.5"));
            checks.That(tagCommand.Contains("Tags:[\"alpha\",\"beta\"]", StringComparison.Ordinal),
                "标签逐个加引号", tagCommand);

            #endregion

            #region 自定义名称

            const string TwoRuns = "{\"text\":\"a\"},{\"text\":\"b\"}";
            ArmorStandState named = ArmorStandState.Empty with
            {
                Name = new NameState(TwoRuns, false),
            };
            const string ArrayNbt = "CustomName:\"[{\\\"text\\\":\\\"a\\\"},{\\\"text\\\":\\\"b\\\"}]\"";
            string namedLegacy = ArmorStandCommandWriter.Write(named, ArmorStandOutputProfile.ForVersion("1.20.4"));
            checks.That(namedLegacy.Contains(ArrayNbt, StringComparison.Ordinal),
                "1.13–1.20.4 的名称仍包成 JSON 数组，并用双引号 NBT 字符串转义", namedLegacy);

            string namedComponents = ArmorStandCommandWriter.Write(named, ArmorStandOutputProfile.ForVersion("1.20.5"));
            checks.That(namedComponents.Contains(ArrayNbt, StringComparison.Ordinal),
                "1.20.5 起的名称是双引号 NBT 字符串里的 JSON 数组", namedComponents);

            string namedEquipment = ArmorStandCommandWriter.Write(named, ArmorStandOutputProfile.ForVersion("1.21.5"));
            checks.That(namedEquipment.Contains("CustomName:[{text:\"a\"},{text:\"b\"}]", StringComparison.Ordinal),
                "1.21.5 起的名称是内联 SNBT 文本组件数组", namedEquipment);

            ArmorStandState styled = ArmorStandState.Empty with
            {
                Name = new NameState("{\"text\":\"a\\\"b\",\"color\":\"#FF0000\",\"bold\":true}", false),
            };
            string styledEquipment = ArmorStandCommandWriter.Write(styled, ArmorStandOutputProfile.ForVersion("1.21.5"));
            checks.That(styledEquipment.Contains("CustomName:[{text:\"a\\\"b\",color:\"#FF0000\",bold:1b}]", StringComparison.Ordinal)
                && !styledEquipment.Contains("CustomName:\"[", StringComparison.Ordinal),
                "1.21.5 文本组件保留颜色/样式并按 SNBT 转义", styledEquipment);
            string styledComponents = ArmorStandCommandWriter.Write(styled, ArmorStandOutputProfile.ForVersion("1.20.5"));
            checks.That(styledComponents.Contains("CustomName:\"[", StringComparison.Ordinal),
                "1.20.5 的名称仍是 JSON 字符串", styledComponents);

            ArmorStandState quoted = ArmorStandState.Empty with
            {
                Name = new NameState("{\"text\":\"it's\"}", false),
            };
            string quotedLegacy = ArmorStandCommandWriter.Write(quoted, ArmorStandOutputProfile.ForVersion("1.20.4"));
            checks.That(quotedLegacy.Contains("CustomName:\"[{\\\"text\\\":\\\"it's\\\"}]\"", StringComparison.Ordinal),
                "名称里有单引号时仍是双引号 NBT 字符串包住整个数组", quotedLegacy);

            ArmorStandState escaped = ArmorStandState.Empty with
            {
                Name = new NameState("{\"text\":\"a\\\\b\\\"c\"}", false),
            };
            string escapedCommand = ArmorStandCommandWriter.Write(escaped, ArmorStandOutputProfile.ForVersion("1.20.5"));
            checks.That(escapedCommand.Contains("CustomName:\"[{\\\"text\\\":\\\"a\\\\\\\\b\\\\\\\"c\\\"}]\"", StringComparison.Ordinal),
                "名称里的反斜杠与双引号都按 NBT 字符串转义（反斜杠先成对，引号再转义）", escapedCommand);

            ArmorStandState plain = ArmorStandState.Empty with
            {
                Name = new NameState("{\"text\":\"a\"}", false),
            };
            string plainSign = ArmorStandCommandWriter.Write(plain, ArmorStandOutputProfile.ForVersion("1.12.2"));
            checks.That(plainSign.Contains("CustomName:", StringComparison.Ordinal)
                && !plainSign.Contains("CustomName:'[", StringComparison.Ordinal),
                "1.12 及更早的名称是普通 NBT 字符串，不包数组", plainSign);

            #endregion

            #region 1.12 通道

            string sign = ArmorStandCommandWriter.Write(boots, ArmorStandOutputProfile.ForVersion("1.12.2"));
            checks.That(sign.StartsWith("give @p minecraft:sign", StringComparison.Ordinal),
                "1.12 走 give 告示牌", sign);
            checks.That(sign.Contains("summon armor_stand ~ ~ ~", StringComparison.Ordinal),
                "告示牌里带着 summon", sign);

            #endregion

            return checks.Finish("armor-stand-writer");
        }

        /// <summary>
        /// 10a 夹具自检：确认它是一份能被解析的 geo.json，并且六个部位骨骼一个不缺。
        /// 解析器本身由 03 负责，这里只守住"夹具没有悄悄坏掉"。
        /// </summary>
        public static int ArmorStandFixture()
        {
            Checks checks = new();

            Newtonsoft.Json.Linq.JObject document;
            try
            {
                document = Newtonsoft.Json.Linq.JObject.Parse(ArmorStandFixtures.ArmorStand);
                checks.That(true, "夹具是合法 JSON");
            }
            catch (Exception error)
            {
                checks.That(false, "夹具是合法 JSON", error.Message);
                return checks.Finish("armor-stand-fixture");
            }

            Newtonsoft.Json.Linq.JObject geometry = document.SelectToken("minecraft:geometry[0]") as Newtonsoft.Json.Linq.JObject;
            checks.That(geometry is not null, "存在 minecraft:geometry[0]");
            if (geometry is null)
            {
                return checks.Finish("armor-stand-fixture");
            }

            checks.That((int?)geometry.SelectToken("description.texture_width") == 64
                && (int?)geometry.SelectToken("description.texture_height") == 64,
                "图集尺寸是 64×64");

            Newtonsoft.Json.Linq.JArray bones = geometry["bones"] as Newtonsoft.Json.Linq.JArray;
            checks.That(bones is not null && bones.Count == 7, "七个骨骼（六部位 + 底盘）", "count=" + (bones?.Count ?? 0));

            foreach (string name in new[] { "head", "body", "left_arm", "right_arm", "left_leg", "right_leg", "base_plate" })
            {
                bool found = false;
                foreach (Newtonsoft.Json.Linq.JToken bone in bones ?? [])
                {
                    if ((string)bone["name"] == name) { found = true; break; }
                }
                checks.That(found, "骨骼存在：" + name);
            }

            return checks.Finish("armor-stand-fixture");
        }
    }
}
