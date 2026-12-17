using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;
using CBHK.Utility.Visual.FireworkRocket.Models;

namespace CBHK.Utility.Visual.FireworkRocket.VelocityField
{
    /// <summary>
    /// 苦力怕形径向初速度场生成器。
    /// 以面部轮廓采样点乘以 BaseSpeed / Scale 得到基础速度（归一化半径 1 处为 BaseSpeed，
    /// 从而保持五官相对位置与比例），再叠加速度倍率变化、各向同性方向扰动、法向厚度、中心抖动与可选的整场随机朝向。
    /// </summary>
    public sealed class CreeperRadialVelocityFieldGenerator : IRadialVelocityFieldGenerator<CreeperExplosionSettings>
    {
        private readonly ICreeperContourSampler sampler;

        /// <param name="sampler">苦力怕面部轮廓采样策略。</param>
        public CreeperRadialVelocityFieldGenerator(ICreeperContourSampler sampler)
        {
            this.sampler = sampler ?? throw new ArgumentNullException(nameof(sampler));
        }

        /// <inheritdoc />
        public IReadOnlyList<ParticleState> Generate(CreeperExplosionSettings settings, int seed)
        {
            if (settings is null)
            {
                throw new ArgumentNullException(nameof(settings));
            }
            CreeperContourSettings contour = settings.Contour ?? throw new ArgumentNullException(nameof(settings), "Contour 不能为空。");
            VelocityFieldSettings velocity = settings.Velocity ?? throw new ArgumentNullException(nameof(settings), "Velocity 不能为空。");
            RadialVelocityFieldMath.Validate(velocity);

            IReadOnlyList<Vector3D> samples = sampler.Sample(contour, velocity.ParticleCount);
            double scale = velocity.BaseSpeed / contour.Scale;
            return RadialVelocityFieldMath.CreateParticles(samples, velocity, scale, seed);
        }
    }
}
