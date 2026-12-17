using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CBHK.Model.Geo;
using CBHK.Utility.Data;
using HelixToolkit.Wpf;
using Newtonsoft.Json.Linq;

namespace CBHK.Utility.Visual.FireworkRocket
{
    /// <summary>
    /// 烟花预览的三维场景模型工厂：草方块地面、体素火箭与爆炸闪光球。
    /// </summary>
    public static class FireworkPreviewSceneFactory
    {
        #region Field
        private const int flashColorSampleCount = 200;
        private const double flashMainColorWeight = 0.15;
        #endregion

        #region 方法
        /// <summary>用 FireworkRocketScene 下的三张纹理和 Helix MeshBuilder 生成 4×4 草方块地面（顶面、四面侧壁与底面）。</summary>
        public static Model3D CreateGrassBlocksModel(string imageRoot)
        {
            const int gridSize = 4;
            MeshBuilder topBuilder = new();
            MeshBuilder sideBuilder = new();
            MeshBuilder bottomBuilder = new();
            for (int x = 0; x < gridSize; x++)
            {
                for (int z = 0; z < gridSize; z++)
                {
                    double x0 = x;
                    double x1 = x + 1;
                    double z0 = z;
                    double z1 = z + 1;
                    topBuilder.AddQuad(
                        new Point3D(x0, 1, z1),
                        new Point3D(x1, 1, z1),
                        new Point3D(x1, 1, z0),
                        new Point3D(x0, 1, z0),
                        new Point(0, 1),
                        new Point(1, 1),
                        new Point(1, 0),
                        new Point(0, 0));
                    bottomBuilder.AddQuad(
                        new Point3D(x0, 0, z0),
                        new Point3D(x1, 0, z0),
                        new Point3D(x1, 0, z1),
                        new Point3D(x0, 0, z1),
                        new Point(0, 0),
                        new Point(1, 0),
                        new Point(1, 1),
                        new Point(0, 1));
                    sideBuilder.AddQuad(
                        new Point3D(x0, 0, z0),
                        new Point3D(x0, 1, z0),
                        new Point3D(x1, 1, z0),
                        new Point3D(x1, 0, z0),
                        new Point(0, 1),
                        new Point(0, 0),
                        new Point(1, 0),
                        new Point(1, 1));
                    sideBuilder.AddQuad(
                        new Point3D(x0, 0, z1),
                        new Point3D(x1, 0, z1),
                        new Point3D(x1, 1, z1),
                        new Point3D(x0, 1, z1),
                        new Point(0, 1),
                        new Point(1, 1),
                        new Point(1, 0),
                        new Point(0, 0));
                    sideBuilder.AddQuad(
                        new Point3D(x0, 0, z0),
                        new Point3D(x0, 0, z1),
                        new Point3D(x0, 1, z1),
                        new Point3D(x0, 1, z0),
                        new Point(0, 1),
                        new Point(1, 1),
                        new Point(1, 0),
                        new Point(0, 0));
                    sideBuilder.AddQuad(
                        new Point3D(x1, 0, z0),
                        new Point3D(x1, 1, z0),
                        new Point3D(x1, 1, z1),
                        new Point3D(x1, 0, z1),
                        new Point(0, 1),
                        new Point(0, 0),
                        new Point(1, 0),
                        new Point(1, 1));
                }
            }

            Material topMaterial = TextureMaterialFactory.Create(LoadSceneBitmap(Path.Combine(imageRoot, "grass_block_top.png")));
            Material sideMaterial = TextureMaterialFactory.Create(LoadSceneBitmap(Path.Combine(imageRoot, "grass_block_side.png")));
            Material bottomMaterial = TextureMaterialFactory.Create(LoadSceneBitmap(Path.Combine(imageRoot, "grass_block_bottom.png")));
            Model3DGroup group = new();
            group.Children.Add(new GeometryModel3D
            {
                Geometry = topBuilder.ToMesh(true),
                Material = topMaterial
            });
            group.Children.Add(new GeometryModel3D
            {
                Geometry = sideBuilder.ToMesh(true),
                Material = sideMaterial
            });
            group.Children.Add(new GeometryModel3D
            {
                Geometry = bottomBuilder.ToMesh(true),
                Material = bottomMaterial
            });
            return group;
        }

