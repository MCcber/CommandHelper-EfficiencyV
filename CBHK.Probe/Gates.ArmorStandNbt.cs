using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using CBHK.Domain;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Utility.Data;
using CBHK.Utility.Data.Mcdoc;
using CBHK.ViewModel.Generator;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 08：从 armor_stand.mcdoc 读 NBT 描述符。
        /// <para>
        /// 钉住三件事：自有字段与 <c>...super::</c> 继承链都读得出来、类型能映射到控件类别、
        /// 1.21.5 处 <c>equipment</c> 与 <c>ArmorItems</c>/<c>HandItems</c> 刚好互斥。
        /// 票面见 .scratch/armor-stand-rework/issues/08-nbt-descriptor.md。
        /// </para>
        /// </summary>
        public static int ArmorStandNbtGate()
        {
            Checks checks = new();
            string relative = System.IO.Path.Combine("Resource", "vanilla-mcdoc", "java");

            bool loaded = ArmorStandNbtDeclaration.TryLoad(AppDomain.CurrentDomain.BaseDirectory, relative,
                out ImmutableArray<NbtFieldDescriptor> fields, out string error);
            checks.That(loaded, "部署目录里读得出盔甲架的 NBT 声明", error ?? (fields.Length + " 项"));
            if (!loaded)
            {
                return checks.Finish("armor-stand-nbt");
            }

            NbtFieldDescriptor Find(string name) => fields.FirstOrDefault(each => each.Name == name);

            checks.That(fields.All(each => !string.IsNullOrWhiteSpace(each.DeclaredBy)),
                "每条声明都记着声明者");

            #region 自有字段与继承链
            string[] own =
            [
                "HandItems", "ArmorItems", "equipment", "Invisible", "Marker",
                "NoBasePlate", "ShowArms", "Small", "DisabledSlots", "Pose",
            ];
            string[] missingOwn = own.Where(name => Find(name) is null || !Find(name).IsOwn).ToArray();
            checks.That(missingOwn.Length == 0, "盔甲架自有字段全部读到且标为自有", string.Join(",", missingOwn));

            string[] inherited =
                ["Health", "AbsorptionAmount", "FallFlying", "NoGravity", "Invulnerable", "Silent", "Glowing"];
            string[] missingInherited = inherited.Where(name => Find(name) is null || Find(name).IsOwn).ToArray();
            checks.That(missingInherited.Length == 0,
                "...super:: 继承链上的字段读得到且不算自有", string.Join(",", missingInherited));

            // 语料的事实：NoAI / LeftHanded 声明在 struct MobBase，而 armor_stand 走的是 LivingEntity
            // 这一支（游戏里 ArmorStand 就是 LivingEntity）。界面若完全照声明渲染，这两个一直由生成器
            // 提供的开关会凭空消失，所以下面才要验补齐。
            checks.That(Find("NoAI") is null && Find("LeftHanded") is null,
                "语料里 NoAI / LeftHanded 属于 MobBase，不在盔甲架的继承链上");

            int ownLast = fields.ToList().FindLastIndex(each => each.IsOwn);
            int inheritedFirst = fields.ToList().FindIndex(each => !each.IsOwn);
            checks.That(ownLast >= 0 && inheritedFirst > ownLast,
                "自有字段排在继承字段前面（界面顺序就是声明顺序）",
                ownLast + " < " + inheritedFirst);
            #endregion

            #region 类型与默认值
            checks.That(Find("Invisible").Kind == NbtFieldKind.Boolean, "boolean 映射成复选框");
            checks.That(Find("DisabledSlots").Kind == NbtFieldKind.Number, "int 映射成数值控件");
            checks.That(Find("Pose").Kind == NbtFieldKind.Compound, "复合标签原样保留");
            checks.That(Find("ArmorItems").Kind == NbtFieldKind.List, "定长数组映射成列表");
            checks.That(Find("equipment").Kind == NbtFieldKind.Compound, "装备复合标签不猜成列表");
            checks.That(Find("DisabledSlots").TypeName == "int", "类型文本与语料逐字一致",
                Find("DisabledSlots").TypeName);

            checks.That(Find("Invisible").DefaultText == "false", "布尔字段缺席默认 false");
            checks.That(Find("DisabledSlots").DefaultText == "0", "数值字段缺席默认 0");
            checks.That(Find("Pose").DefaultText == "省略", "复合字段缺席默认省略");
            #endregion

            #region 版本区间
            checks.That(Find("equipment").VersionText == "1.21.5 起", "equipment 只标下限",
                Find("equipment").VersionText);
            checks.That(Find("ArmorItems").VersionText == "1.21.5 之前", "ArmorItems 只标上限",
                Find("ArmorItems").VersionText);
            checks.That(Find("Invisible").VersionText.Length == 0, "无约束的字段不显示版本");

            checks.That(Find("equipment").IsAvailableAt("1.21.5"), "1.21.5 有 equipment");
            checks.That(!Find("ArmorItems").IsAvailableAt("1.21.5"), "1.21.5 没有 ArmorItems");
            checks.That(!Find("HandItems").IsAvailableAt("1.21.5"), "1.21.5 没有 HandItems");
            checks.That(!Find("equipment").IsAvailableAt("1.21.4"), "1.21.4 没有 equipment");
            checks.That(Find("ArmorItems").IsAvailableAt("1.21.4"), "1.21.4 还有 ArmorItems");
            checks.That(Find("ArmorItems").IsAvailableAt("1.20.5"), "1.20.5 还有 ArmorItems");
            checks.That(!Find("equipment").IsAvailableAt("1.20.2"), "1.20.2 没有 equipment");

            // since 含端点、until 不含端点：左闭右开是这两组字段刚好不重叠的唯一口径。
            string[] versions = ["1.8.0", "1.9.0", "1.12.0", "1.13.0", "1.20.2", "1.20.5", "1.21.4",
                "1.21.5", "1.21.6", "26.1", "26.3"];
            string[] both = versions.Where(version =>
                Find("equipment").IsAvailableAt(version) && Find("ArmorItems").IsAvailableAt(version)).ToArray();
            checks.That(both.Length == 0, "任何一个版本上 equipment 与 ArmorItems 都不同时出现",
                string.Join(",", both));

            checks.That(Find("equipment").IsAvailableAt("未知版本") && Find("ArmorItems").IsAvailableAt("未知版本"),
                "版本认不出时按存在处理（宁可多显示一行，不让字段莫名消失）");
            #endregion

            #region 生成器开关补齐
            ImmutableArray<NbtFieldDescriptor> completed =
                ArmorStandNbtDeclaration.CompleteWithGeneratorFlags(fields, EntityFlags.Names);
            NbtFieldDescriptor completedNoAI = completed.FirstOrDefault(each => each.Name == "NoAI");
            checks.That(completedNoAI is not null
                && completedNoAI.DeclaredBy == ArmorStandNbtDeclaration.GeneratorFlagsDeclaration
                && completedNoAI.Kind == NbtFieldKind.Boolean,
                "补齐后 NoAI 回来了，且标明是生成器开关", completedNoAI?.DeclaredBy);
            checks.That(completed.Any(each => each.Name == "LeftHanded"), "LeftHanded 也补上了");
            checks.That(completed.Length == fields.Length + 2, "只补 Mob 层漏掉的那两个",
                completed.Length + " / " + fields.Length);
            checks.That(completed.Count(each => each.Name == "Invisible") == 1,
                "已声明的名字不会被补出第二份");
            checks.That(completed.First(each => each.Name == "Invisible").DeclaredBy == "ArmorStand",
                "已声明的名字仍然算语料自有");
            checks.That(ArmorStandNbtDeclaration.CompleteWithGeneratorFlags(completed, EntityFlags.Names).Length
                == completed.Length, "补齐是幂等的（重复调用不翻倍）");

            #region 归属与可勾（评审 #2）
            // 这一片钉住"界面上不该有勾了不生效的复选框"：
            // 名称两行归页头（只读 + 指路），其余布尔字段按写出层认不认得决定能不能勾。
            NbtFieldDescriptor nameVisible = Find("CustomNameVisible");
            checks.That(nameVisible is not null, "语料声明了 CustomNameVisible", nameVisible?.DeclaredBy);
            checks.That(nameVisible is not null && nameVisible.IsEditedElsewhere && !nameVisible.CanToggle,
                "CustomNameVisible 归页头：NBT 页只指路，不给复选框");
            checks.That(Find("CustomName") is not null && Find("CustomName").IsEditedElsewhere,
                "CustomName 同理归页头的名称编辑器");
            checks.That(!Find("Pose").CanToggle && !Find("Pose").IsEditedElsewhere,
                "非布尔字段没有复选框，也不算归别处");

            NbtFieldDescriptor fallFlying = Find("FallFlying");
            checks.That(fallFlying is not null && fallFlying.CanToggle && !fallFlying.IsWritable,
                "FallFlying 是布尔字段：保留复选框但不可勾", fallFlying?.Kind.ToString());
            checks.That(Find("OnGround") is not null && !Find("OnGround").IsWritable, "OnGround 不可勾");
            checks.That(Find("HasVisualFire") is not null && !Find("HasVisualFire").IsWritable, "HasVisualFire 不可勾");
            checks.That(Find("Invisible").IsWritable, "Invisible 可勾（写出层认得）");
            checks.That(EntityFlags.Names.All(EntityFlags.CanWrite), "生成器开关表的每个名字写出层都认得");

            // 勾上全部开关，命令里必须逐段出现：名字与 EntityFlags 的构造参数错位时这里会红。
            string allOnCommand = ArmorStandCommandWriter.Write(
                ArmorStandState.Empty with
                {
                    Flags = EntityFlags.All,
                },
                ArmorStandOutputProfile.ForVersion("1.20.4"));
            string[] missingFlags = EntityFlags.Names
                .Where(name => !allOnCommand.Contains(name + ":1b", StringComparison.Ordinal))
                .ToArray();
            checks.That(missingFlags.Length == 0, "开关表里的十一个名字勾上后都进命令", string.Join(",", missingFlags));
            checks.That(!allOnCommand.Contains("CustomNameVisible", StringComparison.Ordinal),
                "名称可见性只由页头那一个开关写，不会因为 NBT 页多一行就多写一段");
            #endregion
            #endregion

            #region 字段行（界面那一层的最小可测部分）
            // 行本身不认识视图模型：勾选初值与回写都靠注入，这里就验这两件事。
            List<string> written = [];
            ArmorStandViewModel.NbtFieldItem toggleRow = new(Find("Invisible"), true, "",
                (name, value) => written.Add(name + "=" + value));
            checks.That(toggleRow.IsChecked, "已勾上的字段重建后仍然勾着（初值取自真实集合）");
            checks.That(written.Count == 0, "构造时不触发回写（否则一开页就往命令里加字段）");

            toggleRow.IsChecked = false;
            checks.That(written.Count == 1 && written[0] == "Invisible=False",
                "取消勾选回写一次且只回写这个字段", string.Join(",", written));

            ArmorStandViewModel.NbtFieldItem readOnlyRow = new(Find("Pose"), false, "提示",
                (name, value) => written.Add(name + "=" + value));
            readOnlyRow.IsChecked = true;
            checks.That(written.Count == 1, "非布尔字段不给复选框，也不回写", string.Join(",", written));
            checks.That(readOnlyRow.ToggleVisibility != readOnlyRow.ReadOnlyVisibility,
                "只读行与布尔行的可见性互斥");
            checks.That(toggleRow.ToggleVisibility != toggleRow.ReadOnlyVisibility,
                "布尔行由复选框显示名字，只读那一格收起");

            // 归页头的那一行：复选框收起，即使被赋值也不回写——第二份真相就是这么来的。
            ArmorStandViewModel.NbtFieldItem ownedRow = new(Find("CustomNameVisible"), false,
                "页头维护", (name, value) => written.Add(name + "=" + value));
            ownedRow.IsChecked = true;
            checks.That(written.Count == 1, "归页头的字段即使被勾也不回写", string.Join(",", written));
            checks.That(ownedRow.ToggleVisibility == Visibility.Collapsed
                && ownedRow.ReadOnlyVisibility == Visibility.Visible,
                "名称可见性在 NBT 页是只读行");

            // 写不出的布尔字段：复选框还在（它确实声明了），但勾不动，并且说清为什么。
            ArmorStandViewModel.NbtFieldItem deadRow = new(Find("OnGround"), false, "",
                (name, value) => written.Add(name + "=" + value));
            checks.That(deadRow.IsToggleable && !deadRow.IsWritable, "写不出的布尔字段保留复选框、但不可勾");
            checks.That(deadRow.DisabledReason.Length > 0 && deadRow.DisabledReasonVisibility == Visibility.Visible,
                "不可勾的行要显示原因", deadRow.DisabledReason);
            checks.That(toggleRow.DisabledReason.Length == 0 && toggleRow.IsWritable, "可勾的行不显示那句原因");
            deadRow.IsChecked = true;
            checks.That(written.Count == 1, "不可勾的行被赋值也不回写", string.Join(",", written));

            ArmorStandViewModel.NbtFieldItem describedRow = new(Find("Small"), false, "小号盔甲架：模型缩小一半",
                (name, value) => written.Add(name + "=" + value));
            checks.That(describedRow.ToolTipText.Contains("小号盔甲架", StringComparison.Ordinal)
                && describedRow.ToolTipText.Contains("boolean", StringComparison.Ordinal),
                "悬停提示里是中文解释加字段类型", describedRow.ToolTipText.Replace("\n", " | "));
            checks.That(deadRow.ToolTipText.Contains(deadRow.DisabledReason, StringComparison.Ordinal),
                "写不出的开关在悬停提示里说明原因", deadRow.ToolTipText.Replace("\n", " | "));
            checks.That(toggleRow.ToolTipText.Contains(toggleRow.TypeText, StringComparison.Ordinal)
                && !toggleRow.ToolTipText.Contains(deadRow.DisabledReason, StringComparison.Ordinal),
                "可勾的行悬停提示不带那句不可勾原因");
            #endregion

            #region 版本清单（与进度、维度这些 mcdoc 页面同源）
            ImmutableArray<string> gameVersions = GameVersionList.From(
                new RegistryDataService(AppDomain.CurrentDomain.BaseDirectory).Versions);
            checks.That(gameVersions.Length > 40, "版本清单来自部署目录的注册表文件",
                gameVersions.Length + " 个");
            checks.That(gameVersions[0] == "26.3", "默认版本就是最新版 26.3", gameVersions[0]);
            checks.That(gameVersions.Distinct().Count() == gameVersions.Length, "清单里没有重复版本");

            bool descending = true;
            for (int i = 1; i < gameVersions.Length; i++)
            {
                if (Version.Parse(gameVersions[i - 1]) < Version.Parse(gameVersions[i]))
                {
                    descending = false;
                    break;
                }
            }
            checks.That(descending, "清单按版本号倒序（新的在前）");

            string registryMissing = System.IO.Path.Combine(Environment.CurrentDirectory, ".probe-tmp",
                "no-registries-" + Guid.NewGuid().ToString("N"));
            ImmutableArray<string> fallback = GameVersionList.From(
                new RegistryDataService(registryMissing).Versions);
            checks.That(fallback.SequenceEqual(GameVersionList.Fallback) && fallback[0] == "26.3",
                "注册表目录不存在时退回兜底清单，第一项仍是 26.3", string.Join(",", fallback.Take(3)));

            // 清单和描述符必须对得上：默认版本下写 equipment，而不是 1.21.5 就被拿掉的 ArmorItems。
            string defaultVersion = gameVersions[0];
            checks.That(Find("equipment").IsAvailableAt(defaultVersion), "默认版本下有 equipment");
            checks.That(!Find("ArmorItems").IsAvailableAt(defaultVersion), "默认版本下没有 ArmorItems");
            checks.That(ArmorStandOutputProfile.ForVersion(defaultVersion).Format
                == ArmorStandOutputFormat.SummonEquipment,
                "默认版本走 equipment 形态的命令",
                ArmorStandOutputProfile.ForVersion(defaultVersion).Format.ToString());
            #endregion

            #region 读不到时的说法
            // 不用 Path.GetTempPath()：这台机器上它指向受限目录，建子目录会被拒。用探针自己的临时目录。
            string root = System.IO.Path.Combine(Environment.CurrentDirectory, ".probe-tmp",
                "armor-stand-nbt-" + Guid.NewGuid().ToString("N"));
            string corpus = System.IO.Path.Combine(root, relative);
            try
            {
                bool missingCorpus = ArmorStandNbtDeclaration.TryLoad(root, relative,
                    out ImmutableArray<NbtFieldDescriptor> missingFields, out string corpusError);
                checks.That(!missingCorpus && missingFields.Length == 0 && corpusError is not null
                    && corpusError.Contains("语料", StringComparison.Ordinal),
                    "语料缺失时把完整路径写进原因里", corpusError);

                Directory.CreateDirectory(corpus);
                File.WriteAllText(System.IO.Path.Combine(corpus, "pack.mcdoc"),
                    "struct Pack {\n\tFormatVersion?: int,\n}\n");
                bool noDispatch = ArmorStandNbtDeclaration.TryLoad(root, relative, out _, out string dispatchError);
                checks.That(!noDispatch && dispatchError.Contains("找不到", StringComparison.Ordinal),
                    "语料里没有 armor_stand 分派就说清找不到声明", dispatchError);

                File.WriteAllText(System.IO.Path.Combine(corpus, "armor_stand.mcdoc"),
                    "dispatch minecraft:entity[armor_stand] to struct ArmorStand {\n"
                    + "\t...super::Missing,\n\tInvisible?: boolean,\n}\n");
                bool brokenChain = ArmorStandNbtDeclaration.TryLoad(root, relative, out _, out string chainError);
                checks.That(!brokenChain && chainError.Contains("父结构", StringComparison.Ordinal),
                    "继承链接不上时把缺的父结构写进原因", chainError);
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
            #endregion

            #region 界面过滤：只留盔甲架自有字段与生成器开关（m02574 3）

            string[] pageVersions = ["26.3", "1.21.4", "1.12.2"];
            foreach (string pageVersion in pageVersions)
            {
                List<NbtFieldDescriptor> pageFields = completed
                    .Where(each => each.IsAvailableAt(pageVersion) && (each.IsOwn || EntityFlags.CanWrite(each.Name)))
                    .ToList();
                List<string> leaked = pageFields.Where(each => !each.IsOwn && !EntityFlags.CanWrite(each.Name)).Select(each => each.Name).ToList();
                checks.That(leaked.Count == 0, "NBT 页过滤后不剩继承来的通用字段（" + pageVersion + "）", string.Join(",", leaked));

                List<string> pageMissingFlags = EntityFlags.Names.Where(name => !pageFields.Any(each => each.Name == name)).ToList();
                checks.That(pageMissingFlags.Count == 0, "十一个生成器开关在 NBT 页一个不少（" + pageVersion + "）", string.Join(",", pageMissingFlags));

                List<string> ownAvailable = completed.Where(each => each.IsOwn && each.IsAvailableAt(pageVersion)).Select(each => each.Name).ToList();
                List<string> pageMissingOwn = ownAvailable.Where(name => !pageFields.Any(each => each.Name == name)).ToList();
                checks.That(pageMissingOwn.Count == 0, "盔甲架自有且该版本可用的字段全都保留（" + pageVersion + "）", string.Join(",", pageMissingOwn));
            }

            List<NbtFieldDescriptor> defaultPage = completed
                .Where(each => each.IsAvailableAt("26.3") && (each.IsOwn || EntityFlags.CanWrite(each.Name))).ToList();
            string[] droppedInherited = ["Health", "AbsorptionAmount", "FallFlying", "HurtTime", "CustomName", "CustomNameVisible"];
            List<string> leakedInherited = droppedInherited.Where(name => defaultPage.Any(each => each.Name == name)).ToList();
            checks.That(leakedInherited.Count == 0, "生命值/吸收/摔落/受伤/名称这些继承或页头字段不再出现在 NBT 页", string.Join(",", leakedInherited));
            checks.That(!defaultPage.Any(each => each.Name == "ArmorItems" || each.Name == "HandItems")
                && defaultPage.Any(each => each.Name == "equipment"),
                "默认版本 26.3 的 NBT 页只有 equipment，没有过期的 ArmorItems/HandItems");
            checks.That(defaultPage.Count == completed.Count(each => each.IsAvailableAt("26.3") && (each.IsOwn || EntityFlags.CanWrite(each.Name))),
                "默认版本 NBT 页的字段数 = 该版本可用字段里的自有字段＋生成器开关", defaultPage.Count.ToString());

            #region 过滤接线（源码扫描）
            string nbtRepositoryRoot = null;
            for (DirectoryInfo directory = new(AppDomain.CurrentDomain.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln")))
                {
                    nbtRepositoryRoot = directory.FullName;
                    break;
                }
            }
            checks.That(nbtRepositoryRoot is not null, "找得到仓库根（源码扫描需要）", nbtRepositoryRoot ?? "<未找到>");
            if (nbtRepositoryRoot is not null)
            {
                string viewModelPath = System.IO.Path.Combine(nbtRepositoryRoot, "CBHK", "ViewModel", "Generator", "ArmorStandViewModel.cs");
                checks.That(System.IO.File.Exists(viewModelPath), "找得到 ArmorStandViewModel.cs 源文件", viewModelPath);
                if (System.IO.File.Exists(viewModelPath))
                {
                    string viewModel = System.IO.File.ReadAllText(viewModelPath);
                    int rebuildStart = viewModel.IndexOf("private void RebuildNbtFields", StringComparison.Ordinal);
                    int describeStart = viewModel.IndexOf("private static string DescribeFor", StringComparison.Ordinal);
                    checks.That(rebuildStart >= 0 && describeStart > rebuildStart, "找得到 RebuildNbtFields 与 DescribeFor 两段源码");
                    if (rebuildStart >= 0 && describeStart > rebuildStart)
                    {
                        string rebuild = viewModel.Substring(rebuildStart, describeStart - rebuildStart);
                        checks.That(Regex.IsMatch(rebuild, @"if\s*\(!field\.IsOwn && !EntityFlags\.CanWrite\(field\.Name\)\)\s*\{\s*continue;\s*\}"),
                            "RebuildNbtFields 用 IsOwn || EntityFlags.CanWrite 过滤界面字段");
                        checks.That(Regex.IsMatch(rebuild, @"if\s*\(field\.Name == ""DisabledSlots""\)\s*\{\s*continue;\s*\}"),
                            "控制部位交互的 DisabledSlots 条目在 NBT 页特判去掉（「姿态」页权限开关维护）");
                        checks.That(Regex.IsMatch(rebuild, @"if\s*\(!field\.CanToggle\)\s*\{\s*continue;\s*\}"),
                            "NBT 页只留能勾的布尔字段：Pose、equipment 这类只读行不再占位");
                        checks.That(rebuild.Contains("NbtFields.Clear()", StringComparison.Ordinal)
                            && rebuild.Contains("NbtDeclarationNote = \"\"", StringComparison.Ordinal)
                            && !rebuild.Contains("字段来自", StringComparison.Ordinal),
                            "过滤在重建列表时生效；正常有字段时不再显示「字段来自 armor_stand.mcdoc…」的来源说明");
                    }
                    int classStart = viewModel.IndexOf("public sealed class NbtFieldItem", StringComparison.Ordinal);
                    if (describeStart >= 0 && classStart > describeStart)
                    {
                        string describe = viewModel.Substring(describeStart, classStart - describeStart);
                        string[] describedNames = ["Invisible", "Marker", "NoBasePlate", "ShowArms", "Small", "NoAI", "Silent", "Glowing", "NoGravity", "Invulnerable", "LeftHanded"];
                        List<string> missingDescriptions = describedNames
                            .Where(name => !describe.Contains("\"" + name + "\" =>", StringComparison.Ordinal)).ToList();
                        checks.That(missingDescriptions.Count == 0,
                            "DescribeFor 给十一个开关都写了中文解释（悬停提示用）", string.Join(",", missingDescriptions));
                        checks.That(!describe.Contains("CustomName", StringComparison.Ordinal),
                            "DescribeFor 里不再有页头名称字段的分支（它们不会进列表）");
                    }
                }
            }
            List<NbtFieldDescriptor> checkboxRows = completed
                .Where(each => each.IsAvailableAt("26.3") && (each.IsOwn || EntityFlags.CanWrite(each.Name))
                    && each.Name != "DisabledSlots" && each.CanToggle).ToList();
            checks.That(checkboxRows.Count == 11 && checkboxRows.All(each => each.Kind == NbtFieldKind.Boolean),
                "默认版本 NBT 页的复选框行只剩 11 个布尔开关（DisabledSlots/Pose/equipment 都不再列出）",
                checkboxRows.Count + ": " + string.Join(",", checkboxRows.Select(each => each.Name)));

            // 界面那一层：只摆复选框，解释文字收进悬停提示；不再有类型/原因/提示文本块。
            string nbtViewRoot = null;
            for (DirectoryInfo directory = new(AppDomain.CurrentDomain.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln")))
                {
                    nbtViewRoot = directory.FullName;
                    break;
                }
            }
            if (nbtViewRoot is not null)
            {
                string nbtXamlPath = System.IO.Path.Combine(nbtViewRoot, "CBHK", "View", "Generator", "ArmorStandView.xaml");
                if (System.IO.File.Exists(nbtXamlPath))
                {
                    string nbtXaml = System.IO.File.ReadAllText(nbtXamlPath);
                    checks.That(nbtXaml.Contains("ToolTip=\"{Binding ToolTipText}\"", StringComparison.Ordinal),
                        "NBT 复选框的悬停提示绑到 ToolTipText");
                    checks.That(!nbtXaml.Contains("{Binding TypeText}", StringComparison.Ordinal)
                        && !nbtXaml.Contains("{Binding DisabledReason}", StringComparison.Ordinal)
                        && !nbtXaml.Contains("{Binding Hint}", StringComparison.Ordinal)
                        && !nbtXaml.Contains("HintVisibility", StringComparison.Ordinal)
                        && !nbtXaml.Contains("ReadOnlyVisibility", StringComparison.Ordinal),
                        "NBT 页不再摆类型/原因/提示/只读名文本块（说明全进 Tooltip）");
                    System.Xml.Linq.XDocument nbtDocument = System.Xml.Linq.XDocument.Parse(nbtXaml);
                    System.Xml.Linq.XElement nbtList = nbtDocument.Descendants()
                        .FirstOrDefault(element => element.Name.LocalName == "ItemsControl"
                            && (string)element.Attribute("ItemsSource") == "{Binding NbtFields}");
                    System.Xml.Linq.XElement nbtScroll = nbtList?.Ancestors()
                        .FirstOrDefault(element => element.Name.LocalName == "VectorScrollViewer");
                    checks.That(nbtScroll is not null && (string)nbtScroll.Attribute("Background") == "#515B59",
                        "NBT 复选框列表背景改成与姿态页部位子面板一致的 #515B59",
                        nbtScroll is null ? "<未找到列表容器>" : ((string)nbtScroll.Attribute("Background")) ?? "<无>");
                }
            }
            #endregion
            #endregion

            return checks.Finish("armor-stand-nbt");
        }
    }
}
