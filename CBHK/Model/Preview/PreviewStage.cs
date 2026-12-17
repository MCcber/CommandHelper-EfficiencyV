using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CBHK.Utility.Data;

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

    /// <summary>小景里一盏点光源的描述（每次创建灯光时按它新建 PointLight 实例）。</summary>
    public sealed record PreviewLight(
        PreviewLightKind Kind,
        Point3D Position,
        Color Color,
        double Range,
        double ConstantAttenuation,
        double LinearAttenuation,
        double QuadraticAttenuation,
        Point3D BakePosition);

    /// <summary>小景每个面的贴图来源；离线烘焙按它把原版像素铺进图集。</summary>
    public enum StagePaintMode
    {
        Texture,
        Face,
        Crop,
        Solid,
    }

    /// <summary>一个面的材质描述：平铺 / 整图 / 裁剪 / 纯色，以及是否自发光、是否为透明抠图（花）。</summary>
    public sealed record StagePaint(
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

    /// <summary>一个四边形面（4 个顶点、4 个纹理坐标）及其材质描述；<see cref="PreviewStage.Faces"/> 的顺序和 <see cref="PreviewStage.Models"/> 一一对应。</summary>
    public sealed record StageFace(
        Point3D P0,
        Point3D P1,
        Point3D P2,
        Point3D P3,
        Point T0,
        Point T1,
        Point T2,
        Point T3,
        StagePaint Paint);

    /// <summary>
    /// 预览视口里的 L 形双墙切面中世纪壁炉客厅：11×11 方块的云杉/深橡木地板与两面 5 格高的暖色原木墙，
    /// 石砖墙裙、深色木梁与木檐口收边；壁炉主墙有大书架、石砖壁炉烟囱与窄书架，窗墙有釉陶瓦拼花与两扇自发光暖窗，
    /// 室内摆橙色沙发、釉陶大地毯、茶几、干草箱堆、边桌、木桶陶罐与灯笼蜡烛，全部用原版方块与贴图拼出。
    /// <para>
    /// 小景只做盔甲架的参照物，不参与模型、姿态、装备与发光轮廓的计算；地板顶面正好在 y=0，
    /// 盔甲架仍站在原点。大墙与地板合并成大盒平铺贴图，单块图案用归一面贴图；缺图改纯色并记进提示。
    /// </para>
    /// </summary>
    public sealed class PreviewStage
    {
        #region Field
        /// <summary>相对于运行目录的方块贴图目录。</summary>
        public const string TextureDirectory = @"Resource\Common\Image\Block";

        /// <summary>相对于运行目录的离线烘焙图集目录（日/夜基底 + 火把/灯笼/蜡烛/篝火四张光照层）。</summary>
        public const string BakeDirectory = @"Resource\Common\Image\StageBake";

        /// <summary>火把光照等级上限（0..14 级，默认满级）。</summary>
        public const int TorchMaxLightLevel = 14;

        /// <summary>灯笼光照等级上限（0..15 级，默认满级）。</summary>
        public const int LanternMaxLightLevel = 15;

        /// <summary>单根蜡烛光照等级上限（0..3 级，默认满级）。</summary>
        public const int CandleMaxLightLevel = 3;

        /// <summary>篝火光照等级上限（0..15 级，默认满级）。</summary>
        public const int FireplaceMaxLightLevel = 15;

        /// <summary>等级到线性光增益的感知指数：gain = (level / maxLevel) ^ 2.2。</summary>
        public const double LightLevelGamma = 2.2;

        private const int TargetTextureSize = 512;
        private const double PixelsPerBlock = 16.0;
        private static readonly Color SoilColor = Color.FromRgb(0x3E, 0x2A, 0x1E);
        private static readonly Color WickColor = Color.FromRgb(0x2B, 0x21, 0x18);
        private static readonly Color CandleFlameColor = Color.FromRgb(0xFF, 0xD2, 0x7A);
        private readonly BakeState bake;
        private readonly IReadOnlyList<SwitchableGlow> glows;
        private int torchLightLevel = TorchMaxLightLevel;
        private int lanternLightLevel = LanternMaxLightLevel;
        private int candleLightLevel = CandleMaxLightLevel;
        private int fireplaceLightLevel = FireplaceMaxLightLevel;
        private int lightVersion;
        private readonly SemaphoreSlim lightGate = new(1, 1);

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

        private PreviewStage(ModelVisual3D root, Rect3D bounds, List<GeometryModel3D> models, List<string> textures, List<PreviewLight> lights, List<StageFace> faces, BakeState bake, IReadOnlyList<SwitchableGlow> glows)
        {
            Root = root;
            Bounds = bounds;
            Models = models;
            Textures = textures;
            Lights = lights;
            Faces = faces;
            this.bake = bake;
            this.glows = glows;
        }

        #region Property
        /// <summary>小景根节点（只提供给视口的小景层，不进 <see cref="ModelScene"/>）。</summary>
        public ModelVisual3D Root { get; }

        /// <summary>整个小景的包围盒（地板、墙和家具，不含盔甲架）。</summary>
        public Rect3D Bounds { get; }

        /// <summary>每个面的模型，门禁用它核对材质与占位。</summary>
        public IReadOnlyList<GeometryModel3D> Models { get; }

        /// <summary>实际加载成功的贴图名（不含扩展名）。</summary>
        public IReadOnlyList<string> Textures { get; }

        /// <summary>小景里的暖色灯具（火把、灯笼、蜡烛与篝火）描述；四个滑块分别控制火把/灯笼/蜡烛/篝火。</summary>
        public IReadOnlyList<PreviewLight> Lights { get; }

        /// <summary>每个面的结构描述（与 <see cref="Models"/> 同序），离线烘焙导出器用它生成图集。</summary>
        public IReadOnlyList<StageFace> Faces { get; }

        /// <summary>是否使用 Blender Cycles 离线烘焙图集（自然光开关切日/夜图集）；false 时用实时材质与灯光。</summary>
        public bool IsBaked => bake is not null;

        /// <summary>火把光照等级（0..<see cref="TorchMaxLightLevel"/>，默认满级）。</summary>
        public int TorchLightLevel => torchLightLevel;

        /// <summary>灯笼光照等级（0..<see cref="LanternMaxLightLevel"/>，默认满级）。</summary>
        public int LanternLightLevel => lanternLightLevel;

        /// <summary>蜡烛光照等级（0..<see cref="CandleMaxLightLevel"/>，默认满级）。</summary>
        public int CandleLightLevel => candleLightLevel;

        /// <summary>篝火光照等级（0..<see cref="FireplaceMaxLightLevel"/>，默认满级）。</summary>
        public int FireplaceLightLevel => fireplaceLightLevel;
        #endregion

        #region 方法
        /// <summary>把 0..maxLevel 的等级换算成线性光增益：感知亮度占比的 <see cref="LightLevelGamma"/> 次方。</summary>
        public static double LightLevelGain(int level, int maxLevel)
        {
            if (maxLevel <= 0)
            {
                return 1.0;
            }
            double ratio = Math.Clamp(level, 0, maxLevel) / (double)maxLevel;
            return Math.Pow(ratio, LightLevelGamma);
        }

        /// <summary>
        /// 设置四个灯具的光照等级（火把 0..14、灯笼 0..15、蜡烛 0..3、篝火 0..15，默认满级；0 级不发光）。
        /// 烘焙模式会按新等级的线性光增益重新合成日/夜两张图集并切换灯具自发光面的亮/灭材质；实时模式只影响
        /// <see cref="CreateLights"/> 的点光颜色与自发光面材质。
        /// </summary>
        public void SetLightLevels(int torch, int lantern, int candle, int fireplace)
        {
            if (!UpdateLightLevels(torch, lantern, candle, fireplace))
            {
                return;
            }
            if (bake is null)
            {
                ApplyGlowMaterials();
                return;
            }
            lightVersion++;
            BakeState current = bake;
            (Material day, Material night) = ComposeBakedMaterials(current.Images,
                LightLevelGain(torchLightLevel, TorchMaxLightLevel),
                LightLevelGain(lanternLightLevel, LanternMaxLightLevel),
                LightLevelGain(candleLightLevel, CandleMaxLightLevel),
                LightLevelGain(fireplaceLightLevel, FireplaceMaxLightLevel));
            current.DayMaterial = day;
            current.NightMaterial = night;
            ApplyBakedMaterials();
        }

        /// <summary>
        /// 与 <see cref="SetLightLevels"/> 语义相同，但把两张 4096² 图集的混光与材质创建放到线程池；
        /// 回到调用线程（UI 线程）后只在版本仍是最新时换上结果，拖动滑块期间旧结果不会覆盖新等级。
        /// </summary>
        public async Task SetLightLevelsAsync(int torch, int lantern, int candle, int fireplace)
        {
            if (!UpdateLightLevels(torch, lantern, candle, fireplace))
            {
                return;
            }
            if (bake is null)
            {
                ApplyGlowMaterials();
                return;
            }
            int version = ++lightVersion;
            BakeState current = bake;
            StageBakeImages images = current.Images;
            double torchGain = LightLevelGain(torchLightLevel, TorchMaxLightLevel);
            double lanternGain = LightLevelGain(lanternLightLevel, LanternMaxLightLevel);
            double candleGain = LightLevelGain(candleLightLevel, CandleMaxLightLevel);
            double fireplaceGain = LightLevelGain(fireplaceLightLevel, FireplaceMaxLightLevel);
            await lightGate.WaitAsync();
            try
            {
                if (version != lightVersion)
                {
                    return;
                }
                (Material Day, Material Night) materials = await Task.Run(
                    () => ComposeBakedMaterials(images, torchGain, lanternGain, candleGain, fireplaceGain));
                if (version != lightVersion)
                {
                    return;
                }
                current.DayMaterial = materials.Day;
                current.NightMaterial = materials.Night;
                ApplyBakedMaterials();
            }
            finally
            {
                lightGate.Release();
            }
        }

        private bool UpdateLightLevels(int torch, int lantern, int candle, int fireplace)
        {
            int nextTorch = Math.Clamp(torch, 0, TorchMaxLightLevel);
            int nextLantern = Math.Clamp(lantern, 0, LanternMaxLightLevel);
            int nextCandle = Math.Clamp(candle, 0, CandleMaxLightLevel);
            int nextFireplace = Math.Clamp(fireplace, 0, FireplaceMaxLightLevel);
            if (nextTorch == torchLightLevel && nextLantern == lanternLightLevel && nextCandle == candleLightLevel
                && nextFireplace == fireplaceLightLevel)
            {
                return false;
            }
            torchLightLevel = nextTorch;
            lanternLightLevel = nextLantern;
            candleLightLevel = nextCandle;
            fireplaceLightLevel = nextFireplace;
            return true;
        }

        private static (Material Day, Material Night) ComposeBakedMaterials(StageBakeImages images,
            double torchGain, double lanternGain, double candleGain, double fireplaceGain)
        {
            const double dayScale = ModelLighting.DaylightStageLightScale;
            (byte[] dayPixels, byte[] nightPixels) = StageBakeComposer.ComposeDayNight(
                images.DayBase, images.NightBase, images.Torch, images.Lantern, images.Candle, images.Fireplace,
                dayScale * torchGain, dayScale * lanternGain, dayScale * candleGain, dayScale * fireplaceGain,
                torchGain, lanternGain, candleGain, fireplaceGain);
            Material day = CreateBakedMaterial(dayPixels, images.Width, images.Height);
            Material night = CreateBakedMaterial(nightPixels, images.Width, images.Height);
            return (day, night);
        }

        private int LightLevelFor(PreviewLightKind kind) => kind switch
        {
            PreviewLightKind.Torch => torchLightLevel,
            PreviewLightKind.Lantern => lanternLightLevel,
            PreviewLightKind.Candle => candleLightLevel,
            PreviewLightKind.Fireplace => fireplaceLightLevel,
            _ => 0,
        };

        /// <summary>0 级灯具的灯芯/玻璃/余烬/火焰切到压暗材质，任何等级大于 0 时切回原自发光材质。</summary>
        private void ApplyGlowMaterials()
        {
            foreach (SwitchableGlow glow in glows)
            {
                Material material = LightLevelFor(glow.Kind) > 0 ? glow.Lit : glow.Unlit;
                glow.Model.Material = material;
                glow.Model.BackMaterial = material;
            }
        }

        /// <summary>烘焙模式下切换日/夜图集；实时模式下不做事（实时模式由 <see cref="ModelLighting"/> 与视口灯光负责）。</summary>
        public void SetNaturalLight(bool naturalLight)
        {
            if (bake is null)
            {
                return;
            }
            bake.NaturalLight = naturalLight;
            ApplyBakedMaterials();
        }

        private void ApplyBakedMaterials()
        {
            if (bake is null)
            {
                return;
            }
            bool naturalLight = bake.NaturalLight;
            Material material = naturalLight ? bake.DayMaterial : bake.NightMaterial;
            foreach (GeometryModel3D model in bake.Models)
            {
                model.Material = material;
                model.BackMaterial = material;
            }
            foreach (CutoutModel cutout in bake.Cutouts)
            {
                Material cutoutMaterial = naturalLight ? cutout.Day : cutout.Night;
                cutout.Model.Material = cutoutMaterial;
                cutout.Model.BackMaterial = cutoutMaterial;
            }
            ApplyGlowMaterials();
        }
        #endregion

        #region 嵌套类型
        private sealed record CutoutModel(GeometryModel3D Model, Material Day, Material Night);

        private sealed record SwitchableGlow(GeometryModel3D Model, Material Lit, Material Unlit, PreviewLightKind Kind);

        private sealed class StageBakeImages
        {
            public int Width { get; init; }

            public int Height { get; init; }

            public byte[] DayBase { get; init; }

            public byte[] NightBase { get; init; }

            public byte[] Torch { get; init; }

            public byte[] Lantern { get; init; }

            public byte[] Candle { get; init; }

            public byte[] Fireplace { get; init; }
        }

        private sealed class BakeState
        {
            public List<GeometryModel3D> Models { get; } = [];

            public List<CutoutModel> Cutouts { get; } = [];

            public Material DayMaterial { get; set; }

            public Material NightMaterial { get; set; }

            public StageBakeImages Images { get; init; }

            public bool NaturalLight { get; set; } = true;

            public int NextRect { get; set; }
        }
        #endregion

        #region 方法
        /// <summary>按当前小景灯具新建点光源实例（不能把同一 Model3D 实例同时挂到两个视口，所以每次调用都新建）。
        /// <paramref name="intensityScale"/> 给颜色通道整体缩放，关闭自然光时传 1，白天传 <see cref="ModelLighting.DaylightStageLightScale"/>。</summary>
        public IReadOnlyList<Light> CreateLights(double intensityScale = 1.0)
        {
            double scale = double.IsNaN(intensityScale) || double.IsInfinity(intensityScale)
                ? 1.0
                : Math.Clamp(intensityScale, 0.0, 1.0);
            List<Light> result = new(Lights.Count);
            foreach (PreviewLight item in Lights)
            {
                double weight = item.Kind switch
                {
                    PreviewLightKind.Torch => LightLevelGain(torchLightLevel, TorchMaxLightLevel),
                    PreviewLightKind.Lantern => LightLevelGain(lanternLightLevel, LanternMaxLightLevel),
                    PreviewLightKind.Candle => LightLevelGain(candleLightLevel, CandleMaxLightLevel),
                    PreviewLightKind.Fireplace => LightLevelGain(fireplaceLightLevel, FireplaceMaxLightLevel),
                    _ => 1.0,
                };
                double kindScale = scale * weight;
                Color color = Color.FromRgb(
                    ScaleChannel(item.Color.R, kindScale),
                    ScaleChannel(item.Color.G, kindScale),
                    ScaleChannel(item.Color.B, kindScale));
                PointLight point = new(color, item.Position)
                {
                    Range = item.Range,
                    ConstantAttenuation = item.ConstantAttenuation,
                    LinearAttenuation = item.LinearAttenuation,
                    QuadraticAttenuation = item.QuadraticAttenuation,
                };
                point.Freeze();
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
        /// 优先加载随程序发布的 Blender Cycles 离线烘焙图集（16 次反弹），每个烘焙面直接用法线无关的
        /// 不透明 <see cref="DiffuseMaterial"/> + 纯白环境光显示图集原色，花等透明抠图面仍用实时材质；图集缺失或损坏时退回实时小景并写进提示。
        /// </summary>
        public static PreviewStage CreateBakedDefault(out string note)
        {
            string blockDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, TextureDirectory);
            string[] files = GetBakedAtlasFiles();
            try
            {
                if (AllBakedAtlasesExist(files))
                {
                    BakedAtlasPreparation preparation = PrepareBakedAtlas(files);
                    return BuildBakedStage(blockDirectory, preparation, out note);
                }
            }
            catch (Exception exception) when (exception is IOException or NotSupportedException or InvalidOperationException
                or ArgumentException or IndexOutOfRangeException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
            }
            return CreateLiveFallback(blockDirectory, out note);
        }

        /// <summary>
        /// 与 <see cref="CreateBakedDefault"/> 相同，但把六张图集解码、日/夜混光和冻结材质创建放到线程池，
        /// 回到调用线程（UI 线程）后只做 Builder.Build 与绑定，窗口 Loaded 时不再阻塞首帧。
        /// </summary>
        public static async Task<(PreviewStage Stage, string Note)> CreateBakedDefaultAsync()
        {
            string blockDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, TextureDirectory);
            string[] files = GetBakedAtlasFiles();
            try
            {
                if (AllBakedAtlasesExist(files))
                {
                    BakedAtlasPreparation preparation = await Task.Run(() => PrepareBakedAtlas(files));
                    PreviewStage stage = BuildBakedStage(blockDirectory, preparation, out string note);
                    return (stage, note);
                }
            }
            catch (Exception exception) when (exception is IOException or NotSupportedException or InvalidOperationException
                or ArgumentException or IndexOutOfRangeException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
            }
            PreviewStage live = CreateLiveFallback(blockDirectory, out string liveNote);
            return (live, liveNote);
        }

        private static string[] GetBakedAtlasFiles()
        {
            string bakeDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, BakeDirectory);
            return
            [
                Path.Combine(bakeDirectory, "stage_day.png"),
                Path.Combine(bakeDirectory, "stage_night.png"),
                Path.Combine(bakeDirectory, "stage_light_torch.png"),
                Path.Combine(bakeDirectory, "stage_light_lantern.png"),
                Path.Combine(bakeDirectory, "stage_light_candle.png"),
                Path.Combine(bakeDirectory, "stage_light_fireplace.png"),
            ];
        }
        #endregion

        /// <summary>后台线程可完成的图集准备结果：解码后的六层像素与已合成的日/夜冻结材质。</summary>
        private sealed record BakedAtlasPreparation(StageBakeImages Images, Material DayMaterial, Material NightMaterial);

        #region 方法
        private static bool AllBakedAtlasesExist(string[] files)
        {
            foreach (string file in files)
            {
                if (!File.Exists(file))
                {
                    return false;
                }
            }
            return true;
        }

        private static BakedAtlasPreparation PrepareBakedAtlas(string[] files)
        {
            byte[][] layers = new byte[files.Length][];
            // 并行解码 6 张 4096² 图集（每张解码/转换/输出瞬时约 190 MiB），限制 3 路以免同时解码撑高瞬时内存。
            Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = 3 }, index =>
            {
                layers[index] = LoadBakedPixels(files[index]);
            });
            StageBakeImages images = new()
            {
                Width = PreviewStageBakeData.Width,
                Height = PreviewStageBakeData.Height,
                DayBase = layers[0],
                NightBase = layers[1],
                Torch = layers[2],
                Lantern = layers[3],
                Candle = layers[4],
                Fireplace = layers[5],
            };
            const double dayScale = ModelLighting.DaylightStageLightScale;
            (byte[] dayPixels, byte[] nightPixels) = StageBakeComposer.ComposeDayNight(
                images.DayBase, images.NightBase, images.Torch, images.Lantern, images.Candle, images.Fireplace,
                dayScale, dayScale, dayScale, dayScale,
                1.0, 1.0, 1.0, 1.0);
            // 两张图转冻结 BitmapSource/ImageBrush/DiffuseMaterial 互相独立，并行创建后可跨线程交给 UI。
            Task<Material> dayMaterial = Task.Run(() => CreateBakedMaterial(dayPixels, images.Width, images.Height));
            Task<Material> nightMaterial = Task.Run(() => CreateBakedMaterial(nightPixels, images.Width, images.Height));
            return new BakedAtlasPreparation(images, dayMaterial.GetAwaiter().GetResult(), nightMaterial.GetAwaiter().GetResult());
        }

        private static PreviewStage BuildBakedStage(string blockDirectory, BakedAtlasPreparation preparation, out string note)
        {
            BakeState bake = new()
            {
                Images = preparation.Images,
                DayMaterial = preparation.DayMaterial,
                NightMaterial = preparation.NightMaterial,
            };
            Builder builder = new(blockDirectory, bake);
            PreviewStage stage = builder.Build();
            note = builder.Note;
            return stage;
        }

        private static PreviewStage CreateLiveFallback(string blockDirectory, out string note)
        {
            PreviewStage live = Create(blockDirectory, out note);
            const string fallback = "缺少离线烘焙图集，已改用实时照明";
            note = string.IsNullOrEmpty(note) ? fallback : note + "；" + fallback;
            return live;
        }

        private static byte[] LoadBakedPixels(string path)
        {
            BitmapImage image = new();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.EndInit();
            FormatConvertedBitmap converted = new(image, PixelFormats.Bgr32, null, 0);
            converted.Freeze();
            int width = converted.PixelWidth;
            int height = converted.PixelHeight;
            if (width != PreviewStageBakeData.Width || height != PreviewStageBakeData.Height)
            {
                throw new InvalidOperationException("烘焙图集尺寸不匹配：" + Path.GetFileName(path) + " " + width + "x" + height);
            }
            byte[] pixels = new byte[width * height * 4];
            converted.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }

        private static Material CreateBakedMaterial(byte[] pixels, int width, int height)
        {
            BitmapSource image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
            image.Freeze();
            ImageBrush brush = new(image)
            {
                TileMode = TileMode.None,
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, 1, 1),
                Stretch = Stretch.Fill,
            };
            brush.Freeze();
            // 烘焙图集已含光照，必须用不透明的漫反射材质 + 纯白环境光显示：
            // WPF 的 EmissiveMaterial 走加法混合且不写深度，重叠面会叠加发白、背面穿透。
            DiffuseMaterial material = new(brush)
            {
                Color = Colors.White,
            };
            material.Freeze();
            return material;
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
            private readonly BakeState bake;
            private readonly List<GeometryModel3D> models = [];
            private readonly List<string> textures = [];
            private readonly List<PreviewLight> lights = [];
            private readonly List<StageFace> faces = [];
            private readonly List<string> missing = [];
            private readonly Dictionary<string, Material> materials = new(StringComparer.Ordinal);
            private readonly Dictionary<string, BitmapSource> bitmaps = new(StringComparer.Ordinal);
            private readonly Dictionary<Material, StagePaint> paints = new(ReferenceEqualityComparer.Instance);
            private readonly List<SwitchableGlow> glows = [];
            private readonly Model3DGroup group = new();
            private Rect3D bounds = Rect3D.Empty;
            #endregion

            public Builder(string textureDirectory, BakeState bake = null)
            {
                this.textureDirectory = textureDirectory;
                this.bake = bake;
            }

            public string Note => missing.Count == 0 ? "" : "缺少小景贴图：" + string.Join("、", missing) + "，已改用纯色代替";

            #region 方法
            public PreviewStage Build()
            {
                BuildRoom();
                BuildFurniture();
                if (bake is not null && bake.NextRect != PreviewStageBakeData.FaceCount)
                {
                    throw new InvalidOperationException("烘焙面数不匹配：" + bake.NextRect + " / " + PreviewStageBakeData.FaceCount);
                }
                ModelVisual3D root = new() { Content = group };
                return new PreviewStage(root, bounds, models, textures, lights, faces, bake, glows);
            }


            private void B(double x0, double x1, double y0, double y1, double z0, double z1, Material all, params (BoxFace Face, Material Material)[] overrides)
                => AddBox(new Point3D(x0, y0, z0), new Point3D(x1, y1, z1), all, overrides);

            private void NBox(double x0, double x1, double y0, double y1, double z0, double z1, Material all, params (BoxFace Face, Material Material)[] overrides)
                => AddBoxNormalized(new Point3D(x0, y0, z0), new Point3D(x1, y1, z1), all, overrides);

            private void BuildRoom()
            {
                Material floor = Texture("planks_oak");
                Material rim = Texture("planks_spruce");
                Material darkLog = Texture("stripped_dark_oak_log");
                Material stone = Texture("stonebrick");
                Material cobble = Texture("cobblestone");
                Material shelfTop = Texture("planks_oak");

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
                Material orange = Face("glazed_terracotta_orange");
                Material cyan = Face("glazed_terracotta_cyan");
                Material yellow = Face("glazed_terracotta_yellow");
                Material winSide = Face("ochre_froglight_side", emissive: true);
                Material winCap = Face("ochre_froglight_top", emissive: true);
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
                        Material tile = Face(border ? "glazed_terracotta_black" : "glazed_terracotta_red");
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
                Material planks = Texture("planks_oak");
                Material shelfSide = Face("bookshelf");
                Material shelfCap = Face("planks_oak");
                Material column = Face("stripped_oak_log");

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

                BuildLanternStanding(2.5, 4.0, 4.5, new Vector3D(0, 0.45, -0.60));
                BuildFlowerPot(3.5, 4.0, 4.5, "potted_azalea_bush_plant", true);
            }

            private void BuildNarrowShelfUnit()
            {
                Material planks = Texture("planks_oak");
                Material shelfSide = Face("bookshelf");
                Material shelfCap = Face("planks_oak");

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
                Material stone = Face("stonebrick");
                Material carved = Face("stonebrick_carved");
                Material dark = Face("polished_blackstone_bricks");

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
                    8.0, 1.0, 0.32, 0.16,
                    new Point3D(-1.0, 0.65, 3.60)));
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
                AddCandleLight(-2.6, 1.62, 0.45, 0.35);
                BuildFlowerPot(-1.5, 1.0 + 3.0 / 16.0, 0.5, null, false);
            }

            private void BuildLeftFrontFurniture()
            {
                Material planks = Texture("planks_oak");
                // 左前 2×1 工作桌：木板桌身 + 橡木活板门桌面。
                B(3, 5, 0, 1, -2, -1, planks);
                TrapdoorHorizontal(3, 1, -2, true, "trapdoor");
                TrapdoorHorizontal(4, 1, -2, true, "trapdoor");

                // 左前 1×1 蜡烛小桌 + 三支白蜡烛。
                B(2, 3, 0, 1, -5, -4, planks);
                TrapdoorHorizontal(2, 1, -5, true, "trapdoor");
                AddCandleCluster(2.5, 1.0 + 3.0 / 16.0, -4.5,
                    [(-0.07, 0.08, 5), (0.09, 0.05, 6), (-0.02, -0.08, 4)]);
                AddCandleLight(2.5, 1.62, -4.5, 0.35);

                // 地面前排装饰陶罐与木桶。
                BuildDecoratedPot(0.5, 0.0, -4.5);
                BuildBarrel(3, 0, -5);
            }

            private void BuildHayStack()
            {
                Material haySide = Face("hay_block_side");
                Material hayTop = Face("hay_block_top");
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
                BuildLanternHanging(-4.5, 4.0, 4.5, new Vector3D(0.55, 0.35, -0.35));
            }

            private void BuildBarrel(int bx, int by, int bz)
            {
                CubeCell(bx, by, bz, Face("barrel_side"), Face("barrel_top"), Face("barrel_bottom"));
            }

            private void BuildDecoratedPot(double cx, double baseY, double cz)
            {
                const double half = 7.0 / 16.0;
                Material side = Crop("decorated_pot_side", 1.0 / 16.0, 0, 15.0 / 16.0, 1);
                Material capTop = Crop("decorated_pot_base", 14.0 / 32.0, 12.0 / 32.0, 28.0 / 32.0, 26.0 / 32.0);
                Material capBottom = Crop("decorated_pot_base", 0, 12.0 / 32.0, 14.0 / 32.0, 26.0 / 32.0);
                Material mouth = Crop("decorated_pot_base", 10.0 / 32.0, 2.0 / 32.0, 14.0 / 32.0, 6.0 / 32.0);
                Box6(cx - half, cx + half, baseY, baseY + 1.0, cz - half, cz + half,
                    side, side, side, side, capTop, capBottom);
                AddTopQuad(cx - 4.0 / 16.0, cx + 4.0 / 16.0, cz - 4.0 / 16.0, cz + 4.0 / 16.0, baseY + 1.003, mouth, 0);
            }

            private void BuildCampfire(int bx, int by, int bz, double lift = 0.0)
            {
                double x0 = bx, x1 = bx + 1, y0 = by + lift, z0 = bz, z1 = bz + 1;
                Material logSide = Crop("campfire_log", 0, 0, 1, 4.0 / 16.0);
                Material logEnd = Crop("campfire_log", 0, 4.0 / 16.0, 4.0 / 16.0, 8.0 / 16.0);
                Material logTop = Crop("campfire_log", 0, 0, 1, 4.0 / 16.0);
                Material coal = Crop("campfire_log_lit", 0, 8.0 / 64.0, 1, 16.0 / 64.0, emissive: true, light: PreviewLightKind.Fireplace);
                Material fire = Crop("fire_0", 0, 48.0 / 512.0, 1, 64.0 / 512.0, emissive: true, cutout: true, light: PreviewLightKind.Fireplace);

                // 交叉原木（2 根沿 X、2 根沿 Z，Z 向略高 1 像素避免共面重叠）：长侧面取原木木纹条、端面取年轮小块。
                for (int i = 0; i < 2; i++)
                {
                    double off = (i == 0 ? 2.0 : 10.0) / 16.0;
                    Box6(x0, x1, y0, y0 + 4.0 / 16.0, z0 + off, z0 + off + 4.0 / 16.0,
                        logEnd, logEnd, logSide, logSide, logTop, logTop);
                    Box6(x0 + off, x0 + off + 4.0 / 16.0, y0 + 1.0 / 16.0, y0 + 5.0 / 16.0, z0, z1,
                        logSide, logSide, logEnd, logEnd, logTop, logTop);
                }

                // 炭床与交叉火焰片（贴图按原版 UV 图集分区裁剪）。
                AddTopQuad(x0, x1, z0, z1, y0 + 0.5 / 16.0, coal, 0);
                double cx = bx + 0.5, cz = bz + 0.5;
                double fw = 7.0 / 16.0;
                double fy0 = y0 + 4.0 / 16.0;
                double fy1 = y0 + 18.0 / 16.0;
                AddQuad(
                    new Point3D(cx - fw, fy0, cz), new Point3D(cx + fw, fy0, cz),
                    new Point3D(cx + fw, fy1, cz), new Point3D(cx - fw, fy1, cz),
                    new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0), fire);
                AddQuad(
                    new Point3D(cx, fy0, cz + fw), new Point3D(cx, fy0, cz - fw),
                    new Point3D(cx, fy1, cz - fw), new Point3D(cx, fy1, cz + fw),
                    new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0), fire);
            }

            private void AddCandleCluster(double cx, double baseY, double cz, (double Dx, double Dz, int HeightPx)[] candles)
            {
                const double half = 1.0 / 16.0;
                Material cap = Crop("candles/white_candle", 0, 8.0 / 16.0, 2.0 / 16.0, 10.0 / 16.0);
                Material flame = Crop("fire_0", 6.0 / 16.0, 56.0 / 512.0, 10.0 / 16.0, 64.0 / 512.0, emissive: true, cutout: true, light: PreviewLightKind.Candle);
                foreach ((double dx, double dz, int heightPx) in candles)
                {
                    double x = cx + dx;
                    double z = cz + dz;
                    double h = heightPx / 16.0;
                    Material side = Crop("candles/white_candle", 0, 1.0 - heightPx / 16.0, 2.0 / 16.0, 1);
                    Box6(x - half, x + half, baseY, baseY + h, z - half, z + half,
                        side, side, side, side, cap, cap);

                    double fy0 = baseY + h;
                    double fy1 = fy0 + 4.0 / 16.0;
                    AddQuad(
                        new Point3D(x - half, fy0, z), new Point3D(x + half, fy0, z),
                        new Point3D(x + half, fy1, z), new Point3D(x - half, fy1, z),
                        new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0), flame);
                    AddQuad(
                        new Point3D(x, fy0, z + half), new Point3D(x, fy0, z - half),
                        new Point3D(x, fy1, z - half), new Point3D(x, fy1, z + half),
                        new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0), flame);
                }
            }

            private void AddCandleLight(double x, double y, double z, double offsetY)
            {
                Point3D pos = new(x, y, z);
                lights.Add(new PreviewLight(
                    PreviewLightKind.Candle, pos, Color.FromRgb(205, 150, 74),
                    2.8, 1.0, 0.6, 0.3, new Point3D(x, y + offsetY, z)));
            }

            private void BuildFlowerPot(double cx, double baseY, double cz, string plantTexture, bool bush)
            {
                const double half = 3.0 / 16.0;
                Material potSide = Crop("flower_pot", 4.0 / 16.0, 8.0 / 16.0, 12.0 / 16.0, 1);
                Box6(cx - half, cx + half, baseY, baseY + 6.0 / 16.0, cz - half, cz + half,
                    potSide, potSide, potSide, potSide, potSide, potSide);
                if (plantTexture is null)
                {
                    return;
                }

                Material plant = Crop(plantTexture, 0, 0, 1, 1, cutout: true);
                double low = baseY + 6.0 / 16.0;
                double high = baseY + 1.0;
                double spread = bush ? 5.0 / 16.0 : 5.0 / 16.0;
                AddQuad(
                    new Point3D(cx - spread, low, cz), new Point3D(cx + spread, low, cz),
                    new Point3D(cx + spread, high, cz), new Point3D(cx - spread, high, cz),
                    new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0), plant);
                AddQuad(
                    new Point3D(cx, low, cz + spread), new Point3D(cx, low, cz - spread),
                    new Point3D(cx, high, cz - spread), new Point3D(cx, high, cz + spread),
                    new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0), plant);
            }

            private void BuildLanternStanding(double cx, double baseY, double cz, Vector3D bakeOffset)
            {
                const double half = 3.0 / 16.0;
                Material glass = Crop("lantern", 0, 3.0 / 48.0, 6.0 / 16.0, 8.0 / 48.0, emissive: true, light: PreviewLightKind.Lantern);
                Material dark = Crop("lantern", 0, 8.0 / 48.0, 6.0 / 16.0, 12.0 / 48.0);
                Material cap = Crop("lantern", 0, 2.0 / 48.0, 6.0 / 16.0, 4.0 / 48.0);
                Box6(cx - half, cx + half, baseY, baseY + 3.0 / 16.0, cz - half, cz + half, dark, dark, dark, dark, dark, dark);
                Box6(cx - half, cx + half, baseY + 3.0 / 16.0, baseY + 8.0 / 16.0, cz - half, cz + half, glass, glass, glass, glass, cap, dark);
                Box6(cx - half, cx + half, baseY + 8.0 / 16.0, baseY + 10.0 / 16.0, cz - half, cz + half, cap, cap, cap, cap, cap, cap);
                Box6(cx - 1.0 / 16.0, cx + 1.0 / 16.0, baseY + 10.0 / 16.0, baseY + 12.0 / 16.0, cz - 1.0 / 16.0, cz + 1.0 / 16.0, dark, dark, dark, dark, dark, dark);
                Point3D pos = new(cx, baseY + 5.5 / 16.0, cz);
                lights.Add(new PreviewLight(PreviewLightKind.Lantern, pos, Color.FromRgb(242, 164, 84), 5.0, 1.0, 0.5, 0.25, pos + bakeOffset));
            }

            private void BuildLanternHanging(double cx, double topY, double cz, Vector3D bakeOffset)
            {
                const double half = 3.0 / 16.0;
                const double q = 1.0 / 16.0;
                Material glass = Crop("lantern", 0, 3.0 / 48.0, 6.0 / 16.0, 8.0 / 48.0, emissive: true, light: PreviewLightKind.Lantern);
                Material dark = Crop("lantern", 0, 8.0 / 48.0, 6.0 / 16.0, 12.0 / 48.0);
                Material cap = Crop("lantern", 0, 2.0 / 48.0, 6.0 / 16.0, 4.0 / 48.0);
                Box6(cx - q, cx + q, topY - 4.0 / 16.0, topY, cz - q, cz + q, dark, dark, dark, dark, dark, dark);
                Box6(cx - half, cx + half, topY - 6.0 / 16.0, topY - 4.0 / 16.0, cz - half, cz + half, cap, cap, cap, cap, cap, cap);
                Box6(cx - half, cx + half, topY - 11.0 / 16.0, topY - 6.0 / 16.0, cz - half, cz + half, glass, glass, glass, glass, cap, dark);
                Box6(cx - half, cx + half, topY - 14.0 / 16.0, topY - 11.0 / 16.0, cz - half, cz + half, dark, dark, dark, dark, dark, dark);
                Point3D pos = new(cx, topY - 8.5 / 16.0, cz);
                lights.Add(new PreviewLight(PreviewLightKind.Lantern, pos, Color.FromRgb(242, 164, 84), 5.0, 1.0, 0.5, 0.25, pos + bakeOffset));
            }

            private void AddOrientedPrism(Point3D start, Vector3D axis, Vector3D side, double half, double length, Material material)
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
                Material stick = Crop("torch_on", 7.0 / 16.0, 8.0 / 16.0, 9.0 / 16.0, 1);
                Material flame = Crop("torch_on", 7.0 / 16.0, 6.0 / 16.0, 9.0 / 16.0, 8.0 / 16.0, emissive: true, light: PreviewLightKind.Torch);
                AddOrientedPrism(wallPoint + axis * (-2.0 / 16.0), axis, sideDir, half, 8.0 / 16.0, stick);
                AddOrientedPrism(wallPoint + axis * (6.0 / 16.0), axis, sideDir, half, 2.0 / 16.0, flame);
                Point3D lightPos = wallPoint + axis * (7.0 / 16.0);
                Point3D bakePos = onZWall ? new Point3D(across, lightPos.Y, wallCoord - 0.65) : new Point3D(wallCoord + 0.65, lightPos.Y, across);
                lights.Add(new PreviewLight(PreviewLightKind.Torch, lightPos, Color.FromRgb(255, 196, 112), 6.5, 1.0, 0.4, 0.2, bakePos));
            }

            private void CubeCell(int bx, int by, int bz, Material side, Material top = null, Material bottom = null)
                => Box6(bx, bx + 1, by, by + 1, bz, bz + 1, side, side, side, side, top ?? side, bottom ?? side);

            private void Box6(double x0, double x1, double y0, double y1, double z0, double z1,
                Material east, Material west, Material north, Material south, Material top, Material bottom)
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
                Material side = Crop(texture, 0, top ? 0.0 : 0.5, 1, top ? 0.5 : 1.0);
                Material cap = Face(texture);
                Box6(bx, bx + 1, y0, y1, bz, bz + 1, side, side, side, side, cap, cap);
            }

            private void PanelZ(int bx, int by, double wallZ, string texture, bool towardNegativeZ)
            {
                double z0 = towardNegativeZ ? wallZ - 3.0 / 16.0 : wallZ;
                double z1 = towardNegativeZ ? wallZ : wallZ + 3.0 / 16.0;
                Material face = Face(texture);
                Material edgeX = Crop(texture, 0, 0, 3.0 / 16.0, 1);
                Material edgeY = Crop(texture, 0, 0, 1, 3.0 / 16.0);
                Box6(bx, bx + 1, by, by + 1, z0, z1, edgeX, edgeX, face, face, edgeY, edgeY);
            }

            private void PanelX(double wallX, int by, int bz, string texture, bool towardPositiveX)
            {
                double x0 = towardPositiveX ? wallX : wallX - 3.0 / 16.0;
                double x1 = towardPositiveX ? wallX + 3.0 / 16.0 : wallX;
                Material face = Face(texture);
                Material edge = Crop(texture, 0, 0, 3.0 / 16.0, 1);
                Box6(x0, x1, by, by + 1, bz, bz + 1, face, face, edge, edge, edge, edge);
            }

            private void TrapdoorHorizontal(int bx, int by, int bz, bool bottomHalf, string texture)
            {
                double y0 = by + (bottomHalf ? 0 : 13.0 / 16.0);
                double y1 = by + (bottomHalf ? 3.0 / 16.0 : 1);
                Material face = Face(texture);
                Material edge = Crop(texture, 0, 0, 1, 3.0 / 16.0);
                Box6(bx, bx + 1, y0, y1, bz, bz + 1, edge, edge, edge, edge, face, face);
            }

            private void AddTopQuad(double x0, double x1, double z0, double z1, double y, Material material, int rotation)
            {
                Point3D p0 = new(x0, y, z1), p1 = new(x1, y, z1), p2 = new(x1, y, z0), p3 = new(x0, y, z0);
                Point[] c = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];
                int r = ((rotation % 4) + 4) % 4;
                AddQuad(p0, p1, p2, p3, c[r], c[(r + 1) % 4], c[(r + 2) % 4], c[(r + 3) % 4], material);
            }

            private BitmapSource LoadBitmap(string texture)
            {
                if (bitmaps.TryGetValue(texture, out BitmapSource cached))
                {
                    return cached;
                }
                BitmapSource source = ArmorTextureLoader.TryLoad(Path.Combine(textureDirectory, texture));
                BitmapSource crisp = source is null ? null : UpscaleNearest(source);
                bitmaps[texture] = crisp;
                if (crisp is not null)
                {
                    textures.Add(texture);
                }
                else
                {
                    missing.Add(texture);
                }
                return crisp;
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

            /// <summary>按方块单位平铺的贴图材质（UV 1 单位 = 1 格 = 1 张完整贴图）。</summary>
            private Material Texture(string texture, bool emissive = false, PreviewLightKind? light = null)
            {
                string key = (emissive ? "tile-em:" : "tile:") + (light is null ? "" : "light:" + light + ":") + texture;
                if (materials.TryGetValue(key, out Material cached))
                {
                    return cached;
                }
                BitmapSource bitmap = LoadBitmap(texture);
                Material material;
                if (bitmap is null)
                {
                    material = Solid(FallbackColor(texture), emissive, light);
                }
                else
                {
                    ImageBrush brush = new(bitmap)
                    {
                        TileMode = TileMode.Tile,
                        ViewportUnits = BrushMappingMode.Absolute,
                        Viewport = new Rect(0, 0, 1, 1),
                        Stretch = Stretch.Fill,
                    };
                    brush.Freeze();
                    material = Wrap(brush, emissive);
                    paints[material] = new StagePaint(StagePaintMode.Texture, texture, 0, 0, 1, 1, Colors.Transparent, emissive, false, light);
                }
                materials[key] = material;
                return material;
            }

            /// <summary>单面整图映射（UV 归一化 0..1，不平铺、不裁剪）。</summary>
            private Material Face(string texture, bool emissive = false, PreviewLightKind? light = null)
            {
                string key = (emissive ? "face-em:" : "face:") + (light is null ? "" : "light:" + light + ":") + texture;
                if (materials.TryGetValue(key, out Material cached))
                {
                    return cached;
                }
                BitmapSource bitmap = LoadBitmap(texture);
                Material material;
                if (bitmap is null)
                {
                    material = Solid(FallbackColor(texture), emissive, light);
                }
                else
                {
                    ImageBrush brush = new(bitmap)
                    {
                        TileMode = TileMode.None,
                        Stretch = Stretch.Fill,
                    };
                    brush.Freeze();
                    material = Wrap(brush, emissive);
                    paints[material] = new StagePaint(StagePaintMode.Face, texture, 0, 0, 1, 1, Colors.Transparent, emissive, false, light);
                }
                materials[key] = material;
                return material;
            }

            /// <summary>裁剪原贴图的一块子矩形（按原图归一化 0..1 的 u0,v0,u1,v1，v 从图像顶部往下）贴到整个面；<paramref name="cutout"/> 为透明抠图面（不进烘焙图集），<paramref name="light"/> 标出受该灯具等级控制的发光面（实时切换亮/灭材质）。</summary>
            private Material Crop(string texture, double u0, double v0, double u1, double v1, bool emissive = false, bool cutout = false, PreviewLightKind? light = null)
            {
                string key = (emissive ? "crop-em:" : "crop:") + (cutout ? "cut:" : "") + (light is null ? "" : "light:" + light + ":") + texture + ":"
                    + u0.ToString("R") + ":" + v0.ToString("R") + ":" + u1.ToString("R") + ":" + v1.ToString("R");
                if (materials.TryGetValue(key, out Material cached))
                {
                    return cached;
                }
                BitmapSource bitmap = LoadBitmap(texture);
                bool isCutout = cutout || (texture != "flower_pot" && texture.StartsWith("flower_", StringComparison.Ordinal));
                Material material;
                if (bitmap is null)
                {
                    material = Solid(FallbackColor(texture), emissive, light, isCutout);
                }
                else
                {
                    int x = Math.Clamp((int)Math.Round(u0 * bitmap.PixelWidth), 0, bitmap.PixelWidth - 1);
                    int y = Math.Clamp((int)Math.Round(v0 * bitmap.PixelHeight), 0, bitmap.PixelHeight - 1);
                    int x2 = Math.Clamp((int)Math.Round(u1 * bitmap.PixelWidth), x + 1, bitmap.PixelWidth);
                    int y2 = Math.Clamp((int)Math.Round(v1 * bitmap.PixelHeight), y + 1, bitmap.PixelHeight);
                    CroppedBitmap cropped = new(bitmap, new Int32Rect(x, y, x2 - x, y2 - y));
                    cropped.Freeze();
                    ImageBrush brush = new(cropped)
                    {
                        TileMode = TileMode.None,
                        Stretch = Stretch.Fill,
                    };
                    brush.Freeze();
                    material = Wrap(brush, emissive);
                    paints[material] = new StagePaint(StagePaintMode.Crop, texture, u0, v0, u1, v1, Colors.Transparent, emissive, isCutout, light);
                }
                materials[key] = material;
                return material;
            }

            private static Material Wrap(Brush brush, bool emissive)
            {
                DiffuseMaterial diffuse = new(brush);
                diffuse.Freeze();
                if (!emissive)
                {
                    return diffuse;
                }
                EmissiveMaterial glow = new(brush);
                glow.Freeze();
                MaterialGroup group = new();
                group.Children.Add(diffuse);
                group.Children.Add(glow);
                group.Freeze();
                return group;
            }

            private Material Solid(Color color, bool emissive = false, PreviewLightKind? light = null, bool cutout = false)
            {
                SolidColorBrush brush = new(color);
                brush.Freeze();
                DiffuseMaterial diffuse = new(brush);
                diffuse.Freeze();
                if (!emissive)
                {
                    paints[diffuse] = new StagePaint(StagePaintMode.Solid, "", 0, 0, 1, 1, color, false, cutout, light);
                    return diffuse;
                }
                EmissiveMaterial glow = new(brush);
                glow.Freeze();
                MaterialGroup group = new();
                group.Children.Add(diffuse);
                group.Children.Add(glow);
                group.Freeze();
                paints[group] = new StagePaint(StagePaintMode.Solid, "", 0, 0, 1, 1, color, true, cutout, light);
                return group;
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

            private void AddBox(Point3D min, Point3D max, Material all, params (BoxFace Face, Material Material)[] overrides)
                => AddBoxFaces(min, max, all, normalized: false, overrides);

            private void AddBoxNormalized(Point3D min, Point3D max, Material all, params (BoxFace Face, Material Material)[] overrides)
                => AddBoxFaces(min, max, all, normalized: true, overrides);

            private void AddBoxFaces(Point3D min, Point3D max, Material all, bool normalized, (BoxFace Face, Material Material)[] overrides)
            {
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

            private static Material Pick(Material fallback, (BoxFace Face, Material Material)[] overrides, BoxFace face)
            {
                foreach ((BoxFace key, Material material) in overrides)
                {
                    if (key == face && material is not null)
                    {
                        return material;
                    }
                }
                return fallback;
            }

            /// <summary>夜间把花朵等实时抠图面压暗：图集已烘焙夜色，这几片透明面仍走实时漫反射；火焰等自发光 MaterialGroup 保持原样。</summary>
            private static Material CreateUnlitGlowMaterial(Material lit)
            {
                Brush brush = null;
                if (lit is MaterialGroup group)
                {
                    foreach (Material child in group.Children)
                    {
                        if (child is DiffuseMaterial childDiffuse && childDiffuse.Brush is not null)
                        {
                            brush = childDiffuse.Brush;
                            break;
                        }
                    }
                }
                else if (lit is DiffuseMaterial diffuse)
                {
                    brush = diffuse.Brush;
                }
                if (brush is null)
                {
                    SolidColorBrush fallback = new(Color.FromRgb(0x3C, 0x42, 0x54));
                    fallback.Freeze();
                    brush = fallback;
                }
                DiffuseMaterial unlit = new(brush)
                {
                    Color = Color.FromRgb(0x3C, 0x42, 0x54),
                    AmbientColor = Color.FromRgb(0x3C, 0x42, 0x54),
                };
                unlit.Freeze();
                return unlit;
            }

            private static Material CreateNightCutoutMaterial(Material day)
            {
                if (day is DiffuseMaterial diffuse && diffuse.Brush is not null)
                {
                    DiffuseMaterial night = new(diffuse.Brush)
                    {
                        Color = Color.FromRgb(0x3C, 0x42, 0x54),
                        AmbientColor = Color.FromRgb(0x3C, 0x42, 0x54),
                    };
                    night.Freeze();
                    return night;
                }
                return day;
            }

            private void AddQuad(Point3D p0, Point3D p1, Point3D p2, Point3D p3,
                Point t0, Point t1, Point t2, Point t3, Material material)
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
                Point u0 = t0;
                Point u1 = t1;
                Point u2 = t2;
                Point u3 = t3;
                Material faceMaterial = material;
                bool controlledGlow = paint.Light is not null;
                bool bakedFace = bake is not null && !paint.Cutout && !controlledGlow
                    && bake.NextRect < PreviewStageBakeData.FaceCount;
                if (bakedFace)
                {
                    int index = bake.NextRect * 4;
                    bake.NextRect++;
                    int[] rects = PreviewStageBakeData.Rects;
                    double rx = rects[index];
                    double ry = rects[index + 1];
                    double rw = rects[index + 2];
                    double rh = rects[index + 3];
                    double aw = PreviewStageBakeData.Width;
                    double ah = PreviewStageBakeData.Height;
                    u0 = new Point(rx / aw, ry / ah);
                    u1 = new Point((rx + rw) / aw, ry / ah);
                    u2 = new Point((rx + rw) / aw, (ry + rh) / ah);
                    u3 = new Point(rx / aw, (ry + rh) / ah);
                    faceMaterial = bake.DayMaterial;
                }

                MeshGeometry3D mesh = new();
                mesh.Positions.Add(p0);
                mesh.Positions.Add(p1);
                mesh.Positions.Add(p2);
                mesh.Positions.Add(p3);
                mesh.TextureCoordinates.Add(u0);
                mesh.TextureCoordinates.Add(u1);
                mesh.TextureCoordinates.Add(u2);
                mesh.TextureCoordinates.Add(u3);
                mesh.TriangleIndices.Add(0);
                mesh.TriangleIndices.Add(1);
                mesh.TriangleIndices.Add(2);
                mesh.TriangleIndices.Add(0);
                mesh.TriangleIndices.Add(2);
                mesh.TriangleIndices.Add(3);
                mesh.Freeze();

                GeometryModel3D model = new(mesh, faceMaterial) { BackMaterial = faceMaterial };
                if (controlledGlow)
                {
                    glows.Add(new SwitchableGlow(model, faceMaterial, CreateUnlitGlowMaterial(faceMaterial), paint.Light.Value));
                }
                else if (bakedFace)
                {
                    bake.Models.Add(model);
                }
                else if (bake is not null)
                {
                    bake.Cutouts.Add(new CutoutModel(model, faceMaterial, CreateNightCutoutMaterial(faceMaterial)));
                }
                else
                {
                    model.Freeze();
                }
                group.Children.Add(model);
                models.Add(model);
                faces.Add(new StageFace(p0, p1, p2, p3, t0, t1, t2, t3, paint));
            }
            #endregion
        }
    }
}
