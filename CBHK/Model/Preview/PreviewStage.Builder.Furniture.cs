using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;

namespace CBHK.Model.Preview
{
    public sealed partial class PreviewStage
    {
        private sealed partial class Builder
        {
            private void BuildFurniture()
            {
                BuildBigShelfUnit();
                BuildFireplace();
                BuildNarrowShelfUnit();
                BuildWindowWall();
                BuildSofa();
                BuildSofaCornerProps();
                BuildCoffeeTable();
                BuildLeftFrontFurniture();
                BuildHayStack();
                BuildCornerLantern();
                BuildWallTorch(true, 5.5, 5.0, 3.0);
                BuildWallTorch(false, -4.5, -5.0, 3.0);
            }

            private void BuildBigShelfUnit()
            {
                DxMaterial planks = Texture("planks_oak");
                DxMaterial shelfSide = Face("bookshelf");
                DxMaterial shelfCap = Face("planks_oak");
                DxMaterial column = Face("stripped_oak_log");

                // 4 格宽书架柜：下柜（深色橡木活板门柜门）、两排 1×1 书架、整格台面、上部一格高凹龛（立灯+盆栽杜鹃）、檐头与挑板。
                B(1, 5, 0, 1, 4, 5, planks);
                for (int bx = 1; bx <= 4; bx++)
                {
                    PanelZ(bx, 0, 4.0, "dark_oak_trapdoor", true);
                }
                for (int by = 1; by <= 2; by++)
                {
                    for (int bx = 1; bx <= 4; bx++)
                    {
                        CubeCell(bx, by, 4, shelfSide, shelfCap, shelfCap);
                    }
                }
                B(1, 5, 3, 4, 4, 5, planks);
                for (int bx = 1; bx <= 4; bx++)
                {
                    SlabCell(bx, 3, 3, false, "planks_oak");
                }
                CubeCell(1, 4, 4, column);
                CubeCell(4, 4, 4, column);
                B(1, 5, 5, 6, 4, 5, planks);
                for (int bx = 1; bx <= 4; bx++)
                {
                    SlabCell(bx, 5, 3, true, "planks_oak");
                }

                BuildLanternStanding(2.5, 4.0, 4.5);
                BuildFlowerPot(3.5, 4.0, 4.5, "potted_azalea_bush_plant", true);
            }

            private void BuildNarrowShelfUnit()
            {
                DxMaterial planks = Texture("planks_oak");
                DxMaterial shelfSide = Face("bookshelf");
                DxMaterial shelfCap = Face("planks_oak");

                // 1 格宽窄书架：下柜、两排书架、台面、橙郁金香盆栽、檐头与挑板。
                B(-4, -3, 0, 1, 4, 5, planks);
                PanelZ(-4, 0, 4.0, "dark_oak_trapdoor", true);
                CubeCell(-4, 1, 4, shelfSide, shelfCap, shelfCap);
                CubeCell(-4, 2, 4, shelfSide, shelfCap, shelfCap);
                B(-4, -3, 3, 4, 4, 5, planks);
                B(-4, -3, 5, 6, 4, 5, planks);
                SlabCell(-4, 5, 3, true, "planks_oak");
                BuildFlowerPot(-3.5, 4.0, 4.5, "flower_tulip_orange", false);
            }

            private void BuildFireplace()
            {
                DxMaterial stone = Face("stonebrick");
                DxMaterial carved = Face("stonebrick_carved");
                DxMaterial dark = Face("polished_blackstone_bricks");

                // 4 格宽石砖壁炉：两侧墩柱、圆石炉膛后壁（在墙体里）、石砖过梁、雕纹石壁炉台与挑板、深色砖胸墙、铁活板门饰带、石砖压顶与烟囱。
                for (int by = 0; by <= 1; by++)
                {
                    CubeCell(-3, by, 4, stone);
                    CubeCell(0, by, 4, stone);
                }
                for (int bx = -3; bx <= 0; bx++)
                {
                    CubeCell(bx, 2, 4, stone);
                    CubeCell(bx, 3, 4, (bx == -2 || bx == -1) ? carved : stone);
                    SlabCell(bx, 3, 3, false, "stonebrick");
                    SlabCell(bx, 0, 3, false, "stonebrick");
                    SlabCell(bx, 0, 2, false, "stone_andesite_smooth");
                    CubeCell(bx, 4, 4, dark);
                    PanelZ(bx, 4, 4.0, "iron_trapdoor", true);
                    CubeCell(bx, 5, 4, stone);
                }

                // 两格宽石烟囱，烟囱喉部深色砖、石砖身、石砖台阶式压顶。
                for (int bx = -2; bx <= -1; bx++)
                {
                    CubeCell(bx, 6, 4, dark);
                    CubeCell(bx, 7, 4, stone);
                    SlabCell(bx, 8, 4, false, "stonebrick");
                }

                // 炉膛地面抬高半格石砖台阶，两格篝火坐在其上；原木与炭床高过炉前石台可露出来。
                for (int bx = -2; bx <= -1; bx++)
                {
                    SlabCell(bx, 0, 4, false, "stonebrick");
                }
                BuildCampfire(-2, 0, 4, 0.5);
                BuildCampfire(-1, 0, 4, 0.5);

                AddLight(PreviewLightPreset.Fireplace, new Point3D(-1.0, 0.75, 4.30));
            }

