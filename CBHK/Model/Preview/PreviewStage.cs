using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CBHK.Lighting;
using DxGroupModel = HelixToolkit.Wpf.SharpDX.GroupModel3D;
using DxMeshModel = HelixToolkit.Wpf.SharpDX.MeshGeometryModel3D;
using DxPointLight = HelixToolkit.Wpf.SharpDX.PointLight3D;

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
    public sealed partial class PreviewStage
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
    }
}
