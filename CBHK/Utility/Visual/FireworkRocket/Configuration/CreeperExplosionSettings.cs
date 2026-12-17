namespace CBHK.Utility.Visual.FireworkRocket.Configuration
{
    /// <summary>
    /// 苦力怕形烟花爆炸粒子场的完整配置。
    /// </summary>
    public sealed record CreeperExplosionSettings
    {
        /// <summary>苦力怕面部轮廓配置。</summary>
        public CreeperContourSettings Contour { get; init; } = new();

        /// <summary>径向初速度场配置。</summary>
        public VelocityFieldSettings Velocity { get; init; } = new();

        /// <summary>运动积分配置。</summary>
        public ParticleMotionSettings Motion { get; init; } = new();
    }
}
