using System.Windows;
using System.Windows.Media.Media3D;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;

namespace CBHK.Model.Preview
{
    public sealed partial class PreviewStage
    {
        private sealed partial class Builder
        {
            private void BuildRoom()
            {
                DxMaterial floor = Texture("planks_oak");
                DxMaterial rim = Texture("planks_spruce");
                DxMaterial darkLog = Texture("stripped_dark_oak_log");
                DxMaterial stone = Texture("stonebrick");
                DxMaterial cobble = Texture("cobblestone");
                DxMaterial shelfTop = Texture("planks_oak");

                // 12×12 方块网格（1 格 = 1 方块 = 16 像素）：内室 x[-5,5]、z[-5,5]，后墙 z[5,6]，窗墙 x[-6,-5]。
                // 地毯为与地板齐平的釉陶瓦嵌块，先铺周围地板，再补 6×6 地毯方块顶面。
                B(-5, 5, -1, 0, 2, 5, floor);
                B(-5, 5, -1, 0, -5, -4, floor);
                B(-5, -2, -1, 0, -4, 2, floor);
                B(4, 5, -1, 0, -4, 2, floor);
                B(5, 6, -1, 0, -5, 5, rim);
                B(-6, 6, -1, 0, -6, -5, rim);
                B(-6, -5, -1, 0, -5, 5, floor);
                B(-6, 6, -1, 0, 5, 6, floor);
                BuildRug();

                // 后墙（z=5..6，朝 -Z）：两端深色原木柱，圆石墙裙，火膛后壁圆石，暖色橡木板墙身，深色檐口梁。
                B(-6, -5, 0, 6, 5, 6, darkLog);
                B(5, 6, 0, 6, 5, 6, darkLog);
                B(-5, -2, 0, 1, 5, 6, stone);
                B(-2, 0, 0, 2, 5, 6, cobble);
                B(0, 5, 0, 1, 5, 6, stone);
                B(-5, -2, 1, 5, 5, 6, shelfTop);
                B(0, 5, 1, 5, 5, 6, shelfTop);
                B(-5, 5, 5, 6, 5, 6, rim);

                // 窗墙（x=-6..-5，朝 +X）：深色原木端柱、石砖墙裙、釉陶瓦与发光窗格嵌块、木板收边、檐口梁。
                B(-6, -5, 0, 6, -5, -4, darkLog);
                B(-6, -5, 0, 1, -4, 5, stone);
                DxMaterial orange = Face("glazed_terracotta_orange");
                DxMaterial cyan = Face("glazed_terracotta_cyan");
                DxMaterial yellow = Face("glazed_terracotta_yellow");
                DxMaterial winSide = Face("ochre_froglight_side", emissive: true);
                DxMaterial winCap = Face("ochre_froglight_top", emissive: true);
                for (int by = 1; by <= 3; by++)
                {
                    for (int bz = -4; bz <= 4; bz++)
                    {
                        if (bz == -2 || bz == 2)
                        {
                            CubeCell(-6, by, bz, winSide, winCap, winCap);
                            continue;
                        }
                        bool orangeColumn = bz == -4 || bz == 0 || bz == 1 || bz == 4;
                        if (orangeColumn)
                        {
                            CubeCell(-6, by, bz, orange);
                        }
                        else if (bz == -3 || bz == -1 || bz == 3)
                        {
                            CubeCell(-6, by, bz, by == 2 ? yellow : cyan);
                        }
                    }
                }
                for (int bz = -3; bz <= -1; bz++)
                {
                    CubeCell(-6, 4, bz, cyan);
                }
                CubeCell(-6, 4, 2, cyan);
                CubeCell(-6, 4, 3, cyan);
                B(-6, -5, 4, 5, -4, -3, shelfTop);
                B(-6, -5, 4, 5, 4, 5, shelfTop);
                B(-6, -5, 5, 6, -5, 5, rim);

                // 窗墙檐口挑板（贴檐口梁上半部向内挑出 1 格、厚 8/16）。
                for (int bz = -5; bz <= 4; bz++)
                {
                    SlabCell(-5, 5, bz, true, "planks_spruce");
                }

                // 后墙檐口挑板与烟囱两侧空位。
                SlabCell(-5, 5, 4, true, "planks_spruce");
            }

