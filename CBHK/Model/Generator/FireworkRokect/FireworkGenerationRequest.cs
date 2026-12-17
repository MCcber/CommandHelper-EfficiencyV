using System.Collections.Generic;
using System.Windows.Media;

namespace CBHK.Model.Generator.FireworkRokect
{
    /// <summary>
    /// 生成一条烟花命令所需的纯业务参数，不依赖 WPF 控件。
    /// </summary>
    public sealed class FireworkGenerationRequest
    {
        public int NormalizedDuration => FireworkConfig.NormalizeDuration(Duration);
        public int NormalizedLife => FireworkConfig.NormalizeCount(Life);
        public int NormalizedLifeTime => FireworkConfig.NormalizeCount(LifeTime);
        public int NormalizedShapeIndex => FireworkConfig.NormalizeShape(ShapeIndex);

        public string Version { get; init; } = "";
        public bool Give { get; init; }
        public bool GenerateFireworkStar { get; init; }
        public double Duration { get; init; } = 1;
        public double Life { get; init; }
        public double LifeTime { get; init; } = 20;
        public bool FlyAngle { get; init; }
        public bool Flicker { get; init; }
        public bool Trail { get; init; }
        public int ShapeIndex { get; init; }
        public IReadOnlyList<Color> MainColors { get; init; } = [];
        public IReadOnlyList<Color> FadeColors { get; init; } = [];
    }
}