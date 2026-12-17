using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CBHK.Utility.Data;
using HelixToolkit.Wpf;

namespace CBHK.Model.Preview
{
    /// <summary>
    /// 按图集的 alpha 把盔甲网格裁开，只给不透明纹素留几何。
    /// <para>
    /// WPF 的三维材质没有 alpha-test：图集里 alpha=0 的纹素照样光栅化、写深度缓冲。
    /// 于是头盔“镂空”的地方看着是透明的，却会把紧挨着它的另一件盔甲或木架挡住。
    /// 这里把每个三角形按纹素网格切碎：只发出完全不透明的纹素块，镂空处干脆没有面。
    /// 与 Minecraft 一样，剩下的面只画正面（不再给背面材质），从镂空看进去能看到后面的部件而不是盔甲内壁。
    /// </para>
    /// </summary>
    public static class ArmorCutout
    {
        /// <summary>alpha 达到这个值的纹素算实体。交进来的图集已由 ArmorTextureLoader.NormalizeAlpha 归成 0 与 255，取中间只是留余量。</summary>
        public const byte OpaqueThreshold = 128;

        #region 方法
        /// <summary>整份网格集合逐骨骼裁切。没有几何的骨骼原样保留。</summary>
        public static GeoMeshSet Cut(GeoMeshSet set, BitmapSource image)
        {
            if (set is null)
            {
                throw new ArgumentNullException(nameof(set));
            }
            if (image is null || set.Bones.IsDefaultOrEmpty)
            {
                return set;
            }

            ImmutableArray<GeoBoneMesh>.Builder bones = ImmutableArray.CreateBuilder<GeoBoneMesh>(set.Bones.Length);
            foreach (GeoBoneMesh bone in set.Bones)
            {
                bones.Add(bone.Geometry is null ? bone : bone with { Geometry = Cut(bone.Geometry, image) });
            }
            return set with { Bones = bones.MoveToImmutable() };
        }

