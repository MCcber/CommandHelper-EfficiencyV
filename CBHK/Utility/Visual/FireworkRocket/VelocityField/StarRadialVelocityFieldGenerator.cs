using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;
using CBHK.Utility.Visual.FireworkRocket.Models;

namespace CBHK.Utility.Visual.FireworkRocket.VelocityField
{
    /// <summary>
    /// 星形径向初速度场生成器。
    /// 以轮廓采样点乘以 BaseSpeed / OuterRadius 得到基础速度（外顶点为 BaseSpeed，内凹按半径比例缩小），
    /// 再叠加速度倍率变化、各向同性扰动、法向厚度与可选的整场随机朝向。
    /// </summary>
    public sealed class StarRadialVelocityFieldGenerator : IRadialVelocityFieldGenerator<StarExplosionSettings>
    {
        private readonly IStarContourSampler sampler;

        /// <param name="sampler">星形轮廓采样策略。</param>
        public StarRadialVelocityFieldGenerator(IStarContourSampler sampler)
        {
            this.sampler = sampler ?? throw new ArgumentNullException(nameof(sampler));
        }

        /// <inheritdoc />
        public IReadOnlyList<ParticleState> Generate(StarExplosionSettings settings, int seed)
        {
            if (settings is null)
            {
                throw new ArgumentNullException(nameof(settings));
            }
            StarContourSettings contour = settings.Contour ?? throw new ArgumentNullException(nameof(settings), "Contour 不能为空。");
            VelocityFieldSettings velocity = settings.Velocity ?? throw new ArgumentNullException(nameof(settings), "Velocity 不能为空。");
            RadialVelocityFieldMath.Validate(velocity);

            IReadOnlyList<Vector3D> samples = sampler.Sample(contour, velocity.ParticleCount);
            double scale = velocity.BaseSpeed / contour.OuterRadius;
            return RadialVelocityFieldMath.CreateParticles(samples, velocity, scale, seed);
        }

    }
}
