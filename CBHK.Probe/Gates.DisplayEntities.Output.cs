using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Media.Media3D;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Utility.Data.DisplayEntities;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        private static DisplayEntitiesNodeSnapshot MakeItemSnapshot(string id, DisplayEntitiesTransform transform, DisplayEntitiesDisplayData display = null, IReadOnlyList<DisplayEntitiesKeyframe> keyframes = null)
        {
            return new DisplayEntitiesNodeSnapshot
            {
                Id = id,
                Kind = DisplayEntitiesAnimationNodeKind.ItemDisplayer,
                Name = id,
                Transform = transform,
                Display = display ?? new DisplayEntitiesDisplayData { Item = "minecraft:diamond_sword", Billboard = "fixed" },
                Keyframes = keyframes ?? Array.Empty<DisplayEntitiesKeyframe>(),
            };
        }

        public static int DisplaySnbtFormat()
        {
            Checks checks = new();
            CultureInfo originalCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                checks.That(DisplayEntitiesSnbtWriter.FormatFloat(1) == "1.0f" && DisplayEntitiesSnbtWriter.FormatFloat(1.5) == "1.5f",
                    "浮点格式带小数点且区域无关", $"{DisplayEntitiesSnbtWriter.FormatFloat(1)} / {DisplayEntitiesSnbtWriter.FormatFloat(1.5)}");
                checks.That(DisplayEntitiesSnbtWriter.FormatDouble(2) == "2.0d", "double 格式带小数点", DisplayEntitiesSnbtWriter.FormatDouble(2));
                checks.That(DisplayEntitiesSnbtWriter.FormatInt(7) == "7" && DisplayEntitiesSnbtWriter.FormatByte(1) == "1b"
                    && DisplayEntitiesSnbtWriter.FormatBool(true) == "1b" && DisplayEntitiesSnbtWriter.FormatBool(false) == "0b",
                    "整数/字节/布尔后缀", "");
                string quoted = DisplayEntitiesSnbtWriter.Quote("a\"b\\c\n");
                checks.That(quoted == "\"a\\\"b\\\\c\\n\"", "字符串转义与引号", quoted);
                bool rejected = false;
                try
                {
                    DisplayEntitiesSnbtWriter.FormatFloat(double.NaN);
                }
                catch (ArgumentException)
                {
                    rejected = true;
                }
                checks.That(rejected, "非有限浮点被拒绝", "");

                DisplayEntitiesTransform transform = new(new Vector3D(1, 2, 3), new Quaternion(0, 0, 0, 1), new Vector3D(1, 1, 1), new Quaternion(0, 0, 0, 1));
                string transformation = DisplayEntitiesSnbtWriter.BuildTransformation(transform);
                checks.That(transformation.Contains("translation:[1.0f,2.0f,3.0f]")
                    && transformation.Contains("left_rotation:[0.0f,0.0f,0.0f,1.0f]")
                    && transformation.Contains("scale:[1.0f,1.0f,1.0f]"),
                    "canonical transformation 输出", transformation);
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
            return checks.Finish("--case display-snbt-format");
        }

        public static int DisplayCommandGolden()
        {
            Checks checks = new();
            Quaternion unit = new(0, 0, 0, 1);
            Vector3D ones = new(1, 1, 1);
            DisplayEntitiesSceneSettings settings = new() { Duration = 20, Loop = false, TargetVersion = "1.21.5" };

            DisplayEntitiesNodeSnapshot item = MakeItemSnapshot("item1",
                new DisplayEntitiesTransform(new Vector3D(0, 2, 0), unit, ones, unit),
                new DisplayEntitiesDisplayData { Item = "minecraft:diamond_sword", ItemTransform = "fixed", Billboard = "fixed", BrightnessSky = 7, ShadowRadius = 0.5 });
            DisplayEntitiesNodeSnapshot block = new()
            {
                Id = "block1",
                Kind = DisplayEntitiesAnimationNodeKind.BlockDisplayer,
                Name = "block1",
                Transform = new DisplayEntitiesTransform(default, unit, new Vector3D(-1, 1, 1), unit),
                Display = new DisplayEntitiesDisplayData
                {
                    BlockStateName = "minecraft:stone",
                },
            };
            block.Display.BlockStateProperties["facing"] = "north";
            block.Display.BlockStateProperties["powered"] = "true";
            DisplayEntitiesNodeSnapshot text = new()
            {
                Id = "text1",
                Kind = DisplayEntitiesAnimationNodeKind.TextDisplayer,
                Name = "text1",
                Transform = DisplayEntitiesTransform.Identity,
                Display = new DisplayEntitiesDisplayData
                {
                    Text = "Hello \"world\"",
                    LineWidth = 120,
                    TextAlignment = "left",
                    Shadow = true,
                    SeeThrough = false,
                },
            };
            DisplayEntitiesNodeSnapshot root = new()
            {
                Id = "root",
                Kind = DisplayEntitiesAnimationNodeKind.Root,
                Name = "root",
                Transform = new DisplayEntitiesTransform(new Vector3D(1, 0, 0), unit, ones, unit),
                Children = [item, block, text],
            };
            DisplayEntitiesSceneSnapshot snapshot = new(settings, [root]);

            DisplayEntitiesCommandResult current = DisplayEntitiesCommandWriter.Generate(snapshot, "1.21.5", DisplayEntitiesCommandMode.CurrentTime, 0, "gold");
            checks.That(current.Success && current.Commands.Count == 4 && current.Commands[0] == "# t=0",
                "当前时刻输出按 tick 注释分组", $"success={current.Success} count={current.Commands.Count} err={current.Error}");
            string itemLine = current.Commands.FirstOrDefault(line => line.Contains("minecraft:item_display", StringComparison.Ordinal)) ?? string.Empty;
            string blockLine = current.Commands.FirstOrDefault(line => line.Contains("minecraft:block_display", StringComparison.Ordinal)) ?? string.Empty;
            string textLine = current.Commands.FirstOrDefault(line => line.Contains("minecraft:text_display", StringComparison.Ordinal)) ?? string.Empty;
            checks.That(itemLine.StartsWith("summon minecraft:item_display ~ ~ ~ {", StringComparison.Ordinal)
                && itemLine.Contains("item:{id:\"minecraft:diamond_sword\",count:1}", StringComparison.Ordinal)
                && itemLine.Contains("item_display:\"fixed\"", StringComparison.Ordinal)
                && itemLine.Contains("brightness:{sky:7}", StringComparison.Ordinal)
                && itemLine.Contains("shadow_radius:0.5f", StringComparison.Ordinal)
                && itemLine.Contains("translation:[1.0f,2.0f,0.0f]", StringComparison.Ordinal)
                && itemLine.Contains("Tags:[\"gold_item1\"]", StringComparison.Ordinal),
                "物品展示实体 golden（1.20.5+ 组件物品格式、世界平移叠加、标签）", itemLine);
            checks.That(blockLine.Contains("block_state:{Name:\"minecraft:stone\",Properties:{facing:\"north\",powered:\"true\"}}", StringComparison.Ordinal)
                && blockLine.Contains("scale:[1.0f,1.0f,-1.0f]", StringComparison.Ordinal),
                "方块展示实体 golden（block_state 属性确定性排序、负缩放 canonical 分解）", blockLine);
            checks.That(textLine.Contains("text:\"Hello \\\"world\\\"\"", StringComparison.Ordinal)
                && textLine.Contains("line_width:120", StringComparison.Ordinal)
                && textLine.Contains("alignment:\"left\"", StringComparison.Ordinal)
                && textLine.Contains("shadow:1b", StringComparison.Ordinal)
                && textLine.Contains("see_through:0b", StringComparison.Ordinal),
                "文本展示实体 golden（1.21.5 文本组件、对齐与布尔）", textLine);

            DisplayEntitiesCommandResult legacy = DisplayEntitiesCommandWriter.Generate(snapshot, "1.19.4", DisplayEntitiesCommandMode.CurrentTime, 0, "gold");
            string legacyItem = legacy.Commands.FirstOrDefault(line => line.Contains("minecraft:item_display", StringComparison.Ordinal)) ?? string.Empty;
            string legacyText = legacy.Commands.FirstOrDefault(line => line.Contains("minecraft:text_display", StringComparison.Ordinal)) ?? string.Empty;
            checks.That(legacy.Success && legacyItem.Contains("item:{id:\"minecraft:diamond_sword\",Count:1b}", StringComparison.Ordinal),
                "1.19.4 物品 NBT 形态分档", legacyItem);
            checks.That(legacyText.Contains("text:\"{\\\"text\\\":\\\"Hello \\\\\\\"world\\\\\\\"\\\"}\"", StringComparison.Ordinal),
                "1.19.4 文本为 JSON 组件字符串", legacyText);

            DisplayEntitiesCommandResult unsupported = DisplayEntitiesCommandWriter.Generate(snapshot, "1.18.2", DisplayEntitiesCommandMode.CurrentTime);
            checks.That(!unsupported.Success && unsupported.Error.Contains("不支持", StringComparison.Ordinal), "低于 1.19.4 明确提示不支持", unsupported.Error);
            DisplayEntitiesCommandResult empty = DisplayEntitiesCommandWriter.Generate(new DisplayEntitiesSceneSnapshot(settings, [new DisplayEntitiesNodeSnapshot { Id = "root", Kind = DisplayEntitiesAnimationNodeKind.Root, Name = "root" }]), "1.21.5", DisplayEntitiesCommandMode.CurrentTime);
            checks.That(!empty.Success && empty.Error.Contains("没有可召唤", StringComparison.Ordinal), "只有 Root 时提示无展示实体", empty.Error);

            DisplayEntitiesSceneSettings animatedSettings = new() { Duration = 20, Loop = true, TargetVersion = "1.21.5" };
            DisplayEntitiesTransform start = new(default, unit, ones, unit);
            DisplayEntitiesTransform middle = new(new Vector3D(10, 0, 0), unit, ones, unit);
            DisplayEntitiesTransform end = new(new Vector3D(0, 0, 0), unit, ones, unit);
            DisplayEntitiesNodeSnapshot animated = MakeItemSnapshot("anim1", start, null,
            [
                new DisplayEntitiesKeyframe { Tick = 0, Transform = start, Interpolation = DisplayEntitiesKeyframeInterpolation.Linear },
                new DisplayEntitiesKeyframe { Tick = 10, Transform = middle, Interpolation = DisplayEntitiesKeyframeInterpolation.Linear },
                new DisplayEntitiesKeyframe { Tick = 20, Transform = end, Interpolation = DisplayEntitiesKeyframeInterpolation.Step },
            ]);
            DisplayEntitiesSceneSnapshot animatedSnapshot = new(animatedSettings, [animated]);
            DisplayEntitiesCommandResult full = DisplayEntitiesCommandWriter.Generate(animatedSnapshot, "1.21.5", DisplayEntitiesCommandMode.FullAnimation, 0, "anim");
            checks.That(full.Success, "完整动画生成成功", full.Error);
            checks.That(full.Commands.Contains("# loop=true：纯命令序列仅生成一周期"), "loop 注明只生成一周期", "");
            checks.That(full.Commands.Any(line => line == "# t=0") && full.Commands.Any(line => line == "# t=20"), "完整动画按 tick 分组注释", "");
            List<string> tick20Lines = [];
            bool inTick20 = false;
            foreach (string line in full.Commands)
            {
                if (line.StartsWith("# t=", StringComparison.Ordinal))
                {
                    inTick20 = line == "# t=20";
                }
                else if (inTick20)
                {
                    tick20Lines.Add(line);
                }
            }
            checks.That(full.Commands.Any(line => line.StartsWith("summon minecraft:item_display ~ ~ ~", StringComparison.Ordinal)), "t=0 召唤展示实体", "");
            string tick0Merge = full.Commands.FirstOrDefault(line => line.StartsWith("data merge entity", StringComparison.Ordinal) && line.Contains("interpolation_duration:10", StringComparison.Ordinal)) ?? string.Empty;
            checks.That(tick0Merge.Contains("limit=1", StringComparison.Ordinal) && tick0Merge.Contains("start_interpolation:0", StringComparison.Ordinal),
                "linear 关键帧在上一帧时刻写入目标并设插值时长", tick0Merge);
            checks.That(tick20Lines.Count == 1 && tick20Lines[0].Contains("interpolation_duration:0", StringComparison.Ordinal),
                "step 关键帧在目标 tick 瞬时切换", string.Join(" | ", tick20Lines));

            DisplayEntitiesSceneSettings ancestorSettings = new() { Duration = 3, Loop = false, TargetVersion = "1.21.5" };
            DisplayEntitiesNodeSnapshot movingRoot = new()
            {
                Id = "mvroot",
                Kind = DisplayEntitiesAnimationNodeKind.Root,
                Name = "mvroot",
                Transform = start,
                Keyframes =
                [
                    new DisplayEntitiesKeyframe { Tick = 0, Transform = start, Interpolation = DisplayEntitiesKeyframeInterpolation.Linear },
                    new DisplayEntitiesKeyframe { Tick = 3, Transform = new DisplayEntitiesTransform(new Vector3D(3, 0, 0), unit, ones, unit), Interpolation = DisplayEntitiesKeyframeInterpolation.Linear },
                ],
                Children = [MakeItemSnapshot("child", DisplayEntitiesTransform.Identity)],
            };
            DisplayEntitiesSceneSnapshot ancestorSnapshot = new(ancestorSettings, [movingRoot]);
            DisplayEntitiesCommandResult sampled = DisplayEntitiesCommandWriter.Generate(ancestorSnapshot, "1.21.5", DisplayEntitiesCommandMode.FullAnimation, 0, "anim");
            int sampledMerges = sampled.Commands.Count(line => line.StartsWith("data merge entity", StringComparison.Ordinal) && line.Contains("interpolation_duration:1", StringComparison.Ordinal));
            checks.That(sampled.Success && sampledMerges == 3, "祖先动画时子展示实体按整数 tick 采样输出", $"merges={sampledMerges}");

            return checks.Finish("--case display-command-golden");
        }

        public static int DisplayDatapack()
        {
            Checks checks = new();
            Quaternion unit = new(0, 0, 0, 1);
            Vector3D ones = new(1, 1, 1);
            DisplayEntitiesSceneSettings settings = new() { Duration = 20, Loop = false, TargetVersion = "1.21.5" };
            DisplayEntitiesNodeSnapshot item = MakeItemSnapshot("item1", new DisplayEntitiesTransform(new Vector3D(0, 1, 0), unit, ones, unit));
            DisplayEntitiesSceneSnapshot snapshot = new(settings, [item]);

            checks.That(DisplayEntitiesOutputProfile.TryCreate("1.19.4", out _)?.PackFormat == 12
                && DisplayEntitiesOutputProfile.TryCreate("1.20.5", out _)?.PackFormat == 41
                && DisplayEntitiesOutputProfile.TryCreate("1.21.5", out _)?.PackFormat == 71,
                "版本档案 pack_format 分档", "");
            checks.That(DisplayEntitiesOutputProfile.TryCreate("1.21.5", out _)?.FunctionDirectoryName == "function"
                && DisplayEntitiesOutputProfile.TryCreate("1.20.5", out _)?.FunctionDirectoryName == "functions",
                "function/functions 目录名按版本分档", "");
            checks.That(DisplayEntitiesOutputProfile.TryCreate("1.19.3", out string lowError) is null
                && lowError.Contains("不支持", StringComparison.Ordinal), "低于 1.19.4 档案拒绝", lowError);

            DisplayEntitiesDatapackResult modern = DisplayEntitiesDatapackWriter.Build(snapshot, "1.21.5", "My Scene!", DisplayEntitiesCommandMode.CurrentTime, 0, ["my_scene"]);
            checks.That(modern.Success && modern.Namespace == "my_scene_2", "命名空间净化与冲突确定性后缀", $"{modern.Namespace} {modern.Error}");
            checks.That(modern.Files.ContainsKey("pack.mcmeta")
                && modern.Files.ContainsKey("data/my_scene_2/function/display_entities.mcfunction"),
                "1.21.5 数据包目录结构", string.Join(",", modern.Files.Keys));
            checks.That(modern.Files["pack.mcmeta"].Contains("\"pack_format\": 71", StringComparison.Ordinal), "pack.mcmeta 写入版本档案 pack_format", "");
            DisplayEntitiesDatapackResult legacy = DisplayEntitiesDatapackWriter.Build(snapshot, "1.20.5", "n s", DisplayEntitiesCommandMode.CurrentTime);
            checks.That(legacy.Success && legacy.Files.ContainsKey("data/n_s/functions/display_entities.mcfunction"),
                "1.20.5 使用 functions 目录", string.Join(",", legacy.Files.Keys));

            DisplayEntitiesSceneSettings loopSettings = new() { Duration = 30, Loop = true, TargetVersion = "1.21.5" };
            DisplayEntitiesSceneSnapshot loopSnapshot = new(loopSettings, [item]);
            DisplayEntitiesDatapackResult loop = DisplayEntitiesDatapackWriter.Build(loopSnapshot, "1.21.5", "looped", DisplayEntitiesCommandMode.FullAnimation);
            string loopContent = loop.Files.Values.FirstOrDefault(value => value.Contains("schedule function", StringComparison.Ordinal)) ?? string.Empty;
            checks.That(loop.Success && loopContent.Contains("schedule function looped:display_entities 30t", StringComparison.Ordinal),
                "loop 完整动画附加循环调度", loopContent);

            string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"cbhk-probe-datapack-{Guid.NewGuid():N}");
            try
            {
                DisplayEntitiesDatapackWriter.Export(modern, directory);
                string exported = System.IO.Path.Combine(directory, "data", "my_scene_2", "function", "display_entities.mcfunction");
                checks.That(File.Exists(exported) && File.ReadAllText(exported) == modern.Files["data/my_scene_2/function/display_entities.mcfunction"],
                    "导出数据包成功且文件内容一致", exported);
                bool failedExportThrown = false;
                try
                {
                    DisplayEntitiesDatapackWriter.Export(new DisplayEntitiesDatapackResult { Success = false, Error = "失败" }, directory);
                }
                catch (InvalidOperationException)
                {
                    failedExportThrown = true;
                }
                checks.That(failedExportThrown, "导出失败结果显式报错", "");
            }
            finally
            {
                try
                {
                    if (Directory.Exists(directory))
                    {
                        Directory.Delete(directory, true);
                    }
                }
                catch (Exception)
                {
                }
            }
            return checks.Finish("--case display-datapack");
        }
    }
}
