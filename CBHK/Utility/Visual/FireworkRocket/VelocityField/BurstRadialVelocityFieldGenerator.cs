using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;
using CBHK.Utility.Visual.FireworkRocket.Models;

namespace CBHK.Utility.Visual.FireworkRocket.VelocityField
{
    /// <summary>
    /// 爆裂/喷射形径向初速度场生成器。
    /// 默认从均匀三维球面采样方向；JetBias 大于 0 时按概率把粒子投入绕 JetDirection 的均匀圆锥，
    /// 并以 [1-SpeedVariation, 1+SpeedVariation] 的速度倍率制造内外层错落的参差边缘。
    /// </summary>
    public sealed class BurstRadialVelocityFieldGenerator : IRadialVelocityFieldGenerator<BurstExplosionSettings>
    {
        /// <inheritdoc />
        public IReadOnlyList<ParticleState> Generate(BurstExplosionSettings settings, int seed)
        {
            if (settings is null)
            {
                throw new ArgumentNullException(nameof(settings));
            }
            BurstVelocityFieldSettings velocity = settings.Velocity
                ?? throw new ArgumentNullException(nameof(settings), "Velocity 不能为空。");
            if (velocity.ParticleCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "ParticleCount 必须大于 0。");
            }
            if (!double.IsFinite(velocity.BaseSpeed) || velocity.BaseSpeed <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "BaseSpeed 必须为大于 0 的有限数。");
            }
            if (!double.IsFinite(velocity.SpeedVariation) || velocity.SpeedVariation < 0 || velocity.SpeedVariation >= 1)
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "SpeedVariation 必须在 [0, 1) 之间。");
            }
            if (!double.IsFinite(velocity.CenterJitter) || velocity.CenterJitter < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "CenterJitter 不能为负。");
            }
            if (!double.IsFinite(velocity.JetBias) || velocity.JetBias < 0 || velocity.JetBias > 1)
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "JetBias 必须在 [0, 1] 之间。");
            }
            if (!double.IsFinite(velocity.JetConeHalfAngleDegrees) || velocity.JetConeHalfAngleDegrees < 0 || velocity.JetConeHalfAngleDegrees > 180)
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "JetConeHalfAngleDegrees 必须在 [0, 180] 之间。");
            }
            Vector3D jetDirection = velocity.JetDirection;
            if (!IsFinite(jetDirection) || jetDirection.LengthSquared <= 1e-12)
            {
                throw new ArgumentException("JetDirection 必须为非零有限向量。", nameof(settings));
            }
            jetDirection.Normalize();

            double halfAngleRadians = velocity.JetConeHalfAngleDegrees * Math.PI / 180;
            Random random = new(seed);
            ParticleState[] particles = new ParticleState[velocity.ParticleCount];
            for (int i = 0; i < particles.Length; i++)
            {
                Vector3D direction;
                bool insideJet = velocity.JetBias >= 1
                    || (velocity.JetBias > 0 && random.NextDouble() < velocity.JetBias);
                if (insideJet)
                {
                    direction = RadialVelocityFieldMath.RandomUnitVectorInCone(random, jetDirection, halfAngleRadians);
                }
                else
                {
                    direction = RadialVelocityFieldMath.RandomUnitVector(random);
                }

                double speedFactor = 1 + (random.NextDouble() * 2 - 1) * velocity.SpeedVariation;
                Vector3D particleVelocity = direction * (velocity.BaseSpeed * speedFactor);
                Vector3D position = RadialVelocityFieldMath.RandomUnitVector(random)
                    * (Math.Cbrt(random.NextDouble()) * velocity.CenterJitter);
                particles[i] = new ParticleState
                {
                    Position = position,
                    Velocity = particleVelocity,
                    Age = 0,
                };
            }
            return particles;
        }

        private static bool IsFinite(Vector3D vector)
        {
            return double.IsFinite(vector.X) && double.IsFinite(vector.Y) && double.IsFinite(vector.Z);
        }
    }
}