        /// <summary>
        /// 从 FireworkRocket 的 item 贴图生成体素 GeoModel，并交给盔甲架同款 GeoMeshBuilder 折成竖直的三维火箭网格。
        /// 顶部按行旋成逐层缩小的方形阶梯，箭筒由四块竖向长方体壁板围成 3×3 方管，底部为深色引线。
        /// </summary>
        public static Model3D CreateFireworkModel(string fireworkModelRoot, Transform3D fireworkTransform)
        {
            string texturePath = Path.Combine(fireworkModelRoot, "textures", "items", "fireworks.png");
            BitmapImage texture = LoadSceneBitmap(texturePath);
            FormatConvertedBitmap readable = new(texture, PixelFormats.Bgra32, null, 0);
            int width = readable.PixelWidth;
            int height = readable.PixelHeight;
            byte[] pixels = new byte[width * height * 4];
            readable.CopyPixels(pixels, width * 4, 0);

            JArray cubes = new();

            // 贴图第 2..5 行为锥顶与帽檐：每行按不透明像素范围旋成方形层（1×1、3×3、5×5、5×5）。
            const int coneTopRow = 2;
            const int coneBottomRow = 5;
            for (int py = coneTopRow; py <= coneBottomRow; py++)
            {
                int minX = width;
                int maxX = -1;
                for (int px = 0; px < width; px++)
                {
                    if (pixels[(py * width + px) * 4 + 3] <= 127)
                    {
                        continue;
                    }
                    minX = Math.Min(minX, px);
                    maxX = Math.Max(maxX, px);
                }
                if (maxX < minX)
                {
                    continue;
                }
                for (int px = minX; px <= maxX; px++)
                {
                    for (int pz = minX; pz <= maxX; pz++)
                    {
                        cubes.Add(CreateVoxelCube(px, height - 1 - py, pz, 1, 1, 1, CreatePixelCubeUv(px, py)));
                    }
                }
            }

            // 贴图第 6..13 行为箭筒：四块 1 像素厚的竖向长方体壁板围成 3×3 方管（中心 1×1 留空）。
            // 南北壁板各占 3 像素外侧面，东西壁板外表面取中间列，与南北壁板的东西端面拼成完整 3 列图案。
            const int bodyPixelLeft = 7;
            const int bodyPixelTop = 6;
            const int bodyPixelWidth = 3;
            const int bodyPixelHeight = 8;
            const int bodyWorldY = 2;
            JObject fullBody = CreateFaceUv(bodyPixelLeft, bodyPixelTop, bodyPixelWidth, bodyPixelHeight);
            JObject bodyLeftColumn = CreateFaceUv(bodyPixelLeft, bodyPixelTop, 1, bodyPixelHeight);
            JObject bodyMiddleColumn = CreateFaceUv(bodyPixelLeft + 1, bodyPixelTop, 1, bodyPixelHeight);
            JObject bodyRightColumn = CreateFaceUv(bodyPixelLeft + 2, bodyPixelTop, 1, bodyPixelHeight);

            cubes.Add(CreateVoxelCube(7, bodyWorldY, 7, 3, bodyPixelHeight, 1, CreateCubeUv(
                north: fullBody,
                south: fullBody,
                east: bodyRightColumn,
                west: bodyLeftColumn,
                up: fullBody,
                down: fullBody)));
            cubes.Add(CreateVoxelCube(7, bodyWorldY, 9, 3, bodyPixelHeight, 1, CreateCubeUv(
                north: fullBody,
                south: fullBody,
                east: bodyLeftColumn,
                west: bodyRightColumn,
                up: fullBody,
                down: fullBody)));
            cubes.Add(CreateVoxelCube(9, bodyWorldY, 8, 1, bodyPixelHeight, 1, CreateCubeUv(
                north: bodyMiddleColumn,
                south: bodyMiddleColumn,
                east: bodyMiddleColumn,
                west: bodyMiddleColumn,
                up: fullBody,
                down: fullBody)));
            cubes.Add(CreateVoxelCube(7, bodyWorldY, 8, 1, bodyPixelHeight, 1, CreateCubeUv(
                north: bodyMiddleColumn,
                south: bodyMiddleColumn,
                east: bodyMiddleColumn,
                west: bodyMiddleColumn,
                up: fullBody,
                down: fullBody)));

            // 底部深色引线：从箭筒中空处向下伸出的两格高折线。
            cubes.Add(CreateVoxelCube(8, 1, 8, 1, 1, 1, CreatePixelCubeUv(10, 14)));
            cubes.Add(CreateVoxelCube(9, 1, 8, 1, 1, 1, CreatePixelCubeUv(9, 14)));
            cubes.Add(CreateVoxelCube(9, 0, 8, 1, 1, 1, CreatePixelCubeUv(12, 12)));

            if (cubes.Count == 0)
            {
                throw new InvalidOperationException("烟花火箭贴图中没有不透明像素：" + texturePath);
            }

            JObject geometryRoot = new()
            {
                ["format_version"] = "1.12.0",
                ["minecraft:geometry"] = new JArray
                {
                    new JObject
                    {
                        ["description"] = new JObject
                        {
                            ["identifier"] = "geometry.fireworks_rocket_voxel",
                            ["texture_width"] = width,
                            ["texture_height"] = height
                        },
                        ["bones"] = new JArray
                        {
                            new JObject
                            {
                                ["name"] = "body",
                                ["pivot"] = new JArray(0, 0, 0),
                                ["cubes"] = cubes
                            }
                        }
                    }
                }
            };
            GeoModel voxelModel = GeoModelParser.Parse(geometryRoot.ToString());
            GeoMeshSet meshSet = GeoMeshBuilder.Build(voxelModel, mirrorX: false);
            if (meshSet.Bones.IsDefaultOrEmpty || !meshSet.Bones[0].HasGeometry)
            {
                throw new InvalidOperationException("烟花火箭体素几何生成失败：" + texturePath);
            }

            Material material = TextureMaterialFactory.Create(texture);
            GeometryModel3D rocket = new()
            {
                Geometry = meshSet.Bones[0].Geometry,
                Material = material,
                BackMaterial = material
            };
            Model3DGroup group = new() { Transform = fireworkTransform };
            group.Children.Add(rocket);
            return group;
        }

