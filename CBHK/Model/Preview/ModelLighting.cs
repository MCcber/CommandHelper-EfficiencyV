using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CBHK.Model.Preview
{
    /// <summary>
    /// 预览光照：环境光 + 六个方向的平行光（±X / ±Y / ±Z），参照 Blockbench 预览。
    /// <para>
    /// 六盏灯各照亮正对它的那一面：顶面最亮、底面最暗，模型正面/背面与左右面居中，
    /// 接近 Minecraft/Blockbench 的方块面明暗。不依赖相机头灯，转视角时明暗不跟着相机跑。
    /// </para>
    /// </summary>
    public static class ModelLighting
    {
        #region Field
        /// <summary>环境光强度（0..1），所有面都拿到。</summary>
        public const double AmbientIntensity = 0.4;

        /// <summary>关闭自然光后的环境光强度：只留极暗底色，主要靠小景里的火把、灯笼、蜡烛点光源照亮。</summary>
        public const double DarkAmbientIntensity = 0.08;

        /// <summary>自然光开启时，小景暖色点光源的缩放（白天只作微弱暖色氛围）。</summary>
        public const double DaylightStageLightScale = 0.35;

        /// <summary>主视口盔甲架的正面反弹补光强度（关闭自然光时满级峰值）：灯具都在墙上或后侧，默认机位看到的正面拿不到直射点光。</summary>
        public const double TorchBounceStrength = 0.6;
        public const double LanternBounceStrength = 0.45;
        public const double CandleBounceStrength = 0.32;
        /// <summary>壁炉营火的正面反弹补光强度：随篝火等级滑块缩放，0 级不补光。</summary>
        public const double FireplaceBounceStrength = 0.35;

        /// <summary>自然光开启时主视口底光（环境光 + 六向平行光）的缩放：给反弹补光留出余量，避免盔甲架亮面被白光推到 255 后调滑块看不出变化。</summary>
        public const double DaylightModelBaseScale = 0.45;

        /// <summary>自然光开启时正面反弹补光的缩放（与 <see cref="DaylightModelBaseScale"/> 相加后，满级总亮度接近原先的纯白日光，但颜色更暖且滑块全程可见）。</summary>
        public const double DaylightModelBounceScale = 0.75;

        /// <summary>主视口默认机位（从 +X/+Y/-Z 看向原点）的平行光入射方向，照亮 +X、+Y、-Z 三个可见面。</summary>
        private static readonly Vector3D ModelBounceDirection = Normalize(new Vector3D(-0.63, -0.46, 0.63));

        // Direction 是光线传播方向：要照亮法线为 +N 的面，光沿 -N 打过来。
        // 世界 +X 是模型正面（原始 geo.json 的 -Z 面），世界 ±Z 是原始左右（±X 面）。
        private static readonly (Vector3D Direction, double Intensity)[] Lamps =
        [
            (new Vector3D(-1, 0, 0), 0.4),  // 照亮 +X 面（正面）→ 0.4 + 0.4 = 0.8
            (new Vector3D(1, 0, 0), 0.4),   // 照亮 -X 面（背面）→ 0.8
            (new Vector3D(0, -1, 0), 0.6),  // 照亮 +Y 面（顶面）→ 1.0
            (new Vector3D(0, 1, 0), 0.1),   // 照亮 -Y 面（底面）→ 0.5
            (new Vector3D(0, 0, -1), 0.2),  // 照亮 +Z 面（右侧）→ 0.6
            (new Vector3D(0, 0, 1), 0.2),   // 照亮 -Z 面（左侧）→ 0.6
        ];
        #endregion

        #region 方法
        /// <summary>新建一套灯光（1 盏环境光 + 6 盏平行光），可直接挂到 <c>HelixViewport3D.Lights</c>。</summary>
        public static Model3DGroup Create()
        {
            Model3DGroup group = new();
            Fill(group);
            return group;
        }

        /// <summary>把灯光替换成这一套：先清空旧灯再加，重复调用不会越叠越多。</summary>
        public static void Apply(Model3DGroup lights)
            => Apply(lights, naturalLight: true, stage: null);

        /// <summary>按自然光开关与小景灯具重建灯光：开自然光时用默认环境光+六向平行光，关掉时只留极暗环境光；
        /// 两种模式都会追加小景里的暖色点光源（关闭自然光时全强度，开启时按 <see cref="DaylightStageLightScale"/> 减弱）。</summary>
        public static void Apply(Model3DGroup lights, bool naturalLight, PreviewStage stage)
        {
            if (lights is null)
            {
                return;
            }
            lights.Children.Clear();
            if (naturalLight)
            {
                Fill(lights);
            }
            else
            {
                lights.Children.Add(new AmbientLight(Shade(DarkAmbientIntensity)));
            }
            if (stage is null)
            {
                return;
            }
            double scale = naturalLight ? DaylightStageLightScale : 1.0;
            foreach (Light light in stage.CreateLights(scale))
            {
                lights.Children.Add(light);
            }
        }

        /// <summary>
        /// 主视口（盔甲架与盔甲）用：在 <see cref="Apply(Model3DGroup, bool, PreviewStage)"/> 的点光之外，
        /// 给四类灯具各补一盏从默认机位方向射来的暖色平行光，模拟墙面/地面反弹到模型可见面的间接光。
        /// 小景的灯都装在墙上，模型朝向相机的那几个面拿不到直射光；不补光时等级滑块对盔甲架几乎没作用。
        /// </summary>
        public static void ApplyForModel(Model3DGroup lights, bool naturalLight, PreviewStage stage)
        {
            if (lights is null)
            {
                return;
            }
            if (stage is null)
            {
                Apply(lights, naturalLight, null);
                return;
            }
            if (naturalLight)
            {
                lights.Children.Clear();
                Fill(lights, DaylightModelBaseScale);
                foreach (Light light in stage.CreateLights(DaylightStageLightScale))
                {
                    lights.Children.Add(light);
                }
            }
            else
            {
                Apply(lights, false, stage);
            }
            double scale = naturalLight ? DaylightModelBounceScale : 1.0;
            AddBounceLight(lights, stage, PreviewLightKind.Torch, stage.TorchLightLevel, PreviewStage.TorchMaxLightLevel, TorchBounceStrength * scale);
            AddBounceLight(lights, stage, PreviewLightKind.Lantern, stage.LanternLightLevel, PreviewStage.LanternMaxLightLevel, LanternBounceStrength * scale);
            AddBounceLight(lights, stage, PreviewLightKind.Candle, stage.CandleLightLevel, PreviewStage.CandleMaxLightLevel, CandleBounceStrength * scale);
            AddBounceLight(lights, stage, PreviewLightKind.Fireplace, stage.FireplaceLightLevel, PreviewStage.FireplaceMaxLightLevel, FireplaceBounceStrength * scale);
        }

        private static void AddBounceLight(Model3DGroup lights, PreviewStage stage, PreviewLightKind kind, int level, int maxLevel, double strength)
        {
            double gain = PreviewStage.LightLevelGain(level, maxLevel);
            if (gain <= 0 || strength <= 0)
            {
                return;
            }
            Color color = default;
            bool found = false;
            foreach (PreviewLight item in stage.Lights)
            {
                if (item.Kind != kind)
                {
                    continue;
                }
                color = item.Color;
                found = true;
                break;
            }
            if (!found)
            {
                return;
            }
            double factor = strength * gain;
            byte red = ScaleChannel(color.R, factor);
            byte green = ScaleChannel(color.G, factor);
            byte blue = ScaleChannel(color.B, factor);
            if (red == 0 && green == 0 && blue == 0)
            {
                return;
            }
            DirectionalLight light = new(Color.FromRgb(red, green, blue), ModelBounceDirection);
            light.Freeze();
            lights.Children.Add(light);
        }

        private static Vector3D Normalize(Vector3D vector)
        {
            vector.Normalize();
            return vector;
        }

        private static byte ScaleChannel(byte channel, double scale)
            => (byte)Math.Round(Math.Clamp(channel * scale, 0.0, 255.0));

        private static void Fill(Model3DGroup group)
            => Fill(group, 1.0);

        private static void Fill(Model3DGroup group, double scale)
        {
            group.Children.Add(new AmbientLight(Shade(AmbientIntensity * scale)));
            foreach ((Vector3D direction, double intensity) in Lamps)
            {
                group.Children.Add(new DirectionalLight(Shade(intensity * scale), direction));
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
