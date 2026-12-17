using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CBHK.CustomControl.ThreeD;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Geo;
using CBHK.Model.Preview;
using CBHK.Utility.Data;
using HelixToolkit.Wpf;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        private static readonly string[] StageTextures =
        [
            "planks_oak", "planks_spruce", "stripped_oak_log", "stripped_dark_oak_log",
            "stonebrick", "stonebrick_carved", "stone_andesite_smooth", "cobblestone", "polished_blackstone_bricks",
            "glazed_terracotta_orange", "glazed_terracotta_cyan", "glazed_terracotta_yellow",
            "glazed_terracotta_black", "glazed_terracotta_red",
            "ochre_froglight_side", "ochre_froglight_top",
            "bookshelf", "dark_oak_trapdoor", "iron_trapdoor", "trapdoor",
            "huge_fungus/warped_trapdoor", "planks_acacia",
            "decorated_pot_side", "decorated_pot_base", "barrel_side", "barrel_top", "barrel_bottom",
            "hay_block_side", "hay_block_top",
            "campfire_log", "campfire_log_lit", "fire_0", "candles/white_candle",
            "lantern", "torch_on", "flower_pot", "flower_tulip_orange", "flower_oxeye_daisy", "potted_azalea_bush_plant",
        ];

        #region 方法
        /// <summary>
        /// 预览室内小景（12×12 原版方块网格 L 形双墙切面「壁炉书架客厅」）：全部 1×1 方块与 1/16 像素模型、
        /// 正确原版贴图 UV 分区（灯笼 16×48 首帧、蜡烛 16×16、篝火原木/炭床、釉陶 facing 旋转、活板门 3/16 厚面板）、
        /// 缺图回退、三层视口接线、取景与带小景的缩放范围。
        /// </summary>
        private static void PreviewStageChecks(Checks checks)
        {
            WindowPerf.EnsureApplication();
            PreviewStage stage = PreviewStage.CreateDefault(out string stageNote);
            checks.That(stage is not null && string.IsNullOrEmpty(stageNote),
                "小景：真实贴图资源齐全，提示为空", "提示=" + (stageNote ?? "<null>"));
            if (stage is null)
            {
                return;
            }

            checks.That(stage.Models.Count == 1286 && stage.Models.Count(model => !model.IsFrozen) == 38
                && stage.Models.Count(model => model.IsFrozen) == 1248,
                "小景：12×12 原版方块网格 L 形双墙客厅（1×1 方块/1/16 像素模型 + 壁炉烟囱 + 书架 + 家具 + 篝火）= 1286 个面模型（1248 个冻结 + 38 个受控自发光面保持未冻结以便 0 级熄灭）",
                "实际=" + stage.Models.Count + " unfrozen=" + stage.Models.Count(model => !model.IsFrozen));
            checks.That(stage.Textures.Count == 39 && StageTextures.Length == 39 && StageTextures.All(stage.Textures.Contains),
                "小景：39 张原版方块贴图（含子目录 candles/white_candle 与 huge_fungus/warped_trapdoor）全部加载",
                "已用=" + stage.Textures.Count + " [" + string.Join(",", stage.Textures) + "]");

            Rect3D b = stage.Bounds;
            checks.That(Math.Abs(b.X + 6) < 1e-6 && Math.Abs(b.X + b.SizeX - 6) < 1e-6
                && Math.Abs(b.Y + 1) < 1e-6 && Math.Abs(b.Y + b.SizeY - 8.5) < 1e-4
                && Math.Abs(b.Z + 6) < 1e-6 && Math.Abs(b.Z + b.SizeZ - 6) < 1e-6,
                "小景：包围盒覆盖 12×12 地板（X/Z ±6）与 6 格墙 + 烟囱顶（Y -1..8.5）", "bounds=" + b);

            bool floorOk = StageHasFace(stage, -5, 0, 2, 10, 0, 3)
                && StageHasFace(stage, 5, 0, -5, 1, 0, 10)
                && StageHasFace(stage, -6, 0, -6, 12, 0, 1)
                && StageHasFace(stage, -5, -1, 2, 0, 1, 3);
            checks.That(floorOk, "小景：地板为 y=-1..0 的完整 1 格厚橡木板（地毯外圈分块），顶面 y=0，外沿云杉收边", "");

            bool centerClear = true;
            string centerBlocker = "";
            foreach (GeometryModel3D model in stage.Models)
            {
                Rect3D face = model.Bounds;
                bool overlaps = face.X < 0.4 && face.X + face.SizeX > -0.4
                    && face.Z < 0.4 && face.Z + face.SizeZ > -0.4
                    && face.Y + face.SizeY > 0.08 && face.Y < 3.0;
                if (!overlaps)
                {
                    continue;
                }
                centerClear = false;
                centerBlocker = "face bounds=" + face;
                break;
            }
            checks.That(centerClear, "小景：原点中心 0.8×0.8 的站位只铺齐平地毯（Y=0），不挡盔甲架", centerBlocker);

            int CountTexture(string texture) => stage.Faces.Count(face => face.Paint.Texture == texture);

            bool wallsOk = StageHasFace(stage, -5, 0, 5, 3, 1, 0)
                && StageHasFace(stage, 0, 0, 5, 5, 1, 0)
                && StageHasFace(stage, -5, 0, -4, 0, 1, 9)
                && StageHasFace(stage, -5, 1, 5, 3, 4, 0)
                && StageHasFace(stage, 0, 1, 5, 5, 4, 0)
                && StageHasFace(stage, -5, 5, 5, 10, 1, 0)
                && StageHasFace(stage, -5, 5, -5, 0, 1, 10)
                && StageHasFace(stage, -6, 0, 5, 1, 6, 0)
                && StageHasFace(stage, 6, 0, 5, 0, 6, 1)
                && StageHasFace(stage, -5, 0, -5, 0, 6, 1)
                && StageHasFace(stage, -2, 0, 5, 2, 2, 0);
            checks.That(wallsOk, "小景：L 形双墙（后墙 z=5..6 朝 -Z、窗墙 x=-6..-5 朝 +X）按 1×1 方块网格建模：石砖墙裙 + 圆石火膛后壁 + 橡木板墙身 + 深色原木角柱/端柱 + 檐口梁", "");

            int beamFaces = CountTexture("stripped_dark_oak_log");
            checks.That(beamFaces == 24 && CountTexture("stripped_oak_log") == 12 && CountTexture("planks_spruce") == 90,
                "小景：深色原木角柱/端柱（24 面）、去皮橡木书架柱（12 面）与云杉檐口梁/挑板（90 面）全部按 1 格方块/8 格挑板建模", "面=" + beamFaces);

            bool bigShelfOk = StageHasFace(stage, 1, 0, 4, 4, 1, 0) && StageHasFace(stage, 1, 1, 4, 1, 1, 0) && StageHasFace(stage, 4, 2, 4, 1, 1, 0)
                && StageHasFace(stage, 1, 3, 4, 4, 1, 0) && StageHasFace(stage, 1, 4, 4, 1, 1, 0) && StageHasFace(stage, 4, 4, 4, 1, 1, 0)
                && StageHasFace(stage, 1, 5, 4, 4, 1, 0) && StageHasFace(stage, 1, 3.5, 3, 1, 0, 1) && StageHasFace(stage, 1, 6, 3, 1, 0, 1);
            checks.That(bigShelfOk && CountTexture("bookshelf") == 40 && CountTexture("dark_oak_trapdoor") == 30 && CountTexture("stripped_oak_log") == 12,
                "小景：主墙大书架（4 个深橡活板门柜门 + 2 排共 8 个 1×1 书架 + 整格台面/挑板 + 上层凹龛/檐头 + 凹龛立灯与杜鹃盆栽）",
                "bookshelf=" + CountTexture("bookshelf") + " darkTrapdoor=" + CountTexture("dark_oak_trapdoor"));

            bool fireplaceOk = StageHasFace(stage, -3, 0, 4, 1, 1, 0) && StageHasFace(stage, 0, 1, 4, 1, 1, 0) && StageHasFace(stage, -3, 2, 4, 1, 1, 0)
                && StageHasFace(stage, -1, 3, 4, 1, 1, 0) && StageHasFace(stage, -3, 0.5, 3, 1, 0, 1) && StageHasFace(stage, -3, 0.5, 2, 1, 0, 1)
                && StageHasFace(stage, -3, 4, 3.8125, 1, 1, 0) && StageHasFace(stage, 0, 4, 3.8125, 1, 1, 0)
                && StageHasFace(stage, -3, 4, 4, 1, 1, 0) && StageHasFace(stage, -2, 6, 4, 1, 1, 0) && StageHasFace(stage, -1, 7, 4, 1, 1, 0)
                && StageHasFace(stage, -2, 8.5, 4, 1, 0, 1) && StageHasFace(stage, -1, 8.5, 4, 1, 0, 1);
            checks.That(fireplaceOk && CountTexture("stonebrick") == 186 && CountTexture("stonebrick_carved") == 12 && CountTexture("stone_andesite_smooth") == 24
                && CountTexture("polished_blackstone_bricks") == 36 && CountTexture("cobblestone") == 6 && CountTexture("iron_trapdoor") == 24,
                "小景：4 格宽石砖壁炉（墩柱/过梁/雕纹壁炉台/炉前石砖+安山岩台阶/深色胸墙/4 块 1×1 铁活板门饰带/石砖压顶、烟囱与深色喉部、圆石炉膛后壁）",
                "stonebrick=" + CountTexture("stonebrick") + " carved=" + CountTexture("stonebrick_carved"));

            bool campfireOk = StageHasFace(stage, -2, 0.5, 4.125, 1, 0.25, 0) && StageHasFace(stage, -1, 0.5, 4.125, 1, 0.25, 0)
                && StageHasFace(stage, -2, 0.53125, 4, 1, 0, 1) && StageHasFace(stage, -1, 0.53125, 4, 1, 0, 1)
                && stage.Faces.Where(face => face.Paint.Texture == "campfire_log").All(face => !face.Paint.Emissive && face.Paint.Light is null)
                && CountTexture("campfire_log") == 48
                && stage.Faces.Where(face => face.Paint.Texture == "campfire_log_lit").All(face => face.Paint.Emissive && face.Paint.Light == PreviewLightKind.Fireplace && !face.Paint.Cutout)
                && CountTexture("campfire_log_lit") == 2
                && stage.Faces.Count(face => face.Paint.Texture == "fire_0" && face.Paint.Light == PreviewLightKind.Fireplace && face.Paint.Cutout && face.Paint.Emissive) == 4;
            checks.That(campfireOk, "小景：炉膛内两格 1×1 篝火（4 根交叉原木取木纹/年轮 UV + 原木下方炭床 + 4 片 cutout fire_0 火焰），炭床与火焰由篝火等级控制实时材质、夜间不压暗", "");

            bool narrowShelfOk = StageHasFace(stage, -4, 0, 4, 1, 1, 0) && StageHasFace(stage, -4, 1, 4, 1, 1, 0) && StageHasFace(stage, -4, 2, 4, 1, 1, 0)
                && StageHasFace(stage, -4, 3, 4, 1, 1, 0) && StageHasFace(stage, -4, 5, 4, 1, 1, 0) && StageHasFace(stage, -4, 6, 3, 1, 0, 1);
            checks.That(narrowShelfOk, "小景：壁炉右侧窄书架（1 门柜 + 2 个 1×1 书架 + 台面 + 橙郁金香凹龛 + 檐头挑板）", "");

            bool windowWallOk = StageHasFace(stage, -5, 1, -2, 0, 1, 1) && StageHasFace(stage, -5, 3, -2, 0, 1, 1)
                && StageHasFace(stage, -5, 1, 2, 0, 1, 1) && StageHasFace(stage, -5, 3, 2, 0, 1, 1)
                && StageHasFace(stage, -5, 1, -4, 0, 1, 1) && StageHasFace(stage, -5, 1.5, 2, 1, 0, 1);
            bool windowCounts = CountTexture("ochre_froglight_side") == 24 && CountTexture("ochre_froglight_top") == 12
                && stage.Faces.Where(face => face.Paint.Texture.StartsWith("ochre_froglight_", StringComparison.Ordinal))
                    .All(face => face.Paint.Emissive && face.Paint.Light is null && !face.Paint.Cutout)
                && CountTexture("glazed_terracotta_cyan") == 66 && CountTexture("glazed_terracotta_yellow") == 18
                && CountTexture("glazed_terracotta_orange") == 72;
            checks.That(windowWallOk && windowCounts,
                "小景：窗墙双 1×3 竖排 ochre_froglight 发光窗（6 个 1×1 方块 36 面全烘焙自发光）+ 两组对称釉陶拼花（青 66 / 黄 18 / 橙 72 面）+ 右窗木台阶窗台", "");

            bool sofaOk = StageHasFace(stage, -3, 0, -2, 0, 1, 4)
                && StageHasFace(stage, -4, 1, -2, 0, 0.5, 1) && StageHasFace(stage, -4, 1, 1, 0, 0.5, 1)
                && StageHasFace(stage, -3, 1, -2, 0, 0.5, 1) && StageHasFace(stage, -3, 1, 1, 0, 0.5, 1)
                && StageHasFace(stage, -4, 1.1875, -1, 1, 0, 1) && StageHasFace(stage, -4, 1.1875, 0, 1, 0, 1)
                && CountTexture("planks_acacia") == 42 && CountTexture("huge_fungus/warped_trapdoor") == 12;
            checks.That(sofaOk, "小景：窗墙前 4 格长金合欢沙发（1×1 木板座基/靠背台阶板/扶手台阶板）+ 2 块青绿鬼木活板门坐垫", "");

            bool rugOk = StageHasFace(stage, -2, 0, -4, 1, 0, 1) && StageHasFace(stage, -1, 0, -3, 1, 0, 1)
                && stage.Faces.Count(face => face.Paint.Texture == "glazed_terracotta_black" && Math.Abs(face.P0.Y) < 1e-9) == 20
                && stage.Faces.Count(face => face.Paint.Texture == "glazed_terracotta_red" && Math.Abs(face.P0.Y) < 1e-9) == 16
                && CountTexture("glazed_terracotta_black") == 20 && CountTexture("glazed_terracotta_red") == 16;
            int sparkleCount = stage.Faces.Count(face => face.Paint.Mode == StagePaintMode.Solid)
                + stage.Faces.Count(face => face.Paint.Texture.StartsWith("wool_", StringComparison.Ordinal));
            checks.That(rugOk && sparkleCount == 0,
                "小景：6×6 黑边红心釉陶瓦拼花地毯（20 黑 + 16 红，齐平地板仅 1×1 顶面，四向旋转 UV 对应 facing），无任何纯色亮片/羊毛", "sparkles=" + sparkleCount);

            bool tablesOk = StageHasFace(stage, -3, 0, 0, 2, 1, 0) && StageHasFace(stage, -3, 1.1875, 0, 1, 0, 1) && StageHasFace(stage, -2, 1.1875, 0, 1, 0, 1)
                && StageHasFace(stage, 2, 0, -5, 1, 1, 0) && StageHasFace(stage, 2, 1.1875, -5, 1, 0, 1)
                && StageHasFace(stage, 3, 0, -2, 2, 1, 0) && StageHasFace(stage, 3, 1.1875, -2, 1, 0, 1) && StageHasFace(stage, 4, 1.1875, -2, 1, 0, 1)
                && StageHasFace(stage, -4.0625, 0, 2.0625, 0, 1, 0.875) && StageHasFace(stage, 0.9375, 0, -4.9375, 0, 1, 0.875)
                && StageHasFace(stage, -4, 0, 3, 0, 1, 1) && StageHasFace(stage, 4, 0, -5, 0, 1, 1);
            checks.That(tablesOk && CountTexture("trapdoor") == 60 && CountTexture("barrel_side") == 8 && CountTexture("barrel_top") == 2 && CountTexture("barrel_bottom") == 2
                && CountTexture("decorated_pot_side") == 8 && CountTexture("decorated_pot_base") == 6,
                "小景：茶几/工作桌/蜡烛小桌（整格橡木桌身 + 水平橡木活板门桌面）、2 个 14×16×14 素面装饰陶罐（侧面/顶底/罐口 UV 分区）与 2 个 1×1 木桶", "");

            bool hayOk = StageHasFace(stage, -4, 0, -5, 1, 1, 0) && StageHasFace(stage, -4, 1, -5, 1, 0, 1)
                && StageHasFace(stage, -4, 2, -4, 1, 0, 1) && StageHasFace(stage, -3, 2, -4, 1, 0, 1)
                && StageHasFace(stage, -1.8125, 0, -5, 0, 1, 1) && StageHasFace(stage, -1.8125, 1, -4, 0, 1, 1)
                && StageHasFace(stage, -4, 0, -5.1875, 1, 1, 0) && StageHasFace(stage, -3, 0, -5.1875, 1, 1, 0)
                && CountTexture("hay_block_side") == 24 && CountTexture("hay_block_top") == 12;
            checks.That(hayOk, "小景：右前两级阶梯干草块堆（每级 2 格宽：1 格/2 格高，共 6 个 1×1 hay_block）+ 5 块 3/16 厚橡木活板门格栅面板", "");

            bool candleWaxOk = CountTexture("candles/white_candle") == 36
                && stage.Faces.Where(face => face.Paint.Texture == "candles/white_candle").All(face => !face.Paint.Emissive && !face.Paint.Cutout && face.Paint.Light is null)
                && StageHasFace(stage, -2.6275, 1.1875, 0.3275, 0, 0.375, 0.125);
            int candleFlames = stage.Faces.Count(face => face.Paint.Texture == "fire_0" && face.Paint.Light == PreviewLightKind.Candle && face.Paint.Cutout && face.Paint.Emissive);
            checks.That(candleWaxOk && candleFlames == 12 && CountTexture("fire_0") == 16,
                "小景：2 组共 6 支 2px 宽白蜡烛（Crop candles/white_candle 蜡体 + fire_0 帧 3 的 2×4px 交叉火苗面），全部受蜡烛等级控制、无纯色蜡块", "flames=" + candleFlames);

            bool flowerPotsOk = CountTexture("flower_pot") == 24
                && stage.Faces.Where(face => face.Paint.Texture == "flower_pot").All(face => !face.Paint.Cutout && !face.Paint.Emissive && face.Paint.Light is null)
                && StageHasFace(stage, 3.6875, 4, 4.3125, 0, 0.375, 0.375)
                && StageHasFace(stage, -3.3125, 4, 4.3125, 0, 0.375, 0.375)
                && StageHasFace(stage, -4.3125, 1.5, 2.3125, 0, 0.375, 0.375)
                && StageHasFace(stage, 3.1875, 4.375, 4.5, 0.625, 0.625, 0)
                && StageHasFace(stage, -3.8125, 4.375, 4.5, 0.625, 0.625, 0)
                && StageHasFace(stage, -4.8125, 1.875, 2.5, 0.625, 0.625, 0);
            int plantCutoutFaces = stage.Faces.Count(face => face.Paint.Cutout && face.Paint.Light is null);
            bool plantCutoutOk = plantCutoutFaces == 6 && stage.Faces.Where(face => face.Paint.Cutout && face.Paint.Light is null)
                .All(face => (face.Paint.Texture == "potted_azalea_bush_plant" || face.Paint.Texture == "flower_tulip_orange" || face.Paint.Texture == "flower_oxeye_daisy") && !face.Paint.Emissive);
            checks.That(flowerPotsOk && plantCutoutOk,
                "小景：4 个 6×6×6px 花盆（大书架杜鹃/窄书架郁金香/窗台雏菊 + 茶几空盆）与 3 组共 6 片透明植物交叉面，夜间压暗", "cutout=" + plantCutoutFaces);

            var torchSpecs = new (bool OnZWall, double Across, double WallCoord, double MountY)[]
            {
                (true, 5.5, 5.0, 3.0),
                (false, -4.5, -5.0, 3.0),
            };
            bool torchFacesOk = true;
            int torchMatched = 0;
            foreach (var spec in torchSpecs)
            {
                foreach (var quad in ExpectedTorchQuads(spec.OnZWall, spec.Across, spec.WallCoord, spec.MountY))
                {
                    if (stage.Faces.Any(face => face.Paint.Texture == "torch_on" && StageQuadNear(face, quad)))
                    {
                        torchMatched++;
                    }
                    else
                    {
                        torchFacesOk = false;
                    }
                }
            }
            int torchGlow = stage.Faces.Count(face => face.Paint.Light == PreviewLightKind.Torch);
            int torchStick = stage.Faces.Count(face => face.Paint.Texture == "torch_on" && face.Paint.Light is null);
            checks.That(torchFacesOk && torchMatched == 24 && torchGlow == 12 && torchStick == 12 && CountTexture("torch_on") == 24,
                "小景：2 支 22.5° 斜插墙火把（木棒 2×8px 棱柱 12 面 + 火苗 2×2px 棱柱 12 面，按原版 torch_on 中心竖条 UV 裁剪）与公式顶点逐一吻合",
                "torch=" + torchMatched + " glow=" + torchGlow + " stick=" + torchStick);

            bool lanternOk = StageHasFace(stage, 2.6875, 4.1875, 4.3125, 0, 0.3125, 0.375)
                && StageHasFace(stage, -4.3125, 3.3125, 4.3125, 0, 0.3125, 0.375)
                && CountTexture("lantern") == 48 && stage.Faces.Count(face => face.Paint.Light == PreviewLightKind.Lantern) == 8;
            checks.That(lanternOk, "小景：2 盏原版灯笼（6×5px 发光玻璃 + 深色底座/顶盖/链/顶钮，按 16×48 动画首帧 UV 分区裁剪），8 片玻璃受灯笼等级控制", "");

            double torchY = 3.0 + 7.0 / 16.0 * Math.Cos(Math.PI / 8.0);
            double torchOff = 7.0 / 16.0 * Math.Sin(Math.PI / 8.0);
            bool torchLightsOk = stage.Lights.Any(light => light.Kind == PreviewLightKind.Torch
                    && NearPoint(light.Position, new Point3D(5.5, torchY, 5.0 - torchOff))
                    && NearPoint(light.BakePosition, new Point3D(5.5, torchY, 4.35)))
                && stage.Lights.Any(light => light.Kind == PreviewLightKind.Torch
                    && NearPoint(light.Position, new Point3D(-5.0 + torchOff, torchY, -4.5))
                    && NearPoint(light.BakePosition, new Point3D(-4.35, torchY, -4.5)));
            checks.That(torchLightsOk, "小景：2 支火把点光沿 22.5° 斜轴落在 2×2px 火苗上，烘焙点向房内偏移 0.65 避免被墙遮挡", "");

            bool lanternLightsOk = stage.Lights.Any(light => light.Kind == PreviewLightKind.Lantern
                    && NearPoint(light.Position, new Point3D(2.5, 4.0 + 5.5 / 16.0, 4.5))
                    && NearPoint(light.BakePosition, new Point3D(2.5, 4.0 + 5.5 / 16.0 + 0.45, 4.5 - 0.60)))
                && stage.Lights.Any(light => light.Kind == PreviewLightKind.Lantern
                    && NearPoint(light.Position, new Point3D(-4.5, 4.0 - 8.5 / 16.0, 4.5))
                    && NearPoint(light.BakePosition, new Point3D(-4.5 + 0.55, 4.0 - 8.5 / 16.0 + 0.35, 4.5 - 0.35)));
            checks.That(lanternLightsOk, "小景：2 盏灯笼点光在玻璃灯身中心（立灯 baseY+5.5/16、吊灯 topY-8.5/16），烘焙点按凹龛/转角向房内偏移", "");

            bool candleLightsOk = stage.Lights.Any(light => light.Kind == PreviewLightKind.Candle
                    && NearPoint(light.Position, new Point3D(-2.6, 1.62, 0.45))
                    && NearPoint(light.BakePosition, new Point3D(-2.6, 1.97, 0.45)))
                && stage.Lights.Any(light => light.Kind == PreviewLightKind.Candle
                    && NearPoint(light.Position, new Point3D(2.5, 1.62, -4.5))
                    && NearPoint(light.BakePosition, new Point3D(2.5, 1.97, -4.5)));
            checks.That(candleLightsOk, "小景：2 组三蜡烛点光在茶几与左前桌火苗上方，烘焙点再上移 0.35", "");

            PreviewLight torchLight = stage.Lights.FirstOrDefault(light => light.Kind == PreviewLightKind.Torch);
            PreviewLight lanternLight = stage.Lights.FirstOrDefault(light => light.Kind == PreviewLightKind.Lantern);
            PreviewLight candleLight = stage.Lights.FirstOrDefault(light => light.Kind == PreviewLightKind.Candle);
            PreviewLight fireplaceLight = stage.Lights.FirstOrDefault(light => light.Kind == PreviewLightKind.Fireplace);
            bool lightSet = stage.Lights.Count == 7
                && stage.Lights.Count(light => light.Kind == PreviewLightKind.Torch) == 2
                && stage.Lights.Count(light => light.Kind == PreviewLightKind.Lantern) == 2
                && stage.Lights.Count(light => light.Kind == PreviewLightKind.Candle) == 2
                && stage.Lights.Count(light => light.Kind == PreviewLightKind.Fireplace) == 1
                && torchLight is not null && lanternLight is not null && candleLight is not null && fireplaceLight is not null
                && torchLight.Range == 6.5 && lanternLight.Range == 5.0 && candleLight.Range == 2.8 && fireplaceLight.Range == 8.0
                && torchLight.Color == Color.FromRgb(255, 196, 112)
                && lanternLight.Color == Color.FromRgb(242, 164, 84)
                && candleLight.Color == Color.FromRgb(205, 150, 74)
                && fireplaceLight.Color == Color.FromRgb(255, 138, 64)
                && fireplaceLight.ConstantAttenuation == 1.0
                && Math.Abs(fireplaceLight.LinearAttenuation - 0.32) < 1e-9
                && Math.Abs(fireplaceLight.QuadraticAttenuation - 0.16) < 1e-9
                && NearPoint(fireplaceLight.Position, new Point3D(-1.0, 0.75, 4.30))
                && NearPoint(fireplaceLight.BakePosition, new Point3D(-1.0, 0.65, 3.60));
            checks.That(lightSet, "小景灯具：2 斜插火把 + 2 灯笼 + 2 蜡烛 + 1 篝火灯（Range 6.5/5.0/2.8/8.0，位置与烘焙点错开）",
                "lights=" + stage.Lights.Count + " ranges=" + string.Join(",", stage.Lights.Select(l => l.Kind + ":" + l.Range)));

            IReadOnlyList<Light> fullLights = stage.CreateLights(1.0);
            IReadOnlyList<Light> dayLights = stage.CreateLights(ModelLighting.DaylightStageLightScale);
            int torchIndex = stage.Lights.ToList().FindIndex(light => light.Kind == PreviewLightKind.Torch);
            int fireplaceIndex = stage.Lights.ToList().FindIndex(light => light.Kind == PreviewLightKind.Fireplace);
            bool createLights = fullLights.Count == 7 && fullLights.All(light => light is PointLight && light.IsFrozen)
                && fullLights.Zip(stage.Lights).All(pair => pair.First is PointLight point
                    && point.Range == pair.Second.Range && point.Position == pair.Second.Position)
                && dayLights.Count == 7 && torchIndex >= 0 && dayLights[torchIndex] is PointLight dimTorch
                && dimTorch.Color == Color.FromRgb(89, 69, 39)
                && fireplaceIndex >= 0 && dayLights[fireplaceIndex] is PointLight dimFire
                && NearColor(dimFire.Color, 89, 48, 22);
            checks.That(createLights, "小景灯具：CreateLights 每次新建 7 盏冻结 PointLight，白天按 0.35 缩放颜色（火把 255,196,112 → 89,69,39，壁炉 255,138,64 → 89,48,22）",
                torchIndex >= 0 && dayLights[torchIndex] is PointLight sample ? sample.Color.ToString() : "count=" + fullLights.Count);

            Model3DGroup dayStageGroup = new();
            ModelLighting.Apply(dayStageGroup, true, stage);
            bool dayStage = dayStageGroup.Children.OfType<AmbientLight>().Count() == 1
                && dayStageGroup.Children.OfType<DirectionalLight>().Count() == 6
                && dayStageGroup.Children.OfType<PointLight>().Count() == 7
                && dayStageGroup.Children.OfType<AmbientLight>().First().Color == Color.FromRgb(102, 102, 102);
            checks.That(dayStage, "自然光开：0.4 环境光 + 六向平行光 + 7 盏 0.35 强度的暖色点光（含壁炉）",
                "ambient=" + dayStageGroup.Children.OfType<AmbientLight>().Count() + " directional=" + dayStageGroup.Children.OfType<DirectionalLight>().Count()
                + " point=" + dayStageGroup.Children.OfType<PointLight>().Count());
            Model3DGroup nightStageGroup = new();
            ModelLighting.Apply(nightStageGroup, false, stage);
            PointLight[] nightPoints = nightStageGroup.Children.OfType<PointLight>().ToArray();
            bool nightStage = nightStageGroup.Children.OfType<AmbientLight>().Count() == 1
                && nightStageGroup.Children.OfType<AmbientLight>().First().Color == Color.FromRgb(20, 20, 20)
                && nightStageGroup.Children.OfType<DirectionalLight>().Count() == 0
                && nightPoints.Length == 7 && nightPoints.All(point => point.IsFrozen)
                && nightPoints.Any(point => point.Color == Color.FromRgb(255, 196, 112) && point.Range == 6.5)
                && nightPoints.Any(point => point.Color == Color.FromRgb(255, 138, 64) && point.Range == 8.0);
            checks.That(nightStage, "自然光关：环境光 0.08(20,20,20) + 无平行光 + 7 盏全强度点光，火把/灯笼/蜡烛/壁炉在暗处明显发光",
                "ambient=" + nightStageGroup.Children.OfType<AmbientLight>().First().Color + " directional=" + nightStageGroup.Children.OfType<DirectionalLight>().Count()
                + " point=" + nightPoints.Length);
            Model3DGroup darkOnlyGroup = new();
            ModelLighting.Apply(darkOnlyGroup, false, null);
            Model3DGroup plainDay = ModelLighting.Create();
            bool lightingModes = darkOnlyGroup.Children.Count == 1 && darkOnlyGroup.Children[0] is AmbientLight darkOnly && darkOnly.Color == Color.FromRgb(20, 20, 20)
                && plainDay.Children.OfType<AmbientLight>().Count() == 1 && plainDay.Children.OfType<DirectionalLight>().Count() == 6
                && plainDay.Children.Count == 7;
            checks.That(lightingModes, "ModelLighting：原有 Create()/无小景模式保持 0.4 环境光 + 六向平行光；无小景且关自然光只留 0.08 环境光", "");

            // 主视口盔甲架：两层小景灯大多在侧墙与壁炉内，默认机位看到的正面需要反弹补光；白天把底光收到 0.45 给补光留余量，避免亮面被推到 255 后调滑块没反应。
            Model3DGroup modelDayGroup = new();
            ModelLighting.ApplyForModel(modelDayGroup, true, stage);
            DirectionalLight[] modelDayDirectional = modelDayGroup.Children.OfType<DirectionalLight>().ToArray();
            DirectionalLight[] modelDayBounce = modelDayDirectional.Where(light => light.Direction.X < 0 && light.Direction.Y < 0 && light.Direction.Z > 0).ToArray();
            bool modelDay = modelDayGroup.Children.OfType<AmbientLight>().Single().Color == Color.FromRgb(46, 46, 46)
                && modelDayGroup.Children.OfType<PointLight>().Count() == 7
                && modelDayDirectional.Length == 10 && modelDayBounce.Length == 4
                && modelDayBounce.All(light => Math.Abs(light.Direction.Length - 1.0) < 1e-6)
                && modelDayBounce.Any(light => light.Color == Color.FromRgb(115, 88, 50))
                && modelDayBounce.Any(light => light.Color == Color.FromRgb(82, 55, 28))
                && modelDayBounce.Any(light => light.Color == Color.FromRgb(49, 36, 18))
                && modelDayBounce.Any(light => light.Color == Color.FromRgb(67, 36, 17));
            checks.That(modelDay, "主视口补光（自然光开）：底光×0.45（环境 46/46/46 + 六向平行光）+ 四类正面反弹光×0.75（火把 115,88,50 / 灯笼 82,55,28 / 蜡烛 49,36,18 / 壁炉 67,36,17）+ 7 盏点光",
                "ambient=" + modelDayGroup.Children.OfType<AmbientLight>().Single().Color + " directional=" + modelDayDirectional.Length + " bounce=" + modelDayBounce.Length
                + " colors=" + string.Join("|", modelDayBounce.Select(light => light.Color.ToString())));
            Model3DGroup modelNightGroup = new();
            ModelLighting.ApplyForModel(modelNightGroup, false, stage);
            DirectionalLight[] modelNightDirectional = modelNightGroup.Children.OfType<DirectionalLight>().ToArray();
            PointLight[] modelNightPoints = modelNightGroup.Children.OfType<PointLight>().ToArray();
            bool modelNight = modelNightGroup.Children.OfType<AmbientLight>().Single().Color == Color.FromRgb(20, 20, 20)
                && modelNightDirectional.Length == 4 && modelNightPoints.Length == 7
                && modelNightDirectional.Any(light => light.Color == Color.FromRgb(153, 118, 67))
                && modelNightDirectional.Any(light => light.Color == Color.FromRgb(109, 74, 38))
                && modelNightDirectional.Any(light => light.Color == Color.FromRgb(66, 48, 24))
                && modelNightDirectional.Any(light => light.Color == Color.FromRgb(89, 48, 22));
            checks.That(modelNight, "主视口补光（自然光关）：环境 20,20,20 + 四类全强度反弹光（火把 153,118,67 / 灯笼 109,74,38 / 蜡烛 66,48,24 / 壁炉 89,48,22）+ 7 盏全强度点光",
                "ambient=" + modelNightGroup.Children.OfType<AmbientLight>().Single().Color + " directional=" + modelNightDirectional.Length
                + " colors=" + string.Join("|", modelNightDirectional.Select(light => light.Color.ToString())));
            stage.SetLightLevels(0, 0, 0, 0);
            Model3DGroup modelZeroGroup = new();
            ModelLighting.ApplyForModel(modelZeroGroup, true, stage);
            PointLight[] zeroPoints = modelZeroGroup.Children.OfType<PointLight>().ToArray();
            DirectionalLight[] zeroDirectional = modelZeroGroup.Children.OfType<DirectionalLight>().ToArray();
            bool modelZero = zeroDirectional.Length == 6
                && zeroDirectional.All(light => !(light.Direction.X < 0 && light.Direction.Y < 0 && light.Direction.Z > 0))
                && zeroPoints.Length == 7
                && zeroPoints.All(point => point.Color == Color.FromRgb(0, 0, 0));
            stage.SetLightLevels(PreviewStage.TorchMaxLightLevel, PreviewStage.LanternMaxLightLevel, PreviewStage.CandleMaxLightLevel, 0);
            Model3DGroup modelFireOffGroup = new();
            ModelLighting.ApplyForModel(modelFireOffGroup, false, stage);
            DirectionalLight[] modelFireOffDirectional = modelFireOffGroup.Children.OfType<DirectionalLight>().ToArray();
            PointLight[] modelFireOffPoints = modelFireOffGroup.Children.OfType<PointLight>().ToArray();
            bool modelFireOff = modelFireOffDirectional.Length == 3
                && modelFireOffDirectional.All(light => light.Color != Color.FromRgb(89, 48, 22))
                && modelFireOffDirectional.Any(light => light.Color == Color.FromRgb(153, 118, 67))
                && modelFireOffPoints.Length == 7
                && modelFireOffPoints.Count(point => point.Color == Color.FromRgb(0, 0, 0)) == 1
                && modelFireOffPoints.Any(point => point.Range == 8.0 && point.Color == Color.FromRgb(0, 0, 0));
            stage.SetLightLevels(0, 0, 0, PreviewStage.FireplaceMaxLightLevel);
            Model3DGroup modelFireOnlyGroup = new();
            ModelLighting.ApplyForModel(modelFireOnlyGroup, true, stage);
            DirectionalLight[] modelFireOnlyDirectional = modelFireOnlyGroup.Children.OfType<DirectionalLight>().ToArray();
            PointLight[] modelFireOnlyPoints = modelFireOnlyGroup.Children.OfType<PointLight>().ToArray();
            bool modelFireOnly = modelFireOnlyDirectional.Length == 7
                && modelFireOnlyDirectional.Any(light => light.Color == Color.FromRgb(67, 36, 17))
                && modelFireOnlyPoints.Length == 7
                && modelFireOnlyPoints.Count(point => point.Color == Color.FromRgb(0, 0, 0)) == 6
                && modelFireOnlyPoints.Any(point => point.Range == 8.0 && NearColor(point.Color, 89, 48, 22));
            stage.SetLightLevels(PreviewStage.TorchMaxLightLevel, PreviewStage.LanternMaxLightLevel, PreviewStage.CandleMaxLightLevel, PreviewStage.FireplaceMaxLightLevel);
            Model3DGroup modelNullGroup = new();
            ModelLighting.ApplyForModel(modelNullGroup, true, null);
            checks.That(modelZero && modelFireOff && modelFireOnly && modelNullGroup.Children.OfType<AmbientLight>().Single().Color == Color.FromRgb(102, 102, 102)
                && modelNullGroup.Children.OfType<DirectionalLight>().Count() == 6,
                "主视口补光：四灯 0 级时无任何反弹光（6 平行光）、7 盏点光全黑；仅篝火 0 级时暗处 3 道反弹光且 Range 8 点光熄灭；仅篝火满级（其余 0）时只留篝火反弹 67,36,17；无小景时回退到原来的 0.4 环境光 + 六向平行光", "");
            // ---- 离线烘焙小景：Blender Cycles 16 反弹日/夜图集 ----
            PreviewStage baked = PreviewStage.CreateBakedDefault(out string bakedNote);
            checks.That(baked is not null && baked.IsBaked && !stage.IsBaked && string.IsNullOrEmpty(bakedNote)
                && baked.Models.Count == stage.Models.Count && baked.Faces.Count == stage.Faces.Count,
                "烘焙小景：默认加载日/夜烘焙图集，模型与面数与实时小景一致、提示为空",
                "baked=" + baked?.IsBaked + " note=" + (bakedNote ?? "<null>") + " models=" + baked?.Models.Count);
            if (baked is not null && baked.IsBaked)
            {
                int cutoutFaces = baked.Faces.Count(face => face.Paint.Cutout && face.Paint.Light is null);
                int bakedFaces = baked.Faces.Count(face => !face.Paint.Cutout && face.Paint.Light is null);
                int glowFaces = baked.Faces.Count(face => face.Paint.Light is not null);
                Material dayMaterial = null;
                Material[] realtimeMaterials = new Material[baked.Models.Count];
                int firstSolid = -1;
                int firstCutout = -1;
                int firstGlow = -1;
                bool bakedOk = true;
                bool cutoutOk = true;
                bool glowOk = true;
                bool sameInstances = true;
                string bakedDetail = "";
                for (int i = 0; i < baked.Models.Count; i++)
                {
                    GeometryModel3D model = baked.Models[i];
                    StagePaint paint = baked.Faces[i].Paint;
                    if (!ReferenceEquals(model.Material, model.BackMaterial)) { sameInstances = false; bakedDetail = "back@" + i; }
                    if (paint.Light is not null)
                    {
                        if (firstGlow < 0)
                        {
                            firstGlow = i;
                        }
                        MaterialGroup litGroup = model.Material as MaterialGroup;
                        DiffuseMaterial litDiffuse = litGroup?.Children.OfType<DiffuseMaterial>().SingleOrDefault();
                        EmissiveMaterial litEmissive = litGroup?.Children.OfType<EmissiveMaterial>().SingleOrDefault();
                        if (model.IsFrozen || litGroup is null || litGroup.Children.Count != 2 || !paint.Emissive
                            || litDiffuse?.Brush is null || litEmissive?.Brush is null
                            || !ReferenceEquals(litDiffuse.Brush, litEmissive.Brush))
                        { glowOk = false; bakedDetail = "glow@" + i + " frozen=" + model.IsFrozen; }
                        else
                        {
                            realtimeMaterials[i] = model.Material;
                        }
                        continue;
                    }
                    if (paint.Cutout)
                    {
                        if (firstCutout < 0)
                        {
                            firstCutout = i;
                        }
                        if (model.IsFrozen || model.Material is not DiffuseMaterial dayCut
                            || dayCut.Color != Colors.White || dayCut.AmbientColor != Colors.White
                            || dayCut.Brush is not ImageBrush)
                        { cutoutOk = false; bakedDetail = "cutout@" + i + " frozen=" + model.IsFrozen; }
                        else
                        {
                            realtimeMaterials[i] = model.Material;
                        }
                        continue;
                    }
                    if (firstSolid < 0)
                    {
                        firstSolid = i;
                    }
                    if (model.Material is not DiffuseMaterial mat
                        || mat.Brush is not ImageBrush { IsFrozen: true } brush
                        || brush.ViewportUnits != BrushMappingMode.Absolute
                        || brush.TileMode != TileMode.None
                        || brush.Stretch != Stretch.Fill
                        || brush.Viewport != new Rect(0, 0, 1, 1)
                        || brush.ImageSource is not BitmapSource image
                        || !image.IsFrozen || image.PixelWidth != 4096 || image.PixelHeight != 4096
                        || mat.Color != Colors.White)
                    { bakedOk = false; bakedDetail = "baked@" + i + " " + model.Material?.GetType().Name; break; }
                    if (dayMaterial is null)
                    {
                        dayMaterial = model.Material;
                    }
                    else if (!ReferenceEquals(dayMaterial, model.Material)) { bakedOk = false; bakedDetail = "baked material shared@" + i; break; }
                    MeshGeometry3D mesh = model.Geometry as MeshGeometry3D;
                    if (mesh is null || mesh.TextureCoordinates.Count != 4
                        || mesh.TextureCoordinates.Any(uv => uv.X < 0 || uv.X > 1 || uv.Y < 0 || uv.Y > 1))
                    { bakedOk = false; bakedDetail = "baked uv@" + i; break; }
                }
                checks.That(bakedFaces == 1242 && glowFaces == 38 && cutoutFaces == 6
                    && baked.Faces.Count(face => face.Paint.Light == PreviewLightKind.Torch) == 12
                    && baked.Faces.Count(face => face.Paint.Light == PreviewLightKind.Lantern) == 8
                    && baked.Faces.Count(face => face.Paint.Light == PreviewLightKind.Candle) == 12
                    && baked.Faces.Count(face => face.Paint.Light == PreviewLightKind.Fireplace) == 6
                    && baked.Faces.Count(face => face.Paint.Texture == "fire_0" && face.Paint.Light == PreviewLightKind.Fireplace && face.Paint.Cutout && face.Paint.Emissive) == 4
                    && baked.Faces.Where(face => face.Paint.Texture.StartsWith("ochre_froglight_", StringComparison.Ordinal)).Count() == 36
                    && baked.Faces.Where(face => face.Paint.Texture.StartsWith("ochre_froglight_", StringComparison.Ordinal)).All(face => face.Paint.Light is null && face.Paint.Emissive && !face.Paint.Cutout)
                    && bakedOk && cutoutOk && glowOk && sameInstances && dayMaterial is not null,
                    "烘焙小景：1242 个烘焙面共用不透明冻结 DiffuseMaterial + 绝对 UV 4096 图集；38 个受控自发光面（火把 12/灯笼 8/蜡烛 12/篝火 6，含 4 片 fire_0）为未冻结 Lit/Unlit 实时材质，6 片花朵 cutout 保持未冻结，窗 ochre_froglight 36 面常亮烘焙",
                    "baked=" + bakedFaces + " glow=" + glowFaces + " cutout=" + cutoutFaces + " ok=" + bakedOk + " cutoutOk=" + cutoutOk + " glowOk=" + glowOk + " " + bakedDetail);

                if (firstSolid >= 0 && firstCutout >= 0 && firstGlow >= 0 && dayMaterial is not null)
                {
                    ImageBrush dayBrush = (ImageBrush)((DiffuseMaterial)dayMaterial).Brush;
                    BitmapSource dayImage = (BitmapSource)dayBrush.ImageSource;
                    baked.SetNaturalLight(false);
                    Material nightMaterial = baked.Models[firstSolid].Material;
                    bool nightOk = nightMaterial is DiffuseMaterial { Brush: ImageBrush nightBrush }
                        && nightBrush.ViewportUnits == BrushMappingMode.Absolute
                        && nightBrush.ImageSource is BitmapSource nightImage
                        && !ReferenceEquals(nightImage, dayImage)
                        && nightImage.PixelWidth == 4096 && nightImage.PixelHeight == 4096;
                    if (nightOk)
                    {
                        for (int i = 0; i < baked.Models.Count; i++)
                        {
                            GeometryModel3D model = baked.Models[i];
                            StagePaint paint = baked.Faces[i].Paint;
                            if (paint.Light is not null)
                            {
                                if (!ReferenceEquals(model.Material, realtimeMaterials[i]))
                                { nightOk = false; bakedDetail = "glow night@" + i; break; }
                            }
                            else if (paint.Cutout)
                            {
                                if (model.Material is not DiffuseMaterial cut
                                    || cut.Color != Color.FromRgb(0x3C, 0x42, 0x54)
                                    || cut.AmbientColor != Color.FromRgb(0x3C, 0x42, 0x54)
                                    || realtimeMaterials[i] is not DiffuseMaterial cutDay
                                    || !ReferenceEquals(cut.Brush, cutDay.Brush))
                                { nightOk = false; bakedDetail = "cutout night@" + i; break; }
                            }
                            else if (!ReferenceEquals(model.Material, nightMaterial))
                            { nightOk = false; bakedDetail = "night material mixed@" + i; break; }
                        }
                    }
                    baked.SetNaturalLight(true);
                    bool restored = ReferenceEquals(baked.Models[firstSolid].Material, dayMaterial);
                    for (int i = 0; i < baked.Models.Count && restored; i++)
                    {
                        StagePaint paint = baked.Faces[i].Paint;
                        if ((paint.Cutout || paint.Light is not null) && !ReferenceEquals(baked.Models[i].Material, realtimeMaterials[i]))
                        {
                            restored = false;
                        }
                    }
                    checks.That(nightOk && restored,
                        "烘焙小景：SetNaturalLight 切换日/夜图集，夜间 6 片花朵用 #3C4254 压暗、38 片受控自发光面保持点亮、烘焙面换夜间图集，切回白天还原",
                        "night=" + nightOk + " restored=" + restored + " " + bakedDetail);

                    baked.SetLightLevels(0, 0, 0, 0);
                    bool glowOffOk = true;
                    string glowOffDetail = "";
                    for (int i = 0; i < baked.Models.Count; i++)
                    {
                        StagePaint paint = baked.Faces[i].Paint;
                        GeometryModel3D model = baked.Models[i];
                        if (paint.Light is not null)
                        {
                            DiffuseMaterial litDiffuse = ((MaterialGroup)realtimeMaterials[i]).Children.OfType<DiffuseMaterial>().Single();
                            if (!ReferenceEquals(model.Material, model.BackMaterial)
                                || model.Material is not DiffuseMaterial offMat
                                || offMat.Color != Color.FromRgb(0x3C, 0x42, 0x54)
                                || offMat.AmbientColor != Color.FromRgb(0x3C, 0x42, 0x54)
                                || !ReferenceEquals(offMat.Brush, litDiffuse.Brush))
                            { glowOffOk = false; glowOffDetail = "off@" + i + " " + model.Material?.GetType().Name; break; }
                        }
                        else if (paint.Cutout && !ReferenceEquals(model.Material, realtimeMaterials[i]))
                        { glowOffOk = false; glowOffDetail = "flower changed@" + i; break; }
                    }
                    baked.SetLightLevels(PreviewStage.TorchMaxLightLevel, PreviewStage.LanternMaxLightLevel, PreviewStage.CandleMaxLightLevel, PreviewStage.FireplaceMaxLightLevel);
                    bool glowOnOk = true;
                    for (int i = 0; i < baked.Models.Count; i++)
                    {
                        StagePaint paint = baked.Faces[i].Paint;
                        if ((paint.Light is not null || paint.Cutout) && !ReferenceEquals(baked.Models[i].Material, realtimeMaterials[i]))
                        { glowOnOk = false; glowOffDetail = "on@" + i; break; }
                    }
                    checks.That(glowOffOk && glowOnOk,
                        "烘焙小景：四路等级全 0 时 38 片受控自发光面（火把火焰/灯笼玻璃/蜡烛火苗/篝火余烬与火焰）切到 #3C4254 暗漫反射且共享原 Brush、无 EmissiveMaterial；6 片花朵和烘焙图集不受等级影响；恢复满级 14/15/3/15 全部回到原 Lit 材质",
                        "off=" + glowOffOk + " on=" + glowOnOk + " " + glowOffDetail);

                    bool gainOk = PreviewStage.TorchMaxLightLevel == 14 && PreviewStage.LanternMaxLightLevel == 15 && PreviewStage.CandleMaxLightLevel == 3
                        && PreviewStage.FireplaceMaxLightLevel == 15
                        && Math.Abs(PreviewStage.LightLevelGamma - 2.2) < 1e-9
                        && PreviewStage.LightLevelGain(0, 14) == 0.0 && PreviewStage.LightLevelGain(14, 14) == 1.0
                        && PreviewStage.LightLevelGain(20, 14) == 1.0 && PreviewStage.LightLevelGain(-5, 14) == 0.0
                        && Math.Abs(PreviewStage.LightLevelGain(7, 14) - 0.217638) < 1e-4
                        && Math.Abs(PreviewStage.LightLevelGain(13, 14) - 0.849559) < 1e-4
                        && Math.Abs(PreviewStage.LightLevelGain(14, 15) - 0.859174) < 1e-4
                        && Math.Abs(PreviewStage.LightLevelGain(2, 3) - 0.409826) < 1e-4
                        && Math.Abs(PreviewStage.LightLevelGain(7, 15) - Math.Pow(7.0 / 15.0, 2.2)) < 1e-12
                        && PreviewStage.LightLevelGain(15, 15) == 1.0;
                    for (int level = 1; level <= 14; level++)
                    {
                        if (PreviewStage.LightLevelGain(level, 14) <= PreviewStage.LightLevelGain(level - 1, 14))
                        {
                            gainOk = false;
                        }
                    }
                    for (int level = 1; level <= 15; level++)
                    {
                        if (PreviewStage.LightLevelGain(level, 15) <= PreviewStage.LightLevelGain(level - 1, 15))
                        {
                            gainOk = false;
                        }
                    }
                    for (int level = 1; level <= 3; level++)
                    {
                        if (PreviewStage.LightLevelGain(level, 3) <= PreviewStage.LightLevelGain(level - 1, 3))
                        {
                            gainOk = false;
                        }
                    }
                    checks.That(gainOk && baked.TorchLightLevel == PreviewStage.TorchMaxLightLevel
                        && baked.LanternLightLevel == PreviewStage.LanternMaxLightLevel
                        && baked.CandleLightLevel == PreviewStage.CandleMaxLightLevel
                        && baked.FireplaceLightLevel == PreviewStage.FireplaceMaxLightLevel,
                        "小景光照等级：火把 0–14、灯笼 0–15、单根蜡烛 0–3、篝火 0–15，默认满级 14/15/3/15，增益按 (level/max)^2.2 递增",
                        baked.TorchLightLevel + "/" + baked.LanternLightLevel + "/" + baked.CandleLightLevel + "/" + baked.FireplaceLightLevel + " gain=" + gainOk);

                    Type bakeDataType = typeof(PreviewStage).Assembly.GetType("CBHK.Model.Preview.PreviewStageBakeData");
                    int[] bakeRects = bakeDataType?.GetField("Rects")?.GetValue(null) as int[];
                    byte[] daySnapshot = ReadMaterialPixels(dayMaterial, out _, out _);
                    checks.That(bakeRects is not null && bakeRects.Length == 4968 && daySnapshot is not null,
                        "烘焙小景：读得到 1242 面烘焙矩形表（4968 项）与白天图集像素",
                        "rects=" + (bakeRects?.Length ?? -1) + " pixels=" + (daySnapshot?.Length ?? -1));
                    if (bakeRects is not null && bakeRects.Length == 4968 && daySnapshot is not null)
                    {
                        int rx = bakeRects[16];
                        int ry = bakeRects[17];
                        int rw = bakeRects[18];
                        int rh = bakeRects[19];
                        baked.SetNaturalLight(false);
                        Material nightDefault = baked.Models[firstSolid].Material;
                        double nightDefaultLuma = AverageRegionLuma(nightDefault, rx, ry, rw, rh);
                        byte[] nightSnapshot = ReadMaterialPixels(nightDefault, out _, out _);
                        baked.SetLightLevels(0, 0, 0, 0);
                        Material nightZero = baked.Models[firstSolid].Material;
                        double nightZeroLuma = AverageRegionLuma(nightZero, rx, ry, rw, rh);
                        bool zeroChanged = !ReferenceEquals(nightDefault, nightZero);
                        baked.SetLightLevels(7, 7, 2, 7);
                        double nightMidLuma = AverageRegionLuma(baked.Models[firstSolid].Material, rx, ry, rw, rh);
                        bool midChanged = !ReferenceEquals(nightZero, baked.Models[firstSolid].Material);
                        baked.SetLightLevels(13, 15, 3, 15);
                        double nightTorchTopStepLuma = AverageRegionLuma(baked.Models[firstSolid].Material, rx, ry, rw, rh);
                        baked.SetLightLevels(14, 14, 3, 15);
                        double nightLanternTopStepLuma = AverageRegionLuma(baked.Models[firstSolid].Material, rx, ry, rw, rh);
                        baked.SetLightLevels(14, 15, 2, 15);
                        double nightCandleTopStepLuma = AverageRegionLuma(baked.Models[firstSolid].Material, rx, ry, rw, rh);
                        baked.SetLightLevels(14, 15, 3, 14);
                        double nightFireplaceTopStepLuma = AverageRegionLuma(baked.Models[firstSolid].Material, rx, ry, rw, rh);
                        baked.SetLightLevels(14, 15, 3, 0);
                        double nightFireplaceOffLuma = AverageRegionLuma(baked.Models[firstSolid].Material, rx, ry, rw, rh);
                        baked.SetLightLevels(14, 15, 3, 15);
                        Material nightRestored = baked.Models[firstSolid].Material;
                        byte[] nightRestoredPixels = ReadMaterialPixels(nightRestored, out _, out _);
                        bool nightRestoredSame = nightRestoredPixels is not null && nightSnapshot is not null
                            && nightRestoredPixels.AsSpan().SequenceEqual(nightSnapshot);
                        baked.SetNaturalLight(true);
                        baked.SetLightLevels(0, 0, 0, 0);
                        double dayZeroLuma = AverageRegionLuma(baked.Models[firstSolid].Material, rx, ry, rw, rh);
                        baked.SetLightLevels(14, 15, 3, 15);
                        Material dayRestored = baked.Models[firstSolid].Material;
                        byte[] dayRestoredPixels = ReadMaterialPixels(dayRestored, out _, out _);
                        bool dayRestoredSame = dayRestoredPixels is not null
                            && dayRestoredPixels.AsSpan().SequenceEqual(daySnapshot);
                        checks.That(zeroChanged && midChanged && nightZeroLuma < nightDefaultLuma - 4
                            && nightMidLuma > nightZeroLuma + 1 && nightMidLuma < nightDefaultLuma - 2
                            && nightTorchTopStepLuma < nightDefaultLuma - 0.2
                            && nightLanternTopStepLuma < nightDefaultLuma - 0.02
                            && nightCandleTopStepLuma < nightDefaultLuma - 0.03
                            && nightFireplaceTopStepLuma < nightDefaultLuma - 0.03
                            && nightFireplaceOffLuma < nightDefaultLuma - 0.2
                            && dayZeroLuma > 20
                            && nightRestoredSame && dayRestoredSame,
                            "烘焙小景：四路等级全归零夜景变暗、7/7/2/7 中间档可见、四类灯各降一级（13/15/3/15、14/14/3/15、14/15/2/15、14/15/3/14）与篝火归零（14/15/3/0）亮度都能测出下降，恢复满级 14/15/3/15 像素与初始一致",
                            "night default/zero/mid=" + nightDefaultLuma.ToString("F2") + "/" + nightZeroLuma.ToString("F2") + "/" + nightMidLuma.ToString("F2")
                            + " steps=" + nightTorchTopStepLuma.ToString("F2") + "/" + nightLanternTopStepLuma.ToString("F2") + "/" + nightCandleTopStepLuma.ToString("F2") + "/" + nightFireplaceTopStepLuma.ToString("F2")
                            + " fireplaceOff=" + nightFireplaceOffLuma.ToString("F2")
                            + " dayZero=" + dayZeroLuma.ToString("F1") + " restore=" + nightRestoredSame + "/" + dayRestoredSame);

                        baked.SetLightLevels(-1, 20, 99, 20);
                        bool clamped = baked.TorchLightLevel == 0
                            && baked.LanternLightLevel == PreviewStage.LanternMaxLightLevel
                            && baked.CandleLightLevel == PreviewStage.CandleMaxLightLevel
                            && baked.FireplaceLightLevel == PreviewStage.FireplaceMaxLightLevel;
                        baked.SetLightLevels(7, 15, 2, 7);
                        IReadOnlyList<Light> scaledLights = baked.CreateLights(1.0);
                        PointLight torchScaled = scaledLights.OfType<PointLight>().FirstOrDefault(p => Math.Abs(p.Range - 6.5) < 1e-6);
                        PointLight lanternScaled = scaledLights.OfType<PointLight>().FirstOrDefault(p => Math.Abs(p.Range - 5.0) < 1e-6);
                        PointLight candleScaled = scaledLights.OfType<PointLight>().FirstOrDefault(p => Math.Abs(p.Range - 2.8) < 1e-6);
                        PointLight fireplaceScaled = scaledLights.OfType<PointLight>().FirstOrDefault(p => Math.Abs(p.Range - 8.0) < 1e-6);
                        bool scaledOk = scaledLights.Count == 7
                            && torchScaled is not null && NearColor(torchScaled.Color, 55, 43, 24)
                            && lanternScaled is not null && lanternScaled.Color == Color.FromRgb(242, 164, 84)
                            && candleScaled is not null && NearColor(candleScaled.Color, 84, 61, 30)
                            && fireplaceScaled is not null && NearColor(fireplaceScaled.Color, 48, 26, 12);
                        baked.SetLightLevels(0, 0, 0, 0);
                        IReadOnlyList<Light> zeroLights = baked.CreateLights(1.0);
                        PointLight[] zeroPointLights = zeroLights.OfType<PointLight>().ToArray();
                        bool zeroLightsOk = zeroLights.Count == 7
                            && zeroPointLights.All(light => light.Color == Color.FromRgb(0, 0, 0));
                        baked.SetLightLevels(14, 15, 3, 15);
                        checks.That(clamped && scaledOk && zeroLightsOk,
                            "烘焙小景：等级夹紧到 0..14/0..15/0..3/0..15，CreateLights 按四类灯各自等级增益缩放颜色（7/15/2/7 → 55,43,24 / 242,164,84 / 84,61,30 / 48,26,12）；全 0 时 7 盏点光全黑",
                            "clamped=" + clamped + " scaled=" + scaledOk + " zero=" + zeroLightsOk
                            + " torch=" + (torchScaled?.Color.ToString() ?? "<null>") + " lantern=" + (lanternScaled?.Color.ToString() ?? "<null>") + " candle=" + (candleScaled?.Color.ToString() ?? "<null>") + " fireplace=" + (fireplaceScaled?.Color.ToString() ?? "<null>"));
                    }
                    Material beforeLive = stage.Models[0].Material;
                    stage.SetNaturalLight(false);
                    checks.That(ReferenceEquals(stage.Models[0].Material, beforeLive),
                        "烘焙小景：实时回退小景的 SetNaturalLight 不做事", "");
                }
            }

            // ---- 分层混光纯函数：sRGB 线性域相加、夹紧与参数校验 ----
            byte[] blackPixel = [0, 0, 0, 255];
            byte[] midPixel = [64, 64, 64, 255];
            byte[] whitePixel = [255, 255, 255, 255];
            bool composeNull = false;
            bool composeFireplaceNull = false;
            bool composeLength = false;
            bool composeFireplaceLength = false;
            bool composeMod = false;
            byte[] composeRoundtrip = null;
            byte[] composeHalf = null;
            byte[] composeAdd = null;
            byte[] composeFireplaceHalf = null;
            byte[] composeFireplaceAdd = null;
            byte[] composeClamp = null;
            byte[] composeNan = null;
            try { StageBakeComposer.Compose(null, whitePixel, whitePixel, whitePixel, whitePixel, 1, 1, 1, 1); }
            catch (ArgumentNullException) { composeNull = true; }
            try { StageBakeComposer.Compose(blackPixel, whitePixel, whitePixel, whitePixel, null, 1, 1, 1, 1); }
            catch (ArgumentNullException) { composeFireplaceNull = true; }
            try { StageBakeComposer.Compose(blackPixel, [0, 0], whitePixel, whitePixel, whitePixel, 1, 1, 1, 1); }
            catch (ArgumentException) { composeLength = true; }
            try { StageBakeComposer.Compose(blackPixel, whitePixel, whitePixel, whitePixel, [0, 0], 1, 1, 1, 1); }
            catch (ArgumentException) { composeFireplaceLength = true; }
            try { StageBakeComposer.Compose([0, 0, 0], whitePixel, whitePixel, whitePixel, whitePixel, 1, 1, 1, 1); }
            catch (ArgumentException) { composeMod = true; }
            composeRoundtrip = StageBakeComposer.Compose(midPixel, whitePixel, whitePixel, whitePixel, whitePixel, 0, 0, 0, 0);
            composeHalf = StageBakeComposer.Compose(blackPixel, whitePixel, blackPixel, blackPixel, blackPixel, 0.5, 0, 0, 0);
            composeAdd = StageBakeComposer.Compose(midPixel, whitePixel, blackPixel, blackPixel, blackPixel, 0.5, 0, 0, 0);
            composeFireplaceHalf = StageBakeComposer.Compose(blackPixel, blackPixel, blackPixel, blackPixel, whitePixel, 0, 0, 0, 0.5);
            composeFireplaceAdd = StageBakeComposer.Compose(midPixel, blackPixel, blackPixel, blackPixel, whitePixel, 0, 0, 0, 0.5);
            composeClamp = StageBakeComposer.Compose(whitePixel, whitePixel, whitePixel, whitePixel, whitePixel, 8, 8, 8, 8);
            composeNan = StageBakeComposer.Compose(blackPixel, whitePixel, blackPixel, blackPixel, whitePixel, double.NaN, double.NegativeInfinity, -5, double.NaN);
            (byte[] Day, byte[] Night) dual = StageBakeComposer.ComposeDayNight(blackPixel, midPixel,
                whitePixel, blackPixel, blackPixel, whitePixel, 0.5, 0, 0, 0, 0.5, 0, 0, 0);
            bool dualNull = false;
            bool dualLength = false;
            bool dualMod = false;
            try { StageBakeComposer.ComposeDayNight(null, midPixel, whitePixel, blackPixel, blackPixel, whitePixel, 0, 0, 0, 0, 0, 0, 0, 0); }
            catch (ArgumentNullException) { dualNull = true; }
            try { StageBakeComposer.ComposeDayNight(blackPixel, [0, 0], whitePixel, blackPixel, blackPixel, whitePixel, 0, 0, 0, 0, 0, 0, 0, 0); }
            catch (ArgumentException) { dualLength = true; }
            try { StageBakeComposer.ComposeDayNight(blackPixel, midPixel, whitePixel, blackPixel, blackPixel, [0, 0, 0], 0, 0, 0, 0, 0, 0, 0, 0); }
            catch (ArgumentException) { dualMod = true; }
            checks.That(composeNull && composeFireplaceNull && composeLength && composeFireplaceLength && composeMod
                && composeRoundtrip[0] == 64 && composeRoundtrip[3] == 255
                && composeHalf[0] >= 187 && composeHalf[0] <= 189 && composeHalf[3] == 255
                && composeAdd[0] >= 195 && composeAdd[0] <= 197
                && composeFireplaceHalf[0] >= 187 && composeFireplaceHalf[0] <= 189 && composeFireplaceHalf[3] == 255
                && composeFireplaceAdd[0] >= 195 && composeFireplaceAdd[0] <= 197
                && composeClamp[0] == 255 && composeClamp[1] == 255 && composeClamp[2] == 255
                && composeNan[0] == 0 && composeNan[1] == 0 && composeNan[2] == 0 && composeNan[3] == 255
                && dual.Day[0] >= 187 && dual.Day[0] <= 189 && dual.Day[3] == 255
                && dual.Night[0] >= 195 && dual.Night[0] <= 197 && dual.Night[3] == 255
                && dualNull && dualLength && dualMod,
                "StageBakeComposer：五路输入（日/夜基底 + 火把/灯笼/蜡烛/篝火四张光层）sRGB 线性域叠加、过曝夹紧，单遍 ComposeDayNight 同时算日/夜两张且与单张语义一致，非法输入抛异常，NaN/负增益归零",
                "null/len/mod=" + composeNull + "/" + composeLength + "/" + composeMod + " fireNull/len=" + composeFireplaceNull + "/" + composeFireplaceLength
                + " roundtrip=" + composeRoundtrip[0] + " half=" + composeHalf[0] + " add=" + composeAdd[0]
                + " fireHalf/Add=" + composeFireplaceHalf[0] + "/" + composeFireplaceAdd[0] + " clamp=" + composeClamp[0] + " nan=" + composeNan[0]
                + " dualDay/Night=" + dual.Day[0] + "/" + dual.Night[0] + " dualNull/len/mod=" + dualNull + "/" + dualLength + "/" + dualMod);

            // 缺图回退：空目录里没有一张 Block 贴图，模型数量/布局不变、材质退成冻结纯色、提示写明缺图。
            string missingDirectory = System.IO.Path.Combine(Environment.CurrentDirectory, ".probe-tmp",
                "stage-missing-" + Guid.NewGuid().ToString("N"));
            PreviewStage fallback = null;
            string fallbackNote = "";
            string fallbackError = "";
            try
            {
                fallback = PreviewStage.Create(missingDirectory, out fallbackNote);
            }
            catch (Exception error)
            {
                fallbackError = error.GetType().Name + ": " + error.Message;
            }
            checks.That(fallback is not null && fallback.Models.Count == stage.Models.Count
                && fallback.Textures.Count == 0 && !string.IsNullOrEmpty(fallbackNote)
                && fallbackNote.Contains("缺少小景贴图") && fallbackNote.Contains("纯色代替"),
                "小景缺图：不抛异常，模型完整，提示改为纯色回退",
                fallbackError.Length > 0 ? fallbackError : (fallbackNote ?? "<null>"));
            if (fallback is not null)
            {
                Rect3D fb = fallback.Bounds;
                bool sameBounds = Math.Abs(fb.X - b.X) < 1e-6 && Math.Abs(fb.Y - b.Y) < 1e-6 && Math.Abs(fb.Z - b.Z) < 1e-6
                    && Math.Abs(fb.SizeX - b.SizeX) < 1e-6 && Math.Abs(fb.SizeY - b.SizeY) < 1e-6 && Math.Abs(fb.SizeZ - b.SizeZ) < 1e-6;
                checks.That(sameBounds, "小景缺图：包围盒与正常资源一致", "fallback=" + fb);
                List<Brush> fallbackDiffuse = [];
                List<Brush> fallbackEmissive = [];
                foreach (GeometryModel3D model in fallback.Models)
                    CollectStageBrushes(model.Material, fallbackDiffuse, fallbackEmissive);
                bool solidOnly = fallbackDiffuse.Count > 0
                    && fallbackDiffuse.All(brush => brush is SolidColorBrush { IsFrozen: true });
                checks.That(solidOnly, "小景缺图：材质全部回退为冻结纯色", "diffuse=" + fallbackDiffuse.Count);
            }

            // Small 只缩盔甲架：场景包围盒减半，而小景包围盒和取景输入完全不变。
            GeoModel stageModel = GeoModelParser.Parse(ArmorStandFixtures.ArmorStand);
            GeoMeshSet meshes = GeoMeshBuilder.Build(stageModel);
            ArmorStandPartBinding binding = ArmorStandPartBinding.Bind(meshes);
            ModelScene scene = new(meshes, binding, new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4))), stageModel);
            Rect3D stageBoundsBefore = stage.Bounds;
            double sceneHeightBefore = scene.Bounds.SizeY;
            CameraFrame stageFrameBefore = ModelCameraPresets.ForStage(stage.Bounds, 520, 620);
            scene.SetAppearance(StandAppearance.Default with { Small = true });
            checks.That(scene.Root.Children.Count == 7, "小景 + Small：盔甲架仍只有 7 个三维节点", "count=" + scene.Root.Children.Count);
            checks.That(scene.Bounds.SizeY < sceneHeightBefore * 0.7,
                "小景 + Small：盔甲架包围盒明显缩小", sceneHeightBefore.ToString("F3") + "→" + scene.Bounds.SizeY.ToString("F3"));
            checks.That(stage.Bounds == stageBoundsBefore && ModelCameraPresets.ForStage(stage.Bounds, 520, 620) == stageFrameBefore,
                "小景不变：Small 不改小景包围盒与取景", "");

            // ForStage：真实包围盒 8 角点投影全在画面内，注视点是小景中心，俯角 26°，距离有界（大房间放宽到 StageMaxZoomDistance）。
            CameraFrame frame = stageFrameBefore;
            PerspectiveCamera frameCamera = new();
            ModelCameraPresets.ApplyLens(frameCamera, 520, 620);
            frame.ApplyTo(frameCamera);
            bool fit = true;
            string fitDetail = "";
            double x0 = b.X, x1 = b.X + b.SizeX, y0 = b.Y, y1 = b.Y + b.SizeY, z0 = b.Z, z1 = b.Z + b.SizeZ;
            for (int corner = 0; corner < 8; corner++)
            {
                Point3D point = new((corner & 1) == 0 ? x0 : x1, (corner & 2) == 0 ? y0 : y1, (corner & 4) == 0 ? z0 : z1);
                if (!ModelOutline.TryProject(point, frameCamera, 520, 620, out Point screen)
                    || screen.X < 0 || screen.X > 520 || screen.Y < 0 || screen.Y > 620)
                {
                    fit = false;
                    fitDetail = "corner=" + point + " screen=" + screen;
                    break;
                }
            }
            checks.That(fit, "ForStage：520×620 下 12×12 小景 8 个角点全在画面内", fitDetail);
            Point3D target = ModelCameraPresets.Target(b);
            Vector3D targetError = frame.Target - target;
            checks.That(targetError.Length < 1e-6
                && Math.Abs(-frame.LookDirection.Y / frame.LookDirection.Length - Math.Sin(ModelCameraPresets.StagePitchDegrees * Math.PI / 180)) < 1e-6
                && frame.LookDirection.Length >= ModelCameraPresets.StageMinDistance - 1e-9
                && frame.LookDirection.Length <= ModelCameraPresets.StageMaxZoomDistance + 1e-9,
                "ForStage：注视小景中心、俯角 26°、距离在 5..48 格", "target=" + frame.Target + " dist=" + frame.LookDirection.Length.ToString("F3"));

            // ForStage 双包围盒重载：注视点是盔甲架身体中心（focusBounds），整个小景仍收进画面；空焦点退回小景中心。
            CameraFrame centeredFrame = ModelCameraPresets.ForStage(b, scene.Bounds, 520, 620);
            PerspectiveCamera centeredCamera = new();
            ModelCameraPresets.ApplyLens(centeredCamera, 520, 620);
            centeredFrame.ApplyTo(centeredCamera);
            bool centeredFit = true;
            string centeredFitDetail = "";
            for (int corner = 0; corner < 8; corner++)
            {
                Point3D point = new((corner & 1) == 0 ? x0 : x1, (corner & 2) == 0 ? y0 : y1, (corner & 4) == 0 ? z0 : z1);
                if (!ModelOutline.TryProject(point, centeredCamera, 520, 620, out Point screen)
                    || screen.X < 0 || screen.X > 520 || screen.Y < 0 || screen.Y > 620)
                {
                    centeredFit = false;
                    centeredFitDetail = "corner=" + point + " screen=" + screen;
                    break;
                }
            }
            Point3D bodyCenter = ModelCameraPresets.Target(scene.Bounds);
            CameraFrame emptyFocusFrame = ModelCameraPresets.ForStage(b, Rect3D.Empty, 520, 620);
            checks.That(centeredFit && (centeredFrame.Target - bodyCenter).Length < 1e-6
                && centeredFrame.LookDirection.Length >= ModelCameraPresets.StageMinDistance - 1e-9
                && centeredFrame.LookDirection.Length <= ModelCameraPresets.StageMaxZoomDistance + 1e-9
                && NearPoint(emptyFocusFrame.Position, frame.Position) && NearVector(emptyFocusFrame.LookDirection, frame.LookDirection),
                "ForStage(小景+身体)：注视盔甲架身体中心、整个小景仍全在画面内，空注视包围盒退回小景中心",
                "target=" + centeredFrame.Target + " body=" + bodyCenter + " dist=" + centeredFrame.LookDirection.Length.ToString("F3") + " fit=" + centeredFit + " " + centeredFitDetail);

            checks.That(ModelCameraPresets.StageMaxZoomDistance == 48.0,
                "小景缩放：带小景的机位上限是 48 格（模型上限仍是 12 格）",
                "stageMax=" + ModelCameraPresets.StageMaxZoomDistance + " modelMax=" + ModelCameraPresets.MaxZoomDistance);
            double defaultZoomCap = ModelCameraPresets.ZoomedDistance(11.9, -4);
            double stageZoomFree = ModelCameraPresets.ZoomedDistance(14.8, -4, ModelCameraPresets.StageMaxZoomDistance);
            double stageZoomCap = ModelCameraPresets.ZoomedDistance(47.9, -4, ModelCameraPresets.StageMaxZoomDistance);
            checks.That(Math.Abs(defaultZoomCap - ModelCameraPresets.MaxZoomDistance) < 1e-9
                && Math.Abs(stageZoomFree - 15.8) < 1e-9
                && Math.Abs(stageZoomCap - ModelCameraPresets.StageMaxZoomDistance) < 1e-9,
                "小景缩放：默认上限 12 不变；带小景可拉到 15.8 并夹在 48",
                defaultZoomCap.ToString("F3") + "/" + stageZoomFree.ToString("F3") + "/" + stageZoomCap.ToString("F3"));
            Point3D farDefault = ModelCameraPresets.ZoomedPosition(new Point3D(0, 0, 15), new Vector3D(0, 0, -1), new Point3D(0, 0, 0), -4);
            Point3D farStage = ModelCameraPresets.ZoomedPosition(new Point3D(0, 0, 15), new Vector3D(0, 0, -1), new Point3D(0, 0, 0), -4, ModelCameraPresets.StageMaxZoomDistance);
            Point3D nearStage = ModelCameraPresets.ZoomedPosition(new Point3D(0, 0, 15), new Vector3D(0, 0, -1), new Point3D(0, 0, 0), 4, ModelCameraPresets.StageMaxZoomDistance);
            checks.That(NearPoint(farDefault, new Point3D(0, 0, 15)) && NearPoint(farStage, new Point3D(0, 0, 16)) && NearPoint(nearStage, new Point3D(0, 0, 14)),
                "小景缩放：自由视角越界时旧上限不动、带小景上限贴边 16 格停住",
                farDefault + " / " + farStage + " / " + nearStage);

            bool narrowFit = true;
            string narrowDetail = "";
            foreach ((double width, double height) in new[] { (900.0, 400.0), (450.0, 600.0) })
            {
                CameraFrame variant = ModelCameraPresets.ForStage(b, width, height);
                PerspectiveCamera variantCamera = new();
                ModelCameraPresets.ApplyLens(variantCamera, width, height);
                variant.ApplyTo(variantCamera);
                for (int corner = 0; corner < 8; corner++)
                {
                    Point3D point = new((corner & 1) == 0 ? x0 : x1, (corner & 2) == 0 ? y0 : y1, (corner & 4) == 0 ? z0 : z1);
                    if (!ModelOutline.TryProject(point, variantCamera, width, height, out Point screen)
                        || screen.X < 0 || screen.X > width || screen.Y < 0 || screen.Y > height)
                    {
                        narrowFit = false;
                        narrowDetail = width + "x" + height + " corner=" + point + " screen=" + screen + " dist=" + variant.LookDirection.Length.ToString("F3");
                    }
                }
            }
            checks.That(narrowFit, "ForStage：宽屏 900×400 与窄屏 450×600 都按包围盒取景（距离放宽到 48 格内）", narrowDetail);

            bool safe = true;
            string safeDetail = "";
            foreach ((Rect3D bounds, double width, double height) in new[]
            {
                (Rect3D.Empty, 520.0, 620.0), (b, 0.0, 620.0), (b, double.NaN, 620.0), (b, double.PositiveInfinity, 620.0),
            })
            {
                try
                {
                    CameraFrame invalid = ModelCameraPresets.ForStage(bounds, width, height);
                    bool finite = double.IsFinite(invalid.Position.X) && double.IsFinite(invalid.Position.Y) && double.IsFinite(invalid.Position.Z)
                        && double.IsFinite(invalid.LookDirection.X) && double.IsFinite(invalid.LookDirection.Y) && double.IsFinite(invalid.LookDirection.Z)
                        && invalid.LookDirection.Length > 0;
                    if (!finite) { safe = false; safeDetail = "bounds=" + bounds + " size=" + width + "x" + height; }
                }
                catch (Exception error)
                {
                    safe = false;
                    safeDetail = error.GetType().Name + ": " + error.Message;
                }
            }
            checks.That(safe, "ForStage：空包围盒、零宽、NaN/Infinity 都不抛且机位合法", safeDetail);

            // ---- 离屏视口接线：StageViewport 在底层、OutlinePath 居中、主视口在上层且共用同一相机 ----
            ModelViewport viewport = new()
            {
                Scene = scene,
                Stage = stage,
            };
            Window window = new()
            {
                Content = viewport,
                Width = 520,
                Height = 620,
                Left = -4000,
                Top = -4000,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
                Background = new SolidColorBrush(Color.FromRgb(0x2F, 0x33, 0x30)),
            };
            window.Show();
            PumpGate();
            viewport.ResetCamera();
            PumpGate();
            try
            {
                HelixViewport3D main = FindHelix(viewport);
                Viewport3D stageViewport = viewport.FindName("StageViewport") as Viewport3D;
                System.Windows.Shapes.Path outline = viewport.FindName("OutlinePath") as System.Windows.Shapes.Path;
                checks.That(main is not null && stageViewport is not null && outline is not null,
                    "小景视口：找得到主视口、小景视口与轮廓层（FindHelix 仍返回主视口）",
                    "main=" + main?.Name + " stage=" + stageViewport?.Name);
                if (main is not null && stageViewport is not null && outline is not null)
                {
                    PerspectiveCamera mainCamera = main.Viewport.Camera as PerspectiveCamera;
                    checks.That(mainCamera is not null && ReferenceEquals(stageViewport.Camera, mainCamera),
                        "小景视口：小景视口与主视口共用同一个相机实例",
                        "stage=" + (stageViewport.Camera?.GetHashCode().ToString() ?? "<null>")
                        + " main=" + (mainCamera?.GetHashCode().ToString() ?? "<null>"));
                    checks.That(stageViewport.Children.Contains(stage.Root) && !main.Children.Contains(stage.Root)
                        && main.Children.Contains(scene.Root),
                        "小景视口：小景根只在底层视口、盔甲架只在主视口",
                        "stageChildren=" + stageViewport.Children.Count + " mainChildren=" + main.Children.Count);
                    checks.That(Panel.GetZIndex(stageViewport) < Panel.GetZIndex(outline) && Panel.GetZIndex(outline) < Panel.GetZIndex(main),
                        "小景视口：叠放顺序 小景(-2) < 轮廓(-1) < 主视口(0)",
                        Panel.GetZIndex(stageViewport) + "/" + Panel.GetZIndex(outline) + "/" + Panel.GetZIndex(main));
                    bool stageLights = stageViewport.Children.OfType<ModelVisual3D>().Any(visual =>
                        visual.Content is Model3DGroup lights
                        && lights.Children.OfType<AmbientLight>().Count() == 1
                        && lights.Children.OfType<DirectionalLight>().Count() == 6);
                    checks.That(!stageViewport.IsHitTestVisible && stageViewport.ClipToBounds && stageLights
                        && outline.IsHitTestVisible == false
                        && outline.Fill is SolidColorBrush { Color: var fill } && fill == Colors.White,
                        "小景视口：纯 Viewport3D 不抢鼠标、裁剪到边界、带环境光与六向平行光，轮廓层纯白不拦鼠标", "");

                    ModelVisual3D stageLightVisual = stageViewport.Children.OfType<ModelVisual3D>().FirstOrDefault(visual =>
                        visual.Content is Model3DGroup lightGroup && lightGroup.Children.OfType<PointLight>().Any());
                    Model3DGroup stageLightGroup = stageLightVisual?.Content as Model3DGroup;
                    bool naturalDay = viewport.NaturalLightEnabled
                        && main.Lights.Children.OfType<AmbientLight>().Single().Color == Color.FromRgb(46, 46, 46)
                        && main.Lights.Children.OfType<DirectionalLight>().Count() == 10
                        && main.Lights.Children.OfType<PointLight>().Count() == 7;
                    viewport.NaturalLightEnabled = false;
                    PumpGate();
                    bool naturalNight = !viewport.NaturalLightEnabled
                        && main.Lights.Children.OfType<AmbientLight>().Single().Color == Color.FromRgb(20, 20, 20)
                        && main.Lights.Children.OfType<DirectionalLight>().Count() == 4
                        && main.Lights.Children.OfType<PointLight>().Count() == 7
                        && stageLightGroup is not null
                        && stageLightGroup.Children.OfType<AmbientLight>().Single().Color == Color.FromRgb(20, 20, 20)
                        && stageLightGroup.Children.OfType<DirectionalLight>().Count() == 0
                        && stageLightGroup.Children.OfType<PointLight>().Count() == 7;
                    viewport.NaturalLightEnabled = true;
                    PumpGate();
                    viewport.ToggleNaturalLightCommand.Execute(null);
                    PumpGate();
                    bool toggledOff = !viewport.NaturalLightEnabled
                        && main.Lights.Children.OfType<AmbientLight>().Single().Color == Color.FromRgb(20, 20, 20)
                        && main.Lights.Children.OfType<DirectionalLight>().Count() == 4
                        && stageLightGroup is not null && stageLightGroup.Children.OfType<DirectionalLight>().Count() == 0;
                    viewport.ToggleNaturalLightCommand.Execute(null);
                    PumpGate();
                    bool toggledOn = viewport.NaturalLightEnabled
                        && main.Lights.Children.OfType<AmbientLight>().Single().Color == Color.FromRgb(46, 46, 46)
                        && main.Lights.Children.OfType<DirectionalLight>().Count() == 10
                        && stageLightGroup is not null && stageLightGroup.Children.OfType<DirectionalLight>().Count() == 6;
                    checks.That(naturalDay && naturalNight && toggledOff && toggledOn,
                        "小景视口：自然光默认开（底光×0.45 + 六向 + 4 反弹 + 10 点光），关掉后主视口 0.08 环境光 + 4 反弹 + 全强度 10 点光、小景只留 0.08 环境光，命令可来回切换",
                        "day=" + naturalDay + " night=" + naturalNight + " off=" + toggledOff + " on=" + toggledOn);

                    if (mainCamera is not null)
                    {
                        CameraFrame expected = ModelCameraPresets.ForStage(stage.Bounds, scene.Bounds, main.ActualWidth, main.ActualHeight);
                        Point3D resetBodyCenter = ModelCameraPresets.Target(scene.Bounds);
                        checks.That(NearPoint(mainCamera.Position, expected.Position) && NearVector(mainCamera.LookDirection, expected.LookDirection)
                            && NearVector(mainCamera.UpDirection, expected.UpDirection)
                            && NearPoint(mainCamera.Position + mainCamera.LookDirection, resetBodyCenter),
                            "小景视口：ResetCamera 使用 ForStage(小景包围盒, 盔甲架包围盒, 视口宽高)，注视点落在盔甲架身体中心",
                            "actual=" + mainCamera.Position + " expected=" + expected.Position + " target=" + (mainCamera.Position + mainCamera.LookDirection) + " body=" + resetBodyCenter);

                        viewport.Stage = fallback;
                        PumpGate();
                        checks.That(stageViewport.Children.Count == 2 && stageViewport.Children.Contains(fallback.Root)
                            && !stageViewport.Children.Contains(stage.Root),
                            "小景视口：替换 Stage 时摘旧根挂新根", "children=" + stageViewport.Children.Count);
                        CameraFrame replaced = ModelCameraPresets.ForStage(fallback.Bounds, scene.Bounds, main.ActualWidth, main.ActualHeight);
                        checks.That(NearPoint(mainCamera.Position, replaced.Position)
                            && NearPoint(mainCamera.Position + mainCamera.LookDirection, ModelCameraPresets.Target(scene.Bounds)),
                            "小景视口：替换 Stage 后按新小景重新取景，仍注视盔甲架身体中心", "");

                        viewport.Stage = null;
                        PumpGate();
                        checks.That(stageViewport.Children.Count == 1 && !stageViewport.Children.Contains(stage.Root)
                            && !main.Children.Contains(stage.Root) && main.Children.Contains(scene.Root),
                            "小景视口：Stage=null 后底层只剩灯光，盔甲架留在主视口", "children=" + stageViewport.Children.Count);
                        CameraFrame noStage = ModelCameraPresets.For(viewport.ViewMode, scene.Bounds);
                        checks.That(NearPoint(mainCamera.Position, noStage.Position),
                            "小景视口：Stage=null 后恢复旧的模型取景", "actual=" + mainCamera.Position + " expected=" + noStage.Position);

                        viewport.Scene = null;
                        viewport.Stage = stage;
                        viewport.ResetCamera();
                        PumpGate();
                        CameraFrame aloneStage = ModelCameraPresets.ForStage(stage.Bounds, main.ActualWidth, main.ActualHeight);
                        checks.That(stageViewport.Children.Contains(stage.Root) && !main.Children.Contains(scene.Root)
                            && NearPoint(mainCamera.Position, aloneStage.Position),
                            "小景视口：没有盔甲架时小景也单独可见并可取景", "mainChildren=" + main.Children.Count);

                        viewport.Scene = scene;
                        viewport.Stage = stage;
                        PumpGate();
                        scene.SetAppearance(StandAppearance.Default with { Small = true, Glowing = true });
                        PumpGate();
                        Geometry glowGeometry = viewport.OutlineGeometry;
                        Rect glowBounds = glowGeometry?.Bounds ?? Rect.Empty;
                        checks.That(glowGeometry is not null && !glowBounds.IsEmpty
                            && glowBounds.X >= -0.5 && glowBounds.Y >= -0.5
                            && glowBounds.Right <= main.ActualWidth + 0.5
                            && glowBounds.Bottom <= main.ActualHeight + 0.5
                            && stageViewport.Children.Contains(stage.Root),
                            "小景视口：Glowing+Small 仍算统一轮廓，且小景留在底层",
                            "bounds=" + glowBounds + " actual=" + main.ActualWidth + "x" + main.ActualHeight);

                        // 烘焙小景：底层只用纯白环境光按图集原色显示；自然光开关切日/夜图集，主视口盔甲架配灯保持原逻辑。
                        PreviewStage bakedViewportStage = PreviewStage.CreateBakedDefault(out _);
                        if (bakedViewportStage.IsBaked)
                        {
                            bool StageHasWhiteAmbient() => stageViewport.Children.OfType<ModelVisual3D>().Any(visual =>
                                visual.Content is Model3DGroup group && group.Children.Count == 1
                                && group.Children[0] is AmbientLight ambient && ambient.Color == Colors.White);
                            int solidIndex = -1;
                            int cutoutIndex = -1;
                            for (int i = 0; i < bakedViewportStage.Faces.Count; i++)
                            {
                                StagePaint paint = bakedViewportStage.Faces[i].Paint;
                                if (paint.Light is not null)
                                {
                                    continue;
                                }
                                if (paint.Cutout)
                                {
                                    if (cutoutIndex < 0)
                                    {
                                        cutoutIndex = i;
                                    }
                                }
                                else if (solidIndex < 0)
                                {
                                    solidIndex = i;
                                }
                            }
                            viewport.Scene = scene;
                            viewport.Stage = bakedViewportStage;
                            viewport.NaturalLightEnabled = true;
                            viewport.ResetCamera();
                            PumpGate();
                            Material dayMat = bakedViewportStage.Models[solidIndex].Material;
                            Material cutDay = bakedViewportStage.Models[cutoutIndex].Material;
                            bool bakedDay = StageHasWhiteAmbient()
                                && main.Lights.Children.OfType<AmbientLight>().Single().Color == Color.FromRgb(46, 46, 46)
                                && main.Lights.Children.OfType<DirectionalLight>().Count() == 10
                                && main.Lights.Children.OfType<PointLight>().Count() == 7;
                            viewport.NaturalLightEnabled = false;
                            PumpGate();
                            bool bakedNight = StageHasWhiteAmbient()
                                && main.Lights.Children.OfType<AmbientLight>().Single().Color == Color.FromRgb(20, 20, 20)
                                && main.Lights.Children.OfType<DirectionalLight>().Count() == 4
                                && main.Lights.Children.OfType<PointLight>().Count() == 7
                                && !ReferenceEquals(bakedViewportStage.Models[solidIndex].Material, dayMat)
                                && bakedViewportStage.Models[cutoutIndex].Material is DiffuseMaterial { Color: var nightCut }
                                && nightCut == Color.FromRgb(0x3C, 0x42, 0x54);
                            viewport.ToggleNaturalLightCommand.Execute(null);
                            PumpGate();
                            bool bakedOn = viewport.NaturalLightEnabled && StageHasWhiteAmbient()
                                && ReferenceEquals(bakedViewportStage.Models[solidIndex].Material, dayMat)
                                && ReferenceEquals(bakedViewportStage.Models[cutoutIndex].Material, cutDay)
                                && main.Lights.Children.OfType<AmbientLight>().Single().Color == Color.FromRgb(46, 46, 46)
                                && main.Lights.Children.OfType<DirectionalLight>().Count() == 10;
                            checks.That(bakedDay && bakedNight && bakedOn,
                                "烘焙小景视口：底层只挂纯白环境光显示图集，自然光开关切换日/夜材质且主视口盔甲架配灯不变",
                                "day=" + bakedDay + " night=" + bakedNight + " on=" + bakedOn);

                            // 四滑块 DP：80ms 防抖后把整数等级传给 baked stage，同时刷新主视口点光（照亮盔甲架）。
                            bool PumpUntil(Func<bool> condition, int timeoutMilliseconds)
                            {
                                DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
                                while (!condition())
                                {
                                    if (DateTime.UtcNow >= deadline)
                                    {
                                        return false;
                                    }
                                    System.Threading.Thread.Sleep(25);
                                    PumpGate();
                                }
                                PumpGate();
                                return true;
                            }
                            byte[] sliderDaySnapshot = ReadMaterialPixels(bakedViewportStage.Models[solidIndex].Material, out _, out _);
                            viewport.Stage = bakedViewportStage;
                            viewport.NaturalLightEnabled = false;
                            viewport.TorchLightLevel = PreviewStage.TorchMaxLightLevel;
                            viewport.LanternLightLevel = PreviewStage.LanternMaxLightLevel;
                            viewport.CandleLightLevel = PreviewStage.CandleMaxLightLevel;
                            viewport.FireplaceLightLevel = PreviewStage.FireplaceMaxLightLevel;
                            PumpGate();
                            System.Threading.Thread.Sleep(160);
                            PumpGate();
                            Material sliderStart = bakedViewportStage.Models[solidIndex].Material;
                            viewport.TorchLightLevel = 0;
                            System.Threading.Thread.Sleep(160);
                            PumpGate();
                            PumpUntil(() => !ReferenceEquals(sliderStart, bakedViewportStage.Models[solidIndex].Material), 10000);
                            PointLight torchZeroLight = main.Lights.Children.OfType<PointLight>().FirstOrDefault(p => Math.Abs(p.Range - 6.5) < 0.01);
                            bool sliderTorchZero = bakedViewportStage.TorchLightLevel == 0
                                && !ReferenceEquals(sliderStart, bakedViewportStage.Models[solidIndex].Material)
                                && torchZeroLight is not null && torchZeroLight.Color == Color.FromRgb(0, 0, 0);
                            viewport.TorchLightLevel = 7;
                            viewport.LanternLightLevel = 15;
                            viewport.CandleLightLevel = 2;
                            viewport.FireplaceLightLevel = 7;
                            System.Threading.Thread.Sleep(160);
                            PumpGate();
                            PointLight torchMidLight = main.Lights.Children.OfType<PointLight>().FirstOrDefault(p => Math.Abs(p.Range - 6.5) < 0.01);
                            PointLight lanternMidLight = main.Lights.Children.OfType<PointLight>().FirstOrDefault(p => Math.Abs(p.Range - 5.0) < 0.01);
                            PointLight candleMidLight = main.Lights.Children.OfType<PointLight>().FirstOrDefault(p => Math.Abs(p.Range - 2.8) < 0.01);
                            PointLight fireplaceMidLight = main.Lights.Children.OfType<PointLight>().FirstOrDefault(p => Math.Abs(p.Range - 8.0) < 0.01);
                            bool sliderMidLevels = bakedViewportStage.TorchLightLevel == 7
                                && bakedViewportStage.LanternLightLevel == 15 && bakedViewportStage.CandleLightLevel == 2
                                && bakedViewportStage.FireplaceLightLevel == 7
                                && torchMidLight is not null && NearColor(torchMidLight.Color, 55, 43, 24)
                                && lanternMidLight is not null && lanternMidLight.Color == Color.FromRgb(242, 164, 84)
                                && candleMidLight is not null && NearColor(candleMidLight.Color, 84, 61, 30)
                                && fireplaceMidLight is not null && NearColor(fireplaceMidLight.Color, 48, 26, 12);
                            viewport.TorchLightLevel = 99;
                            viewport.LanternLightLevel = -5;
                            viewport.CandleLightLevel = 99;
                            viewport.FireplaceLightLevel = -1;
                            bool coerceTorch = viewport.TorchLightLevel == PreviewStage.TorchMaxLightLevel;
                            bool coerceLantern = viewport.LanternLightLevel == 0;
                            bool coerceCandle = viewport.CandleLightLevel == PreviewStage.CandleMaxLightLevel;
                            bool coerceFireplace = viewport.FireplaceLightLevel == 0;
                            System.Threading.Thread.Sleep(160);
                            PumpGate();
                            PointLight lanternZeroLight = main.Lights.Children.OfType<PointLight>().FirstOrDefault(p => Math.Abs(p.Range - 5.0) < 0.01);
                            PointLight candleMaxLight = main.Lights.Children.OfType<PointLight>().FirstOrDefault(p => Math.Abs(p.Range - 2.8) < 0.01);
                            PointLight fireplaceZeroLight = main.Lights.Children.OfType<PointLight>().FirstOrDefault(p => Math.Abs(p.Range - 8.0) < 0.01);
                            bool sliderExtremes = bakedViewportStage.TorchLightLevel == PreviewStage.TorchMaxLightLevel
                                && bakedViewportStage.LanternLightLevel == 0 && bakedViewportStage.CandleLightLevel == PreviewStage.CandleMaxLightLevel
                                && bakedViewportStage.FireplaceLightLevel == 0
                                && lanternZeroLight is not null && lanternZeroLight.Color == Color.FromRgb(0, 0, 0)
                                && candleMaxLight is not null && candleMaxLight.Color == Color.FromRgb(205, 150, 74)
                                && fireplaceZeroLight is not null && fireplaceZeroLight.Color == Color.FromRgb(0, 0, 0);
                            viewport.TorchLightLevel = PreviewStage.TorchMaxLightLevel;
                            viewport.LanternLightLevel = PreviewStage.LanternMaxLightLevel;
                            viewport.CandleLightLevel = PreviewStage.CandleMaxLightLevel;
                            viewport.FireplaceLightLevel = PreviewStage.FireplaceMaxLightLevel;
                            viewport.NaturalLightEnabled = true;
                            System.Threading.Thread.Sleep(160);
                            PumpGate();
                            PumpUntil(() =>
                            {
                                byte[] pixels = ReadMaterialPixels(bakedViewportStage.Models[solidIndex].Material, out _, out _);
                                return pixels is not null && sliderDaySnapshot is not null && pixels.AsSpan().SequenceEqual(sliderDaySnapshot);
                            }, 15000);
                            byte[] sliderDayAfter = ReadMaterialPixels(bakedViewportStage.Models[solidIndex].Material, out _, out _);
                            bool sliderRestored = bakedViewportStage.TorchLightLevel == PreviewStage.TorchMaxLightLevel
                                && bakedViewportStage.LanternLightLevel == PreviewStage.LanternMaxLightLevel
                                && bakedViewportStage.CandleLightLevel == PreviewStage.CandleMaxLightLevel
                                && bakedViewportStage.FireplaceLightLevel == PreviewStage.FireplaceMaxLightLevel
                                && sliderDaySnapshot is not null && sliderDayAfter is not null
                                && sliderDaySnapshot.AsSpan().SequenceEqual(sliderDayAfter)
                                && main.Lights.Children.OfType<AmbientLight>().Single().Color == Color.FromRgb(46, 46, 46)
                                && main.Lights.Children.OfType<DirectionalLight>().Count() == 10;
                            checks.That(sliderTorchZero && sliderMidLevels && coerceTorch && coerceLantern && coerceCandle && coerceFireplace && sliderExtremes && sliderRestored,
                                "小景滑块：四个整数等级 DP 80ms 后下发到舞台并刷新主视口点光，火把 0 熄灯、7/15/2/7 中间档颜色按增益缩放，越界钳制到 0..14/0..15/0..3/0..15，恢复满级 14/15/3/15 回到白天原图",
                                "zero=" + sliderTorchZero + " mid=" + sliderMidLevels + " coerce=" + coerceTorch + "/" + coerceLantern + "/" + coerceCandle + "/" + coerceFireplace
                                + " extremes=" + sliderExtremes + " restored=" + sliderRestored);
                        }
                    }
                }
            }
            finally
            {
                window.Close();
                PumpGate();
            }

            // ---- 源码接线扫描 ----
            string repositoryRoot = null;
            System.IO.DirectoryInfo directory = new(AppDomain.CurrentDomain.BaseDirectory);
            while (directory is not null)
            {
                if (System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln"))) { repositoryRoot = directory.FullName; break; }
                directory = directory.Parent;
            }
            checks.That(repositoryRoot is not null, "小景源码：找得到仓库根", repositoryRoot ?? "<未找到>");
            if (repositoryRoot is not null)
            {
                string viewXaml = ReadSource(repositoryRoot, "CBHK", "CustomControl", "ThreeD", "ModelViewport.xaml");
                string viewCode = ReadSource(repositoryRoot, "CBHK", "CustomControl", "ThreeD", "ModelViewport.xaml.cs");
                string cameraCode = ReadSource(repositoryRoot, "CBHK", "Model", "Preview", "ModelCamera.cs");
                string stageCode = ReadSource(repositoryRoot, "CBHK", "Model", "Preview", "PreviewStage.cs");
                string viewModelCode = ReadSource(repositoryRoot, "CBHK", "ViewModel", "Generator", "ArmorStandViewModel.cs");
                string armorView = ReadSource(repositoryRoot, "CBHK", "View", "Generator", "ArmorStandView.xaml");
                string project = ReadSource(repositoryRoot, "CBHK", "CBHK.csproj");

                int viewIndex = viewXaml.IndexOf("x:Name=\"Viewport\"", StringComparison.Ordinal);
                int outlineIndex = viewXaml.IndexOf("x:Name=\"OutlinePath\"", StringComparison.Ordinal);
                int stageIndex = viewXaml.IndexOf("x:Name=\"StageViewport\"", StringComparison.Ordinal);
                checks.That(viewIndex >= 0 && outlineIndex >= 0 && stageIndex >= 0 && viewIndex < outlineIndex && outlineIndex < stageIndex
                    && viewXaml.Contains("Panel.ZIndex=\"-2\"") && viewXaml.Contains("Panel.ZIndex=\"-1\"") && viewXaml.Contains("Panel.ZIndex=\"0\""),
                    "小景源码：XAML 声明顺序 主视口→轮廓→小景，ZIndex 反向叠放",
                    "index=" + viewIndex + "/" + outlineIndex + "/" + stageIndex);
                checks.That(viewCode.Contains("StageViewport.Camera = camera;")
                    && viewCode.Contains("new ModelVisual3D { Content = stageLights }")
                    && viewCode.Contains("public PreviewStage Stage")
                    && viewCode.Contains("ForStage(Stage.Bounds, Scene.Bounds, Viewport.ActualWidth, Viewport.ActualHeight)")
                    && viewCode.Contains("ForStage(Stage.Bounds, Viewport.ActualWidth, Viewport.ActualHeight)")
                    && viewCode.Contains("StageViewport.Children.Add(next.Root)")
                    && viewCode.Contains("StageViewport.Children.Remove(oldStage.Root)"),
                    "小景源码：视口挂小景、共用相机与灯光、有模型时按身体中心配小景取景（无模型退回小景中心）、换 Stage 摘挂根", "");
                checks.That(viewCode.Contains("NaturalLightEnabledProperty")
                    && viewCode.Contains("ToggleNaturalLightCommand")
                    && viewCode.Contains("private void ApplyLighting()")
                    && viewCode.Contains("ModelLighting.ApplyForModel(Viewport.Lights, NaturalLightEnabled, Stage)")
                    && viewCode.Contains("ModelLighting.Apply(stageLights, NaturalLightEnabled, Stage)")
                    && viewCode.Contains("Stage?.IsBaked == true")
                    && viewCode.Contains("Stage.SetNaturalLight(NaturalLightEnabled);")
                    && viewCode.Contains("stageLights.Children.Add(new AmbientLight(Colors.White));")
                    && viewCode.Contains("ApplyLighting();"),
                    "小景源码：自然光开关 DP/命令驱动 ApplyLighting，烘焙小景只挂纯白环境光、实时回退仍按 NaturalLightEnabled 配灯", "");
                checks.That(viewCode.Contains("private Point3D CameraAnchor")
                    && viewCode.Contains("Scene is not null")
                    && viewCode.Contains("ModelCameraPresets.Target(Scene.Bounds)")
                    && viewCode.Contains("ModelCameraPresets.Target(Stage.Bounds)")
                    && viewCode.Contains("Stage is not null ? ModelCameraPresets.StageMaxZoomDistance : ModelCameraPresets.MaxZoomDistance"),
                    "小景源码：带小景时环绕/缩放锚点是盔甲架身体中心（无模型退回小景中心），滚轮上限用 StageMaxZoomDistance", "");
                checks.That(cameraCode.Contains("public static CameraFrame ForStage(Rect3D bounds, double width, double height)")
                    && cameraCode.Contains("public static CameraFrame ForStage(Rect3D bounds, Rect3D focusBounds, double width, double height)")
                    && cameraCode.Contains("StagePitchDegrees = 26") && cameraCode.Contains("StageFrameMargin = 1.12")
                    && cameraCode.Contains("StageMaxZoomDistance = 48.0") && cameraCode.Contains("double maxDistance = MaxZoomDistance"),
                    "小景源码：ModelCamera.ForStage 单/双包围盒重载存在，常量与带上限的缩放范围保持", "");
                checks.That(stageCode.Contains("public static PreviewStage CreateDefault(out string note)")
                    && stageCode.Contains("public static PreviewStage Create(string textureDirectory, out string note)")
                    && stageCode.Contains("TextureDirectory = @\"Resource\\Common\\Image\\Block\"")
                    && stageCode.Contains("TargetTextureSize = 512") && stageCode.Contains("UpscaleNearest")
                    && stageCode.Contains("BuildRoom") && stageCode.Contains("BuildFurniture")
                    && stageCode.Contains("BuildRug") && stageCode.Contains("BuildBigShelfUnit")
                    && stageCode.Contains("BuildNarrowShelfUnit") && stageCode.Contains("BuildFireplace")
                    && stageCode.Contains("BuildWindowWall") && stageCode.Contains("BuildSofa")
                    && stageCode.Contains("BuildSofaCornerProps") && stageCode.Contains("BuildCoffeeTable")
                    && stageCode.Contains("BuildLeftFrontFurniture") && stageCode.Contains("BuildHayStack")
                    && stageCode.Contains("BuildCornerLantern") && stageCode.Contains("BuildBarrel")
                    && stageCode.Contains("BuildDecoratedPot") && stageCode.Contains("BuildCampfire")
                    && stageCode.Contains("AddCandleCluster") && stageCode.Contains("AddCandleLight")
                    && stageCode.Contains("BuildFlowerPot") && stageCode.Contains("BuildLanternStanding")
                    && stageCode.Contains("BuildLanternHanging") && stageCode.Contains("BuildWallTorch")
                    && stageCode.Contains("AddOrientedPrism") && stageCode.Contains("Box6")
                    && stageCode.Contains("CubeCell") && stageCode.Contains("SlabCell")
                    && stageCode.Contains("PanelZ") && stageCode.Contains("PanelX")
                    && stageCode.Contains("TrapdoorHorizontal") && stageCode.Contains("AddTopQuad")
                    && stageCode.Contains("Crop(\"fire_0\", 0, 48.0 / 512.0, 1, 64.0 / 512.0, emissive: true, cutout: true, light: PreviewLightKind.Fireplace)")
                    && stageCode.Contains("Crop(\"campfire_log_lit\", 0, 8.0 / 64.0, 1, 16.0 / 64.0, emissive: true, light: PreviewLightKind.Fireplace)")
                    && stageCode.Contains("Crop(\"fire_0\", 6.0 / 16.0, 56.0 / 512.0, 10.0 / 16.0, 64.0 / 512.0, emissive: true, cutout: true, light: PreviewLightKind.Candle)")
                    && stageCode.Contains("Crop(\"lantern\", 0, 3.0 / 48.0, 6.0 / 16.0, 8.0 / 48.0, emissive: true, light: PreviewLightKind.Lantern)")
                    && stageCode.Contains("Crop(\"candles/white_candle\", 0, 8.0 / 16.0, 2.0 / 16.0, 10.0 / 16.0)")
                    && stageCode.Contains("Crop(\"decorated_pot_side\", 1.0 / 16.0, 0, 15.0 / 16.0, 1)")
                    && stageCode.Contains("Crop(\"decorated_pot_base\", 14.0 / 32.0, 12.0 / 32.0, 28.0 / 32.0, 26.0 / 32.0)")
                    && stageCode.Contains("Crop(\"torch_on\", 7.0 / 16.0, 8.0 / 16.0, 9.0 / 16.0, 1)")
                    && stageCode.Contains("Crop(\"torch_on\", 7.0 / 16.0, 6.0 / 16.0, 9.0 / 16.0, 8.0 / 16.0, emissive: true, light: PreviewLightKind.Torch)")
                    && stageCode.Contains("Face(\"ochre_froglight_side\", emissive: true)") && stageCode.Contains("Face(\"ochre_froglight_top\", emissive: true)")
                    && stageCode.Contains("light: PreviewLightKind.Torch") && stageCode.Contains("light: PreviewLightKind.Lantern")
                    && stageCode.Contains("light: PreviewLightKind.Candle") && stageCode.Contains("light: PreviewLightKind.Fireplace")
                    && stageCode.Contains("BuildCampfire(-2, 0, 4, 0.5)") && stageCode.Contains("BuildCampfire(-1, 0, 4, 0.5)")
                    && stageCode.Contains("SlabCell(bx, 0, 4, false, \"stonebrick\")")
                    && stageCode.Contains("CreateUnlitGlowMaterial") && stageCode.Contains("ApplyGlowMaterials") && stageCode.Contains("SwitchableGlow")
                    && stageCode.Contains("public const int FireplaceMaxLightLevel = 15;") && stageCode.Contains("PreviewLightKind? light = null")
                    && stageCode.Contains("planks_acacia") && stageCode.Contains("planks_spruce") && stageCode.Contains("stripped_oak_log") && stageCode.Contains("stripped_dark_oak_log")
                    && stageCode.Contains("glazed_terracotta_cyan") && stageCode.Contains("glazed_terracotta_yellow") && stageCode.Contains("glazed_terracotta_orange")
                    && stageCode.Contains("glazed_terracotta_black") && stageCode.Contains("glazed_terracotta_red")
                    && stageCode.Contains("hay_block_side") && stageCode.Contains("hay_block_top") && stageCode.Contains("bookshelf")
                    && stageCode.Contains("dark_oak_trapdoor") && stageCode.Contains("iron_trapdoor") && stageCode.Contains("trapdoor")
                    && stageCode.Contains("huge_fungus/warped_trapdoor") && stageCode.Contains("ochre_froglight_side") && stageCode.Contains("ochre_froglight_top")
                    && stageCode.Contains("barrel_side") && stageCode.Contains("decorated_pot_side") && stageCode.Contains("decorated_pot_base")
                    && stageCode.Contains("candles/white_candle") && stageCode.Contains("flower_pot")
                    && stageCode.Contains("EmissiveMaterial") && stageCode.Contains("纯色代替")
                    && !stageCode.Contains("shroomlight") && !stageCode.Contains("magma") && !stageCode.Contains("oxidized_copper_grate")
                    && !stageCode.Contains("spruce_trapdoor") && !stageCode.Contains("AddFlameCross") && !stageCode.Contains("AddCandle(")
                    && !stageCode.Contains("AddFlowerPot") && !stageCode.Contains("AddBushPot") && !stageCode.Contains("BuildLantern(")
                    && !stageCode.Contains("BuildChairZ") && !stageCode.Contains("BuildSideTable") && !stageCode.Contains("BuildArmchair")
                    && !stageCode.Contains("BuildCake") && !stageCode.Contains("BuildFencePost") && !stageCode.Contains("BuildTapestry")
                    && !stageCode.Contains("BuildBanner") && !stageCode.Contains("BuildSettle") && !stageCode.Contains("BuildBookcase")
                    && !stageCode.Contains("BuildWoodpile") && !stageCode.Contains("BuildSmallTable")
                    && !stageCode.Contains("glass_pane_top") && !stageCode.Contains("flower_tulip_red") && !stageCode.Contains("flower_blue_orchid")
                    && !stageCode.Contains("flower_cornflower") && !stageCode.Contains("chiseled_bookshelf") && !stageCode.Contains("wool_colored_red")
                    && !stageCode.Contains("calcite"),
                    "小景源码：PreviewStage 为 12×12 原版方块网格壁炉客厅切面（1×1 方块与 1/16 像素模型：石砖/圆石/雕纹/深色砖壁炉+原版铁活板门饰带+篝火；1×1 釉陶拼花窗墙与 ochre_froglight 发光窗；金合欢木板沙发+鬼木活板门坐垫；齐平 6×6 釉陶地毯无纯色亮片；1×1 bookshelf+深橡活板门柜门；原版铁活板门、暗橡活板门、橡木活板门、灯笼、白蜡烛、花盆盆栽、饰纹陶罐与木桶；全部使用原版贴图 UV 分区裁剪，无拉伸/纯色替代）", "");
                checks.That(stageCode.Contains("PreviewLightKind") && stageCode.Contains("CreateLights")
                    && stageCode.Contains("BuildWallTorch") && stageCode.Contains("AddCandleCluster") && stageCode.Contains("AddCandleLight") && stageCode.Contains("BuildLanternStanding") && stageCode.Contains("BuildLanternHanging")
                    && stageCode.Contains("torch_on")
                    && stageCode.Contains("flower_tulip_orange") && stageCode.Contains("flower_oxeye_daisy") && stageCode.Contains("potted_azalea_bush_plant")
                    && stageCode.Contains("PreviewLightKind.Fireplace") && stageCode.Contains("Point3D BakePosition")
                    && stageCode.Contains("PreviewLightKind.Fireplace => LightLevelGain(fireplaceLightLevel, FireplaceMaxLightLevel)")
                    && stageCode.Contains("new Point3D(-1.0, 0.75, 4.30)")
                    && stageCode.Contains("new Point3D(-1.0, 0.65, 3.60)")
                    && stageCode.Contains("BuildWallTorch(true, 5.5, 5.0, 3.0)")
                    && stageCode.Contains("BuildWallTorch(false, -4.5, -5.0, 3.0)")
                    && stageCode.Contains("BuildLanternStanding(2.5, 4.0, 4.5, new Vector3D(0, 0.45, -0.60))")
                    && stageCode.Contains("BuildLanternHanging(-4.5, 4.0, 4.5, new Vector3D(0.55, 0.35, -0.35))")
                    && stageCode.Contains("AddCandleLight(-2.6, 1.62, 0.45, 0.35)")
                    && stageCode.Contains("AddCandleLight(2.5, 1.62, -4.5, 0.35)"),
                    "小景源码：7 盏灯（2 支 22.5° 斜插火把、2 站/吊灯笼、2 组共 6 支白蜡烛暖光、1 篝火）带烘焙点偏移，篝火同样走等级增益，4 个花盆（3 盆栽+空盆）", "");
                string lightingCode = ReadSource(repositoryRoot, "CBHK", "Model", "Preview", "ModelLighting.cs");
                checks.That(lightingCode.Contains("DarkAmbientIntensity = 0.08")
                    && lightingCode.Contains("DaylightStageLightScale = 0.35")
                    && lightingCode.Contains("Apply(Model3DGroup lights, bool naturalLight, PreviewStage stage)")
                    && lightingCode.Contains("stage.CreateLights(scale)")
                    && lightingCode.Contains("DaylightModelBaseScale = 0.45")
                    && lightingCode.Contains("DaylightModelBounceScale = 0.75")
                    && lightingCode.Contains("TorchBounceStrength = 0.6")
                    && lightingCode.Contains("LanternBounceStrength = 0.45")
                    && lightingCode.Contains("CandleBounceStrength = 0.32")
                    && lightingCode.Contains("FireplaceBounceStrength = 0.35") && lightingCode.Contains("ApplyForModel(Model3DGroup lights, bool naturalLight, PreviewStage stage)")
                    && lightingCode.Contains("Fill(lights, DaylightModelBaseScale)")
                    && lightingCode.Contains("AddBounceLight(lights, stage, PreviewLightKind.Fireplace, stage.FireplaceLightLevel, PreviewStage.FireplaceMaxLightLevel, FireplaceBounceStrength * scale)")
                    && !lightingCode.Contains("AddFixedBounceLight"),
                    "小景源码：ModelLighting 支持自然光开关、舞台点光缩放与主视口模型四类灯（含篝火）按等级反弹补光", "");
                string iconXaml = ReadSource(repositoryRoot, "CBHK", "ControlDictionary", "Icon.xaml");
                int sunAt = iconXaml.IndexOf("x:Key=\"IconSun\"", StringComparison.Ordinal);
                int sunEnd = sunAt >= 0 ? iconXaml.IndexOf("</DrawingImage>", sunAt, StringComparison.Ordinal) : -1;
                string sunBlock = sunEnd > sunAt ? iconXaml.Substring(sunAt, sunEnd - sunAt) : "";
                checks.That(sunAt >= 0 && sunBlock.Contains("GeometryDrawing") && sunBlock.Contains("EllipseGeometry")
                    && sunBlock.Contains("RotateTransform") && !sunBlock.Contains("BitmapImage"),
                    "小景图标：IconSun 是纯矢量 DrawingImage（圆盘 + 8 条旋转光芒），不依赖位图", "");
                int freeUid = armorView.IndexOf("Uid=\"Free\"", StringComparison.Ordinal);
                int lightUid = armorView.IndexOf("Uid=\"NaturalLight\"", StringComparison.Ordinal);
                checks.That(lightUid > freeUid && lightUid >= 0
                    && armorView.Contains("Command=\"{Binding ToggleNaturalLightCommand, ElementName=ModelViewer}\"")
                    && armorView.Contains("Image=\"{StaticResource IconSun}\"")
                    && armorView.Contains("Content=\"开启/关闭自然光\"")
                    && armorView.Contains("Width=\"40\"") && armorView.Contains("Height=\"40\""),
                    "小景按钮：功能列表最下方（Free 之后）是 40×40 的太阳按钮，ToolTip「开启/关闭自然光」", "");
                checks.That(armorView.Contains("Stage=\"{Binding PreviewStage}\"")
                    && viewModelCode.Contains("public PreviewStage PreviewStage")
                    && viewModelCode.Contains("PreviewStage.CreateBakedDefaultAsync()")
                    && viewModelCode.Contains("EnsurePreviewStage();")
                    && viewModelCode.Contains("await previewStageTask"),
                    "小景源码：VM 先启动后台烘焙 PreviewStage 准备任务（只启动一次），等图集/混光/材质完成后再设置 PreviewStage 绑定到视口", "");

                checks.That(stageCode.Contains("BakeDirectory = @\"Resource\\Common\\Image\\StageBake\"")
                    && stageCode.Contains("public static PreviewStage CreateBakedDefault(out string note)")
                    && stageCode.Contains("public static async Task<(PreviewStage Stage, string Note)> CreateBakedDefaultAsync()")
                    && stageCode.Contains("await Task.Run(() => PrepareBakedAtlas(files))")
                    && stageCode.Contains("private static BakedAtlasPreparation PrepareBakedAtlas(string[] files)")
                    && stageCode.Contains("new ParallelOptions { MaxDegreeOfParallelism = 3 }")
                    && stageCode.Contains("Task.Run(() => CreateBakedMaterial(dayPixels, images.Width, images.Height))")
                    && stageCode.Contains("Task.Run(() => CreateBakedMaterial(nightPixels, images.Width, images.Height))")
                    && stageCode.Contains("StageBakeComposer.ComposeDayNight(")
                    && stageCode.Contains("private static Material CreateBakedMaterial(byte[] pixels, int width, int height)")
                    && stageCode.Contains("private static byte[] LoadBakedPixels(string path)")
                    && stageCode.Contains("DiffuseMaterial material = new(brush)")
                    && stageCode.Contains("ViewportUnits = BrushMappingMode.Absolute")
                    && stageCode.Contains("缺少离线烘焙图集，已改用实时照明")
                    && stageCode.Contains("private sealed record CutoutModel")
                    && stageCode.Contains("CreateNightCutoutMaterial")
                    && stageCode.Contains("bake.Cutouts.Add(new CutoutModel")
                    && stageCode.Contains("public bool IsBaked => bake is not null;")
                    && stageCode.Contains("public void SetNaturalLight(bool naturalLight)")
                    && stageCode.Contains("public const int TorchMaxLightLevel = 14;")
                    && stageCode.Contains("public const int LanternMaxLightLevel = 15;")
                    && stageCode.Contains("public const int CandleMaxLightLevel = 3;")
                    && stageCode.Contains("public const int FireplaceMaxLightLevel = 15;")
                    && stageCode.Contains("public const double LightLevelGamma = 2.2;")
                    && stageCode.Contains("public static double LightLevelGain(int level, int maxLevel)")
                    && stageCode.Contains("public int TorchLightLevel => torchLightLevel;")
                    && stageCode.Contains("public void SetLightLevels(int torch, int lantern, int candle, int fireplace)")
                    && stageCode.Contains("LightLevelGain(torchLightLevel, TorchMaxLightLevel)")
                    && stageCode.Contains("images.DayBase, images.NightBase, images.Torch, images.Lantern, images.Candle, images.Fireplace")
                    && stageCode.Contains("LightLevelFor(glow.Kind) > 0 ? glow.Lit : glow.Unlit")
                    && stageCode.Contains("private void AddOrientedPrism(Point3D start, Vector3D axis, Vector3D side, double half, double length, Material material)")
                    && stageCode.Contains("Math.Cos(Math.PI / 8.0)") && stageCode.Contains("Math.Sin(Math.PI / 8.0)")
                    && !stageCode.Contains("SetLightIntensities") && !stageCode.Contains("LightIntensity")
                    && !stageCode.Contains("MinLightIntensity") && !stageCode.Contains("MaxLightIntensity")
                    && !stageCode.Contains("DefaultLightIntensity") && !stageCode.Contains("IronColor"),
                    "小景源码：离线烘焙默认加载器、不透明漫反射图集、缺图回退实时照明、花朵夜间压暗、四路灯（含篝火）整数等级增益混光与受控自发光面 0 级熄灭、22.5° 无托架斜插火把", "");
                string composerCode = ReadSource(repositoryRoot, "CBHK", "Model", "Preview", "StageBakeComposer.cs");
                checks.That(composerCode.Contains("public static byte[] Compose(byte[] basePixels, byte[] torchPixels, byte[] lanternPixels, byte[] candlePixels, byte[] fireplacePixels")
                    && composerCode.Contains("double torchGain, double lanternGain, double candleGain, double fireplaceGain")
                    && composerCode.Contains("public static (byte[] Day, byte[] Night) ComposeDayNight(")
                    && composerCode.Contains("byte[] dayBasePixels, byte[] nightBasePixels")
                    && composerCode.Contains("double nightTorchGain, double nightLanternGain, double nightCandleGain, double nightFireplaceGain")
                    && composerCode.Contains("SrgbToLinear") && composerCode.Contains("LinearToSrgb")
                    && composerCode.Contains("Parallel.For") && composerCode.Contains("ArgumentNullException")
                    && composerCode.Contains("ArgumentException"),
                    "小景源码：StageBakeComposer 在 sRGB 线性域并行叠加日/夜基底与四张光层并夹紧，参数校验完整", "");
                string bakeDataCode = ReadSource(repositoryRoot, "CBHK", "Model", "Preview", "PreviewStageBakeData.cs");
                checks.That(bakeDataCode.Contains("internal static class PreviewStageBakeData")
                    && bakeDataCode.Contains("Width = 4096") && bakeDataCode.Contains("Height = 4096")
                    && bakeDataCode.Contains("FaceCount = 1242") && bakeDataCode.Contains("public static readonly int[] Rects"),
                    "小景源码：PreviewStageBakeData 记录 4096 图集与 1242 个烘焙面矩形", "");
                string[] bakeAtlasNames = ["stage_day.png", "stage_night.png", "stage_light_torch.png", "stage_light_lantern.png", "stage_light_candle.png", "stage_light_fireplace.png"];
                bool bakeAssetsOk = true;
                string bakeAssetsDetail = "";
                foreach (string atlas in bakeAtlasNames)
                {
                    string repoPath = System.IO.Path.Combine(repositoryRoot, "CBHK", "Resource", "Common", "Image", "StageBake", atlas);
                    string outPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, PreviewStage.BakeDirectory, atlas);
                    if (!System.IO.File.Exists(repoPath) || !System.IO.File.Exists(outPath)
                        || new System.IO.FileInfo(repoPath).Length <= 100000 || new System.IO.FileInfo(outPath).Length <= 100000)
                    { bakeAssetsOk = false; bakeAssetsDetail = atlas + " missing/small"; break; }
                    using System.IO.FileStream stream = System.IO.File.OpenRead(outPath);
                    BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None);
                    if (decoder.Frames[0].PixelWidth != 4096 || decoder.Frames[0].PixelHeight != 4096)
                    { bakeAssetsOk = false; bakeAssetsDetail = atlas + " " + decoder.Frames[0].PixelWidth + "x" + decoder.Frames[0].PixelHeight; break; }
                }
                checks.That(bakeAssetsOk,
                    "小景资源：日/夜基底 + 火把/灯笼/蜡烛/篝火四张光层共 6 张 4096 烘焙图集在仓库与输出目录都存在",
                    bakeAssetsDetail);
                checks.That(viewCode.Contains("TorchLightLevelProperty")
                    && viewCode.Contains("LanternLightLevelProperty")
                    && viewCode.Contains("CandleLightLevelProperty")
                    && viewCode.Contains("FireplaceLightLevelProperty")
                    && viewCode.Contains("public int FireplaceLightLevel")
                    && viewCode.Contains("Interval = TimeSpan.FromMilliseconds(80)")
                    && viewCode.Contains("stage.SetLightLevelsAsync(TorchLightLevel, LanternLightLevel, CandleLightLevel, FireplaceLightLevel)")
                    && viewCode.Contains("Math.Clamp((int)baseValue, 0, PreviewStage.TorchMaxLightLevel)")
                    && viewCode.Contains("Math.Clamp((int)baseValue, 0, PreviewStage.LanternMaxLightLevel)")
                    && viewCode.Contains("Math.Clamp((int)baseValue, 0, PreviewStage.CandleMaxLightLevel)")
                    && viewCode.Contains("Math.Clamp((int)baseValue, 0, PreviewStage.FireplaceMaxLightLevel)")
                    && viewCode.Contains("CoerceFireplaceLightLevel")
                    && viewCode.Contains("private void ApplyLightLevels()")
                    && viewCode.Contains("ApplyLighting();")
                    && !viewCode.Contains("LightIntensity"),
                    "小景源码：视口四盏灯等级 int DP（火把 0–14 / 灯笼 0–15 / 蜡烛 0–3 / 篝火 0–15）、80ms 防抖下发、越界钳制并在等级变化后刷新主视口点光", "");
                int undoIndex = armorView.IndexOf("Command=\"{Binding UndoEditCommand}\"", StringComparison.Ordinal);
                int sliderBlockStart = armorView.IndexOf("<!--  四盏灯", StringComparison.Ordinal);
                string lampBlock = sliderBlockStart >= 0 && undoIndex > sliderBlockStart ? armorView.Substring(sliderBlockStart, undoIndex - sliderBlockStart) : "";
                int lanternIcon = armorView.IndexOf("Source=\"{Binding LanternLightIcon}\"", StringComparison.Ordinal);
                int candleIcon = armorView.IndexOf("Source=\"{Binding CandleLightIcon}\"", StringComparison.Ordinal);
                int torchIcon = armorView.IndexOf("Source=\"{Binding TorchLightIcon}\"", StringComparison.Ordinal);
                int fireplaceIcon = armorView.IndexOf("Source=\"{Binding FireplaceLightIcon}\"", StringComparison.Ordinal);
                int lanternSlider = armorView.IndexOf("Value=\"{Binding LanternLightLevel, ElementName=ModelViewer, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}\"", StringComparison.Ordinal);
                int candleSlider = armorView.IndexOf("Value=\"{Binding CandleLightLevel, ElementName=ModelViewer, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}\"", StringComparison.Ordinal);
                int torchSlider = armorView.IndexOf("Value=\"{Binding TorchLightLevel, ElementName=ModelViewer, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}\"", StringComparison.Ordinal);
                int fireplaceSlider = armorView.IndexOf("Value=\"{Binding FireplaceLightLevel, ElementName=ModelViewer, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}\"", StringComparison.Ordinal);
                int horizontalGroups = lampBlock.Split("Orientation=\"Horizontal\"").Length - 1;
                int wideSliders = lampBlock.Split("Width=\"120\"").Length - 1;
                int tallSliders = lampBlock.Split("Height=\"42\"").Length - 1;
                int iconImages = lampBlock.Split("Width=\"22\"").Length - 1;
                int snapSliders = lampBlock.Split("IsSnapToTickEnabled=\"True\"").Length - 1;
                int tickSliders = lampBlock.Split("TickFrequency=\"1\"").Length - 1;
                int smallSteps = lampBlock.Split("SmallChange=\"1\"").Length - 1;
                int largeTwo = lampBlock.Split("LargeChange=\"2\"").Length - 1;
                int largeOne = lampBlock.Split("LargeChange=\"1\"").Length - 1;
                int minZeros = lampBlock.Split("Minimum=\"0\"").Length - 1;
                checks.That(undoIndex > 0 && sliderBlockStart > 0 && lanternSlider > sliderBlockStart && lanternSlider < candleSlider && candleSlider < torchSlider && torchSlider < fireplaceSlider && fireplaceSlider < undoIndex
                    && lanternIcon > sliderBlockStart && lanternIcon < lanternSlider && candleIcon > lanternSlider && candleIcon < candleSlider && torchIcon > candleSlider && torchIcon < torchSlider && fireplaceIcon > torchSlider && fireplaceIcon < fireplaceSlider
                    && horizontalGroups == 4 && wideSliders == 4 && tallSliders == 4 && iconImages == 4
                    && snapSliders == 4 && tickSliders == 4 && smallSteps == 4 && largeTwo == 3 && largeOne == 1 && minZeros == 4
                    && lampBlock.Split("RenderOptions.BitmapScalingMode=\"NearestNeighbor\"").Length - 1 == 4
                    && !lampBlock.Contains("<TextBlock") && !lampBlock.Contains("Text=\"灯笼\"") && !lampBlock.Contains("Text=\"蜡烛\"") && !lampBlock.Contains("Text=\"火把\"") && !lampBlock.Contains("Text=\"篝火\"")
                    && !lampBlock.Contains("SlidingAreaHeight=") && !lampBlock.Contains("ThumbWidth=") && !lampBlock.Contains("ThumbHeight=")
                    && !lampBlock.Contains("LightIntensity") && !lampBlock.Contains("Maximum=\"2\"")
                    && lampBlock.Split("Maximum=\"15\"").Length - 1 == 2 && lampBlock.Split("Maximum=\"3\"").Length - 1 == 1 && lampBlock.Split("Maximum=\"14\"").Length - 1 == 1
                    && lampBlock.Contains("ToolTip=\"灯笼光照强度（0–15 级）\"") && lampBlock.Contains("ToolTip=\"蜡烛光照强度（0–3 级）\"")
                    && lampBlock.Contains("ToolTip=\"火把光照强度（0–14 级）\"") && lampBlock.Contains("ToolTip=\"篝火光照强度（0–15 级）\"")
                    && lampBlock.Split("Background=\"#D77A34\"").Length - 1 == 4 && lampBlock.Split("ThumbBackground=\"#D0D1D4\"").Length - 1 == 4
                    && armorView.Contains("Style=\"{DynamicResource VectorSliderStyle}\""),
                    "小景滑块：撤回按钮左侧四组横排（灯笼/红蜡烛/火把/篝火），Image 图标在对应滑块左侧，姿态页同款完整 VectorSlider 120×42 无压缩，双向绑定 ModelViewer 整数等级 DP（灯笼 0–15 / 蜡烛 0–3 / 火把 0–14 / 篝火 0–15，Tick 1 吸附）带等级提示",
                    "undo=" + undoIndex + " sliders=" + lanternSlider + "/" + candleSlider + "/" + torchSlider + "/" + fireplaceSlider + " icons=" + lanternIcon + "/" + candleIcon + "/" + torchIcon + "/" + fireplaceIcon + " groups=" + horizontalGroups + " sizes=" + wideSliders + "/" + tallSliders + "/" + iconImages + " snap=" + snapSliders + "/" + tickSliders + " max=" + lampBlock.Split("Maximum=\"15\"").Length + "/" + lampBlock.Split("Maximum=\"3\"").Length + "/" + lampBlock.Split("Maximum=\"14\"").Length);
                checks.That(armorView.Contains("WindowState=\"Maximized\"")
                    && armorView.Contains("Width=\"1500\"") && armorView.Contains("MinWidth=\"1500\"")
                    && armorView.Contains("Height=\"840\"") && armorView.Contains("MinHeight=\"840\"")
                    && armorView.Contains("<DockPanel Grid.Row=\"0\" Height=\"46\">"),
                    "盔甲架窗体：默认最大化启动，默认非最大化 1500×840 为顶栏留足宽度，工具栏高 46 容纳四个完整滑块", "");
                string armorCode = ReadSource(repositoryRoot, "CBHK", "View", "Generator", "ArmorStandView.xaml.cs");
                checks.That(armorCode.Contains("WindowState == WindowState.Maximized")
                    && armorCode.Contains("MaximizeButtonPathData = RestorePathData"),
                    "盔甲架窗体：构造时按最大化状态把标题栏按钮字形同步为还原", "");
                checks.That(viewModelCode.Contains("public ImageSource LanternLightIcon")
                    && viewModelCode.Contains("public ImageSource CandleLightIcon")
                    && viewModelCode.Contains("public ImageSource TorchLightIcon")
                    && viewModelCode.Contains("public ImageSource FireplaceLightIcon")
                    && viewModelCode.Contains("LoadImageSetIcon(Resource.ImageSetDirectoryPath + \"lantern.png\")")
                    && viewModelCode.Contains("LoadImageSetIcon(Resource.ImageSetDirectoryPath + \"red_candle.png\")")
                    && viewModelCode.Contains("LoadImageSetIcon(Resource.ImageSetDirectoryPath + \"torch.png\")")
                    && viewModelCode.Contains("LoadImageSetIcon(Resource.ImageSetDirectoryPath + \"campfire.png\")")
                    && viewModelCode.Contains("private static ImageSource LoadImageSetIcon(string path)")
                    && Regex.IsMatch(viewModelCode, @"if\s*\(!File\.Exists\(path\)\)\s*\{\s*return null;\s*\}")
                    && viewModelCode.Contains("BitmapCacheOption.OnLoad")
                    && viewModelCode.Contains("image.Freeze();"),
                    "盔甲架图标：VM 从 ImageSet 加载 lantern/red_candle/torch/campfire 四个冻结位图作滑块图标，缺文件时安全返回 null", "");

                bool contentCopied = project.Contains("<None Remove=\"Resource\\Common\\Image\\Block\\**\\*\" />");
                string copyDetail = "";
                foreach (string texture in StageTextures)
                {
                    string include = "<Content Include=\"Resource\\Common\\Image\\Block\\" + texture.Replace('/', '\\') + ".png\">";
                    int at = project.IndexOf(include, StringComparison.Ordinal);
                    int end = at >= 0 ? project.IndexOf("</Content>", at, StringComparison.Ordinal) : -1;
                    string block = at >= 0 && end > at ? project.Substring(at, end - at) : "";
                    if (at < 0 || !block.Contains("CopyToOutputDirectory") || !block.Contains("PreserveNewest"))
                    {
                        contentCopied = false;
                        copyDetail = texture;
                        break;
                    }
                }
                checks.That(contentCopied, "小景源码：csproj 复制 39 张 Block 贴图到输出目录且其余不打包", copyDetail);

                bool bakeCopied = project.Contains("<None Remove=\"Resource\\Common\\Image\\StageBake\\**\\*\" />");
                string bakeCopyDetail = "";
                foreach (string atlas in bakeAtlasNames)
                {
                    string include = "<Content Include=\"Resource\\Common\\Image\\StageBake\\" + atlas + "\">";
                    int at = project.IndexOf(include, StringComparison.Ordinal);
                    int end = at >= 0 ? project.IndexOf("</Content>", at, StringComparison.Ordinal) : -1;
                    string block = at >= 0 && end > at ? project.Substring(at, end - at) : "";
                    if (at < 0 || !block.Contains("CopyToOutputDirectory") || !block.Contains("PreserveNewest"))
                    { bakeCopied = false; bakeCopyDetail = atlas; break; }
                }
                checks.That(bakeCopied, "小景源码：csproj 只复制六张烘焙图集（日/夜基底 + 火把/灯笼/蜡烛/篝火四张光层）到输出目录", bakeCopyDetail);
            }
        }

        /// <summary>按 PreviewStage.BuildWallTorch 的几何公式计算单支斜插火把两段棱柱（木棒 6 面 + 火焰 6 面）的 12 个四边形顶点。</summary>
        private static List<(Point3D P0, Point3D P1, Point3D P2, Point3D P3)> ExpectedTorchQuads(bool onZWall, double across, double wallCoord, double mountY)
        {
            List<(Point3D P0, Point3D P1, Point3D P2, Point3D P3)> quads = [];
            const double half = 1.0 / 16.0;
            double c = Math.Cos(Math.PI / 8.0);
            double s = Math.Sin(Math.PI / 8.0);
            Point3D wallPoint = onZWall ? new Point3D(across, mountY, wallCoord) : new Point3D(wallCoord, mountY, across);
            Vector3D axis = onZWall ? new Vector3D(0, c, -s) : new Vector3D(s, c, 0);
            Vector3D side = onZWall ? new Vector3D(1, 0, 0) : new Vector3D(0, 0, 1);
            Vector3D u = axis;
            u.Normalize();
            Vector3D a = side;
            a.Normalize();
            Vector3D b = Vector3D.CrossProduct(u, a);
            b.Normalize();
            void AddPrism(Point3D start, double length)
            {
                Point3D end = start + u * length;
                Point3D S(double sa, double sb) => start + a * (sa * half) + b * (sb * half);
                Point3D E(double sa, double sb) => end + a * (sa * half) + b * (sb * half);
                quads.Add((E(-1, -1), E(1, -1), E(1, 1), E(-1, 1)));
                quads.Add((S(-1, 1), S(1, 1), S(1, -1), S(-1, -1)));
                quads.Add((S(1, -1), S(1, 1), E(1, 1), E(1, -1)));
                quads.Add((S(-1, 1), S(-1, -1), E(-1, -1), E(-1, 1)));
                quads.Add((S(1, 1), S(-1, 1), E(-1, 1), E(1, 1)));
                quads.Add((S(-1, -1), S(1, -1), E(1, -1), E(-1, -1)));
            }
            AddPrism(wallPoint + axis * (-2.0 / 16.0), 8.0 / 16.0);
            AddPrism(wallPoint + axis * (6.0 / 16.0), 2.0 / 16.0);
            return quads;
        }

        private static bool StageQuadNear(StageFace face, (Point3D P0, Point3D P1, Point3D P2, Point3D P3) quad)
            => NearPoint(face.P0, quad.P0) && NearPoint(face.P1, quad.P1) && NearPoint(face.P2, quad.P2) && NearPoint(face.P3, quad.P3);

        private static byte[] ReadMaterialPixels(Material material, out int width, out int height)
        {
            if (material is DiffuseMaterial { Brush: ImageBrush { ImageSource: BitmapSource image } })
            {
                width = image.PixelWidth;
                height = image.PixelHeight;
                byte[] pixels = new byte[width * height * 4];
                image.CopyPixels(pixels, width * 4, 0);
                return pixels;
            }
            width = 0;
            height = 0;
            return null;
        }

        private static double AverageRegionLuma(Material material, int rx, int ry, int rw, int rh)
        {
            byte[] pixels = ReadMaterialPixels(material, out int width, out int height);
            if (pixels is null || rx < 0 || ry < 0 || rw <= 0 || rh <= 0 || rx + rw > width || ry + rh > height)
            {
                return double.NaN;
            }
            double sum = 0;
            int count = 0;
            for (int gy = 0; gy < 16; gy++)
            {
                for (int gx = 0; gx < 16; gx++)
                {
                    int x = rx + (int)((gx + 0.5) * rw / 16);
                    int y = ry + (int)((gy + 0.5) * rh / 16);
                    int i = (y * width + x) * 4;
                    sum += 0.114 * pixels[i] + 0.587 * pixels[i + 1] + 0.299 * pixels[i + 2];
                    count++;
                }
            }
            return sum / count;
        }

        private static bool NearColor(Color color, int r, int g, int b)
        {
            return Math.Abs(color.R - r) <= 1 && Math.Abs(color.G - g) <= 1 && Math.Abs(color.B - b) <= 1;
        }

        private static bool StageHasFace(PreviewStage stage, double x, double y, double z, double sizeX, double sizeY, double sizeZ, double tolerance = 1e-4)
        {
            foreach (GeometryModel3D model in stage.Models)
            {
                Rect3D r = model.Bounds;
                if (Math.Abs(r.X - x) <= tolerance && Math.Abs(r.Y - y) <= tolerance && Math.Abs(r.Z - z) <= tolerance
                    && Math.Abs(r.SizeX - sizeX) <= tolerance && Math.Abs(r.SizeY - sizeY) <= tolerance && Math.Abs(r.SizeZ - sizeZ) <= tolerance)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>最近邻整数倍放大校验：16 像素宽的源按整数 factor 放大，每块 factor×factor 的像素完全相同，长边接近 512。</summary>
        private static bool StageImageIsCrisp(BitmapSource bitmap)
        {
            if (!bitmap.IsFrozen)
            {
                return false;
            }
            int factor = bitmap.PixelWidth / 16;
            if (factor < 1 || bitmap.PixelWidth != factor * 16 || bitmap.PixelHeight % factor != 0)
            {
                return false;
            }
            if (Math.Max(bitmap.PixelWidth, bitmap.PixelHeight) < 480)
            {
                return false;
            }
            int stride = bitmap.PixelWidth * 4;
            byte[] pixels = new byte[bitmap.PixelHeight * stride];
            bitmap.CopyPixels(pixels, stride, 0);
            for (int by = 0; by < bitmap.PixelHeight; by += factor)
            {
                for (int bx = 0; bx < bitmap.PixelWidth; bx += factor)
                {
                    int origin = by * stride + bx * 4;
                    byte b = pixels[origin], g = pixels[origin + 1], r = pixels[origin + 2], a = pixels[origin + 3];
                    for (int dy = 0; dy < factor; dy++)
                    {
                        int row = (by + dy) * stride + bx * 4;
                        for (int dx = 0; dx < factor; dx++)
                        {
                            int index = row + dx * 4;
                            if (pixels[index] != b || pixels[index + 1] != g || pixels[index + 2] != r || pixels[index + 3] != a)
                            {
                                return false;
                            }
                        }
                    }
                }
            }
            return true;
        }

        private static void CollectStageBrushes(Material material, List<Brush> diffuse, List<Brush> emissive)
        {
            if (material is MaterialGroup group)
            {
                foreach (Material child in group.Children) CollectStageBrushes(child, diffuse, emissive);
                return;
            }
            if (material is DiffuseMaterial diff && diff.Brush is not null)
            {
                diffuse.Add(diff.Brush);
            }
            if (material is EmissiveMaterial em && em.Brush is not null)
            {
                emissive.Add(em.Brush);
            }
        }

        private static string ReadSource(string root, params string[] parts)
        {
            string path = System.IO.Path.Combine(root, System.IO.Path.Combine(parts));
            return System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : "";
        }

        private static bool NearPoint(Point3D left, Point3D right)
            => Math.Abs(left.X - right.X) < 1e-4 && Math.Abs(left.Y - right.Y) < 1e-4 && Math.Abs(left.Z - right.Z) < 1e-4;

        private static bool NearVector(Vector3D left, Vector3D right)
            => Math.Abs(left.X - right.X) < 1e-4 && Math.Abs(left.Y - right.Y) < 1e-4 && Math.Abs(left.Z - right.Z) < 1e-4;
        #endregion
    }
}