            private void BuildWindowWall()
            {
                // 右窗（bz=2）下的石质窗台板与盆栽雏菊；左窗下方为沙发靠背。
                SlabCell(-5, 1, 2, false, "planks_oak");
                BuildFlowerPot(-4.5, 1.5, 2.5, "flower_oxeye_daisy", false);
            }

            private void BuildSofa()
            {
                // 沿窗墙 4 格长沙发：金合欢木板基座与靠背/扶手台阶板，青绿鬼木活板门坐垫。
                B(-5, -3, 0, 1, -2, 2, Texture("planks_acacia"));
                for (int bz = -2; bz <= 1; bz++)
                {
                    SlabCell(-5, 1, bz, false, "planks_acacia");
                }
                SlabCell(-4, 1, -2, false, "planks_acacia");
                SlabCell(-4, 1, 1, false, "planks_acacia");
                TrapdoorHorizontal(-4, 1, -1, true, "huge_fungus/warped_trapdoor");
                TrapdoorHorizontal(-4, 1, 0, true, "huge_fungus/warped_trapdoor");
            }

            private void BuildSofaCornerProps()
            {
                BuildDecoratedPot(-4.5, 0.0, 2.5);
                BuildBarrel(-5, 0, 3);
            }

            private void BuildCoffeeTable()
            {
                // 2×1 橡木矮桌：整格木板桌身 + 水平闭合的橡木活板门桌面，放三支白蜡烛与小空花盆。
                B(-3, -1, 0, 1, 0, 1, Texture("planks_oak"));
                TrapdoorHorizontal(-3, 1, 0, true, "trapdoor");
                TrapdoorHorizontal(-2, 1, 0, true, "trapdoor");
                AddCandleCluster(-2.6, 1.0 + 3.0 / 16.0, 0.45,
                    [(-0.09, -0.06, 6), (0.10, -0.07, 5), (0.01, 0.11, 4)]);
                AddCandleLight(-2.6, 1.62, 0.45);
                BuildFlowerPot(-1.5, 1.0 + 3.0 / 16.0, 0.5, null, false);
            }

            private void BuildLeftFrontFurniture()
            {
                DxMaterial planks = Texture("planks_oak");
                // 左前 2×1 工作桌：木板桌身 + 橡木活板门桌面。
                B(3, 5, 0, 1, -2, -1, planks);
                TrapdoorHorizontal(3, 1, -2, true, "trapdoor");
                TrapdoorHorizontal(4, 1, -2, true, "trapdoor");

                // 左前 1×1 蜡烛小桌 + 三支白蜡烛。
                B(2, 3, 0, 1, -5, -4, planks);
                TrapdoorHorizontal(2, 1, -5, true, "trapdoor");
                AddCandleCluster(2.5, 1.0 + 3.0 / 16.0, -4.5,
                    [(-0.07, 0.08, 5), (0.09, 0.05, 6), (-0.02, -0.08, 4)]);
                AddCandleLight(2.5, 1.62, -4.5);

                // 地面前排装饰陶罐与木桶。
                BuildDecoratedPot(0.5, 0.0, -4.5);
                BuildBarrel(3, 0, -5);
            }

