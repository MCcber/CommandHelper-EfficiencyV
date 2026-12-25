using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CBHK.Model.Preview
{
    /// <summary>
    /// 四类小景灯具的唯一参数表：点光源颜色/范围/衰减、正面反弹补光强度、平滑光照通道键与等级上限。
    /// 顺序与 <see cref="PreviewLightKind"/> 枚举一致，供 <see cref="PreviewStage"/>、<see cref="ModelLighting"/>
    /// 与光照通道映射共同派生，避免数值散落在各处。
    /// </summary>
    internal sealed record PreviewLightPreset(
        PreviewLightKind Kind,
        string ChannelKey,
        int MaxLevel,
        Color Color,
        double Range,
        double ConstantAttenuation,
        double LinearAttenuation,
        double QuadraticAttenuation,
        double BounceStrength)
    {
        /// <summary>火把光照等级上限（0..14）。</summary>
        public const int TorchMaxLevel = 14;

        /// <summary>灯笼光照等级上限（0..15）。</summary>
        public const int LanternMaxLevel = 15;

        /// <summary>单根蜡烛光照等级上限（0..3）。</summary>
        public const int CandleMaxLevel = 3;

        /// <summary>篝火光照等级上限（0..15）。</summary>
        public const int FireplaceMaxLevel = 15;

        /// <summary>火把的正面反弹补光强度。</summary>
        public const double TorchBounceStrength = 0.6;

        /// <summary>灯笼的正面反弹补光强度。</summary>
        public const double LanternBounceStrength = 0.45;

        /// <summary>蜡烛的正面反弹补光强度。</summary>
        public const double CandleBounceStrength = 0.32;

        /// <summary>篝火的正面反弹补光强度。</summary>
        public const double FireplaceBounceStrength = 0.35;

        public static readonly PreviewLightPreset Torch = new(
            PreviewLightKind.Torch, "torch", TorchMaxLevel, System.Windows.Media.Color.FromRgb(255, 196, 112),
            6.5, 1.0, 0.4, 0.2, TorchBounceStrength);

        public static readonly PreviewLightPreset Lantern = new(
            PreviewLightKind.Lantern, "lantern", LanternMaxLevel, System.Windows.Media.Color.FromRgb(242, 164, 84),
            5.0, 1.0, 0.5, 0.25, LanternBounceStrength);

        public static readonly PreviewLightPreset Candle = new(
            PreviewLightKind.Candle, "candle", CandleMaxLevel, System.Windows.Media.Color.FromRgb(205, 150, 74),
            2.8, 1.0, 0.6, 0.3, CandleBounceStrength);

        public static readonly PreviewLightPreset Fireplace = new(
            PreviewLightKind.Fireplace, "fireplace", FireplaceMaxLevel, System.Windows.Media.Color.FromRgb(255, 138, 64),
            8.0, 1.0, 0.32, 0.16, FireplaceBounceStrength);

        /// <summary>按 <see cref="PreviewLightKind"/> 顺序排列的全部灯种预设。</summary>
        public static readonly PreviewLightPreset[] All = [Torch, Lantern, Candle, Fireplace];

        public static PreviewLightPreset For(PreviewLightKind kind)
        {
            return All[(int)kind];
        }

        public PreviewLight CreateLight(Point3D position)
        {
            return new PreviewLight(Kind, position, Color, Range, ConstantAttenuation, LinearAttenuation, QuadraticAttenuation);
        }
    }
}