        private static JObject CreateVoxelCube(double originX, double originY, double originZ,
            double sizeX, double sizeY, double sizeZ, JObject uv)
        {
            return new JObject
            {
                ["origin"] = new JArray(originX, originY, originZ),
                ["size"] = new JArray(sizeX, sizeY, sizeZ),
                ["uv"] = uv
            };
        }

        private static JObject CreateCubeUv(JObject north, JObject south, JObject east, JObject west, JObject up, JObject down)
        {
            return new JObject
            {
                ["north"] = north,
                ["south"] = south,
                ["east"] = east,
                ["west"] = west,
                ["up"] = up,
                ["down"] = down
            };
        }

        private static JObject CreateFaceUv(int u, int v, int width, int height)
        {
            return new JObject
            {
                ["uv"] = new JArray(u, v),
                ["uv_size"] = new JArray(width, height)
            };
        }

        private static JObject CreatePixelFaceUv(int x, int y) => CreateFaceUv(x, y, 1, 1);

        private static JObject CreatePixelCubeUv(int x, int y)
        {
            return CreateCubeUv(
                north: CreatePixelFaceUv(x, y),
                south: CreatePixelFaceUv(x, y),
                east: CreatePixelFaceUv(x, y),
                west: CreatePixelFaceUv(x, y),
                up: CreatePixelFaceUv(x, y),
                down: CreatePixelFaceUv(x, y));
        }