            private void BuildHayStack()
            {
                DxMaterial haySide = Face("hay_block_side");
                DxMaterial hayTop = Face("hay_block_top");
                // 右前两级干草块台阶（各 2 格宽，逐级升高），侧面钉橡木活板门格栅。
                for (int step = 0; step < 2; step++)
                {
                    int bz = -5 + step;
                    for (int bx = -4; bx <= -3; bx++)
                    {
                        for (int by = 0; by <= step; by++)
                        {
                            CubeCell(bx, by, bz, haySide, hayTop, hayTop);
                        }
                    }
                }
                PanelX(-2.0, 0, -5, "trapdoor", true);
                PanelX(-2.0, 0, -4, "trapdoor", true);
                PanelX(-2.0, 1, -4, "trapdoor", true);
                PanelZ(-4, 0, -5.0, "trapdoor", true);
                PanelZ(-3, 0, -5.0, "trapdoor", true);
            }

            private void BuildCornerLantern()
            {
                // 后墙转角深色原木托座下方悬挂原版灯笼。
                CubeCell(-5, 4, 4, Face("stripped_dark_oak_log"));
                BuildLanternHanging(-4.5, 4.0, 4.5);
            }

            private void BuildBarrel(int bx, int by, int bz)
            {
                CubeCell(bx, by, bz, Face("barrel_side"), Face("barrel_top"), Face("barrel_bottom"));
            }

            private void BuildDecoratedPot(double cx, double baseY, double cz)
            {
                const double half = 7.0 / 16.0;
                DxMaterial side = Crop("decorated_pot_side", 1.0 / 16.0, 0, 15.0 / 16.0, 1);
                DxMaterial capTop = Crop("decorated_pot_base", 14.0 / 32.0, 12.0 / 32.0, 28.0 / 32.0, 26.0 / 32.0);
                DxMaterial capBottom = Crop("decorated_pot_base", 0, 12.0 / 32.0, 14.0 / 32.0, 26.0 / 32.0);
                DxMaterial mouth = Crop("decorated_pot_base", 10.0 / 32.0, 2.0 / 32.0, 14.0 / 32.0, 6.0 / 32.0);
                Box6(cx - half, cx + half, baseY, baseY + 1.0, cz - half, cz + half,
                    side, side, side, side, capTop, capBottom);
                AddTopQuad(cx - 4.0 / 16.0, cx + 4.0 / 16.0, cz - 4.0 / 16.0, cz + 4.0 / 16.0, baseY + 1.003, mouth, 0);
            }

            private void BuildCampfire(int bx, int by, int bz, double lift = 0.0)
            {
                double x0 = bx, x1 = bx + 1, y0 = by + lift, z0 = bz, z1 = bz + 1;
                // 木柴：点亮换 campfire_log_lit（炭火余烬），熄灭换回 campfire_log 并压暗；不再铺 1×1 的方形余烬顶板。
                DxMaterial litSide = Crop("campfire_log_lit", 0, 0, 1, 4.0 / 64.0, live: true);
                DxMaterial litEnd = Crop("campfire_log_lit", 0, 4.0 / 64.0, 4.0 / 16.0, 8.0 / 64.0, live: true);
                DxMaterial litTop = Crop("campfire_log_lit", 0, 8.0 / 64.0, 1, 16.0 / 64.0, live: true);
                DxMaterial darkSide = Crop("campfire_log", 0, 0, 1, 4.0 / 16.0, live: true);
                DxMaterial darkEnd = Crop("campfire_log", 0, 4.0 / 16.0, 4.0 / 16.0, 8.0 / 16.0, live: true);
                LiveSlot sideSlot = GetCustomGlowSlot("campfire-log-side", litSide, CreateUnlitGlowMaterial(darkSide), PreviewLightKind.Fireplace);
                LiveSlot endSlot = GetCustomGlowSlot("campfire-log-end", litEnd, CreateUnlitGlowMaterial(darkEnd), PreviewLightKind.Fireplace);
                LiveSlot topSlot = GetCustomGlowSlot("campfire-log-top", litTop, CreateUnlitGlowMaterial(darkSide), PreviewLightKind.Fireplace);

                // 交叉原木（2 根沿 X、2 根沿 Z，Z 向略高 1 像素避免共面重叠）：长侧面取木纹条、端面取年轮小块、顶面点亮时露出余烬条。
                for (int i = 0; i < 2; i++)
                {
                    double off = (i == 0 ? 2.0 : 10.0) / 16.0;
                    AddBoxFacesToSlots(x0, x1, y0, y0 + 4.0 / 16.0, z0 + off, z0 + off + 4.0 / 16.0,
                        endSlot, endSlot, sideSlot, sideSlot, topSlot, topSlot);
                    AddBoxFacesToSlots(x0 + off, x0 + off + 4.0 / 16.0, y0 + 1.0 / 16.0, y0 + 5.0 / 16.0, z0, z1,
                        sideSlot, sideSlot, endSlot, endSlot, topSlot, topSlot);
                }

                // 交叉火焰片：改用原版 campfire.png 第 0 帧的真实火焰轮廓（静态单帧），按 alpha 裁成不透明几何。
                DxMaterial fire = Crop("campfire", 0, 0, 1, 16.0 / 128.0, cutout: true, light: PreviewLightKind.Fireplace);
                double cx = bx + 0.5, cz = bz + 0.5;
                double fw = 7.0 / 16.0;
                double fy0 = y0 + 4.0 / 16.0;
                double fy1 = y0 + 14.0 / 16.0;
                AddSpriteQuads(fire, "campfire", 0, 0, 16, 16,
                    new Point3D(cx - fw, fy1, cz), new Point3D(cx + fw, fy1, cz),
                    new Point3D(cx - fw, fy0, cz), new Point3D(cx + fw, fy0, cz));
                AddSpriteQuads(fire, "campfire", 0, 0, 16, 16,
                    new Point3D(cx, fy1, cz + fw), new Point3D(cx, fy1, cz - fw),
                    new Point3D(cx, fy0, cz + fw), new Point3D(cx, fy0, cz - fw));
            }

