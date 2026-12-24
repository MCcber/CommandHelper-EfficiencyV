using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CBHK.Lighting;
using CBHK.Utility.Data;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;
using DxDiffuseMaterial = HelixToolkit.Wpf.SharpDX.DiffuseMaterial;
using DxMeshModel = HelixToolkit.Wpf.SharpDX.MeshGeometryModel3D;
using DxMeshGeometry = HelixToolkit.SharpDX.MeshGeometry3D;
using DxGroupModel = HelixToolkit.Wpf.SharpDX.GroupModel3D;
using DxTextureModel = HelixToolkit.SharpDX.TextureModel;
using DxPointLight = HelixToolkit.Wpf.SharpDX.PointLight3D;
using DxColor4 = HelixToolkit.Maths.Color4;
using DxSampler = HelixToolkit.SharpDX.Shaders.DefaultSamplers;
using DxFormat = SharpDX.DXGI.Format;
using DxCullMode = SharpDX.Direct3D11.CullMode;

namespace CBHK.Model.Preview
{
    /// <summary>小景里的暖色灯具种类；光照强度按 火把 &gt; 灯笼 &gt; 蜡烛。</summary>
    public enum PreviewLightKind
    {
        Torch,
        Lantern,
        Candle,
        Fireplace,
    }

    /// <summary>小景里一盏点光源的描述（每次创建灯光时按它新建 PointLight 实例；运行时平滑光照也按它定位发光格）。</summary>
    public sealed record PreviewLight(
        PreviewLightKind Kind,
        Point3D Position,
        Color Color,
        double Range,
        double ConstantAttenuation,
        double LinearAttenuation,
        double QuadraticAttenuation);

    /// <summary>
    /// 预览视口里的 L 形双墙切面中世纪壁炉客厅：11×11 方块的云杉/深橡木地板与两面 5 格高的暖色原木墙，
    /// 石砖墙裙、深色木梁与木檐口收边；壁炉主墙有大书架、石砖壁炉烟囱与窄书架，窗墙有釉陶瓦拼花与两扇自发光暖窗，
    /// 室内摆橙色沙发、釉陶大地毯、茶几、干草箱堆、边桌、木桶陶罐与灯笼蜡烛，全部用原版方块与贴图拼出。
    /// <para>
    /// 小景只做盔甲架的参照物，不参与模型、姿态、装备与发光轮廓的计算；地板顶面正好在 y=0，
    /// 盔甲架仍站在原点。光照在运行时按“方块光网格 + 逐顶点平滑光照 + 环境光遮蔽”合成进日/夜两张小图集，
    /// 四类灯具的滑块只重算图集；缺图改纯色并记进提示。
    /// </para>
    /// </summary>
    public sealed class PreviewStage
    {
        #region Field
        /// <summary>相对于运行目录的方块贴图目录。</summary>
        public const string TextureDirectory = @"Resource\Common\Image\Block";

        /// <summary>火把光照等级上限（0..14 级，默认满级）。</summary>
        public const int TorchMaxLightLevel = PreviewLightChannels.TorchMaxLightLevel;

        /// <summary>灯笼光照等级上限（0..15 级，默认满级）。</summary>
        public const int LanternMaxLightLevel = PreviewLightChannels.LanternMaxLightLevel;

        /// <summary>单根蜡烛光照等级上限（0..3 级，默认满级）。</summary>
        public const int CandleMaxLightLevel = PreviewLightChannels.CandleMaxLightLevel;

        /// <summary>篝火光照等级上限（0..15 级，默认满级）。</summary>
        public const int FireplaceMaxLightLevel = PreviewLightChannels.FireplaceMaxLightLevel;

        private const int TargetTextureSize = 512;
        private const double PixelsPerBlock = 16.0;

        private readonly StageLightingBinding lighting;

        /// <summary>蜡烛默认的红色（没有红色时用 <see cref="CandleBlueColor"/>，当前仓库无 candle 贴图，红色总是可选）。</summary>
        public static readonly Color CandleRedColor = Color.FromRgb(0xC0, 0x39, 0x2B);

        /// <summary>没有红色蜡烛时的蓝色回退。</summary>
        public static readonly Color CandleBlueColor = Color.FromRgb(0x2E, 0x6F, 0xDB);
        #endregion

        /// <summary>选蜡烛颜色：有红用红，没有红用蓝。</summary>
        public static Color ChooseCandleColor(bool redAvailable) => redAvailable ? CandleRedColor : CandleBlueColor;

        private enum BoxFace
        {
            East,
            West,
            Top,
            Bottom,
            North,
            South,
        }

        /// <summary>小景每个面的贴图来源；合成运行时图集时按它从原版像素取反照率。</summary>
        private enum StagePaintMode
        {
            Texture,
            Face,
            Crop,
            Solid,
        }

        /// <summary>一个面的材质描述：平铺 / 整图 / 裁剪 / 纯色，以及是否自发光、是否为透明抠图（花）。</summary>
        private sealed record StagePaint(
            StagePaintMode Mode,
            string Texture,
            double U0,
            double V0,
            double U1,
            double V1,
            Color Color,
            bool Emissive,
            bool Cutout,
            PreviewLightKind? Light = null);

        private sealed record PixelBuffer(byte[] Pixels, int Width, int Height);

        private PreviewStage(DxGroupModel root, Rect3D bounds, List<DxMeshModel> models, List<string> textures,
            List<PreviewLight> lights, StageLightingBinding lighting)
        {
            Root = root;
            Bounds = bounds;
            Models = models;
            Textures = textures;
            Lights = lights;
            this.lighting = lighting;
        }

        #region Property
        /// <summary>小景根节点（只提供给视口的小景层，不进 <see cref="ModelScene"/>）。</summary>
        public DxGroupModel Root { get; }

        /// <summary>整个小景的包围盒（地板、墙和家具，不含盔甲架）。</summary>
        public Rect3D Bounds { get; }

        /// <summary>每个面的模型，门禁用它核对材质与占位。</summary>
        public IReadOnlyList<DxMeshModel> Models { get; }

        /// <summary>实际加载成功的贴图名（不含扩展名）。</summary>
        public IReadOnlyList<string> Textures { get; }

        /// <summary>小景里的暖色灯具（火把、灯笼、蜡烛与篝火）描述；四个滑块分别控制火把/灯笼/蜡烛/篝火。</summary>
        public IReadOnlyList<PreviewLight> Lights { get; }

