namespace CBHK.Utility.Visual.FireworkRocket.Configuration
{
    /// <summary>
    /// 爆裂/喷射形烟花爆炸粒子场的完整配置。
    /// </summary>
    public sealed record BurstExplosionSettings
    {
        /// <summary>爆裂/喷射径向初速度场配置。</summary>
        public BurstVelocityFieldSettings Velocity { get; init; } = new();

        /// <summary>运动积分配置。</summary>
        public ParticleMotionSettings Motion { get; init; } = new();
    }
}