        /// <summary>
        /// 裁一份网格。每个三角形按其贴图坐标的仿射映射落到纹素网格上：
        /// 纹素中心落在三角形内且不透明的，才发出一个与纹素对齐的小四边形。
        /// 贴图坐标退化的三角形（纯色回退、没有图集）原样保留。
        /// </summary>
        public static MeshGeometry3D Cut(MeshGeometry3D geometry, BitmapSource image)
        {
            if (geometry is null)
            {
                throw new ArgumentNullException(nameof(geometry));
            }
            if (image is null)
            {
                return geometry;
            }

            Point3DCollection positions = geometry.Positions;
            PointCollection uvs = geometry.TextureCoordinates;
            Int32Collection indices = geometry.TriangleIndices;
            if (positions is null || uvs is null || indices is null)
            {
                return geometry;
            }
            if (positions.Count == 0 || indices.Count < 3 || uvs.Count < positions.Count)
            {
                return geometry;
            }

            byte[] alpha = ReadAlpha(image, out int width, out int height);
            if (width <= 0 || height <= 0)
            {
                return geometry;
            }

            MeshBuilder builder = new();
            // 同一纹素可能落在相邻/重叠三角形里：每个纹素只发一个小四边形，否则半透明纹饰会叠亮。
            HashSet<(int X, int Y)> emitted = [];
            for (int index = 0; index + 2 < indices.Count; index += 3)
            {
                int i0 = indices[index];
                int i1 = indices[index + 1];
                int i2 = indices[index + 2];
                if (i0 < 0 || i1 < 0 || i2 < 0)
                {
                    continue;
                }
                if (i0 >= positions.Count || i1 >= positions.Count || i2 >= positions.Count)
                {
                    continue;
                }
                if (i0 >= uvs.Count || i1 >= uvs.Count || i2 >= uvs.Count)
                {
                    continue;
                }

                Point3D p0 = positions[i0];
                Point3D p1 = positions[i1];
                Point3D p2 = positions[i2];
                Point uv0 = uvs[i0];
                Point uv1 = uvs[i1];
                Point uv2 = uvs[i2];

                double du1 = uv1.X - uv0.X;
                double dv1 = uv1.Y - uv0.Y;
                double du2 = uv2.X - uv0.X;
                double dv2 = uv2.Y - uv0.Y;
                double det = du1 * dv2 - du2 * dv1;
                if (Math.Abs(det) < 1e-12)
                {
                    builder.AddTriangle(p0, p1, p2, uv0, uv1, uv2);
                    continue;
                }

                double minU = Math.Min(uv0.X, Math.Min(uv1.X, uv2.X));
                double maxU = Math.Max(uv0.X, Math.Max(uv1.X, uv2.X));
                double minV = Math.Min(uv0.Y, Math.Min(uv1.Y, uv2.Y));
                double maxV = Math.Max(uv0.Y, Math.Max(uv1.Y, uv2.Y));

                int firstX = Math.Max(0, (int)Math.Ceiling(minU * width - 0.5 - 1e-9));
                int lastX = Math.Min(width - 1, (int)Math.Floor(maxU * width - 0.5 + 1e-9));
                int firstY = Math.Max(0, (int)Math.Ceiling(minV * height - 0.5 - 1e-9));
                int lastY = Math.Min(height - 1, (int)Math.Floor(maxV * height - 0.5 + 1e-9));

                Vector3D edge1 = (Vector3D)(p1 - p0);
                Vector3D edge2 = (Vector3D)(p2 - p0);

                for (int ty = firstY; ty <= lastY; ty++)
                {
                    for (int tx = firstX; tx <= lastX; tx++)
                    {
                        if (alpha[ty * width + tx] < OpaqueThreshold)
                        {
                            continue;
                        }

                        double cu = (tx + 0.5) / width;
                        double cv = (ty + 0.5) / height;
                        if (!Inside(cu, cv))
                        {
                            continue;
                        }
                        if (!emitted.Add((tx, ty)))
                        {
                            continue;
                        }

                        double u0 = (double)tx / width;
                        double u1 = (tx + 1.0) / width;
                        double v0 = (double)ty / height;
                        double v1 = (ty + 1.0) / height;

                        Point3D a = Map(u0, v0);
                        Point3D b = Map(u1, v0);
                        Point3D c = Map(u1, v1);
                        Point3D d = Map(u0, v1);

                        // 裁出来的小四边形必须沿用原三角形的绕序，否则正面朝里，光照和剔除都会反。
                        if (det > 0)
                        {
                            builder.AddQuad(a, b, c, d, new Point(u0, v0), new Point(u1, v0), new Point(u1, v1), new Point(u0, v1));
                        }
                        else
                        {
                            builder.AddQuad(a, d, c, b, new Point(u0, v0), new Point(u0, v1), new Point(u1, v1), new Point(u1, v0));
                        }
                    }
                }

                bool Inside(double u, double v)
                {
                    double du = u - uv0.X;
                    double dv = v - uv0.Y;
                    double a = (du * dv2 - du2 * dv) / det;
                    double b = (du1 * dv - du * dv1) / det;
                    const double epsilon = 1e-9;
                    return a >= -epsilon && b >= -epsilon && a + b <= 1 + epsilon;
                }

                Point3D Map(double u, double v)
                {
                    double du = u - uv0.X;
                    double dv = v - uv0.Y;
                    double a = (du * dv2 - du2 * dv) / det;
                    double b = (du1 * dv - du * dv1) / det;
                    return p0 + a * edge1 + b * edge2;
                }
            }

            return builder.ToMesh(true);
        }

        /// <summary>取整张图的 alpha 通道（Bgra32 的第 4 字节）。</summary>
        private static byte[] ReadAlpha(BitmapSource image, out int width, out int height)
        {
            BitmapSource source = image.Format == PixelFormats.Bgra32
                ? image
                : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            width = source.PixelWidth;
            height = source.PixelHeight;
            byte[] pixels = new byte[width * height * 4];
            source.CopyPixels(pixels, width * 4, 0);

            byte[] alpha = new byte[width * height];
            for (int index = 0; index < alpha.Length; index++)
            {
                alpha[index] = pixels[index * 4 + 3];
            }
            return alpha;
        }
        #endregion
    }
}