        /// <summary>火把光照等级（0..<see cref="TorchMaxLightLevel"/>，默认满级）。</summary>
        public int TorchLightLevel => lighting.Level(PreviewLightKind.Torch);

        /// <summary>灯笼光照等级（0..<see cref="LanternMaxLightLevel"/>，默认满级）。</summary>
        public int LanternLightLevel => lighting.Level(PreviewLightKind.Lantern);

        /// <summary>蜡烛光照等级（0..<see cref="CandleMaxLightLevel"/>，默认满级）。</summary>
        public int CandleLightLevel => lighting.Level(PreviewLightKind.Candle);

        /// <summary>篝火光照等级（0..<see cref="FireplaceMaxLightLevel"/>，默认满级）。</summary>
        public int FireplaceLightLevel => lighting.Level(PreviewLightKind.Fireplace);
        #endregion

        #region 方法
        /// <summary>把 0..maxLevel 的等级换算成线性光增益：感知亮度占比的 <see cref="LightLevelCurve.Gamma"/> 次方。</summary>
        public static double LightLevelGain(int level, int maxLevel) => LightLevelCurve.Gain(level, maxLevel);

        /// <summary>
        /// 设置四个灯具的光照等级（火把 0..14、灯笼 0..15、蜡烛 0..3、篝火 0..15，默认满级；0 级不发光）。
        /// 按新等级重算方块光网格与逐顶点平滑光照，重新合成日/夜两张运行时图集并切换灯具自发光面的亮/灭材质。
        /// </summary>
        public void SetLightLevels(int torch, int lantern, int candle, int fireplace)
            => lighting.SetLevels(torch, lantern, candle, fireplace);

        /// <summary>
        /// 与 <see cref="SetLightLevels"/> 语义相同，但把光网格传播、平滑光照与两张运行时图集的合成放到线程池；
        /// 回到调用线程（UI 线程）后只在版本仍是最新时换上结果，拖动滑块期间旧结果不会覆盖新等级。
        /// </summary>
        public Task SetLightLevelsAsync(int torch, int lantern, int candle, int fireplace)
            => lighting.SetLevelsAsync(torch, lantern, candle, fireplace);

        /// <summary>当前灯种的线性光增益，供视口实时点光与正面反弹补光按等级缩放。</summary>
        internal double GetLightGain(PreviewLightKind kind) => lighting.Gain(kind);

        /// <summary>切换日/夜两张运行时图集材质（非发光抠图面与普通面同在日/夜图集里），并同步受控发光面。</summary>
        public void SetNaturalLight(bool naturalLight) => lighting.SetNaturalLight(naturalLight);

        /// <summary>按当前小景灯具新建点光源实例（不能把同一 Model3D 实例同时挂到两个视口，所以每次调用都新建）。
        /// <paramref name="intensityScale"/> 给颜色通道整体缩放，关闭自然光时传 1，白天传 <see cref="LightingRules.DaylightArtificialLightScale"/>。</summary>
        public IReadOnlyList<DxPointLight> CreateLights(double intensityScale = 1.0)
        {
            double scale = double.IsNaN(intensityScale) || double.IsInfinity(intensityScale)
                ? 1.0
                : Math.Clamp(intensityScale, 0.0, 1.0);
            List<DxPointLight> result = new(Lights.Count);
            foreach (PreviewLight item in Lights)
            {
                double weight = lighting.Gain(item.Kind);
                double kindScale = scale * weight;
                Color color = Color.FromRgb(
                    ScaleChannel(item.Color.R, kindScale),
                    ScaleChannel(item.Color.G, kindScale),
                    ScaleChannel(item.Color.B, kindScale));
                DxPointLight point = new()
                {
                    Color = color,
                    Position = item.Position,
                    Range = item.Range,
                    Attenuation = new Vector3D(item.ConstantAttenuation, item.LinearAttenuation, item.QuadraticAttenuation),
                };
                result.Add(point);
            }
            return result;
        }

        private static byte ScaleChannel(byte channel, double scale)
            => (byte)Math.Round(Math.Clamp(channel * scale, 0.0, 255.0));

        /// <summary>从运行目录下的 <see cref="TextureDirectory"/> 加载贴图并搭出默认小景。</summary>
        public static PreviewStage CreateDefault(out string note)
        {
            string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, TextureDirectory);
            return Create(directory, out note);
        }

