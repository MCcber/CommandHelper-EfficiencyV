namespace CBHK.Lighting
{
    /// <summary>一套昼夜响应参数：各朝向的环境基值、色调、人工光增益与自发光亮度。</summary>
    internal sealed record LightingProfile(
        double TopBase,
        double BottomBase,
        double XBase,
        double ZBase,
        double TintR,
        double TintG,
        double TintB,
        double ArtificialLightGain,
        double EmissiveScale)
    {
        public static readonly LightingProfile Day = new(
            1.0, 0.55, 0.80, 0.74,
            1.0, 0.995, 0.985,
            LightingRules.DaylightArtificialLightScale,
            1.0);

        public static readonly LightingProfile Night = new(
            0.16, 0.08, 0.12, 0.12,
            0.82, 0.90, 1.12,
            1.0,
            0.78);

        public double BaseFor(LightVector normal)
        {
            if (normal.Y > 0.5)
            {
                return TopBase;
            }
            if (normal.Y < -0.5)
            {
                return BottomBase;
            }
            return System.Math.Abs(normal.X) > 0.5 ? XBase : ZBase;
        }
    }
}
