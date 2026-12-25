using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CBHK.Lighting;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;

namespace CBHK.Model.Preview
{
    /// <summary>
    /// 预览光照：六个方向的平行光（±X / ±Y / ±Z），参照 Blockbench 预览。
    /// <para>
    /// 六盏灯各照亮正对它的那一面：顶面最亮、底面最暗，模型正面/背面与左右面居中，
    /// 接近 Minecraft/Blockbench 的方块面明暗。不依赖相机头灯，转视角时明暗不跟着相机跑。
    /// </para>
    /// <para>
    /// 不再添加 AmbientLight3D：HelixToolkit 的 BlinnPhong 着色器把环境光作为加色直接叠到最终颜色上、不乘漫反射贴图，
    /// 会在受光贴图上形成灰雾。原先的环境光份额已折入六向平行灯，由它们承担底光。
    /// </para>
    /// </summary>
    public static class ModelLighting
    {
        #region Field
        /// <summary>原环境光份额（0..1），已折入 <see cref="Lamps"/> 的六向平行灯强度；仅保留作亮度换算基准，不再直接创建环境光。</summary>
        public const double AmbientIntensity = 0.4;

        /// <summary>关闭自然光后的底光强度：由六向平行灯各给这个强度，只留极暗底色，不带环境光的加色灰雾。</summary>
        public const double DarkAmbientIntensity = 0.08;

        /// <summary>自然光开启时，小景暖色点光源的缩放（白天只作微弱暖色氛围）。</summary>
        public const double DaylightStageLightScale = LightingRules.DaylightArtificialLightScale;

        /// <summary>主视口盔甲架的正面反弹补光强度（关闭自然光时满级峰值）：灯具都在墙上或后侧，默认机位看到的正面拿不到直射点光。</summary>
        public const double TorchBounceStrength = PreviewLightPreset.TorchBounceStrength;
        public const double LanternBounceStrength = PreviewLightPreset.LanternBounceStrength;
        public const double CandleBounceStrength = PreviewLightPreset.CandleBounceStrength;
        /// <summary>壁炉营火的正面反弹补光强度：随篝火等级滑块缩放，0 级不补光。</summary>
        public const double FireplaceBounceStrength = PreviewLightPreset.FireplaceBounceStrength;

        /// <summary>窗墙蛙明灯（ochre_froglight）的正面反弹补光强度：常亮，不随四个灯具滑块变化。</summary>
        public const double FroglightBounceStrength = 0.4;

        /// <summary>窗墙蛙明灯的暖色（按 ochre_froglight 贴图平均色取值）。</summary>
        private static readonly Color FroglightColor = Color.FromRgb(250, 236, 180);

        /// <summary>自然光开启时主视口底光（六向平行灯）的缩放：给反弹补光留出余量，避免盔甲架亮面被白光推到 255 后调滑块看不出变化。</summary>
        public const double DaylightModelBaseScale = 0.45;

        /// <summary>自然光开启时正面反弹补光的缩放（与 <see cref="DaylightModelBaseScale"/> 相加后，满级总亮度接近原先的纯白日光，但颜色更暖且滑块全程可见）。</summary>
        public const double DaylightModelBounceScale = 0.75;

        /// <summary>主视口默认机位（从 +X/+Y/-Z 看向原点）的平行光入射方向，照亮 +X、+Y、-Z 三个可见面。</summary>
        private static readonly Vector3D ModelBounceDirection = Normalize(new Vector3D(-0.63, -0.46, 0.63));

        /// <summary>四类灯具的正面反弹补光强度；从 <see cref="PreviewLightPreset"/> 表派生，避免每增加灯种就复制一段调用。</summary>
        private static readonly (PreviewLightKind Kind, double Strength)[] BounceLights =
        [
            (PreviewLightPreset.Torch.Kind, PreviewLightPreset.Torch.BounceStrength),
            (PreviewLightPreset.Lantern.Kind, PreviewLightPreset.Lantern.BounceStrength),
            (PreviewLightPreset.Candle.Kind, PreviewLightPreset.Candle.BounceStrength),
            (PreviewLightPreset.Fireplace.Kind, PreviewLightPreset.Fireplace.BounceStrength),
        ];

        // Direction 是光线传播方向：要照亮法线为 +N 的面，光沿 -N 打过来。
        // 世界 +X 是模型正面（原始 geo.json 的 -Z 面），世界 ±Z 是原始左右（±X 面）。
        // 强度 = 原环境光份额 0.4 + 原方向份额，各面目标亮度保持不变（自然光完整时顶 1.0 / 正背 0.8 / 侧 0.6 / 底 0.5）。
        private static readonly (Vector3D Direction, double Intensity)[] Lamps =
        [
            (new Vector3D(-1, 0, 0), 0.8),  // 照亮 +X 面（正面）→ 0.4 + 0.4 = 0.8
            (new Vector3D(1, 0, 0), 0.8),   // 照亮 -X 面（背面）→ 0.8
            (new Vector3D(0, -1, 0), 1.0),  // 照亮 +Y 面（顶面）→ 1.0
            (new Vector3D(0, 1, 0), 0.5),   // 照亮 -Y 面（底面）→ 0.5
            (new Vector3D(0, 0, -1), 0.6),  // 照亮 +Z 面（右侧）→ 0.6
            (new Vector3D(0, 0, 1), 0.6),   // 照亮 -Z 面（左侧）→ 0.6
        ];
        #endregion

