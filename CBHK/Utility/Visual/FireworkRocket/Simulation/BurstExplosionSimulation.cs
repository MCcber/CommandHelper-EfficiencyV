using System;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;
using CBHK.Utility.Visual.FireworkRocket.VelocityField;

namespace CBHK.Utility.Visual.FireworkRocket.Simulation
{
    /// <summary>
    /// 爆裂/喷射形烟花粒子场的外观入口：组合径向初速度场与运动积分策略，负责按帧推进粒子并统计存活数量。
    /// </summary>
    /// <example>
    /// <code>
    /// var settings = new BurstExplosionSettings
    /// {
    ///     Velocity = new BurstVelocityFieldSettings { ParticleCount = 256, BaseSpeed = 6.0, JetBias = 0.35 },
    ///     Motion = new ParticleMotionSettings { Drag = 1.8, Gravity = 4.5, GravityEnabled = true },
    /// };
    /// BurstExplosionSimulation simulation = BurstExplosionSimulation.CreateDefault(settings, seed: 42);
    /// for (int frame = 0; frame < 150; frame++)
    /// {
    ///     simulation.Update(1.0 / 60.0);
    ///     // 读取 simulation.Particles[i].Position 绘制粒子
    /// }
    /// </code>
    /// </example>
    public sealed class BurstExplosionSimulation : RadialExplosionSimulation<BurstExplosionSettings, IRadialVelocityFieldGenerator<BurstExplosionSettings>>
    {
        /// <param name="settings">完整粒子场配置。</param>
        /// <param name="velocityField">初速度场生成策略。</param>
        /// <param name="integrator">单粒子运动积分策略。</param>
        /// <param name="seed">随机种子，相同种子可复现同一初始场。</param>
        public BurstExplosionSimulation(
            BurstExplosionSettings settings,
            IRadialVelocityFieldGenerator<BurstExplosionSettings> velocityField,
            IParticleIntegrator integrator,
            int seed)
            : base(settings, velocityField, integrator, seed, s => s.Motion, (field, s, fieldSeed) => field.Generate(s, fieldSeed))
        {
        }

        /// <summary>
        /// 使用默认的爆裂/喷射初速度场生成器与阻尼重力积分器创建仿真。
        /// </summary>
        public static BurstExplosionSimulation CreateDefault(BurstExplosionSettings settings, int seed)
        {
            if (settings is null)
            {
                throw new ArgumentNullException(nameof(settings));
            }
            return new BurstExplosionSimulation(
                settings,
                new BurstRadialVelocityFieldGenerator(),
                new DragGravityIntegrator(),
                seed);
        }
    }
}