            private void AddCandleCluster(double cx, double baseY, double cz, (double Dx, double Dz, int HeightPx)[] candles)
            {
                const double half = 1.0 / 16.0;
                // 烛身/烛帽亮灭两套材质：点亮用 white_candle_lit（顶部几行是暖黄烛泪），熄灭切回 white_candle 并压暗。
                DxMaterial litBody = Crop("candles/white_candle_lit", 0, 6.0 / 16.0, 2.0 / 16.0, 1, live: true);
                DxMaterial litCap = Crop("candles/white_candle_lit", 0, 6.0 / 16.0, 2.0 / 16.0, 10.0 / 16.0, live: true);
                DxMaterial darkBody = Crop("candles/white_candle", 0, 6.0 / 16.0, 2.0 / 16.0, 1, live: true);
                DxMaterial darkCap = Crop("candles/white_candle", 0, 6.0 / 16.0, 2.0 / 16.0, 10.0 / 16.0, live: true);
                LiveSlot bodySlot = GetCustomGlowSlot("candle-body", litBody, CreateUnlitGlowMaterial(darkBody), PreviewLightKind.Candle);
                LiveSlot capSlot = GetCustomGlowSlot("candle-cap", litCap, CreateUnlitGlowMaterial(darkCap), PreviewLightKind.Candle);
                // 火苗：campfire.png 第 0 帧的真实火焰轮廓缩到 4×4 像素（纵向压低，贴合烛身比例），alpha 裁成小片不透明几何。
                DxMaterial flame = Crop("campfire", 0, 0, 1, 16.0 / 128.0, cutout: true, light: PreviewLightKind.Candle);
                const double flameHalf = 2.0 / 16.0;
                const double flameHeight = 4.0 / 16.0;
                foreach ((double dx, double dz, int heightPx) in candles)
                {
                    double x = cx + dx;
                    double z = cz + dz;
                    double h = heightPx / 16.0;
                    AddBoxFacesToSlots(x - half, x + half, baseY, baseY + h, z - half, z + half,
                        bodySlot, bodySlot, bodySlot, bodySlot, capSlot, capSlot);

                    double fy0 = baseY + h;
                    double fy1 = fy0 + flameHeight;
                    AddSpriteQuads(flame, "campfire", 0, 0, 16, 16,
                        new Point3D(x - flameHalf, fy1, z), new Point3D(x + flameHalf, fy1, z),
                        new Point3D(x - flameHalf, fy0, z), new Point3D(x + flameHalf, fy0, z));
                    AddSpriteQuads(flame, "campfire", 0, 0, 16, 16,
                        new Point3D(x, fy1, z + flameHalf), new Point3D(x, fy1, z - flameHalf),
                        new Point3D(x, fy0, z + flameHalf), new Point3D(x, fy0, z - flameHalf));
                }
            }

            private void AddCandleLight(double x, double y, double z)
            {
                Point3D pos = new(x, y, z);
                AddLight(PreviewLightPreset.Candle, pos);
            }