            private void BuildRug()
            {
                for (int iz = 0; iz < 6; iz++)
                {
                    for (int ix = 0; ix < 6; ix++)
                    {
                        int bx = -2 + ix;
                        int bz = -4 + iz;
                        bool border = ix == 0 || ix == 5 || iz == 0 || iz == 5;
                        DxMaterial tile = Face(border ? "glazed_terracotta_black" : "glazed_terracotta_red");
                        int rot = border ? ((ix + iz) & 1) * 2 : (ix < 2 ? (iz < 2 ? 0 : 1) : (iz < 2 ? 3 : 2));
                        AddTopQuad(bx, bx + 1, bz, bz + 1, 0.0, tile, rot);
                    }
                }
            }

            private void CubeCell(int bx, int by, int bz, DxMaterial side, DxMaterial top = null, DxMaterial bottom = null)
            {
                solids.Add((new Point3D(bx, by, bz), new Point3D(bx + 1, by + 1, bz + 1)));
                Box6(bx, bx + 1, by, by + 1, bz, bz + 1, side, side, side, side, top ?? side, bottom ?? side);
            }

            private void SlabCell(int bx, int by, int bz, bool top, string texture)
            {
                double y0 = by + (top ? 0.5 : 0.0);
                double y1 = by + (top ? 1.0 : 0.5);
                DxMaterial side = Crop(texture, 0, top ? 0.0 : 0.5, 1, top ? 0.5 : 1.0);
                DxMaterial cap = Face(texture);
                Box6(bx, bx + 1, y0, y1, bz, bz + 1, side, side, side, side, cap, cap);
            }

            private void PanelZ(int bx, int by, double wallZ, string texture, bool towardNegativeZ)
            {
                double z0 = towardNegativeZ ? wallZ - 3.0 / 16.0 : wallZ;
                double z1 = towardNegativeZ ? wallZ : wallZ + 3.0 / 16.0;
                DxMaterial face = Face(texture);
                DxMaterial edgeX = Crop(texture, 0, 0, 3.0 / 16.0, 1);
                DxMaterial edgeY = Crop(texture, 0, 0, 1, 3.0 / 16.0);
                Box6(bx, bx + 1, by, by + 1, z0, z1, edgeX, edgeX, face, face, edgeY, edgeY);
            }

            private void PanelX(double wallX, int by, int bz, string texture, bool towardPositiveX)
            {
                double x0 = towardPositiveX ? wallX : wallX - 3.0 / 16.0;
                double x1 = towardPositiveX ? wallX + 3.0 / 16.0 : wallX;
                DxMaterial face = Face(texture);
                DxMaterial edge = Crop(texture, 0, 0, 3.0 / 16.0, 1);
                Box6(x0, x1, by, by + 1, bz, bz + 1, face, face, edge, edge, edge, edge);
            }

            private void TrapdoorHorizontal(int bx, int by, int bz, bool bottomHalf, string texture)
            {
                double y0 = by + (bottomHalf ? 0 : 13.0 / 16.0);
                double y1 = by + (bottomHalf ? 3.0 / 16.0 : 1);
                DxMaterial face = Face(texture);
                DxMaterial edge = Crop(texture, 0, 0, 1, 3.0 / 16.0);
                Box6(bx, bx + 1, y0, y1, bz, bz + 1, edge, edge, edge, edge, face, face);
            }

            private void AddTopQuad(double x0, double x1, double z0, double z1, double y, DxMaterial material, int rotation)
            {
                Point3D p0 = new(x0, y, z1), p1 = new(x1, y, z1), p2 = new(x1, y, z0), p3 = new(x0, y, z0);
                Point[] c = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];
                int r = ((rotation % 4) + 4) % 4;
                AddQuad(p0, p1, p2, p3, c[r], c[(r + 1) % 4], c[(r + 2) % 4], c[(r + 3) % 4], material);
            }
        }
    }
}
