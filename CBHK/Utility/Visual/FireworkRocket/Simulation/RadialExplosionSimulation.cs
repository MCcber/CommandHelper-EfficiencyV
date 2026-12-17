using System;
using System.Collections.Generic;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;
using CBHK.Utility.Visual.FireworkRocket.Models;

namespace CBHK.Utility.Visual.FireworkRocket.Simulation
{
    /// <summary>
    /// 径向初速度场烟花粒子场的公共基类：统一管理初始粒子场、按帧积分与存活统计。
    /// 具体形状只负责提供配置、初速度场生成策略与默认采样器。
    /// </summary>
    public abstract class RadialExplosionSimulation<TSettings, TVelocityField> : IExplosionSimulation
        where TSettings : class
        where TVelocityField : class
    {
        #region Field
        private readonly TSettings settings;
        private readonly TVelocityField velocityField;
        private readonly Func<TVelocityField, TSettings, int, IReadOnlyList<ParticleState>> generateField;
        private readonly IParticleIntegrator integrator;
        private readonly int seed;
        private ParticleState[] particles;
        #endregion

        /// <param name="settings">完整粒子场配置。</param>
        /// <param name="velocityField">初速度场生成策略。</param>
        /// <param name="integrator">单粒子运动积分策略。</param>
        /// <param name="seed">随机种子，相同种子可复现同一初始场。</param>
        /// <param name="getMotion">从配置中取出运动参数。</param>
        /// <param name="generateField">调用初速度场生成策略的委托。</param>
        protected RadialExplosionSimulation(
            TSettings settings,
            TVelocityField velocityField,
            IParticleIntegrator integrator,
            int seed,
            Func<TSettings, ParticleMotionSettings> getMotion,
            Func<TVelocityField, TSettings, int, IReadOnlyList<ParticleState>> generateField)
        {
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.velocityField = velocityField ?? throw new ArgumentNullException(nameof(velocityField));
            this.integrator = integrator ?? throw new ArgumentNullException(nameof(integrator));
            Motion = getMotion(settings) ?? throw new ArgumentNullException(nameof(settings), "Motion 不能为空。");
            if (!double.IsFinite(Motion.Drag) || !double.IsFinite(Motion.Gravity) || Motion.Drag < 0 || Motion.Gravity < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "Drag 与 Gravity 必须为非负有限值。");
            }
            if (!double.IsFinite(Motion.Lifetime))
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "Lifetime 必须为有限值。");
            }
            this.generateField = generateField ?? throw new ArgumentNullException(nameof(generateField));
            this.seed = seed;
            particles = CopyInitialField(generateField(velocityField, settings, seed));
        }

        #region Property
        /// <summary>当前粒子场使用的运动参数。</summary>
        protected ParticleMotionSettings Motion { get; }

        /// <summary>全部粒子的当前状态（含已消亡但尚未移除的粒子）。</summary>
        public IReadOnlyList<ParticleState> Particles => particles;

        /// <summary>当前存活粒子数量；Lifetime 小于等于 0 时所有粒子始终存活。</summary>
        public int AliveCount
        {
            get
            {
                double lifetime = Motion.Lifetime;
                if (lifetime <= 0)
                {
                    return particles.Length;
                }
                int alive = 0;
                for (int i = 0; i < particles.Length; i++)
                {
                    if (particles[i].Age < lifetime)
                    {
                        alive++;
                    }
                }
                return alive;
            }
        }
        #endregion

        #region 方法
        /// <summary>按原配置与原 seed 重新生成初始粒子场并清零存活时间。</summary>
        public void Reset()
        {
            particles = CopyInitialField(generateField(velocityField, settings, seed));
        }

        /// <summary>
        /// 按 dt 秒推进所有存活粒子；dt &lt;= 0 时不改变状态，消亡粒子保持最后状态。
        /// </summary>
        public void Update(double dt)
        {
            if (!double.IsFinite(dt) || dt <= 0)
            {
                return;
            }
            double lifetime = Motion.Lifetime;
            ParticleMotionSettings motion = Motion;
            for (int i = 0; i < particles.Length; i++)
            {
                ParticleState particle = particles[i];
                if (lifetime > 0 && particle.Age >= lifetime)
                {
                    continue;
                }
                integrator.Step(ref particle, motion, dt);
                particles[i] = particle;
            }
        }

        private static ParticleState[] CopyInitialField(IReadOnlyList<ParticleState> initial)
        {
            ParticleState[] copy = new ParticleState[initial.Count];
            for (int i = 0; i < copy.Length; i++)
            {
                copy[i] = initial[i];
            }
            return copy;
        }
        #endregion
    }
}
