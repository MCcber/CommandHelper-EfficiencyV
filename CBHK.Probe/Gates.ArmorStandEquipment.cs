using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Utility.Data;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 09：装备与纹饰。
        /// <para>
        /// 钉住五件事：物品生成器那段 give／summon 文本能还原成 <see cref="ItemStack"/>（而不是把整条命令
        /// 塞进槽位字段）、<see cref="EquipmentState"/> 只有一种写法、纹饰的两种语法各写各的键、
        /// 四种写出形态都把纹饰带到正确的位置、图标合成的像素算法。票面见
        /// .scratch/armor-stand-rework/issues/09-equipment-trim.md。
        /// </para>
        /// </summary>
        public static int ArmorStandEquipmentGate()
        {
            Checks checks = new();

            #region 物品文本 → ItemStack
            const string GiveText =
                "give @p minecraft:iron_helmet{oldID:\"minecraft:iron_helmet\",Count:2b,display:{Name:'{\"text\":\"帽\"}'}} 1";
            bool giveOk = ItemStackTextParser.TryParse(GiveText, out ItemStack helmet);
            checks.That(giveOk, "give 文本解析得出物品", GiveText);
            checks.That(helmet?.ItemId == "minecraft:iron_helmet", "id 取自物品数据本身", helmet?.ItemId);
            checks.That(helmet?.Count == 2, "Count:2b 读成 2（类型后缀不影响）", helmet?.Count.ToString());
            checks.That(helmet?.Components == "{display:{Name:'{\"text\":\"帽\"}'}}",
                "物品数据只剩 display，oldID 与 Count 都不在里面", helmet?.Components);
            checks.That(helmet is not null && !helmet.Components.Contains("oldID"),
                "oldID 是项目内部的备忘，不进物品数据", helmet?.Components);

            const string SummonText =
                "summon item ~ ~ ~ {Item:{id:\"minecraft:gold_ingot\",Count:3b,tag:{display:{Name:'\"金锭\"'}}}}";
            bool summonOk = ItemStackTextParser.TryParse(SummonText, out ItemStack ingot);
            checks.That(summonOk, "summon 文本解析得出物品", SummonText);
            checks.That(ingot?.ItemId == "minecraft:gold_ingot", "id 从 Item 里读出来", ingot?.ItemId);
            checks.That(ingot?.Count == 3, "数量从 Item.Count 读出来", ingot?.Count.ToString());
            checks.That(ingot?.Components == "{display:{Name:'\"金锭\"'}}",
                "tag 外壳剥掉、内容留下", ingot?.Components);

            checks.That(ItemStackTextParser.TryParse("give @p minecraft:stone 3", out ItemStack stone)
                        && stone.ItemId == "minecraft:stone" && stone.Count == 3 && !stone.HasComponents,
                "没有物品数据的 give 也认，数量取命令末尾", stone?.ItemId + " × " + stone?.Count);

            checks.That(ItemStackTextParser.TryParse("/give @p minecraft:stone 5 0", out ItemStack legacyGive)
                        && legacyGive.ItemId == "minecraft:stone" && legacyGive.Count == 5 && !legacyGive.HasComponents,
                "旧版 give 的两个尾部数字是 数量 + 数据值，数量取前一个", legacyGive?.ItemId + " × " + legacyGive?.Count);

            checks.That(ItemStackTextParser.TryParse("/give @p minecraft:stone 5 0 {display:{Name:'\"石\"'}}", out ItemStack legacyGiveTagged)
                        && legacyGiveTagged.Count == 5 && legacyGiveTagged.Components == "{display:{Name:'\"石\"'}}",
                "旧版 give 带 NBT 时仍从花括号前读数量", legacyGiveTagged?.Count + " | " + legacyGiveTagged?.Components);

            checks.That(ItemStackTextParser.TryParse("give @p minecraft:stone{display:{Name:'\"石\"'}} 7", out ItemStack modernTrailing)
                        && modernTrailing.Count == 7,
                "现代 give 的数量在花括号之后", modernTrailing?.Count.ToString());

            checks.That(ItemStackTextParser.TryParse(
                        """give @p minecraft:stone[damage=5] 7""", out ItemStack bracketed)
                        && bracketed.ItemId == "minecraft:stone" && bracketed.Count == 7
                        && bracketed.Components == """{"minecraft:damage":5}""",
                "1.20.5+ give 的方括号组件与物品 id 分开，组件折进物品数据",
                bracketed?.ItemId + " × " + bracketed?.Count + " | " + bracketed?.Components);

            checks.That(ItemStackTextParser.TryParse(
                        """give @p minecraft:diamond_chestplate[minecraft:trim={material:"minecraft:gold",pattern:"minecraft:vex"}] 1""",
                        out ItemStack bracketedTrim)
                        && bracketedTrim.ItemId == "minecraft:diamond_chestplate"
                        && ArmorTrimCodec.TryGet(bracketedTrim, TrimSyntax.Component, out ArmorTrim bracketedArmorTrim)
                        && bracketedArmorTrim.Material == "gold" && bracketedArmorTrim.Pattern == "vex",
                "方括号里的嵌套组件保留原文，纹饰仍读得出来",
                bracketedTrim?.ItemId + " | " + bracketedTrim?.Components);

            checks.That(!ItemStackTextParser.TryParse("give @p minecraft:stone[damage=5 7", out _),
                "方括号不闭合时不认");

            checks.That(!ItemStackTextParser.TryParse("这是一段说明文字", out _),
                "认不出的文本不产生物品（不许拿整条命令当槽位内容）");
            checks.That(!ItemStackTextParser.TryParse("give @p minecraft:iron_helmet{display:{Name:'帽'}", out _),
                "花括号不闭合时不认，不留半条命令");
            checks.That(!ItemStackTextParser.TryParse("", out _), "空文本不产生物品");
            #endregion

            #region 装备状态只有一种写法
            ItemStack cap = ItemStack.Of("minecraft:iron_helmet", 2);
            ItemStack boots = ItemStack.Of("minecraft:diamond_boots");
            EquipmentState feetFirst = EquipmentState.Empty.With(EquipmentSlot.Feet, boots).With(EquipmentSlot.Head, cap);
            EquipmentState headFirst = EquipmentState.Empty.With(EquipmentSlot.Head, cap).With(EquipmentSlot.Feet, boots);

            checks.That(feetFirst.Entries.Select(each => each.Slot)
                    .SequenceEqual([EquipmentSlot.Head, EquipmentSlot.Feet]),
                "先放靴子再放头盔，条目仍按固定槽位顺序");
            checks.That(feetFirst.Equals(headFirst),
                "两种放入顺序得到同一份状态（撤销栈按值比较依赖这个）");

            EquipmentState replaced = feetFirst.With(EquipmentSlot.Head, ItemStack.Of("minecraft:golden_helmet"));
            checks.That(replaced.Entries.Length == 2 && replaced.Get(EquipmentSlot.Head).ItemId == "minecraft:golden_helmet",
                "同槽替换不产生第二条", replaced.Entries.Length + " 条");

            EquipmentState cleared = feetFirst.Without(EquipmentSlot.Head);
            checks.That(cleared.Entries.Length == 1 && cleared.Get(EquipmentSlot.Head) is null
                        && cleared.Get(EquipmentSlot.Feet) is not null,
                "清空只动一个槽位，其余照旧");

            checks.That(EquipmentState.Empty.IsEmpty && EquipmentState.Empty.Get(EquipmentSlot.Head) is null,
                "空状态没有条目，空槽用缺席表达");
            #endregion

            #region 两种写法由版本决定
            checks.That(ArmorStandOutputProfile.TrimSyntaxFor("1.19.4") == TrimSyntax.None, "1.19.4 没有纹饰");
            checks.That(ArmorStandOutputProfile.TrimSyntaxFor("1.20") == TrimSyntax.Tag, "1.20 用 Trim 标签");
            checks.That(ArmorStandOutputProfile.TrimSyntaxFor("1.20.4") == TrimSyntax.Tag, "1.20.4 仍是标签");
            checks.That(ArmorStandOutputProfile.TrimSyntaxFor("1.20.5") == TrimSyntax.Component, "1.20.5 起换成组件");
            checks.That(ArmorStandOutputProfile.TrimSyntaxFor("26.3") == TrimSyntax.Component, "26.3 用组件");
            checks.That(ArmorStandOutputProfile.TrimSyntaxFor("") == TrimSyntax.None && ArmorStandOutputProfile.TrimSyntaxFor("认不出") == TrimSyntax.None,
                "版本认不出时一个字都不写，不猜最新版");
            checks.That(ArmorStandOutputProfile.ForVersion("1.13").TrimSyntax == TrimSyntax.None
                && ArmorStandOutputProfile.ForVersion("1.19.4").TrimSyntax == TrimSyntax.None,
                "1.13–1.19.4 的版本档案里也没有纹饰写法");
            #endregion

            #region 纹饰编解码
            ArmorTrim trim = new("silence", "gold");
            ItemStack bare = ItemStack.Of("minecraft:iron_helmet");

            ItemStack tagged = ArmorTrimCodec.Apply(bare, trim, TrimSyntax.Tag);
            checks.That(tagged.Components == "{Trim:{material:\"minecraft:gold\",pattern:\"minecraft:silence\"}}",
                "标签写法：键名 Trim，值形状 material + pattern", tagged.Components);
            checks.That(!bare.HasComponents, "写纹饰不改原物品（物品是不可变记录）");

            ItemStack componented = ArmorTrimCodec.Apply(bare, trim, TrimSyntax.Component);
            checks.That(componented.Components
                        == "{\"minecraft:trim\":{material:\"minecraft:gold\",pattern:\"minecraft:silence\"}}",
                "组件写法的键名是 minecraft:trim，且键名带引号（不带引号的键在冒号处会被截断）",
                componented.Components);
            checks.That(ArmorTrimCodec.TryGet(componented, TrimSyntax.Component, out ArmorTrim componentReadBack)
                        && componentReadBack.Pattern == "silence" && componentReadBack.Material == "gold",
                "组件写法读得回来", componentReadBack?.Text);

            checks.That(ArmorTrimCodec.Apply(bare, trim, TrimSyntax.None) == bare, "1.20 之前写纹饰是空操作");
            checks.That(ArmorTrimCodec.Apply(bare, new ArmorTrim("", "gold"), TrimSyntax.Tag) == bare,
                "缺花纹不写半条纹饰");

            // 读宽：版本一换，物品上留的还是上一版写法的键。读不出来纹饰就在界面上凭空消失，
            // 而数据还在物品里、被原样写进命令（评审 #4）。写出去那一侧由 Project 收紧。
            checks.That(ArmorTrimCodec.TryGet(tagged, TrimSyntax.Component, out ArmorTrim crossRead)
                        && crossRead.Pattern == "silence" && crossRead.Material == "gold",
                "标签写法的纹饰在组件语法下也读得出来（读宽）", crossRead?.Text);
            checks.That(ArmorTrimCodec.TryGet(componented, TrimSyntax.Tag, out ArmorTrim crossBack)
                        && crossBack.Pattern == "silence" && crossBack.Material == "gold",
                "组件写法的纹饰在标签语法下也读得出来（读宽）", crossBack?.Text);
            checks.That(!ArmorTrimCodec.TryGet(tagged, TrimSyntax.None, out _),
                "1.20 之前两套键名都不认（那个版本表达不了纹饰）");
            checks.That(ArmorTrimCodec.TryGet(tagged, TrimSyntax.Tag, out ArmorTrim readBack)
                        && readBack.Pattern == "silence" && readBack.Material == "gold",
                "读回来是裸名，与下拉候选同一口径", readBack?.Text);

            checks.That(ArmorTrimCodec.TryGetAny(tagged, out ArmorTrim anyTag) && anyTag.Equals(trim),
                "TryGetAny 认得标签写法");
            checks.That(ArmorTrimCodec.TryGetAny(componented, out ArmorTrim anyComponent) && anyComponent.Equals(trim),
                "TryGetAny 认得组件写法");
            checks.That(!ArmorTrimCodec.TryGetAny(bare, out _), "没有纹饰的物品读不出纹饰");

            checks.That(!ArmorTrimCodec.Remove(tagged).HasComponents,
                "抹掉纹饰后物品数据回到空");
            checks.That(!ArmorTrimCodec.Remove(componented).HasComponents,
                "清除纹饰两套键名一起抹（切过版本的物品也不会留下旧写法）");

            ItemStack withDisplay = new("minecraft:iron_helmet", 1, "{display:{Name:'\"帽\"'}}");
            ItemStack both = ArmorTrimCodec.Apply(withDisplay, trim, TrimSyntax.Tag);
            checks.That(both.Components.Contains("display:") && both.Components.Contains("Trim:"),
                "纹饰与已有物品数据并存", both.Components);
            checks.That(ArmorTrimCodec.Remove(both).Components == withDisplay.Components,
                "抹纹饰不动别的数据", ArmorTrimCodec.Remove(both).Components);


            ItemStack reapplied = ArmorTrimCodec.Apply(tagged, new ArmorTrim("coast", "copper"), TrimSyntax.Component);
            checks.That(!reapplied.Components.Contains("Trim:", StringComparison.Ordinal)
                        && reapplied.Components.Contains("\"minecraft:trim\"", StringComparison.Ordinal),
                "换写法重新应用不会累积两套键名", reapplied.Components);
            #endregion

            #region 纹饰状态
            TrimState noTrim = TrimState.Empty;
            checks.That(noTrim.IsEmpty && noTrim.Get(EquipmentSlot.Head) is null, "空状态没有纹饰");

            TrimState headTrim = noTrim.With(EquipmentSlot.Head, trim);
            checks.That(headTrim.Get(EquipmentSlot.Head)?.Equals(trim) == true && headTrim.Get(EquipmentSlot.Chest) is null,
                "按槽位取回纹饰，没定的槽位是 null");

            ArmorTrim chestTrim = new("coast", "copper");
            TrimState headThenChest = headTrim.With(EquipmentSlot.Chest, chestTrim);
            TrimState chestThenHead = noTrim.With(EquipmentSlot.Chest, chestTrim).With(EquipmentSlot.Head, trim);
            checks.That(headThenChest.Equals(chestThenHead), "槽位顺序固定：先定头再定胸与反过来是同一份状态");
            checks.That(headThenChest.Entries.Length == 2
                        && headThenChest.Entries[0].Slot == EquipmentSlot.Head
                        && headThenChest.Entries[1].Slot == EquipmentSlot.Chest,
                "条目按槽位声明序排");
            checks.That(headThenChest.Without(EquipmentSlot.Head)
                        .Equals(noTrim.With(EquipmentSlot.Chest, chestTrim)),
                "抹一个槽位不动别的");
            checks.That(headTrim.With(EquipmentSlot.Head, new ArmorTrim("silence", "")).IsEmpty,
                "半截纹饰不收，按清掉处理");
            checks.That(headTrim.With(EquipmentSlot.Head, null).IsEmpty, "传 null 也是清掉");
            #endregion

            #region 四种写出形态
            TrimState headTrimOnly = TrimState.Empty.With(EquipmentSlot.Head, trim);
            ArmorStandState trimmedState = new(PoseState.Default,
                EquipmentState.Empty.With(EquipmentSlot.Head, bare),
                headTrimOnly,
                EntityFlags.None, NameState.Empty, [], DisabledSlotsMask.None);

            string equipmentForm = ArmorStandCommandWriter.Write(trimmedState, ArmorStandOutputProfile.ForVersion("1.21.5"));
            checks.That(equipmentForm.Contains(
                    "equipment:{head:{id:\"minecraft:iron_helmet\",count:1,components:{\"minecraft:trim\":{material:\"minecraft:gold\",pattern:\"minecraft:silence\"}}}}"),
                "1.21.5+：纹饰落在 equipment.head.components 里", equipmentForm);

            string componentsForm = ArmorStandCommandWriter.Write(trimmedState, ArmorStandOutputProfile.ForVersion("1.20.5"));
            checks.That(componentsForm.Contains(
                    "ArmorItems:[{id:\"minecraft:iron_helmet\",count:1,components:{\"minecraft:trim\":"),
                "1.20.5–1.21.4：纹饰落在 ArmorItems 的组件里", componentsForm);

            string legacyForm = ArmorStandCommandWriter.Write(trimmedState, ArmorStandOutputProfile.ForVersion("1.20.4"));
            checks.That(legacyForm.Contains(
                    "ArmorItems:[{id:\"minecraft:iron_helmet\",Count:1b,tag:{Trim:{material:\"minecraft:gold\",pattern:\"minecraft:silence\"}}}"),
                "1.20–1.20.4：纹饰落在 tag 里", legacyForm);

            string oldForm = ArmorStandCommandWriter.Write(trimmedState, ArmorStandOutputProfile.ForVersion("1.19.4"));
            checks.That(oldForm.Contains("ArmorItems:[{id:\"minecraft:iron_helmet\",Count:1b},{},{},{}]", StringComparison.Ordinal)
                        && !oldForm.Contains("Trim:", StringComparison.Ordinal)
                        && !oldForm.Contains("minecraft:trim", StringComparison.Ordinal),
                "1.13–1.19.4 还没有纹饰：状态里带着纹饰也不写", oldForm);

            string signForm = ArmorStandCommandWriter.Write(trimmedState, ArmorStandOutputProfile.ForVersion("1.12.2"));
            checks.That(signForm.StartsWith("give @p minecraft:sign", StringComparison.Ordinal),
                "1.12 及更早仍走告示牌通道", signForm[..Math.Min(36, signForm.Length)]);
            checks.That(!signForm.Contains("Trim:", StringComparison.Ordinal)
                        && !signForm.Contains("minecraft:trim", StringComparison.Ordinal),
                "≤1.12 一个纹饰键都不写（那个版本没有纹饰）", signForm);

            // 写严：同一份状态换个形态写出去，纹饰键名要跟着形态换。
            // 不换的话 1.20.5+ 会收到 components:{Trim:…}——组件表里没有 Trim 这个 id，整件物品可能解析失败。
            string migrated = ArmorStandCommandWriter.Write(trimmedState, ArmorStandOutputProfile.ForVersion("1.20.5"));
            checks.That(!migrated.Contains("components:{Trim:", StringComparison.Ordinal),
                "标签写法不会被塞进 components", migrated);
            checks.That(migrated.Contains("\"minecraft:trim\"", StringComparison.Ordinal),
                "同一份状态写成 1.20.5+ 形态时，纹饰换成组件键名", migrated);

            string downgraded = ArmorStandCommandWriter.Write(trimmedState, ArmorStandOutputProfile.ForVersion("1.20.4"));
            checks.That(downgraded.Contains("tag:{Trim:", StringComparison.Ordinal)
                        && !downgraded.Contains("minecraft:trim", StringComparison.Ordinal),
                "组件写法写成 1.20.4 形态时，纹饰换回标签键名", downgraded);

            // 单一真相：物品上残留任何一版纹饰文本都不进命令；写不写纹饰只看状态。
            ArmorStandState residueOnly = new(PoseState.Default,
                EquipmentState.Empty.With(EquipmentSlot.Head, ArmorTrimCodec.Apply(bare, trim, TrimSyntax.Tag)),
                TrimState.Empty,
                EntityFlags.None, NameState.Empty, [], DisabledSlotsMask.None);
            string residueOutput = ArmorStandCommandWriter.Write(residueOnly, ArmorStandOutputProfile.ForVersion("1.20.4"));
            checks.That(residueOutput.Contains("ArmorItems:[{id:\"minecraft:iron_helmet\",Count:1b},{},{},{}]", StringComparison.Ordinal)
                        && !residueOutput.Contains("Trim:", StringComparison.Ordinal),
                "状态没有纹饰时，物品数据里残留的纹饰文本不会写出去", residueOutput);

            ArmorStandState residueWithTrim = new(PoseState.Default,
                EquipmentState.Empty.With(EquipmentSlot.Head, ArmorTrimCodec.Apply(bare, trim, TrimSyntax.Component)),
                headTrimOnly,
                EntityFlags.None, NameState.Empty, [], DisabledSlotsMask.None);
            string singleCopy = ArmorStandCommandWriter.Write(residueWithTrim, ArmorStandOutputProfile.ForVersion("1.20.4"));
            int materialCount = 0;
            for (int index = singleCopy.IndexOf("material:", StringComparison.Ordinal); index >= 0;
                 index = singleCopy.IndexOf("material:", index + 1, StringComparison.Ordinal))
            {
                materialCount++;
            }
            checks.That(materialCount == 1 && singleCopy.Contains("tag:{Trim:", StringComparison.Ordinal)
                        && !singleCopy.Contains("minecraft:trim", StringComparison.Ordinal),
                "物品上带着另一套写法的纹饰也不重复写，只按状态与形态写一份", singleCopy);

            checks.That(ArmorStandCommandWriter.Write(trimmedState with { Equipment = EquipmentState.Empty },
                    ArmorStandOutputProfile.ForVersion("1.21.5")) == "summon armor_stand ~ ~ ~",
                "空装备连那个复合标签都不写");
            #endregion

            #region 图标合成的像素算法
            byte[] whitePixel = [255, 255, 255, 255];
            byte[] red = TrimIconComposer.Compose(null, 1, 1, whitePixel, 1, 1, Color.FromRgb(255, 0, 0));
            checks.That(red[0] == 0 && red[1] == 0 && red[2] == 255 && red[3] == 255,
                "白遮罩 + 红材质 = 纯红不透明",
                "B=" + red[0] + " G=" + red[1] + " R=" + red[2] + " A=" + red[3]);

            byte[] translucent = TrimIconComposer.Compose(null, 1, 1, [255, 255, 255, 128], 1, 1,
                Color.FromRgb(255, 255, 255));
            checks.That(Math.Abs(translucent[3] - 128) <= 1, "半透明遮罩给出半透明结果", "A=" + translucent[3]);

            byte[] kept = TrimIconComposer.Compose([10, 20, 30, 255], 1, 1, [255, 255, 255, 0], 1, 1,
                Color.FromRgb(255, 0, 0));
            checks.That(kept[0] == 10 && kept[1] == 20 && kept[2] == 30 && kept[3] == 255,
                "全透明遮罩不动基础像素",
                "B=" + kept[0] + " G=" + kept[1] + " R=" + kept[2] + " A=" + kept[3]);

            byte[] baseFour = new byte[2 * 2 * 4];
            for (int index = 0; index < 4; index++) baseFour[index * 4 + 3] = 255;
            byte[] tiled = TrimIconComposer.Compose(baseFour, 2, 2, [0, 0, 255, 255], 1, 1, Color.FromRgb(0, 0, 255));
            checks.That(Enumerable.Range(0, 4).All(index => tiled[index * 4] == 255 && tiled[index * 4 + 3] == 255),
                "1×1 遮罩按最近邻铺满 2×2");

            Color gold = TrimIconComposer.TintOf("gold");
            checks.That(gold.R == 0xDE && gold.G == 0xB1 && gold.B == 0x2D, "gold 的材质色",
                gold.R + "," + gold.G + "," + gold.B);
            checks.That(TrimIconComposer.TintOf("minecraft:gold") == gold, "带命名空间的材质同色");
            checks.That(TrimIconComposer.TintOf("unobtainium") == TrimIconComposer.TintOf("iron"),
                "认不出的材质按铁色，不画成一片黑");
            checks.That(TrimIconComposer.TintOf(null) == TrimIconComposer.TintOf("iron"), "没有材质按铁色");

            EquipmentSlot[] armorSlots =
                [EquipmentSlot.Head, EquipmentSlot.Chest, EquipmentSlot.Legs, EquipmentSlot.Feet];
            checks.That(armorSlots.All(TrimIconComposer.SupportsTrim)
                        && !TrimIconComposer.SupportsTrim(EquipmentSlot.MainHand)
                        && !TrimIconComposer.SupportsTrim(EquipmentSlot.OffHand),
                "只有四个盔甲槽位吃纹饰，手不吃");
            checks.That(TrimIconComposer.MaskFileNameOf(EquipmentSlot.Head) == "helmet_trim.png",
                "槽位对应哪张遮罩", TrimIconComposer.MaskFileNameOf(EquipmentSlot.Head));
            #endregion

            #region 读图与放大
            string maskDirectory = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "Resource", "Common", "Image", "Trims", "items");
            string helmetMask = System.IO.Path.Combine(maskDirectory, "helmet_trim.png");
            checks.That(File.Exists(helmetMask), "部署目录里有纹饰遮罩（csproj 已拷过去）", helmetMask);

            if (File.Exists(helmetMask))
            {
                BitmapSource icon = TrimIconComposer.Render(null, helmetMask, gold);
                checks.That(icon is not null && icon.PixelWidth == 16 && icon.PixelHeight == 16,
                    "合成出来的图标是 16×16", icon?.PixelWidth + "×" + icon?.PixelHeight);

                BitmapSource preview = TrimIconComposer.Render(null, helmetMask, gold, 4);
                checks.That(preview is not null && preview.PixelWidth == 64 && preview.PixelHeight == 64,
                    "放大 4 倍供纹饰页预览", preview?.PixelWidth + "×" + preview?.PixelHeight);
            }

            string missingMask = System.IO.Path.Combine(maskDirectory, "这张遮罩不存在.png");
            checks.That(TrimIconComposer.Render(null, missingMask, gold) is null,
                "遮罩缺失返回 null，界面据此显示占位");
            checks.That(TrimIconComposer.Render(null, null, gold) is null, "路径为空返回 null");
            #endregion

            #region 左下角手部槽位已移除（m02574 2）
            string repositoryRoot = null;
            for (DirectoryInfo directory = new(AppDomain.CurrentDomain.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln")))
                {
                    repositoryRoot = directory.FullName;
                    break;
                }
            }
            string viewPath = repositoryRoot is null ? null : System.IO.Path.Combine(repositoryRoot, "CBHK", "View", "Generator", "ArmorStandView.xaml");
            checks.That(viewPath is not null && File.Exists(viewPath), "找得到 ArmorStandView.xaml 源文件", viewPath ?? "<未找到仓库根>");
            if (viewPath is not null && File.Exists(viewPath))
            {
                System.Xml.Linq.XDocument view = System.Xml.Linq.XDocument.Load(viewPath);
                List<string> handSources = [];
                foreach (System.Xml.Linq.XElement image in view.Descendants().Where(element => element.Name.LocalName == "Image"))
                {
                    string source = (string)image.Attribute("Source") ?? "";
                    if (source.Contains("HandItemImage", StringComparison.Ordinal))
                    {
                        handSources.Add(source);
                    }
                }

                checks.That(handSources.Count == 0, "预览页不再有绑主手/副手槽位图的 Image（左下角两个框已删）",
                    handSources.Count == 0 ? "无" : string.Join(",", handSources));

                string xaml = File.ReadAllText(viewPath);
                checks.That(!xaml.Contains("MainHandItemImage", StringComparison.Ordinal)
                    && !xaml.Contains("OffHandItemImage", StringComparison.Ordinal),
                    "预览页（含遮罩）不再引用两只手的槽位图属性");
                checks.That(!xaml.Contains("Slot.png", StringComparison.Ordinal),
                    "预览页资源里去掉了那两个框的 Slot 底图");
            }

            foreach (string name in new[] { "MainHandItemImage", "OffHandItemImage" })
            {
                System.Reflection.PropertyInfo property = typeof(CBHK.ViewModel.Generator.ArmorStandViewModel).GetProperty(name,
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                checks.That(property is null, "视图模型里删掉了槽位图属性：" + name, property is null ? "已删" : "仍在");
            }
            #endregion

            return checks.Finish("armor-stand-equipment");
        }
    }
}