        #region 方法
        /// <summary>新建一套灯光（6 盏平行光，底光折在灯强里），可直接挂到视口的灯光组。</summary>
        public static GroupModel3D Create()
        {
            GroupModel3D group = new();
            Fill(group.Children);
            return group;
        }

        /// <summary>把灯光替换成这一套：先清空旧灯再加，重复调用不会越叠越多。</summary>
        public static void Apply(ObservableElement3DCollection lights)
            => Apply(lights, naturalLight: true, stage: null);

        /// <summary>按自然光开关与小景灯具重建灯光：开自然光时用六向平行灯，关掉时用六向极暗底光（<see cref="FillDark"/>）；
        /// 两种模式都会追加小景里的暖色点光源（关闭自然光时全强度，开启时按 <see cref="DaylightStageLightScale"/> 减弱）。</summary>
        public static void Apply(ObservableElement3DCollection lights, bool naturalLight, PreviewStage stage)
        {
            if (lights is null)
            {
                return;
            }
            lights.Clear();
            if (naturalLight)
            {
                Fill(lights);
            }
            else
            {
                FillDark(lights);
            }
            if (stage is null)
            {
                return;
            }
            double scale = naturalLight ? DaylightStageLightScale : 1.0;
            foreach (PointLight3D light in stage.CreateLights(scale))
            {
                lights.Add(light);
            }
        }

        /// <summary>
        /// 主视口（盔甲架与盔甲）用：六向底光之外，把火把、灯笼、蜡烛、篝火四类灯具与常亮的蛙明灯
        /// 合成一盏从默认机位方向射来的暖色平行光，模拟墙面/地面反弹到模型可见面的间接光。
        /// 小景的灯都装在墙上，模型朝向相机的那几个面拿不到直射光；不补光时等级滑块对盔甲架几乎没作用。
        /// <para>
        /// HelixToolkit.SharpDX 的灯光缓冲固定只接收前 8 盏灯（<c>LightsBufferModel</c> 的数组长度为 8），
        /// 超出的灯会被静默丢弃。因此这里只保留 6 盏底光 + 1 盏合并后的反弹灯（共 7 盏），
        /// 不能逐类各加一盏，否则排在后面的反弹灯根本进不了缓冲。
        /// </para>
        /// </summary>
        public static void ApplyForModel(ObservableElement3DCollection lights, bool naturalLight, PreviewStage stage)
        {
            if (lights is null)
            {
                return;
            }
            lights.Clear();
            if (naturalLight)
            {
                Fill(lights, DaylightModelBaseScale);
            }
            else
            {
                FillDark(lights);
            }
            if (stage is null)
            {
                return;
            }
            double scale = naturalLight ? DaylightModelBounceScale : 1.0;
            AddCombinedBounceLight(lights, stage, scale);
        }

        private static void AddCombinedBounceLight(ObservableElement3DCollection lights, PreviewStage stage, double scale)
        {
            double red = 0;
            double green = 0;
            double blue = 0;
            foreach ((PreviewLightKind kind, double strength) in BounceLights)
            {
                PreviewLightPreset preset = PreviewLightPreset.For(kind);
                double gain = stage.GetLightGain(kind);
                if (gain <= 0 || strength <= 0)
                {
                    continue;
                }
                bool found = false;
                foreach (PreviewLight item in stage.Lights)
                {
                    if (item.Kind != kind)
                    {
                        continue;
                    }
                    found = true;
                    break;
                }
                if (!found)
                {
                    continue;
                }
                double factor = strength * gain * scale;
                red += preset.Color.R * factor;
                green += preset.Color.G * factor;
                blue += preset.Color.B * factor;
            }
            double froglightFactor = FroglightBounceStrength * scale;
            red += FroglightColor.R * froglightFactor;
            green += FroglightColor.G * froglightFactor;
            blue += FroglightColor.B * froglightFactor;
            byte outputRed = ScaleChannel(red);
            byte outputGreen = ScaleChannel(green);
            byte outputBlue = ScaleChannel(blue);
            if (outputRed == 0 && outputGreen == 0 && outputBlue == 0)
            {
                return;
            }
            lights.Add(new DirectionalLight3D { Color = Color.FromRgb(outputRed, outputGreen, outputBlue), Direction = ModelBounceDirection });
        }

        private static Vector3D Normalize(Vector3D vector)
        {
            vector.Normalize();
            return vector;
        }

        private static byte ScaleChannel(double value)
            => (byte)Math.Round(Math.Clamp(value, 0.0, 255.0));

        private static void Fill(ObservableElement3DCollection lights)
            => Fill(lights, 1.0);

        private static void Fill(ObservableElement3DCollection lights, double scale)
        {
            foreach ((Vector3D direction, double intensity) in Lamps)
            {
                lights.Add(new DirectionalLight3D { Color = Shade(intensity * scale), Direction = direction });
            }
        }

        /// <summary>自然光关闭且没有小景时的极暗底光：六向平行灯各给 <see cref="DarkAmbientIntensity"/>，
        /// 轴对齐面约得 0.08 底光，斜向法线略高；不用环境光，避免加色灰雾。</summary>
        private static void FillDark(ObservableElement3DCollection lights)
        {
            Color dark = Shade(DarkAmbientIntensity);
            foreach ((Vector3D direction, _) in Lamps)
            {
                lights.Add(new DirectionalLight3D { Color = dark, Direction = direction });
            }
        }

        private static Color Shade(double intensity)
        {
            byte channel = (byte)Math.Round(Math.Clamp(intensity, 0, 1) * 255.0);
            return Color.FromRgb(channel, channel, channel);
        }
        #endregion
    }
}
