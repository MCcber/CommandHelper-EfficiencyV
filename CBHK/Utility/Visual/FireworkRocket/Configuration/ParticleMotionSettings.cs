namespace CBHK.Utility.Visual.FireworkRocket.Configuration
{
    /// <summary>
    /// 粒子运动参数：指数阻尼、重力加速度与寿命。
    /// </summary>
    public sealed record ParticleMotionSettings
    {
        /// <summary>指数阻尼系数（1/秒），0 表示无空气阻力，不能为负。</summary>
        public double Drag { get; init; } = 1.8;

        /// <summary>重力加速度大小（世界单位/秒²），方向为世界 -Y，不能为负。</summary>
        public double Gravity { get; init; } = 4.5;

        /// <summary>是否启用重力。</summary>
        public bool GravityEnabled { get; init; } = true;

        /// <summary>粒子寿命（秒）；小于等于 0 表示永不消亡。</summary>
        public double Lifetime { get; init; } = 2.5;
    }
}
