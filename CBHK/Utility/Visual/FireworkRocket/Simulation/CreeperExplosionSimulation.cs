using System;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;
using CBHK.Utility.Visual.FireworkRocket.Contour;
using CBHK.Utility.Visual.FireworkRocket.VelocityField;

namespace CBHK.Utility.Visual.FireworkRocket.Simulation
{
    /// <summary>
    /// 苦力怕形烟花粒子场的外观入口：组合面部轮廓采样、径向初速度场与运动积分三种策略，
    /// 负责按帧推进粒子并统计存活数量。
    /// </summary>
    /// <example>
    /// <code>
    /// var settings = new CreeperExplosionSettings
    /// {
    ///     Velocity = new VelocityFieldSettings { ParticleCount = 256, BaseSpeed = 6.0 },
    /// };
    /// CreeperExplosionSimulation simulation = CreeperExplosionSimulation.CreateDefault(settings, seed: 42);
    /// for (int frame = 0; frame &lt; 150; frame++)
    /// {
    ///     simulation.Update(1.0 / 60.0);
    ///     // 读取 simulation.Particles[i].Position 绘制粒子
    /// }
    /// </code>
    /// </example>
    public sealed class CreeperExplosionSimulation : RadialExplosionSimulation<CreeperExplosionSettings, IRadialVelocityFieldGenerator<CreeperExplosionSettings>>
    {
        /// <param name="settings">完整粒子场配置。</param>
        /// <param name="velocityField">初速度场生成策略。</param>
        /// <param name="integrator">单粒子运动积分策略。</param>
        /// <param name="seed">随机种子，相同种子可复现同一初始场。</param>
        public CreeperExplosionSimulation(
            CreeperExplosionSettings settings,
            IRadialVelocityFieldGenerator<CreeperExplosionSettings> velocityField,
            IParticleIntegrator integrator,
            int seed)
            : base(settings, velocityField, integrator, seed, s => s.Motion, (field, s, fieldSeed) => field.Generate(s, fieldSeed))
        {
        }

        /// <summary>
        /// 使用默认的线性苦力怕轮廓采样器、径向速度场生成器与阻尼重力积分器创建仿真。
        /// </summary>
        public static CreeperExplosionSimulation CreateDefault(CreeperExplosionSettings settings, int seed)
        {
            if (settings is null)
            {
                throw new ArgumentNullException(nameof(settings));
            }
            return new CreeperExplosionSimulation(
                settings,
                new CreeperRadialVelocityFieldGenerator(new LinearCreeperContourSampler()),
                new DragGravityIntegrator(),
                seed);
        }
    }
}
