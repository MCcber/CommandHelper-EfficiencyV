namespace CBHK.Utility.Visual.FireworkRocket.Configuration
{
    /// <summary>
    /// 径向初速度场参数：粒子数量、基础速度、扰动与立体厚度。
    /// </summary>
    public sealed record VelocityFieldSettings
    {
        /// <summary>粒子数量，必须大于 0。</summary>
        public int ParticleCount { get; init; } = 256;

        /// <summary>轮廓归一化半径 Scale 处的基础初速度（世界单位/秒），必须大于 0。</summary>
        public double BaseSpeed { get; init; } = 6.0;

        /// <summary>速度倍率的变化幅度（±SpeedVariation），取值范围 [0, 1)。</summary>
        public double SpeedVariation { get; init; } = 0.12;

        /// <summary>各向同性速度扰动长度上限占 BaseSpeed 的比例，不能为负。</summary>
        public double VelocityJitter { get; init; } = 0.06;

        /// <summary>沿局部 +Z 法线的厚度扰动幅度占 BaseSpeed 的比例，不能为负。</summary>
        public double NormalThickness { get; init; } = 0.12;

        /// <summary>初始位置围绕爆炸中心的均匀球抖动半径（世界单位），不能为负。</summary>
        public double CenterJitter { get; init; } = 0.02;

        /// <summary>true 时对整个粒子速度场施加一次均匀随机的三维刚体旋转。</summary>
        public bool RandomizeOrientation { get; init; } = true;
    }
}