        /// <summary>加载预览资源文件；缺失时抛出带路径的异常，避免静默显示空白模型。</summary>
        private static BitmapImage LoadSceneBitmap(string path)
        {
            if (!File.Exists(path))
            {
                throw new InvalidOperationException("缺少烟花预览资源：" + path);
            }
            return new BitmapImage(new Uri(path, UriKind.Absolute));
        }

        /// <summary>创建爆炸瞬时闪光球：单位球网格配合发光白刷，由 flashScale 从 0 放大到 3 个方块半径并线性淡出。</summary>
        public static Model3D CreateFlashModel(Brush flashBrush, ScaleTransform3D flashScale, TranslateTransform3D flashTranslate)
        {
            const int latitudeSegments = 16;
            const int longitudeSegments = 24;
            MeshGeometry3D mesh = new();
            for (int lat = 0; lat <= latitudeSegments; lat++)
            {
                double theta = Math.PI * lat / latitudeSegments;
                double y = Math.Cos(theta);
                double ringRadius = Math.Sin(theta);
                for (int lon = 0; lon <= longitudeSegments; lon++)
                {
                    double phi = 2 * Math.PI * lon / longitudeSegments;
                    mesh.Positions.Add(new Point3D(ringRadius * Math.Cos(phi), y, ringRadius * Math.Sin(phi)));
                }
            }
            int stride = longitudeSegments + 1;
            for (int lat = 0; lat < latitudeSegments; lat++)
            {
                for (int lon = 0; lon < longitudeSegments; lon++)
                {
                    int upperLeft = lat * stride + lon;
                    int lowerLeft = upperLeft + stride;
                    int upperRight = upperLeft + 1;
                    int lowerRight = lowerLeft + 1;
                    mesh.TriangleIndices.Add(upperLeft);
                    mesh.TriangleIndices.Add(lowerLeft);
                    mesh.TriangleIndices.Add(upperRight);
                    mesh.TriangleIndices.Add(upperRight);
                    mesh.TriangleIndices.Add(lowerLeft);
                    mesh.TriangleIndices.Add(lowerRight);
                }
            }
            mesh.Freeze();
            GeometryModel3D sphere = new()
            {
                Geometry = mesh,
                Material = new EmissiveMaterial(flashBrush),
                BackMaterial = new EmissiveMaterial(flashBrush)
            };
            Transform3DGroup transform = new();
            transform.Children.Add(flashScale);
            transform.Children.Add(flashTranslate);
            Model3DGroup group = new() { Transform = transform };
            group.Children.Add(sphere);
            return group;
        }

        /// <summary>计算闪光球颜色：纯白中混入前 min(200, 粒子数) 个主色粒子平均色的 15%。</summary>
        public static Color ComputeFlashColor(Color[] mainColors, int count)
        {
            int sampleCount = Math.Min(flashColorSampleCount, count);
            if (sampleCount <= 0)
            {
                return Colors.White;
            }
            double red = 0;
            double green = 0;
            double blue = 0;
            for (int i = 0; i < sampleCount; i++)
            {
                red += mainColors[i].R;
                green += mainColors[i].G;
                blue += mainColors[i].B;
            }
            red /= sampleCount;
            green /= sampleCount;
            blue /= sampleCount;
            const double whiteWeight = 1 - flashMainColorWeight;
            byte Blend(byte channel)
                => (byte)Math.Clamp(Math.Round(255 * whiteWeight + channel * flashMainColorWeight), 0, 255);
            return Color.FromRgb(Blend((byte)Math.Round(red)), Blend((byte)Math.Round(green)), Blend((byte)Math.Round(blue)));
        }
        #endregion
    }
}
