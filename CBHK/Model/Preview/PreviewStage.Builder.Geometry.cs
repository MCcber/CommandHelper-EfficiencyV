using System;
using System.Collections.Generic;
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
            private readonly record struct BoxCorner(int X, int Y, int Z);

            private readonly record struct BoxQuadTemplate(
                BoxFace Face,
                BoxCorner P0,
                BoxCorner P1,
                BoxCorner P2,
                BoxCorner P3,
                int UAxis,
                int VAxis,
                bool TopPattern);

            private readonly record struct BoxQuad(
                BoxFace Face,
                Point3D P0,
                Point3D P1,
                Point3D P2,
                Point3D P3,
                Point T0,
                Point T1,
                Point T2,
                Point T3);

            /// <summary>六面盒的顶点顺序与 UV 布局表，顺序固定为东、西、北、南、顶、底；<see cref="BoxQuadTemplate.UAxis"/> / <see cref="BoxQuadTemplate.VAxis"/> 指向 w/h/d 边长，顶底面 UV 反向。</summary>
            private static readonly BoxQuadTemplate[] BoxFaceTemplates =
            [
                new(BoxFace.East, new BoxCorner(1, 0, 1), new BoxCorner(1, 0, 0), new BoxCorner(1, 1, 0), new BoxCorner(1, 1, 1), 2, 1, false),
                new(BoxFace.West, new BoxCorner(0, 0, 0), new BoxCorner(0, 0, 1), new BoxCorner(0, 1, 1), new BoxCorner(0, 1, 0), 2, 1, false),
                new(BoxFace.North, new BoxCorner(1, 0, 0), new BoxCorner(0, 0, 0), new BoxCorner(0, 1, 0), new BoxCorner(1, 1, 0), 0, 1, false),
                new(BoxFace.South, new BoxCorner(0, 0, 1), new BoxCorner(1, 0, 1), new BoxCorner(1, 1, 1), new BoxCorner(0, 1, 1), 0, 1, false),
                new(BoxFace.Top, new BoxCorner(0, 1, 1), new BoxCorner(1, 1, 1), new BoxCorner(1, 1, 0), new BoxCorner(0, 1, 0), 0, 2, true),
                new(BoxFace.Bottom, new BoxCorner(0, 0, 0), new BoxCorner(1, 0, 0), new BoxCorner(1, 0, 1), new BoxCorner(0, 0, 1), 0, 2, true),
            ];

            private void B(double x0, double x1, double y0, double y1, double z0, double z1, DxMaterial all, params (BoxFace Face, DxMaterial DxMaterial)[] overrides)
                => AddBox(new Point3D(x0, y0, z0), new Point3D(x1, y1, z1), all, overrides);

            private void NBox(double x0, double x1, double y0, double y1, double z0, double z1, DxMaterial all, params (BoxFace Face, DxMaterial DxMaterial)[] overrides)
                => AddBoxNormalized(new Point3D(x0, y0, z0), new Point3D(x1, y1, z1), all, overrides);

            private void AddBox(Point3D min, Point3D max, DxMaterial all, params (BoxFace Face, DxMaterial DxMaterial)[] overrides)
                => AddBoxFaces(min, max, all, normalized: false, overrides);

            private void AddBoxNormalized(Point3D min, Point3D max, DxMaterial all, params (BoxFace Face, DxMaterial DxMaterial)[] overrides)
                => AddBoxFaces(min, max, all, normalized: true, overrides);

            private void AddBoxFaces(Point3D min, Point3D max, DxMaterial all, bool normalized, (BoxFace Face, DxMaterial DxMaterial)[] overrides)
            {
                solids.Add((min, max));
                double x0 = min.X, y0 = min.Y, z0 = min.Z;
                double x1 = max.X, y1 = max.Y, z1 = max.Z;
                foreach (BoxQuadTemplate template in BoxFaceTemplates)
                {
                    BoxQuad quad = CreateBoxQuad(template, x0, x1, y0, y1, z0, z1, normalized);
                    AddQuad(quad.P0, quad.P1, quad.P2, quad.P3, quad.T0, quad.T1, quad.T2, quad.T3,
                        Pick(all, overrides, template.Face));
                }
            }

            private static DxMaterial Pick(DxMaterial fallback, (BoxFace Face, DxMaterial DxMaterial)[] overrides, BoxFace face)
            {
                foreach ((BoxFace key, DxMaterial material) in overrides)
                {
                    if (key == face && material is not null)
                    {
                        return material;
                    }
                }
                return fallback;
            }

            private void Box6(double x0, double x1, double y0, double y1, double z0, double z1,
                DxMaterial east, DxMaterial west, DxMaterial north, DxMaterial south, DxMaterial top, DxMaterial bottom)
            {
                foreach (BoxQuadTemplate template in BoxFaceTemplates)
                {
                    BoxQuad quad = CreateBoxQuad(template, x0, x1, y0, y1, z0, z1, normalized: true);
                    AddQuad(quad.P0, quad.P1, quad.P2, quad.P3, quad.T0, quad.T1, quad.T2, quad.T3,
                        PickBoxMaterial(template.Face, east, west, north, south, top, bottom));
                }
            }

            private static DxMaterial PickBoxMaterial(BoxFace face,
                DxMaterial east, DxMaterial west, DxMaterial north, DxMaterial south, DxMaterial top, DxMaterial bottom)
            {
                switch (face)
                {
                    case BoxFace.East:
                        return east;
                    case BoxFace.West:
                        return west;
                    case BoxFace.North:
                        return north;
                    case BoxFace.South:
                        return south;
                    case BoxFace.Top:
                        return top;
                    case BoxFace.Bottom:
                        return bottom;
                    default:
                        return bottom;
                }
            }

            private static BoxQuad CreateBoxQuad(BoxQuadTemplate template,
                double x0, double x1, double y0, double y1, double z0, double z1, bool normalized)
            {
                double w = x1 - x0;
                double h = y1 - y0;
                double d = z1 - z0;
                double uLength = AxisLength(template.UAxis, w, h, d);
                double vLength = AxisLength(template.VAxis, w, h, d);

                // 平铺：UV 用方块单位；归一化：所有面 UV 落在 0..1。
                Point Uv(double u, double v)
                {
                    return normalized ? new Point(u / uLength, v / vLength) : new Point(u, v);
                }

                Point t0;
                Point t1;
                Point t2;
                Point t3;
                if (template.TopPattern)
                {
                    t0 = Uv(0, 0);
                    t1 = Uv(uLength, 0);
                    t2 = Uv(uLength, vLength);
                    t3 = Uv(0, vLength);
                }
                else
                {
                    t0 = Uv(0, vLength);
                    t1 = Uv(uLength, vLength);
                    t2 = Uv(uLength, 0);
                    t3 = Uv(0, 0);
                }
                return new BoxQuad(
                    template.Face,
                    BoxPoint(template.P0, x0, x1, y0, y1, z0, z1),
                    BoxPoint(template.P1, x0, x1, y0, y1, z0, z1),
                    BoxPoint(template.P2, x0, x1, y0, y1, z0, z1),
                    BoxPoint(template.P3, x0, x1, y0, y1, z0, z1),
                    t0,
                    t1,
                    t2,
                    t3);
            }

            private static Point3D BoxPoint(BoxCorner corner, double x0, double x1, double y0, double y1, double z0, double z1)
            {
                return new Point3D(
                    corner.X == 1 ? x1 : x0,
                    corner.Y == 1 ? y1 : y0,
                    corner.Z == 1 ? z1 : z0);
            }

            private static double AxisLength(int axis, double w, double h, double d)
            {
                if (axis == 0)
                {
                    return w;
                }
                if (axis == 1)
                {
                    return h;
                }
                return d;
            }

            private void AddOrientedPrism(Point3D start, Vector3D axis, Vector3D side, double half, double length, DxMaterial material)
            {
                Vector3D u = axis;
                u.Normalize();
                Vector3D a = side;
                a.Normalize();
                Vector3D b = Vector3D.CrossProduct(u, a);
                b.Normalize();
                Point3D end = start + u * length;
                Point3D S(double sa, double sb) => start + a * (sa * half) + b * (sb * half);
                Point3D E(double sa, double sb) => end + a * (sa * half) + b * (sb * half);
                Point c1 = new(0, 1), c2 = new(1, 1), c3 = new(1, 0), c4 = new(0, 0);
                AddQuad(E(-1, -1), E(1, -1), E(1, 1), E(-1, 1), c1, c2, c3, c4, material);
                AddQuad(S(-1, 1), S(1, 1), S(1, -1), S(-1, -1), c1, c2, c3, c4, material);
                AddQuad(S(1, -1), S(1, 1), E(1, 1), E(1, -1), c1, c2, c3, c4, material);
                AddQuad(S(-1, 1), S(-1, -1), E(-1, -1), E(-1, 1), c1, c2, c3, c4, material);
                AddQuad(S(1, 1), S(-1, 1), E(-1, 1), E(1, 1), c1, c2, c3, c4, material);
                AddQuad(S(-1, -1), S(1, -1), E(1, -1), E(-1, -1), c1, c2, c3, c4, material);
            }

            private void AddQuad(Point3D p0, Point3D p1, Point3D p2, Point3D p3,
                Point t0, Point t1, Point t2, Point t3, DxMaterial material)
            {
                IncludeQuadBounds(p0, p1, p2, p3);

                StagePaint paint = paints.TryGetValue(material, out StagePaint known)
                    ? known
                    : new StagePaint(StagePaintMode.Solid, "", 0, 0, 1, 1, Colors.Magenta, false, false);
                // 只有受灯具等级控制的发光面（灯笼玻璃、火焰裁片等）走实时切换槽；
                // 普通面与非发光透明裁片（花盆口沿、盆栽）统一进运行时图集，参与方块光场、AO 与日/夜切换。
                if (paint.Light is not null)
                {
                    LiveSlot slot = GetPaintSlot(material, paint);
                    AddSlotQuad(slot, p0, p1, p2, p3, t0, t1, t2, t3);
                    return;
                }
                Vector3D du = p1 - p0;
                Vector3D dv = p3 - p0;
                Vector3D normal = Vector3D.CrossProduct(du, dv);
                if (normal.LengthSquared < 1e-12)
                {
                    return;
                }
                normal.Normalize();
                if (IsAxisAligned(du, out int axisU, out double lenU) && IsAxisAligned(dv, out int axisV, out double lenV) && axisU != axisV)
                {
                    List<double> aCuts = CutParameters(p0, du, axisU);
                    List<double> bCuts = CutParameters(p0, dv, axisV);
                    for (int i = 0; i + 1 < aCuts.Count; i++)
                    {
                        double a0 = aCuts[i];
                        double a1 = aCuts[i + 1];
                        for (int j = 0; j + 1 < bCuts.Count; j++)
                        {
                            double b0 = bCuts[j];
                            double b1 = bCuts[j + 1];
                            AddPatch(
                                BilinearPoint(p0, p1, p2, p3, a0, b0), BilinearPoint(p0, p1, p2, p3, a1, b0),
                                BilinearPoint(p0, p1, p2, p3, a1, b1), BilinearPoint(p0, p1, p2, p3, a0, b1),
                                BilinearCoord(t0, t1, t2, t3, a0, b0), BilinearCoord(t0, t1, t2, t3, a1, b0),
                                BilinearCoord(t0, t1, t2, t3, a1, b1), BilinearCoord(t0, t1, t2, t3, a0, b1),
                                normal, paint, Math.Abs(lenU) * (a1 - a0), Math.Abs(lenV) * (b1 - b0));
                        }
                    }
                    return;
                }
                AddPatch(p0, p1, p2, p3, t0, t1, t2, t3, normal, paint, du.Length, dv.Length);
            }

            private void AddSlotQuad(LiveSlot slot, Point3D p0, Point3D p1, Point3D p2, Point3D p3,
                Point t0, Point t1, Point t2, Point t3)
            {
                IncludeQuadBounds(p0, p1, p2, p3);
                int b = slot.Positions.Count;
                slot.Positions.Add(p0);
                slot.Positions.Add(p1);
                slot.Positions.Add(p2);
                slot.Positions.Add(p3);
                slot.TextureCoordinates.Add(t0);
                slot.TextureCoordinates.Add(t1);
                slot.TextureCoordinates.Add(t2);
                slot.TextureCoordinates.Add(t3);
                slot.TriangleIndices.Add(b);
                slot.TriangleIndices.Add(b + 1);
                slot.TriangleIndices.Add(b + 2);
                slot.TriangleIndices.Add(b);
                slot.TriangleIndices.Add(b + 2);
                slot.TriangleIndices.Add(b + 3);
            }

            /// <summary>
            /// 按源贴图的不透明像素（alpha&gt;0）生成贴合轮廓的几何：逐行合并连续不透明像素段，每段一块小四边形，
            /// 源像素矩形映射到 topLeft/topRight/bottomLeft/bottomRight 围成的世界平行四边形，UV 相对材质裁片归一化。
            /// 材质的透明区完全不留几何，所以火焰、花盆口沿、植物不会再把透明像素画成不透明矩形。
            /// 受灯具等级控制的发光裁片（篝火火焰、蜡烛火苗）走实时切换槽；其余非发光裁片（花盆口沿、盆栽植株）
            /// 每段生成一张运行时图集 patch，与周围方块共用方块光场、逐顶点平滑光照、AO 与日/夜切换。
            /// </summary>
            private void AddSpriteQuads(DxMaterial material, string texture, int srcX0, int srcY0, int srcX1, int srcY1,
                Point3D topLeft, Point3D topRight, Point3D bottomLeft, Point3D bottomRight)
            {
                StagePaint paint = paints.TryGetValue(material, out StagePaint known)
                    ? known
                    : new StagePaint(StagePaintMode.Solid, "", 0, 0, 1, 1, Colors.Magenta, false, false);
                bool controlledGlow = paint.Light is not null;
                PixelBuffer buffer = GetPixels(texture);
                if (buffer is null)
                {
                    AddQuad(bottomLeft, bottomRight, topRight, topLeft, new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0), material);
                    return;
                }
                LiveSlot slot = controlledGlow ? GetPaintSlot(material, paint) : null;
                double sx0 = Math.Clamp(srcX0, 0, buffer.Width);
                double sy0 = Math.Clamp(srcY0, 0, buffer.Height);
                double sx1 = Math.Clamp(srcX1, 0, buffer.Width);
                double sy1 = Math.Clamp(srcY1, 0, buffer.Height);
                double spanX = Math.Max(1.0, sx1 - sx0);
                double spanY = Math.Max(1.0, sy1 - sy0);
                Vector3D across = topRight - topLeft;
                Vector3D down = bottomLeft - topLeft;
                // 竖直裁片（花草交叉片）双面可见，法线水平翻到朝向房间中心的一侧：
                // 书架上的盆栽背靠后墙/顶板，若法线朝墙，ComputeCornerLight 的采样点会落进实体墙格而几乎收不到灯光。
                double roomCenterX = bounds.X + bounds.SizeX * 0.5;
                double roomCenterZ = bounds.Z + bounds.SizeZ * 0.5;
                Point3D quadCenter = new(
                    (topLeft.X + topRight.X + bottomLeft.X + bottomRight.X) * 0.25,
                    (topLeft.Y + topRight.Y + bottomLeft.Y + bottomRight.Y) * 0.25,
                    (topLeft.Z + topRight.Z + bottomLeft.Z + bottomRight.Z) * 0.25);
                Point3D Map(double px, double py)
                {
                    double u = (px - sx0) / spanX;
                    double v = (py - sy0) / spanY;
                    return new Point3D(topLeft.X + across.X * u + down.X * v, topLeft.Y + across.Y * u + down.Y * v, topLeft.Z + across.Z * u + down.Z * v);
                }
                int xStart = Math.Clamp(srcX0, 0, buffer.Width);
                int xEnd = Math.Clamp(srcX1, 0, buffer.Width);
                int yStart = Math.Clamp(srcY0, 0, buffer.Height);
                int yEnd = Math.Clamp(srcY1, 0, buffer.Height);
                for (int py = yStart; py < yEnd; py++)
                {
                    int px = xStart;
                    while (px < xEnd)
                    {
                        if (buffer.Pixels[(py * buffer.Width + px) * 4 + 3] == 0)
                        {
                            px++;
                            continue;
                        }
                        int runStart = px;
                        while (px < xEnd && buffer.Pixels[(py * buffer.Width + px) * 4 + 3] != 0)
                        {
                            px++;
                        }
                        int runEnd = px;
                        double u0 = (runStart - srcX0) / spanX;
                        double u1 = (runEnd - srcX0) / spanX;
                        double vTop = (py - srcY0) / spanY;
                        double vBottom = (py + 1 - srcY0) / spanY;
                        Point3D p0 = Map(runStart, py + 1);
                        Point3D p1 = Map(runEnd, py + 1);
                        Point3D p2 = Map(runEnd, py);
                        Point3D p3 = Map(runStart, py);
                        Point t0 = new(u0, vBottom);
                        Point t1 = new(u1, vBottom);
                        Point t2 = new(u1, vTop);
                        Point t3 = new(u0, vTop);
                        if (slot is not null)
                        {
                            AddSlotQuad(slot, p0, p1, p2, p3, t0, t1, t2, t3);
                            continue;
                        }
                        Vector3D normal = Vector3D.CrossProduct(p1 - p0, p3 - p0);
                        if (normal.LengthSquared < 1e-12)
                        {
                            continue;
                        }
                        normal.Normalize();
                        if (Math.Abs(normal.Y) < 0.5
                            && normal.X * (roomCenterX - quadCenter.X) + normal.Z * (roomCenterZ - quadCenter.Z) < 0)
                        {
                            normal = -normal;
                        }
                        double widthBlocks = across.Length * (u1 - u0);
                        double heightBlocks = down.Length * (vBottom - vTop);
                        AddPatch(p0, p1, p2, p3, t0, t1, t2, t3, normal, paint, widthBlocks, heightBlocks);
                        IncludeQuadBounds(p0, p1, p2, p3);
                    }
                }
            }

            /// <summary>把一块盒体的六个面直接排进预先分配的实时槽位（蜡烛、木柴这类亮/灭材质成对切换的物体）。</summary>
            private void AddBoxFacesToSlots(double x0, double x1, double y0, double y1, double z0, double z1,
                LiveSlot east, LiveSlot west, LiveSlot north, LiveSlot south, LiveSlot top, LiveSlot bottom)
            {
                foreach (BoxQuadTemplate template in BoxFaceTemplates)
                {
                    BoxQuad quad = CreateBoxQuad(template, x0, x1, y0, y1, z0, z1, normalized: true);
                    LiveSlot slot = PickSlot(template.Face, east, west, north, south, top, bottom);
                    AddSlotQuad(slot, quad.P0, quad.P1, quad.P2, quad.P3, quad.T0, quad.T1, quad.T2, quad.T3);
                }
            }

            private static LiveSlot PickSlot(BoxFace face,
                LiveSlot east, LiveSlot west, LiveSlot north, LiveSlot south, LiveSlot top, LiveSlot bottom)
            {
                switch (face)
                {
                    case BoxFace.East:
                        return east;
                    case BoxFace.West:
                        return west;
                    case BoxFace.North:
                        return north;
                    case BoxFace.South:
                        return south;
                    case BoxFace.Top:
                        return top;
                    case BoxFace.Bottom:
                        return bottom;
                    default:
                        return null;
                }
            }

            private void AddPatch(Point3D p0, Point3D p1, Point3D p2, Point3D p3,
                Point t0, Point t1, Point t2, Point t3, Vector3D normal, StagePaint paint, double widthBlocks, double heightBlocks)
            {
                int width = Math.Max(1, (int)Math.Round(widthBlocks * PixelsPerBlock));
                int height = Math.Max(1, (int)Math.Round(heightBlocks * PixelsPerBlock));
                surfaces.Add(new StageSurface
                {
                    P0 = p0,
                    P1 = p1,
                    P2 = p2,
                    P3 = p3,
                    T0 = t0,
                    T1 = t1,
                    T2 = t2,
                    T3 = t3,
                    Normal = normal,
                    Paint = paint,
                    Width = width,
                    Height = height,
                });
            }

            private static Rect3D QuadBounds(Point3D p0, Point3D p1, Point3D p2, Point3D p3)
            {
                double minX = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X));
                double minY = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
                double minZ = Math.Min(Math.Min(p0.Z, p1.Z), Math.Min(p2.Z, p3.Z));
                double maxX = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
                double maxY = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));
                double maxZ = Math.Max(Math.Max(p0.Z, p1.Z), Math.Max(p2.Z, p3.Z));
                return new Rect3D(minX, minY, minZ, maxX - minX, maxY - minY, maxZ - minZ);
            }

            private void IncludeQuadBounds(Point3D p0, Point3D p1, Point3D p2, Point3D p3)
            {
                bounds.Union(QuadBounds(p0, p1, p2, p3));
            }

            private static double Coordinate(Point3D point, int axis)
                => axis == 0 ? point.X : axis == 1 ? point.Y : point.Z;

            private static double Coordinate(Vector3D vector, int axis)
                => axis == 0 ? vector.X : axis == 1 ? vector.Y : vector.Z;

            private static bool IsAxisAligned(Vector3D vector, out int axis, out double length)
            {
                double ax = Math.Abs(vector.X);
                double ay = Math.Abs(vector.Y);
                double az = Math.Abs(vector.Z);
                axis = 0;
                length = 0;
                if (ax >= ay && ax >= az)
                {
                    if (ay > 1e-6 || az > 1e-6)
                    {
                        return false;
                    }
                    axis = 0;
                    length = vector.X;
                }
                else if (ay >= az)
                {
                    if (ax > 1e-6 || az > 1e-6)
                    {
                        return false;
                    }
                    axis = 1;
                    length = vector.Y;
                }
                else
                {
                    if (ax > 1e-6 || ay > 1e-6)
                    {
                        return false;
                    }
                    axis = 2;
                    length = vector.Z;
                }
                return Math.Abs(length) >= 1.0 - 1e-6;
            }

            /// <summary>沿 du/dv 方向按世界整数方块边界切分参数区间（0..1），返回含 0 与 1 的切点表。</summary>
            private static List<double> CutParameters(Point3D start, Vector3D delta, int axis)
            {
                List<double> cuts = [0.0, 1.0];
                double deltaCoord = Coordinate(delta, axis);
                double c0 = Coordinate(start, axis);
                double c1 = c0 + deltaCoord;
                double lo = Math.Min(c0, c1);
                double hi = Math.Max(c0, c1);
                for (int k = (int)Math.Ceiling(lo + 1e-6); k < hi - 1e-6; k++)
                {
                    double t = (k - c0) / deltaCoord;
                    if (t > 1e-6 && t < 1.0 - 1e-6)
                    {
                        cuts.Add(t);
                    }
                }
                cuts.Sort();
                return cuts;
            }

            private static Point3D BilinearPoint(Point3D p0, Point3D p1, Point3D p2, Point3D p3, double a, double b)
            {
                double ia = 1.0 - a;
                double ib = 1.0 - b;
                double w0 = ia * ib;
                double w1 = a * ib;
                double w2 = a * b;
                double w3 = ia * b;
                return new Point3D(
                    p0.X * w0 + p1.X * w1 + p2.X * w2 + p3.X * w3,
                    p0.Y * w0 + p1.Y * w1 + p2.Y * w2 + p3.Y * w3,
                    p0.Z * w0 + p1.Z * w1 + p2.Z * w2 + p3.Z * w3);
            }

            private static Point BilinearCoord(Point t0, Point t1, Point t2, Point t3, double a, double b)
            {
                double ia = 1.0 - a;
                double ib = 1.0 - b;
                double w0 = ia * ib;
                double w1 = a * ib;
                double w2 = a * b;
                double w3 = ia * b;
                return new Point(
                    t0.X * w0 + t1.X * w1 + t2.X * w2 + t3.X * w3,
                    t0.Y * w0 + t1.Y * w1 + t2.Y * w2 + t3.Y * w3);
            }
        }
    }
}
