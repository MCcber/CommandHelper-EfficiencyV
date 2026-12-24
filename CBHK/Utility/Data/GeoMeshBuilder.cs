using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Windows;
using System.Windows.Media.Media3D;
using CBHK.Model.Geo;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 把解析出来的 geo.json 折成 Helix 的三维网格。
    /// <para>
    /// 几何一律交给 <see cref="PreviewMeshBuilder"/> 生成：顶点、三角面、法线都由它算，本层只提供
    /// "每个面的四个角 + 四个贴图坐标"。这样视口一侧拿到的就是 Helix 自己的产物，
    /// 不需要为了迁就手搓网格写任何适配。
    /// </para>
    /// <para>
    /// 单位与朝向在这里定死，且只做这一次：1 像素 = 1/16 方块；X 向东、Y 向上、Z 向南。
    /// Bedrock 的 geo.json 的 X 与 Blockbench／游戏画面互为镜像：Blockbench 导入时把立方体的 X 区间取反、
    /// 轴心 X 与绕 X／Y 的旋转取反、mirror 对调盒式 UV 的东西两条，这里照同一套约定折进模型空间，
    /// 出图才与游戏一致（leftarm 落在模型自身左侧、左右肩甲对称）。折出来的网格里，贴图正面（人物护甲的脸面）
    /// 落在北面（-Z）；视口要求模型正面水平正对 +X，由 <see cref="CBHK.Model.Preview.ModelOrientation"/> 在场景根节点统一绕 Y 转 -90°。
    /// 除这道左右换算外，上层不再翻任何轴——一旦为了"让正面朝前"去翻某一个轴，左右手会连同贴图一起被镜像，摆姿方向也跟着错。
    /// </para>
    /// <para>
    /// 立方体按骨链把静态旋转折到模型空间（geo.json 的 cubes 本来就写在绑定姿态里）；
    /// 摆姿是运行期变换，不在这里做，见 <see cref="CBHK.Model.Preview.ArmorStandPoseTransform"/>。
    /// </para>
    /// </summary>
    public static class GeoMeshBuilder
    {
        #region Field
        /// <summary>一像素等于多少方块。Minecraft 的实体模型一律以 16 像素为一格。</summary>
        public const double PixelsPerBlock = 16;

        /// <summary>没有声明图集尺寸时按它估：vanilla 的实体贴图基本都是 64×64。</summary>
        private const int FallbackTextureSize = 64;

        /// <summary>六个面的固定顺序，同时决定四边形在网格里的排列顺序（门禁按它定位）。</summary>
        private static readonly string[] FaceOrder = ["north", "south", "east", "west", "up", "down"];
        #endregion

        #region 方法
        /// <param name="extraInflate">
        /// 再往外撑多少像素。纹饰层用它贴在盔甲外侧（同一份几何、多 0.25），
        /// 这样纹饰不会与盔甲同一平面打架（同一深度会出现拉链）。
        /// </param>
        public static GeoMeshSet Build(GeoModel model, double extraInflate = 0, bool mirrorX = true)
        {
            if (model is null)
            {
                throw new ArgumentNullException(nameof(model));
            }

            List<string> diagnostics = [];
            if (!model.HasTextureSize)
            {
                diagnostics.Add("模型没有声明图集尺寸，UV 按 " + FallbackTextureSize + "×" + FallbackTextureSize + " 估算");
            }

            int textureWidth = model.HasTextureSize ? model.TextureWidth : FallbackTextureSize;
            int textureHeight = model.HasTextureSize ? model.TextureHeight : FallbackTextureSize;

            if (!model.HasBones)
            {
                diagnostics.Add("模型里没有骨骼，没有任何可显示的几何");
                return new GeoMeshSet(textureWidth, textureHeight, ImmutableArray<GeoBoneMesh>.Empty, [.. diagnostics]);
            }

            Dictionary<string, GeoBone> lookup = new(StringComparer.Ordinal);
            foreach (GeoBone bone in model.Bones)
            {
                if (bone.Name.Length == 0)
                {
                    continue;
                }
                if (!lookup.TryAdd(bone.Name, bone))
                {
                    diagnostics.Add("骨骼名「" + bone.Name + "」重复，后一个不参与父链解析");
                }
            }

            Dictionary<string, Matrix3D> worldMatrices = new(StringComparer.Ordinal);
            List<GeoBoneMesh> bones = [];

            foreach (GeoBone bone in model.Bones)
            {
                // 盔甲层用它把不属于本件的部位藏掉（`reset`）；藏掉的骨骼不产生任何网格。
                if (bone.Hidden)
                {
                    continue;
                }

                Matrix3D world = WorldMatrix(bone, lookup, worldMatrices, diagnostics, [], mirrorX);
                string label = bone.Name.Length > 0 ? "bone " + bone.Name : "无名骨骼";
                MeshGeometry3D geometry = BuildMesh(bone, world, textureWidth, textureHeight, extraInflate, label, diagnostics, mirrorX);
                bones.Add(new GeoBoneMesh(
                    bone.Name,
                    new Point3D((mirrorX ? -bone.Pivot.X : bone.Pivot.X) / PixelsPerBlock, bone.Pivot.Y / PixelsPerBlock, bone.Pivot.Z / PixelsPerBlock),
                    geometry));
            }

            return new GeoMeshSet(textureWidth, textureHeight, [.. bones], [.. diagnostics]);
        }

        /// <summary>
        /// 骨骼的世界矩阵 = 自身绕轴心的旋转 × 父骨骼的世界矩阵（先自身、后父级）。
        /// 父骨骼不存在或链条成环时按根骨骼处理并记一条说明——宁可显示成直线，也不要死循环。
        /// </summary>
        private static Matrix3D WorldMatrix(GeoBone bone, IReadOnlyDictionary<string, GeoBone> lookup,
            Dictionary<string, Matrix3D> cache, List<string> diagnostics, List<string> path, bool mirrorX)
        {
            if (bone.Name.Length > 0 && cache.TryGetValue(bone.Name, out Matrix3D cached))
            {
                return cached;
            }

            if (bone.Name.Length > 0 && path.Contains(bone.Name))
            {
                diagnostics.Add("骨骼「" + bone.Name + "」的 parent 链绕成环，环上按根骨骼处理");
                return Matrix3D.Identity;
            }

            Matrix3D parent = Matrix3D.Identity;
            if (!bone.IsRoot)
            {
                if (lookup.TryGetValue(bone.Parent, out GeoBone parentBone))
                {
                    path.Add(bone.Name);
                    parent = WorldMatrix(parentBone, lookup, cache, diagnostics, path, mirrorX);
                    path.RemoveAt(path.Count - 1);
                }
                else
                {
                    diagnostics.Add("骨骼「" + bone.Name + "」的 parent「" + bone.Parent + "」不存在，按根骨骼处理");
                }
            }

            GeoVector rotation = mirrorX ? ToModelRotation(bone.Rotation) : new GeoVector(bone.Rotation.X, bone.Rotation.Y, bone.Rotation.Z);
            GeoVector pivot = mirrorX ? ToModelAxis(bone.Pivot) : bone.Pivot;
            Matrix3D result = Matrix3D.Multiply(Rotation(rotation, pivot), parent);
            if (bone.Name.Length > 0)
            {
                cache[bone.Name] = result;
            }
            return result;
        }

        /// <summary>Bedrock→模型空间的左右换算：轴心 X 取反，绕 X／Y 的旋转取反，绕 Z 不变（Blockbench 导入时的约定）。</summary>
        private static GeoVector ToModelAxis(GeoVector point) => new(-point.X, point.Y, point.Z);

        private static GeoVector ToModelRotation(GeoVector rotation) => new(-rotation.X, -rotation.Y, rotation.Z);

        /// <summary>轴序固定 X→Y→Z，右手定则；中心是骨骼轴心。</summary>
        private static Matrix3D Rotation(GeoVector rotation, GeoVector pivot)
        {
            if (rotation.IsZero)
            {
                return Matrix3D.Identity;
            }

            Point3D center = new(pivot.X, pivot.Y, pivot.Z);
            Matrix3D result = RotationMatrix(rotation.X, new Vector3D(1, 0, 0), center);
            result = Matrix3D.Multiply(result, RotationMatrix(rotation.Y, new Vector3D(0, 1, 0), center));
            result = Matrix3D.Multiply(result, RotationMatrix(rotation.Z, new Vector3D(0, 0, 1), center));
            return result;
        }

        private static Matrix3D RotationMatrix(double degrees, Vector3D axis, Point3D center)
            => new RotateTransform3D(new AxisAngleRotation3D(axis, degrees), center).Value;

        private static MeshGeometry3D BuildMesh(GeoBone bone, Matrix3D world, int textureWidth, int textureHeight,
            double extraInflate, string label, List<string> diagnostics, bool mirrorX)
        {
            PreviewMeshBuilder builder = new();

            if (bone.HasCubes)
            {
                for (int index = 0; index < bone.Cubes.Length; index++)
                {
                    GeoCube cube = bone.Cubes[index];
                    if (cube.Size.X <= 0 && cube.Size.Y <= 0 && cube.Size.Z <= 0)
                    {
                        diagnostics.Add(label + ".cubes[" + index + "] 三个方向都不为正，跳过");
                        continue;
                    }
                    AddCube(builder, cube, world, textureWidth, textureHeight, bone.Inflate + extraInflate, mirrorX);
                }
            }

            return builder.ToMesh(true);
        }

        /// <summary>
        /// 一个立方体拆成六个四边形。顶点不共享：每个面要自己的法线与 UV。
        /// `boneInflate` 是骨骼级放大（盔甲层用它把盔甲撑在身体外面），与立方体自身的 inflate 相加。
        /// </summary>
        private static void AddCube(PreviewMeshBuilder builder, GeoCube cube, Matrix3D world, int textureWidth, int textureHeight,
            double boneInflate, bool mirrorX)
        {
            double inflate = cube.Inflate + boneInflate;
            double x0 = cube.Origin.X - inflate;
            double y0 = cube.Origin.Y - inflate;
            double z0 = cube.Origin.Z - inflate;
            double x1 = cube.Origin.X + cube.Size.X + inflate;
            double y1 = cube.Origin.Y + cube.Size.Y + inflate;
            double z1 = cube.Origin.Z + cube.Size.Z + inflate;

            // Bedrock 的 X 与 Blockbench／游戏互为镜像：区间取反成 [-x1, -x0]，轴心与绕 X／Y 的旋转一并换算（见 ToModelAxis）。
            double mx0 = mirrorX ? -x1 : x0;
            double mx1 = mirrorX ? -x0 : x1;

            // 立方体自己的 rotation 绕 cube.Pivot 转，在骨骼局部空间里叠到骨骼世界矩阵上（先自身、后骨骼）。
            // 没写 rotation 时 Rotation 返回单位矩阵，结果仍等于 world。
            GeoVector cubeRotation = mirrorX ? ToModelRotation(cube.Rotation) : new GeoVector(cube.Rotation.X, cube.Rotation.Y, cube.Rotation.Z);
            GeoVector cubePivot = mirrorX ? ToModelAxis(cube.Pivot) : cube.Pivot;
            Matrix3D cubeWorld = Matrix3D.Multiply(Rotation(cubeRotation, cubePivot), world);

            foreach (string face in FaceOrder)
            {
                (double U, double V, double W, double H) rect = FaceRect(face, cube);
                Point3D[] corners = FaceCorners(face, mx0, mx1, y0, y1, z0, z1);

                Point[] textureCoordinates = new Point[4];
                for (int index = 0; index < corners.Length; index++)
                {
                    (double s, double t) = FaceRatio(face, corners[index], mx0, mx1, y0, y1, z0, z1);
                    if (cube.Mirror)
                    {
                        s = 1 - s;
                    }

                    double u = (rect.U + s * rect.W) / textureWidth;
                    double v = (rect.V + t * rect.H) / textureHeight;
                    textureCoordinates[index] = new Point(u, v);
                    corners[index] = ToBlocks(cubeWorld.Transform(corners[index]));
                }

                builder.AddQuad(corners[0], corners[1], corners[2], corners[3],
                    textureCoordinates[0], textureCoordinates[1], textureCoordinates[2], textureCoordinates[3]);
            }
        }

        private static Point3D ToBlocks(Point3D point)
            => new(point.X / PixelsPerBlock, point.Y / PixelsPerBlock, point.Z / PixelsPerBlock);

        /// <summary>
        /// 面的四个角，顺序保证 (p1-p0)×(p2-p0) 指向外侧——PreviewMeshBuilder 按绕序算法线，绕对了法线才朝外。
        /// </summary>
        private static Point3D[] FaceCorners(string face, double x0, double x1, double y0, double y1, double z0, double z1)
        {
            return face switch
            {
                "north" => [new(x1, y0, z0), new(x0, y0, z0), new(x0, y1, z0), new(x1, y1, z0)],
                "south" => [new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1)],
                "east" => [new(x1, y0, z1), new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1)],
                "west" => [new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0)],
                "up" => [new(x0, y1, z1), new(x1, y1, z1), new(x1, y1, z0), new(x0, y1, z0)],
                _ => [new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1)],
            };
        }

        /// <summary>
        /// 面内归一化坐标 (s, t)：s 沿贴图向右，t 沿贴图向下。
        /// <para>
        /// t 直接当成贴图坐标的 v 用，不翻：WPF 材质的贴图原点与 Minecraft 一样在图片左上角
        /// （探针 `--uv-axis` 用一张"底宽顶尖"的楔形图验证过，出图尖朝上即不改写）。
        /// 别照 GL 的印象去算 1-v——多翻一次会让图集上每个面取到另一条带的纹样。
        /// </para>
        /// 逐面定死方向（站在模型外面看这张面）：
        /// north 的 s 朝西、east 的 s 朝北、up 与 down 的 s 朝西且 t 朝北（与 Blockbench 的盒式展开一致，
        /// down 的展开矩形是负向尺寸，直接按 lx/lz 算会把它转 180°）。
        /// 这是把展开图折回立方体得到的朝向，翻面会让贴图左右颠倒。
        /// </summary>
        private static (double S, double T) FaceRatio(string face, Point3D corner,
            double x0, double x1, double y0, double y1, double z0, double z1)
        {
            double lx = Ratio(corner.X - x0, x1 - x0);
            double ly = Ratio(corner.Y - y0, y1 - y0);
            double lz = Ratio(corner.Z - z0, z1 - z0);

            return face switch
            {
                "north" => (1 - lx, 1 - ly),
                "south" => (lx, 1 - ly),
                "east" => (1 - lz, 1 - ly),
                "west" => (lz, 1 - ly),
                "up" => (1 - lx, 1 - lz),
                _ => (1 - lx, 1 - lz),
            };
        }

        private static double Ratio(double value, double extent) => extent == 0 ? 0 : value / extent;

        /// <summary>
        /// 面在贴图上的矩形（像素）。盒式 UV 按 vanilla 的展开布局切：宽 w、高 h、深 d 的立方体占
        /// (2w+2d) × (h+d) 的一块，四个侧面一排，up 在 north 上方、down 在 south 上方。
        /// 拿玩家皮肤的头部验一下就知道宽度是 2w+2d：8 宽 8 深展开是四张 8 像素的侧面并排，32 像素，
        /// 不是 w+2d 的 24。
        /// 给了 uv_size 时整块展开图按比例拉伸（Blockbench 的盒式 UV 语义），没给就是原尺寸。
        /// </summary>
        private static (double U, double V, double W, double H) FaceRect(string face, GeoCube cube)
        {
            foreach (GeoFaceUv faceUv in cube.FaceUvs)
            {
                if (string.Equals(faceUv.Face, face, StringComparison.Ordinal))
                {
                    return (faceUv.Position.U, faceUv.Position.V, faceUv.Size.Width, faceUv.Size.Height);
                }
            }

            double w = cube.Size.X;
            double h = cube.Size.Y;
            double d = cube.Size.Z;
            double u = cube.BoxUv.U;
            double v = cube.BoxUv.V;

            double scaleU = 1;
            double scaleV = 1;
            GeoUvSize uvSize = cube.BoxUvSize;
            if (!uvSize.IsEmpty)
            {
                double naturalWidth = 2 * (w + d);
                double naturalHeight = h + d;
                scaleU = naturalWidth > 0 ? uvSize.Width / naturalWidth : 1;
                scaleV = naturalHeight > 0 ? uvSize.Height / naturalHeight : 1;
            }

            // mirror 的盒式 UV 不是只把 s 反过来：east／west 两条矩形也要对调（Blockbench 的 mirror_uv 语义），
            // 否则镜像的另一条手臂会取到邻面的纹样。逐面 UV 走上面的显式矩形，不受影响。
            (double U, double V, double W, double H) east = (u, v + d * scaleV, d * scaleU, h * scaleV);
            (double U, double V, double W, double H) west = (u + (d + w) * scaleU, v + d * scaleV, d * scaleU, h * scaleV);
            return face switch
            {
                "east" => cube.Mirror ? west : east,
                "north" => (u + d * scaleU, v + d * scaleV, w * scaleU, h * scaleV),
                "west" => cube.Mirror ? east : west,
                "south" => (u + (2 * d + w) * scaleU, v + d * scaleV, w * scaleU, h * scaleV),
                "up" => (u + d * scaleU, v, w * scaleU, d * scaleV),
                _ => (u + (d + w) * scaleU, v, w * scaleU, d * scaleV),
            };
        }
        #endregion
    }
}