        /// <summary>
        /// 与 <see cref="CreateDefault"/> 相同，但先让出调用线程再构建，窗口 Loaded 时首帧先显示。
        /// 小景会在构建时合成运行时日/夜图集（约几十毫秒），几何模型是未冻结的 WPF Freezable，
        /// 必须在调用线程（UI 线程）创建，所以只把这一步放在让出之后而不是线程池。
        /// </summary>
        public static async Task<(PreviewStage Stage, string Note)> CreateDefaultAsync()
        {
            string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, TextureDirectory);
            await Task.Yield();
            PreviewStage stage = Create(directory, out string note);
            return (stage, note);
        }

        /// <summary>从指定目录加载贴图并搭出默认小景；缺图不抛异常，用纯色代替并写进 <paramref name="note"/>。</summary>
        public static PreviewStage Create(string textureDirectory, out string note)
        {
            Builder builder = new(textureDirectory ?? "");
            PreviewStage stage = builder.Build();
            note = builder.Note;
            return stage;
        }
        #endregion
        private sealed class Builder
        {
            #region Field
            private readonly string textureDirectory;
            private readonly List<StageSurface> surfaces = [];
            private readonly List<DxMeshModel> models = [];
            private readonly List<string> textures = [];
            private readonly List<PreviewLight> lights = [];
            private readonly List<string> missing = [];
            private readonly Dictionary<string, DxMaterial> materials = new(StringComparer.Ordinal);
            private readonly Dictionary<string, PixelBuffer> pixelBuffers = new(StringComparer.Ordinal);
            private readonly Dictionary<DxMaterial, StagePaint> paints = new(ReferenceEqualityComparer.Instance);
            private readonly Dictionary<string, BitmapSource> rawBitmaps = new(StringComparer.Ordinal);
            private readonly Dictionary<DxMaterial, LiveSlot> paintSlots = new(ReferenceEqualityComparer.Instance);
            private readonly Dictionary<string, LiveSlot> customSlots = new(StringComparer.Ordinal);
            private readonly List<LiveSlot> liveSlots = [];
            private readonly List<StageGlow> glows = [];
            private readonly List<(Point3D Min, Point3D Max)> solids = [];
            private readonly DxGroupModel group = new();
            private Rect3D bounds = Rect3D.Empty;
            #endregion

            public Builder(string textureDirectory)
            {
                this.textureDirectory = textureDirectory;
            }

            public string Note => missing.Count == 0 ? "" : "缺少小景贴图：" + string.Join("、", missing) + "，已改用纯色代替";

            private static readonly DxMaterial PlaceholderMaterial = CreatePlaceholderMaterial();

            private static DxMaterial CreatePlaceholderMaterial()
            {
                DxDiffuseMaterial material = new()
                {
                    DiffuseColor = new DxColor4(1, 1, 1, 1),
                    EnableUnLit = true,
                };
                material.Freeze();
                return material;
            }

            /// <summary>受控发光面按材质合并成的一个网格：按灯具等级在 Lit/Unlit 间切换。</summary>
            private sealed class LiveSlot
            {
                public LiveSlot(DxMaterial lit, DxMaterial unlit, PreviewLightKind? kind)
                {
                    Lit = lit;
                    Unlit = unlit;
                    Kind = kind;
                }

                public List<Point3D> Positions { get; } = [];

                public List<Point> TextureCoordinates { get; } = [];

                public List<int> TriangleIndices { get; } = [];

                public DxMaterial Lit { get; }

                public DxMaterial Unlit { get; }

                public PreviewLightKind? Kind { get; }
            }

            /// <summary>进入运行时图集的四边形：几何、UV、法线与材质描述在预览侧收集，反照率和光照由独立模块处理。</summary>
            private sealed class StageSurface
            {
                public Point3D P0 { get; init; }

                public Point3D P1 { get; init; }

                public Point3D P2 { get; init; }

                public Point3D P3 { get; init; }

                public Point T0 { get; init; }

                public Point T1 { get; init; }

                public Point T2 { get; init; }

                public Point T3 { get; init; }

                public Vector3D Normal { get; init; }

                public StagePaint Paint { get; init; }

                public int Width { get; init; }

                public int Height { get; init; }
            }

            #region 方法
            public PreviewStage Build()
            {
                BuildRoom();
                BuildFurniture();
                StageLightingBinding lighting = BuildLightmap();
                return new PreviewStage(group, bounds, models, textures, lights, lighting);
            }

            /// <summary>把受光面交给独立模块排版并烘焙，建立图集网格与预览材质适配器；受控发光面另走实时槽。</summary>
            private StageLightingBinding BuildLightmap()
            {
                LightingSceneBuilder sceneBuilder = new();
                foreach (PreviewLightChannelSpec spec in PreviewLightChannels.All)
                {
                    sceneBuilder.AddChannel(spec.Key, PreviewLightChannels.ColorFor(lights, spec.Kind), spec.MaxLevel);
                }
                sceneBuilder.SetBounds(
                    new LightPoint(bounds.X, bounds.Y, bounds.Z),
                    new LightPoint(bounds.X + bounds.SizeX, bounds.Y + bounds.SizeY, bounds.Z + bounds.SizeZ));
                foreach ((Point3D min, Point3D max) in solids)
                {
                    sceneBuilder.AddSolid(new LightPoint(min.X, min.Y, min.Z), new LightPoint(max.X, max.Y, max.Z));
                }
                foreach (PreviewLight light in lights)
                {
                    sceneBuilder.AddEmitter(PreviewLightChannels.Index(light.Kind),
                        new LightPoint(light.Position.X, light.Position.Y, light.Position.Z));
                }
                foreach (StageSurface surface in surfaces)
                {
                    byte[] albedo = FillAlbedo(surface);
                    sceneBuilder.AddSurface(
                        new LightPoint(surface.P0.X, surface.P0.Y, surface.P0.Z),
                        new LightPoint(surface.P1.X, surface.P1.Y, surface.P1.Z),
                        new LightPoint(surface.P2.X, surface.P2.Y, surface.P2.Z),
                        new LightPoint(surface.P3.X, surface.P3.Y, surface.P3.Z),
                        new LightVector(surface.Normal.X, surface.Normal.Y, surface.Normal.Z),
                        surface.Paint.Emissive, surface.Width, surface.Height, albedo);
                }
                LightingScene scene = sceneBuilder.Build();
                LightmapLayout layout = scene.Layout;
                // 所有图集面合并进一个网格/一个模型：单个 MeshGeometryModel3D 交给 SharpDX 渲染。
                DxMeshGeometry atlasMesh = new()
                {
                    Positions = new HelixToolkit.Vector3Collection(),
                    TextureCoordinates = new HelixToolkit.Vector2Collection(),
                    TriangleIndices = new HelixToolkit.IntCollection(),
                };
                for (int i = 0; i < surfaces.Count; i++)
                {
                    StageSurface surface = surfaces[i];
                    LightmapPlacement placement = layout.Placements[i];
                    float u0 = (float)(placement.InnerX / (double)layout.Width);
                    float v0 = (float)(placement.InnerY / (double)layout.Height);
                    float u1 = (float)((placement.InnerX + placement.Width) / (double)layout.Width);
                    float v1 = (float)((placement.InnerY + placement.Height) / (double)layout.Height);
                    int b = atlasMesh.Positions.Count;
                    atlasMesh.Positions.Add(new System.Numerics.Vector3((float)surface.P0.X, (float)surface.P0.Y, (float)surface.P0.Z));
                    atlasMesh.Positions.Add(new System.Numerics.Vector3((float)surface.P1.X, (float)surface.P1.Y, (float)surface.P1.Z));
                    atlasMesh.Positions.Add(new System.Numerics.Vector3((float)surface.P2.X, (float)surface.P2.Y, (float)surface.P2.Z));
                    atlasMesh.Positions.Add(new System.Numerics.Vector3((float)surface.P3.X, (float)surface.P3.Y, (float)surface.P3.Z));
                    atlasMesh.TextureCoordinates.Add(new System.Numerics.Vector2(u0, v0));
                    atlasMesh.TextureCoordinates.Add(new System.Numerics.Vector2(u1, v0));
                    atlasMesh.TextureCoordinates.Add(new System.Numerics.Vector2(u1, v1));
                    atlasMesh.TextureCoordinates.Add(new System.Numerics.Vector2(u0, v1));
                    atlasMesh.TriangleIndices.Add(b);
                    atlasMesh.TriangleIndices.Add(b + 1);
                    atlasMesh.TriangleIndices.Add(b + 2);
                    atlasMesh.TriangleIndices.Add(b);
                    atlasMesh.TriangleIndices.Add(b + 2);
                    atlasMesh.TriangleIndices.Add(b + 3);
                }
                atlasMesh.UpdateBounds();
                DxMeshModel atlasModel = new()
                {
                    Geometry = atlasMesh,
                    Material = PlaceholderMaterial,
                    CullMode = DxCullMode.None,
                };
                group.Children.Add(atlasModel);
                models.Add(atlasModel);
                FinalizeLiveModels();
                return StageLightingBinding.Create(scene, atlasModel, glows, TorchMaxLightLevel, LanternMaxLightLevel,
                    CandleMaxLightLevel, FireplaceMaxLightLevel);
            }
            /// <summary>把按材质合并的受控发光实时面冻结成一个几何模型并登记切换关系；非发光抠图面已并入运行时图集，不再在这里建模型。</summary>
            private void FinalizeLiveModels()
            {
                foreach (LiveSlot slot in liveSlots)
                {
                    DxMeshGeometry mesh = new()
                    {
                        Positions = new HelixToolkit.Vector3Collection(),
                        TextureCoordinates = new HelixToolkit.Vector2Collection(),
                        TriangleIndices = new HelixToolkit.IntCollection(),
                    };
                    foreach (Point3D position in slot.Positions)
                    {
                        mesh.Positions.Add(new System.Numerics.Vector3((float)position.X, (float)position.Y, (float)position.Z));
                    }
                    foreach (Point textureCoordinate in slot.TextureCoordinates)
                    {
                        mesh.TextureCoordinates.Add(new System.Numerics.Vector2((float)textureCoordinate.X, (float)textureCoordinate.Y));
                    }
                    foreach (int index in slot.TriangleIndices)
                    {
                        mesh.TriangleIndices.Add(index);
                    }
                    DxMeshModel model = new()
                    {
                        Geometry = mesh,
                        Material = slot.Lit,
                        CullMode = DxCullMode.None,
                    };
                    if (slot.Kind is PreviewLightKind kind)
                    {
                        glows.Add(new StageGlow(model, slot.Lit, slot.Unlit, kind));
                    }
                    group.Children.Add(model);
                    models.Add(model);
                }
            }

            private static int NextPowerOfTwo(int value)
            {
                int result = 1;
                while (result < value)
                {
                    result <<= 1;
                }
                return result;
            }


            private PixelBuffer GetPixels(string texture)
            {
                if (pixelBuffers.TryGetValue(texture, out PixelBuffer cached))
                {
                    return cached;
                }
                BitmapSource bitmap = LoadSource(texture);
                PixelBuffer buffer = null;
                if (bitmap is not null)
                {
                    BitmapSource bgra = bitmap.Format == PixelFormats.Bgra32 || bitmap.Format == PixelFormats.Pbgra32
                        ? bitmap
                        : new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
                    int w = bgra.PixelWidth;
                    int h = bgra.PixelHeight;
                    byte[] data = new byte[w * h * 4];
                    bgra.CopyPixels(data, w * 4, 0);
                    buffer = new PixelBuffer(data, w, h);
                }
                pixelBuffers[texture] = buffer;
                return buffer;
            }

            /// <summary>把一张面的反照率（源贴图像素或纯色）按纹素采成 R,G,B 字节：平铺按 1 取模、整图 clamp、裁剪映射到裁剪子区间。</summary>
            private byte[] FillAlbedo(StageSurface surface)
            {
                StagePaint paint = surface.Paint;
                int patchWidth = surface.Width;
                int patchHeight = surface.Height;
                byte[] albedo = new byte[patchWidth * patchHeight * 3];
                PixelBuffer buffer = paint.Mode == StagePaintMode.Solid ? null : GetPixels(paint.Texture);
                for (int iy = 0; iy < patchHeight; iy++)
                {
                    double b = (iy + 0.5) / patchHeight;
                    double ib = 1.0 - b;
                    for (int ix = 0; ix < patchWidth; ix++)
                    {
                        double a = (ix + 0.5) / patchWidth;
                        double ia = 1.0 - a;
                        double w0 = ia * ib;
                        double w1 = a * ib;
                        double w2 = a * b;
                        double w3 = ia * b;
                        int target = (iy * patchWidth + ix) * 3;
                        if (buffer is null)
                        {
                            albedo[target] = paint.Color.R;
                            albedo[target + 1] = paint.Color.G;
                            albedo[target + 2] = paint.Color.B;
                            continue;
                        }
                        double u = surface.T0.X * w0 + surface.T1.X * w1 + surface.T2.X * w2 + surface.T3.X * w3;
                        double v = surface.T0.Y * w0 + surface.T1.Y * w1 + surface.T2.Y * w2 + surface.T3.Y * w3;
                        double su;
                        double sv;
                        switch (paint.Mode)
                        {
                            case StagePaintMode.Texture:
                                su = u - Math.Floor(u);
                                sv = v - Math.Floor(v);
                                break;
                            case StagePaintMode.Face:
                                su = Math.Clamp(u, 0.0, 1.0);
                                sv = Math.Clamp(v, 0.0, 1.0);
                                break;
                            case StagePaintMode.Crop:
                                su = paint.U0 + (paint.U1 - paint.U0) * Math.Clamp(u, 0.0, 1.0);
                                sv = paint.V0 + (paint.V1 - paint.V0) * Math.Clamp(v, 0.0, 1.0);
                                break;
                            default:
                                su = 0;
                                sv = 0;
                                break;
                        }
                        int px = Math.Clamp((int)(su * buffer.Width), 0, buffer.Width - 1);
                        int py = Math.Clamp((int)(sv * buffer.Height), 0, buffer.Height - 1);
                        int source = (py * buffer.Width + px) * 4;
                        albedo[target] = buffer.Pixels[source + 2];
                        albedo[target + 1] = buffer.Pixels[source + 1];
                        albedo[target + 2] = buffer.Pixels[source];
                    }
                }
                return albedo;
            }


            private void B(double x0, double x1, double y0, double y1, double z0, double z1, DxMaterial all, params (BoxFace Face, DxMaterial DxMaterial)[] overrides)
                => AddBox(new Point3D(x0, y0, z0), new Point3D(x1, y1, z1), all, overrides);

            private void NBox(double x0, double x1, double y0, double y1, double z0, double z1, DxMaterial all, params (BoxFace Face, DxMaterial DxMaterial)[] overrides)
                => AddBoxNormalized(new Point3D(x0, y0, z0), new Point3D(x1, y1, z1), all, overrides);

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

                lights.Add(new PreviewLight(
                    PreviewLightKind.Fireplace,
                    new Point3D(-1.0, 0.75, 4.30),
                    Color.FromRgb(255, 138, 64),
                    8.0, 1.0, 0.32, 0.16));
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
                lights.Add(new PreviewLight(
                    PreviewLightKind.Candle, pos, Color.FromRgb(205, 150, 74),
                    2.8, 1.0, 0.6, 0.3));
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
                lights.Add(new PreviewLight(PreviewLightKind.Lantern, pos, Color.FromRgb(242, 164, 84), 5.0, 1.0, 0.5, 0.25));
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
                lights.Add(new PreviewLight(PreviewLightKind.Lantern, pos, Color.FromRgb(242, 164, 84), 5.0, 1.0, 0.5, 0.25));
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
                lights.Add(new PreviewLight(PreviewLightKind.Torch, lightPos, Color.FromRgb(255, 196, 112), 6.5, 1.0, 0.4, 0.2));
            }

            private void CubeCell(int bx, int by, int bz, DxMaterial side, DxMaterial top = null, DxMaterial bottom = null)
            {
                solids.Add((new Point3D(bx, by, bz), new Point3D(bx + 1, by + 1, bz + 1)));
                Box6(bx, bx + 1, by, by + 1, bz, bz + 1, side, side, side, side, top ?? side, bottom ?? side);
            }

            private void Box6(double x0, double x1, double y0, double y1, double z0, double z1,
                DxMaterial east, DxMaterial west, DxMaterial north, DxMaterial south, DxMaterial top, DxMaterial bottom)
            {
                Point p00 = new(0, 0), p10 = new(1, 0), p11 = new(1, 1), p01 = new(0, 1);
                AddQuad(new Point3D(x1, y0, z1), new Point3D(x1, y0, z0), new Point3D(x1, y1, z0), new Point3D(x1, y1, z1), p01, p11, p10, p00, east);
                AddQuad(new Point3D(x0, y0, z0), new Point3D(x0, y0, z1), new Point3D(x0, y1, z1), new Point3D(x0, y1, z0), p01, p11, p10, p00, west);
                AddQuad(new Point3D(x1, y0, z0), new Point3D(x0, y0, z0), new Point3D(x0, y1, z0), new Point3D(x1, y1, z0), p01, p11, p10, p00, north);
                AddQuad(new Point3D(x0, y0, z1), new Point3D(x1, y0, z1), new Point3D(x1, y1, z1), new Point3D(x0, y1, z1), p01, p11, p10, p00, south);
                AddQuad(new Point3D(x0, y1, z1), new Point3D(x1, y1, z1), new Point3D(x1, y1, z0), new Point3D(x0, y1, z0), p00, p10, p11, p01, top);
                AddQuad(new Point3D(x0, y0, z0), new Point3D(x1, y0, z0), new Point3D(x1, y0, z1), new Point3D(x0, y0, z1), p00, p10, p11, p01, bottom);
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

            /// <summary>原始分辨率贴图（不放大）：图集反照率采样与 sprite alpha 裁剪用它，省掉逐张 512 放大拷贝。</summary>
            private BitmapSource LoadSource(string texture)
            {
                if (rawBitmaps.TryGetValue(texture, out BitmapSource cached))
                {
                    return cached;
                }
                BitmapSource source = ArmorTextureLoader.TryLoad(Path.Combine(textureDirectory, texture));
                rawBitmaps[texture] = source;
                if (source is not null)
                {
                    textures.Add(texture);
                }
                else
                {
                    missing.Add(texture);
                }
                return source;
            }


            /// <summary>最近邻整数倍放大：让 16×16 的方块纹素在 3D 双线性采样下仍保持清晰边界。</summary>
            private static BitmapSource UpscaleNearest(BitmapSource source)
            {
                int longest = Math.Max(source.PixelWidth, source.PixelHeight);
                if (longest <= 0 || longest >= TargetTextureSize)
                {
                    return source;
                }
                int factor = Math.Max(1, TargetTextureSize / longest);
                FormatConvertedBitmap converted = new(source, PixelFormats.Pbgra32, null, 0);
                int width = converted.PixelWidth;
                int height = converted.PixelHeight;
                int stride = width * 4;
                byte[] pixels = new byte[height * stride];
                converted.CopyPixels(pixels, stride, 0);
                int outWidth = width * factor;
                int outHeight = height * factor;
                int outStride = outWidth * 4;
                byte[] upscaled = new byte[outHeight * outStride];
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int sourceIndex = y * stride + x * 4;
                        byte b = pixels[sourceIndex];
                        byte g = pixels[sourceIndex + 1];
                        byte r = pixels[sourceIndex + 2];
                        byte a = pixels[sourceIndex + 3];
                        if (a == 0)
                        {
                            continue;
                        }
                        for (int dy = 0; dy < factor; dy++)
                        {
                            int row = (y * factor + dy) * outStride + x * factor * 4;
                            for (int dx = 0; dx < factor; dx++)
                            {
                                int target = row + dx * 4;
                                upscaled[target] = b;
                                upscaled[target + 1] = g;
                                upscaled[target + 2] = r;
                                upscaled[target + 3] = a;
                            }
                        }
                    }
                }
                BitmapSource crisp = BitmapSource.Create(outWidth, outHeight, 96, 96, PixelFormats.Pbgra32, null, upscaled, outStride);
                crisp.Freeze();
                return crisp;
            }

            /// <summary>只占位不建位图的材质：面片最终进运行时图集，几何只拿它作 paints 键，反照率由 GetPixels 直接采原始贴图。</summary>
            private DxMaterial CreateAtlasStub(StagePaint paint)
            {
                DxDiffuseMaterial stub = new()
                {
                    DiffuseColor = new DxColor4(1, 1, 1, 1),
                    EnableUnLit = true,
                };
                stub.Freeze();
                paints[stub] = paint;
                return stub;
            }

            /// <summary>把原始像素块（B,G,R,A）裁成独立纹理并生成最近邻采样的无光照实时材质。</summary>
            private DxMaterial CreateLiveMaterial(PixelBuffer buffer, int x, int y, int width, int height)
            {
                byte[] pixels = new byte[width * height * 4];
                for (int row = 0; row < height; row++)
                {
                    int source = ((y + row) * buffer.Width + x) * 4;
                    int target = row * width * 4;
                    for (int column = 0; column < width; column++)
                    {
                        pixels[target] = buffer.Pixels[source];
                        pixels[target + 1] = buffer.Pixels[source + 1];
                        pixels[target + 2] = buffer.Pixels[source + 2];
                        pixels[target + 3] = 255;
                        source += 4;
                        target += 4;
                    }
                }
                DxTextureModel texture = new(pixels, DxFormat.B8G8R8A8_UNorm, width, height);
                DxDiffuseMaterial material = new()
                {
                    DiffuseColor = new DxColor4(1, 1, 1, 1),
                    DiffuseMap = texture,
                    DiffuseMapSampler = DxSampler.PointSamplerWrap,
                    EnableUnLit = true,
                };
                material.Freeze();
                return material;
            }

            /// <summary>按方块单位平铺的贴图材质（UV 1 单位 = 1 格 = 1 张完整贴图）。</summary>
            private DxMaterial Texture(string texture, bool emissive = false, PreviewLightKind? light = null)
            {
                string key = (emissive ? "tile-em:" : "tile:") + (light is null ? "" : "light:" + light + ":") + texture;
                if (materials.TryGetValue(key, out DxMaterial cached))
                {
                    return cached;
                }
                StagePaint paint = new(StagePaintMode.Texture, texture, 0, 0, 1, 1, Colors.Transparent, emissive, false, light);
                DxMaterial material;
                if (LoadSource(texture) is null)
                {
                    material = Solid(FallbackColor(texture), emissive, light);
                }
                else if (light is null)
                {
                    material = CreateAtlasStub(paint);
                }
                else
                {
                    PixelBuffer buffer = GetPixels(texture);
                    material = CreateLiveMaterial(buffer, 0, 0, buffer.Width, buffer.Height);
                    paints[material] = paint;
                }
                materials[key] = material;
                return material;
            }

            /// <summary>单面整图映射（UV 归一化 0..1，不平铺、不裁剪）。</summary>
            private DxMaterial Face(string texture, bool emissive = false, PreviewLightKind? light = null)
            {
                string key = (emissive ? "face-em:" : "face:") + (light is null ? "" : "light:" + light + ":") + texture;
                if (materials.TryGetValue(key, out DxMaterial cached))
                {
                    return cached;
                }
                StagePaint paint = new(StagePaintMode.Face, texture, 0, 0, 1, 1, Colors.Transparent, emissive, false, light);
                DxMaterial material;
                if (LoadSource(texture) is null)
                {
                    material = Solid(FallbackColor(texture), emissive, light);
                }
                else if (light is null)
                {
                    material = CreateAtlasStub(paint);
                }
                else
                {
                    PixelBuffer buffer = GetPixels(texture);
                    material = CreateLiveMaterial(buffer, 0, 0, buffer.Width, buffer.Height);
                    paints[material] = paint;
                }
                materials[key] = material;
                return material;
            }

            /// <summary>裁剪原贴图的一块子矩形（按原图归一化 0..1 的 u0,v0,u1,v1，v 从图像顶部往下）贴到整个面；<paramref name="cutout"/> 为透明抠图面（非发光抠图面并入运行时图集，仅受控发光面走实时材质），<paramref name="light"/> 标出受该灯具等级控制的发光面（实时切换亮/灭材质），<paramref name="live"/> 强制要一张最近邻放大的清晰实时位图（如木柴/蜡烛这类需要亮灭成对切换的外观）。</summary>
            private DxMaterial Crop(string texture, double u0, double v0, double u1, double v1, bool emissive = false, bool cutout = false, PreviewLightKind? light = null, bool live = false)
            {
                string key = (emissive ? "crop-em:" : "crop:") + (live ? "live:" : "") + (cutout ? "cut:" : "") + (light is null ? "" : "light:" + light + ":") + texture + ":"
                    + u0.ToString("R") + ":" + v0.ToString("R") + ":" + u1.ToString("R") + ":" + v1.ToString("R");
                if (materials.TryGetValue(key, out DxMaterial cached))
                {
                    return cached;
                }
                bool isCutout = cutout || (texture != "flower_pot" && texture.StartsWith("flower_", StringComparison.Ordinal));
                StagePaint paint = new(StagePaintMode.Crop, texture, u0, v0, u1, v1, Colors.Transparent, emissive, isCutout, light);
                bool needsBitmap = live || emissive || cutout || isCutout || light is not null;
                // 非发光的透明抠图面（花盆口沿、盆栽植株）不再建实时纹理：像普通面一样只留图集占位，像素由 AddSpriteQuads 直接读取源贴图。
                bool cutoutAtlasOnly = isCutout && light is null;
                DxMaterial material;
                if (LoadSource(texture) is null)
                {
                    material = Solid(FallbackColor(texture), emissive, light, isCutout);
                }
                else if (!needsBitmap || cutoutAtlasOnly)
                {
                    material = CreateAtlasStub(paint);
                }
                else
                {
                    PixelBuffer buffer = GetPixels(texture);
                    int x = Math.Clamp((int)Math.Round(u0 * buffer.Width), 0, buffer.Width - 1);
                    int y = Math.Clamp((int)Math.Round(v0 * buffer.Height), 0, buffer.Height - 1);
                    int x2 = Math.Clamp((int)Math.Round(u1 * buffer.Width), x + 1, buffer.Width);
                    int y2 = Math.Clamp((int)Math.Round(v1 * buffer.Height), y + 1, buffer.Height);
                    material = CreateLiveMaterial(buffer, x, y, x2 - x, y2 - y);
                    paints[material] = paint;
                }
                materials[key] = material;
                return material;
            }


            private DxMaterial Solid(Color color, bool emissive = false, PreviewLightKind? light = null, bool cutout = false)
            {
                DxDiffuseMaterial material = new()
                {
                    DiffuseColor = new DxColor4(color.R / 255f, color.G / 255f, color.B / 255f, 1f),
                    EnableUnLit = true,
                };
                material.Freeze();
                paints[material] = new StagePaint(StagePaintMode.Solid, "", 0, 0, 1, 1, color, emissive, cutout, light);
                return material;
            }

            private static Color FallbackColor(string texture)
            {
                if (texture.StartsWith("stonebrick", StringComparison.Ordinal))
                {
                    return Color.FromRgb(0x8A, 0x8A, 0x82);
                }
                if (texture.StartsWith("flower_oxeye", StringComparison.Ordinal))
                {
                    return Color.FromRgb(0xE8, 0xE6, 0xDA);
                }
                if (texture.StartsWith("flower_tulip", StringComparison.Ordinal))
                {
                    return Color.FromRgb(0xE8, 0x90, 0x2E);
                }
                if (texture.StartsWith("glazed_terracotta_", StringComparison.Ordinal))
                {
                    return texture switch
                    {
                        "glazed_terracotta_cyan" => Color.FromRgb(0x2E, 0x9E, 0x9E),
                        "glazed_terracotta_yellow" => Color.FromRgb(0xE8, 0xB0, 0x3A),
                        "glazed_terracotta_orange" => Color.FromRgb(0xD8, 0x75, 0x2E),
                        "glazed_terracotta_black" => Color.FromRgb(0x2A, 0x26, 0x28),
                        "glazed_terracotta_red" => Color.FromRgb(0xB2, 0x22, 0x22),
                        _ => Color.FromRgb(0x80, 0x80, 0x80),
                    };
                }
                return texture switch
                {
                    "planks_spruce" => Color.FromRgb(0x6B, 0x4A, 0x2F),
                    "planks_oak" => Color.FromRgb(0xB0, 0x8A, 0x57),
                    "planks_acacia" => Color.FromRgb(0xC4, 0x6A, 0x2E),
                    "stripped_oak_log" => Color.FromRgb(0xC8, 0x9A, 0x67),
                    "stripped_dark_oak_log" => Color.FromRgb(0x4B, 0x3A, 0x26),
                    "stone_andesite_smooth" => Color.FromRgb(0x8E, 0x8E, 0x88),
                    "cobblestone" => Color.FromRgb(0x8A, 0x88, 0x84),
                    "polished_blackstone_bricks" => Color.FromRgb(0x34, 0x30, 0x3C),
                    "bookshelf" => Color.FromRgb(0x7A, 0x56, 0x32),
                    "dark_oak_trapdoor" => Color.FromRgb(0x3E, 0x2C, 0x1B),
                    "trapdoor" => Color.FromRgb(0x9A, 0x74, 0x46),
                    "iron_trapdoor" => Color.FromRgb(0xC4, 0xC6, 0xC8),
                    "hay_block_side" => Color.FromRgb(0xC6, 0xA6, 0x3B),
                    "hay_block_top" => Color.FromRgb(0xD8, 0xBF, 0x4A),
                    "barrel_side" => Color.FromRgb(0x8A, 0x64, 0x38),
                    "barrel_top" => Color.FromRgb(0xA0, 0x7C, 0x4A),
                    "barrel_bottom" => Color.FromRgb(0x7E, 0x5C, 0x34),
                    "decorated_pot_side" => Color.FromRgb(0xB5, 0x6F, 0x5C),
                    "decorated_pot_base" => Color.FromRgb(0x8A, 0x62, 0x52),
                    "campfire_log" => Color.FromRgb(0x6E, 0x4A, 0x2C),
                    "campfire_log_lit" => Color.FromRgb(0xD8, 0x6A, 0x26),
                    "fire_0" => Color.FromRgb(0xFF, 0x9A, 0x3C),
                    "lantern" => Color.FromRgb(0xFF, 0xC9, 0x6B),
                    "torch_on" => Color.FromRgb(0xFF, 0xB0, 0x40),
                    "flower_pot" => Color.FromRgb(0x9A, 0x5F, 0x42),
                    "potted_azalea_bush_plant" => Color.FromRgb(0x5C, 0x8A, 0x3A),
                    "ochre_froglight_side" => Color.FromRgb(0xE8, 0xD2, 0x92),
                    "ochre_froglight_top" => Color.FromRgb(0xF0, 0xE0, 0xA8),
                    "candles/white_candle" => Color.FromRgb(0xE8, 0xE6, 0xDC),
                    "huge_fungus/warped_trapdoor" => Color.FromRgb(0x2E, 0x8E, 0x88),
                    _ => Color.FromRgb(0x80, 0x80, 0x80),
                };
            }

            private void AddBox(Point3D min, Point3D max, DxMaterial all, params (BoxFace Face, DxMaterial DxMaterial)[] overrides)
                => AddBoxFaces(min, max, all, normalized: false, overrides);

            private void AddBoxNormalized(Point3D min, Point3D max, DxMaterial all, params (BoxFace Face, DxMaterial DxMaterial)[] overrides)
                => AddBoxFaces(min, max, all, normalized: true, overrides);

            private void AddBoxFaces(Point3D min, Point3D max, DxMaterial all, bool normalized, (BoxFace Face, DxMaterial DxMaterial)[] overrides)
            {
                solids.Add((min, max));
                double x0 = min.X, y0 = min.Y, z0 = min.Z;
                double x1 = max.X, y1 = max.Y, z1 = max.Z;
                double w = x1 - x0, h = y1 - y0, d = z1 - z0;

                // 平铺：UV 用方块单位；归一化：所有面 UV 落在 0..1。
                Point Uv(double u, double v, double uLength, double vLength)
                    => normalized ? new Point(u / uLength, v / vLength) : new Point(u, v);

                AddQuad(
                    new Point3D(x1, y0, z1), new Point3D(x1, y0, z0),
                    new Point3D(x1, y1, z0), new Point3D(x1, y1, z1),
                    Uv(0, h, d, h), Uv(d, h, d, h), Uv(d, 0, d, h), Uv(0, 0, d, h),
                    Pick(all, overrides, BoxFace.East));
                AddQuad(
                    new Point3D(x0, y0, z0), new Point3D(x0, y0, z1),
                    new Point3D(x0, y1, z1), new Point3D(x0, y1, z0),
                    Uv(0, h, d, h), Uv(d, h, d, h), Uv(d, 0, d, h), Uv(0, 0, d, h),
                    Pick(all, overrides, BoxFace.West));
                AddQuad(
                    new Point3D(x1, y0, z0), new Point3D(x0, y0, z0),
                    new Point3D(x0, y1, z0), new Point3D(x1, y1, z0),
                    Uv(0, h, w, h), Uv(w, h, w, h), Uv(w, 0, w, h), Uv(0, 0, w, h),
                    Pick(all, overrides, BoxFace.North));
                AddQuad(
                    new Point3D(x0, y0, z1), new Point3D(x1, y0, z1),
                    new Point3D(x1, y1, z1), new Point3D(x0, y1, z1),
                    Uv(0, h, w, h), Uv(w, h, w, h), Uv(w, 0, w, h), Uv(0, 0, w, h),
                    Pick(all, overrides, BoxFace.South));
                AddQuad(
                    new Point3D(x0, y1, z1), new Point3D(x1, y1, z1),
                    new Point3D(x1, y1, z0), new Point3D(x0, y1, z0),
                    Uv(0, 0, w, d), Uv(w, 0, w, d), Uv(w, d, w, d), Uv(0, d, w, d),
                    Pick(all, overrides, BoxFace.Top));
                AddQuad(
                    new Point3D(x0, y0, z0), new Point3D(x1, y0, z0),
                    new Point3D(x1, y0, z1), new Point3D(x0, y0, z1),
                    Uv(0, 0, w, d), Uv(w, 0, w, d), Uv(w, d, w, d), Uv(0, d, w, d),
                    Pick(all, overrides, BoxFace.Bottom));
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

            /// <summary>受控发光面（篝火火焰、蜡烛火苗等）在对应灯具 0 级时切到的压暗材质：把亮材质贴图乘固定暗蓝灰并保持无光照。</summary>
            private static DxMaterial CreateUnlitGlowMaterial(DxMaterial lit)
            {
                DxTextureModel map = null;
                if (lit is DxDiffuseMaterial diffuse)
                {
                    map = diffuse.DiffuseMap;
                }
                Color dim = Color.FromRgb(0x3C, 0x42, 0x54);
                DxDiffuseMaterial unlit = new()
                {
                    DiffuseColor = new DxColor4(dim.R / 255f, dim.G / 255f, dim.B / 255f, 1f),
                    DiffuseMap = map,
                    DiffuseMapSampler = DxSampler.PointSamplerWrap,
                    EnableUnLit = true,
                };
                unlit.Freeze();
                return unlit;
            }

            private void AddQuad(Point3D p0, Point3D p1, Point3D p2, Point3D p3,
                Point t0, Point t1, Point t2, Point t3, DxMaterial material)
            {
                double minX = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X));
                double minY = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
                double minZ = Math.Min(Math.Min(p0.Z, p1.Z), Math.Min(p2.Z, p3.Z));
                double maxX = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
                double maxY = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));
                double maxZ = Math.Max(Math.Max(p0.Z, p1.Z), Math.Max(p2.Z, p3.Z));
                bounds.Union(new Rect3D(minX, minY, minZ, maxX - minX, maxY - minY, maxZ - minZ));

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


            /// <summary>取受控发光面的实时槽：亮材质即 <paramref name="material"/>，灭灯材质由 <see cref="CreateUnlitGlowMaterial"/> 生成；只服务 <see cref="StagePaint.Light"/> 非空的面。</summary>
            private LiveSlot GetPaintSlot(DxMaterial material, StagePaint paint)
            {
                if (paintSlots.TryGetValue(material, out LiveSlot cached))
                {
                    return cached;
                }
                LiveSlot slot = new(material, CreateUnlitGlowMaterial(material), paint.Light.Value);
                paintSlots[material] = slot;
                liveSlots.Add(slot);
                return slot;
            }

            private LiveSlot GetCustomGlowSlot(string key, DxMaterial lit, DxMaterial unlit, PreviewLightKind kind)
            {
                if (customSlots.TryGetValue(key, out LiveSlot cached))
                {
                    return cached;
                }
                LiveSlot slot = new(lit, unlit, kind);
                customSlots[key] = slot;
                liveSlots.Add(slot);
                return slot;
            }

            private void AddSlotQuad(LiveSlot slot, Point3D p0, Point3D p1, Point3D p2, Point3D p3,
                Point t0, Point t1, Point t2, Point t3)
            {
                double minX = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X));
                double minY = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
                double minZ = Math.Min(Math.Min(p0.Z, p1.Z), Math.Min(p2.Z, p3.Z));
                double maxX = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
                double maxY = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));
                double maxZ = Math.Max(Math.Max(p0.Z, p1.Z), Math.Max(p2.Z, p3.Z));
                bounds.Union(new Rect3D(minX, minY, minZ, maxX - minX, maxY - minY, maxZ - minZ));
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
                        double minX = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X));
                        double minY = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y));
                        double minZ = Math.Min(Math.Min(p0.Z, p1.Z), Math.Min(p2.Z, p3.Z));
                        double maxX = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
                        double maxY = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));
                        double maxZ = Math.Max(Math.Max(p0.Z, p1.Z), Math.Max(p2.Z, p3.Z));
                        bounds.Union(new Rect3D(minX, minY, minZ, maxX - minX, maxY - minY, maxZ - minZ));
                    }
                }
            }

            /// <summary>把一块盒体的六个面直接排进预先分配的实时槽位（蜡烛、木柴这类亮/灭材质成对切换的物体）。</summary>
            private void AddBoxFacesToSlots(double x0, double x1, double y0, double y1, double z0, double z1,
                LiveSlot east, LiveSlot west, LiveSlot north, LiveSlot south, LiveSlot top, LiveSlot bottom)
            {
                Point p00 = new(0, 0), p10 = new(1, 0), p11 = new(1, 1), p01 = new(0, 1);
                AddSlotQuad(east, new Point3D(x1, y0, z1), new Point3D(x1, y0, z0), new Point3D(x1, y1, z0), new Point3D(x1, y1, z1), p01, p11, p10, p00);
                AddSlotQuad(west, new Point3D(x0, y0, z0), new Point3D(x0, y0, z1), new Point3D(x0, y1, z1), new Point3D(x0, y1, z0), p01, p11, p10, p00);
                AddSlotQuad(north, new Point3D(x1, y0, z0), new Point3D(x0, y0, z0), new Point3D(x0, y1, z0), new Point3D(x1, y1, z0), p01, p11, p10, p00);
                AddSlotQuad(south, new Point3D(x0, y0, z1), new Point3D(x1, y0, z1), new Point3D(x1, y1, z1), new Point3D(x0, y1, z1), p01, p11, p10, p00);
                AddSlotQuad(top, new Point3D(x0, y1, z1), new Point3D(x1, y1, z1), new Point3D(x1, y1, z0), new Point3D(x0, y1, z0), p00, p10, p11, p01);
                AddSlotQuad(bottom, new Point3D(x0, y0, z0), new Point3D(x1, y0, z0), new Point3D(x1, y0, z1), new Point3D(x0, y0, z1), p00, p10, p11, p01);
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
            #endregion
        }
    }
}