            private void BuildFlowerPot(double cx, double baseY, double cz, string plantTexture, bool bush)
            {
                const double half = 3.0 / 16.0;
                double x0 = cx - half, x1 = cx + half;
                double z0 = cz - half, z1 = cz + half;
                double top = baseY + 6.0 / 16.0;
                // 锅身：flower_pot.png 的 x=5..11、y=10..16 实心 6×6 像素块，四个侧面按原比例贴；顶面不再复用锅身图。
                DxMaterial body = Crop("flower_pot", 5.0 / 16.0, 10.0 / 16.0, 11.0 / 16.0, 1);
                Point p00 = new(0, 0), p10 = new(1, 0), p11 = new(1, 1), p01 = new(0, 1);
                AddQuad(new Point3D(x1, baseY, z1), new Point3D(x1, baseY, z0), new Point3D(x1, top, z0), new Point3D(x1, top, z1), p01, p11, p10, p00, body);
                AddQuad(new Point3D(x0, baseY, z0), new Point3D(x0, baseY, z1), new Point3D(x0, top, z1), new Point3D(x0, top, z0), p01, p11, p10, p00, body);
                AddQuad(new Point3D(x1, baseY, z0), new Point3D(x0, baseY, z0), new Point3D(x0, top, z0), new Point3D(x1, top, z0), p01, p11, p10, p00, body);
                AddQuad(new Point3D(x0, baseY, z1), new Point3D(x1, baseY, z1), new Point3D(x1, top, z1), new Point3D(x0, top, z1), p01, p11, p10, p00, body);

                // 内腔填芯：口沿中间 4×4 的孔下面是暗色陶土内底（比口沿低 1 像素），不再透出背景或地面。
                const double inset = 1.0 / 16.0;
                DxMaterial inner = Solid(Color.FromRgb(0x3A, 0x24, 0x1A));
                Box6(x0 + inset, x1 - inset, top - 4.0 / 16.0, top - 1.0 / 16.0, z0 + inset, z1 - inset,
                    inner, inner, inner, inner, inner, inner);

                // 口沿：flower_pot.png 的 x=5..11、y=5..11 原版空心环（1 像素外沿 + 4×4 孔），按 alpha 裁成不透明几何走实时抠图材质。
                DxMaterial rim = Crop("flower_pot", 5.0 / 16.0, 5.0 / 16.0, 11.0 / 16.0, 11.0 / 16.0, cutout: true);
                AddSpriteQuads(rim, "flower_pot", 5, 5, 11, 11,
                    new Point3D(x0, top, z0), new Point3D(x1, top, z0),
                    new Point3D(x0, top, z1), new Point3D(x1, top, z1));

                if (plantTexture is null)
                {
                    return;
                }
                PixelBuffer plantPixels = GetPixels(plantTexture);
                if (plantPixels is null)
                {
                    return;
                }
                int bx0 = plantPixels.Width, by0 = plantPixels.Height, bx1 = 0, by1 = 0;
                for (int py = 0; py < plantPixels.Height; py++)
                {
                    for (int px = 0; px < plantPixels.Width; px++)
                    {
                        if (plantPixels.Pixels[(py * plantPixels.Width + px) * 4 + 3] == 0)
                        {
                            continue;
                        }
                        bx0 = Math.Min(bx0, px);
                        by0 = Math.Min(by0, py);
                        bx1 = Math.Max(bx1, px + 1);
                        by1 = Math.Max(by1, py + 1);
                    }
                }
                if (bx1 <= bx0 || by1 <= by0)
                {
                    return;
                }
                // 植物纹素 1 像素 = 1/16 格：按各自不透明包围盒的宽高与中心等比放到盆口上方，底部对齐盆口。
                double texW = plantPixels.Width;
                double texH = plantPixels.Height;
                DxMaterial plant = Crop(plantTexture, bx0 / texW, by0 / texH, bx1 / texW, by1 / texH, cutout: true);
                double centerPx = (bx0 + bx1) / 2.0;
                double left = cx + (bx0 - centerPx) / 16.0;
                double right = cx + (bx1 - centerPx) / 16.0;
                double bottom = top;
                double high = top + (by1 - by0) / 16.0;
                double near = cz + (bx0 - centerPx) / 16.0;
                double far = cz + (bx1 - centerPx) / 16.0;
                AddSpriteQuads(plant, plantTexture, bx0, by0, bx1, by1,
                    new Point3D(left, high, cz), new Point3D(right, high, cz),
                    new Point3D(left, bottom, cz), new Point3D(right, bottom, cz));
                AddSpriteQuads(plant, plantTexture, bx0, by0, bx1, by1,
                    new Point3D(cx, high, near), new Point3D(cx, high, far),
                    new Point3D(cx, bottom, near), new Point3D(cx, bottom, far));
            }

