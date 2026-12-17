namespace CBHK.Utility.Visual.FireworkRocket.Configuration
{
    /// <summary>
    /// 星形烟花爆炸粒子场的完整配置。
    /// </summary>
    public sealed record StarExplosionSettings
    {
        /// <summary>星形轮廓配置。</summary>
        public StarContourSettings Contour { get; init; } = new();

        /// <summary>径向初速度场配置。</summary>
        public VelocityFieldSettings Velocity { get; init; } = new();

        /// <summary>运动积分配置。</summary>
        public ParticleMotionSettings Motion { get; init; } = new();
    }
}
