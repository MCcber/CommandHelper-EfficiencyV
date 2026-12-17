using System.Windows.Media.Media3D;

namespace CBHK.Utility.Visual.FireworkRocket.Configuration
{
    /// <summary>
    /// 爆裂/喷射形径向初速度场参数：粒子数、基础速度与随机波动、中心抖动、喷射主方向/锥角/偏置。
    /// </summary>
    public sealed record BurstVelocityFieldSettings
    {
        /// <summary>粒子数量，必须大于 0。</summary>
        public int ParticleCount { get; init; } = 256;

        /// <summary>基础初速度（世界单位/秒），必须为大于 0 的有限数。</summary>
        public double BaseSpeed { get; init; } = 6.0;

        /// <summary>速度大小随机波动幅度，速度倍率在 [1-SpeedVariation, 1+SpeedVariation] 内均匀分布，取值范围 [0, 1)。</summary>
        public double SpeedVariation { get; init; } = 0.65;

        /// <summary>初始位置围绕爆炸中心的均匀球抖动半径（世界单位），不能为负。</summary>
        public double CenterJitter { get; init; } = 0.02;

        /// <summary>喷射主方向，必须为非零有限向量；JetBias 为 0 时不参与方向采样。</summary>
        public Vector3D JetDirection { get; init; } = new(0, 1, 0);

        /// <summary>喷射圆锥的半角（度），取值范围 [0, 180]。</summary>
        public double JetConeHalfAngleDegrees { get; init; } = 30.0;

        /// <summary>喷射偏置权重（0~1）：每个粒子按该概率落入喷射锥，其余从全向球面采样；0 为全向炸裂，1 为全部锥内喷射。</summary>
        public double JetBias { get; init; } = 0.0;
    }
}