            private void BuildLanternStanding(double cx, double baseY, double cz)
            {
                const double half = 3.0 / 16.0;
                DxMaterial glass = Crop("lantern", 0, 3.0 / 48.0, 6.0 / 16.0, 8.0 / 48.0, emissive: true, light: PreviewLightKind.Lantern);
                DxMaterial dark = Crop("lantern", 0, 8.0 / 48.0, 6.0 / 16.0, 15.0 / 48.0);
                DxMaterial cap = Crop("lantern", 0, 2.0 / 48.0, 6.0 / 16.0, 4.0 / 48.0);
                Box6(cx - half, cx + half, baseY, baseY + 3.0 / 16.0, cz - half, cz + half, dark, dark, dark, dark, dark, dark);
                Box6(cx - half, cx + half, baseY + 3.0 / 16.0, baseY + 8.0 / 16.0, cz - half, cz + half, glass, glass, glass, glass, cap, dark);
                Box6(cx - half, cx + half, baseY + 8.0 / 16.0, baseY + 10.0 / 16.0, cz - half, cz + half, cap, cap, cap, cap, cap, cap);
                Box6(cx - 1.0 / 16.0, cx + 1.0 / 16.0, baseY + 10.0 / 16.0, baseY + 12.0 / 16.0, cz - 1.0 / 16.0, cz + 1.0 / 16.0, dark, dark, dark, dark, dark, dark);
                Point3D pos = new(cx, baseY + 5.5 / 16.0, cz);
                AddLight(PreviewLightPreset.Lantern, pos);
            }

            private void BuildLanternHanging(double cx, double topY, double cz)
            {
                const double half = 3.0 / 16.0;
                const double q = 1.0 / 16.0;
                DxMaterial glass = Crop("lantern", 0, 3.0 / 48.0, 6.0 / 16.0, 8.0 / 48.0, emissive: true, light: PreviewLightKind.Lantern);
                DxMaterial dark = Crop("lantern", 0, 8.0 / 48.0, 6.0 / 16.0, 15.0 / 48.0);
                DxMaterial cap = Crop("lantern", 0, 2.0 / 48.0, 6.0 / 16.0, 4.0 / 48.0);
                Box6(cx - q, cx + q, topY - 4.0 / 16.0, topY, cz - q, cz + q, dark, dark, dark, dark, dark, dark);
                Box6(cx - half, cx + half, topY - 6.0 / 16.0, topY - 4.0 / 16.0, cz - half, cz + half, cap, cap, cap, cap, cap, cap);
                Box6(cx - half, cx + half, topY - 11.0 / 16.0, topY - 6.0 / 16.0, cz - half, cz + half, glass, glass, glass, glass, cap, dark);
                Box6(cx - half, cx + half, topY - 14.0 / 16.0, topY - 11.0 / 16.0, cz - half, cz + half, dark, dark, dark, dark, dark, dark);
                Point3D pos = new(cx, topY - 8.5 / 16.0, cz);
                AddLight(PreviewLightPreset.Lantern, pos);
            }

            private void BuildWallTorch(bool onZWall, double across, double wallCoord, double mountY)
            {
                const double half = 1.0 / 16.0;
                double c = Math.Cos(Math.PI / 8.0);
                double s = Math.Sin(Math.PI / 8.0);
                Point3D wallPoint = onZWall ? new Point3D(across, mountY, wallCoord) : new Point3D(wallCoord, mountY, across);
                Vector3D axis = onZWall ? new Vector3D(0, c, -s) : new Vector3D(s, c, 0);
                Vector3D sideDir = onZWall ? new Vector3D(1, 0, 0) : new Vector3D(0, 0, 1);
                DxMaterial stick = Crop("torch_on", 7.0 / 16.0, 8.0 / 16.0, 9.0 / 16.0, 1);
                DxMaterial flame = Crop("torch_on", 7.0 / 16.0, 6.0 / 16.0, 9.0 / 16.0, 8.0 / 16.0, emissive: true, light: PreviewLightKind.Torch);
                AddOrientedPrism(wallPoint + axis * (-2.0 / 16.0), axis, sideDir, half, 8.0 / 16.0, stick);
                AddOrientedPrism(wallPoint + axis * (6.0 / 16.0), axis, sideDir, half, 2.0 / 16.0, flame);
                Point3D lightPos = wallPoint + axis * (7.0 / 16.0);
                AddLight(PreviewLightPreset.Torch, lightPos);
            }
        }
    }
}
