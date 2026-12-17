using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using CBHK.Utility.Visual.FireworkRocket.Configuration;
using CBHK.Utility.Visual.FireworkRocket.Models;

namespace CBHK.Utility.Visual.FireworkRocket.VelocityField
{
    /// <summary>
    /// 径向速度场共用的随机方向、圆锥采样、刚体旋转与参数校验。
    /// </summary>
    internal static class RadialVelocityFieldMath
    {
        public static void Validate(VelocityFieldSettings velocity)
        {
            if (velocity.ParticleCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(velocity), "ParticleCount 必须大于 0。");
            }
            if (!double.IsFinite(velocity.BaseSpeed) || velocity.BaseSpeed <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(velocity), "BaseSpeed 必须为大于 0 的有限值。");
            }
            if (!double.IsFinite(velocity.SpeedVariation) || velocity.SpeedVariation < 0 || velocity.SpeedVariation >= 1)
            {
                throw new ArgumentOutOfRangeException(nameof(velocity), "SpeedVariation 必须在 [0, 1) 之间。");
            }
            if (!double.IsFinite(velocity.VelocityJitter) || velocity.VelocityJitter < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(velocity), "VelocityJitter 必须为非负有限值。");
            }
            if (!double.IsFinite(velocity.NormalThickness) || velocity.NormalThickness < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(velocity), "NormalThickness 必须为非负有限值。");
            }
            if (!double.IsFinite(velocity.CenterJitter) || velocity.CenterJitter < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(velocity), "CenterJitter 必须为非负有限值。");
            }
        }

        public static Vector3D RandomUnitVector(Random random)
        {
            while (true)
            {
                double x = random.NextDouble() * 2 - 1;
                double y = random.NextDouble() * 2 - 1;
                double z = random.NextDouble() * 2 - 1;
                double lengthSquared = x * x + y * y + z * z;
                if (lengthSquared > 1.0 || lengthSquared <= 1e-12)
                {
                    continue;
                }

                double inverseLength = 1 / Math.Sqrt(lengthSquared);
                return new Vector3D(x * inverseLength, y * inverseLength, z * inverseLength);
            }
        }

        /// <summary>
        /// 在绕 axis 的圆锥内按立体角均匀采样单位方向：极角余弦在 [cos(halfAngle), 1] 均匀、方位角均匀。
        /// </summary>
        public static Vector3D RandomUnitVectorInCone(Random random, Vector3D axis, double halfAngleRadians)
        {
            Vector3D unitAxis = axis;
            unitAxis.Normalize();
            Vector3D helper = Math.Abs(unitAxis.Y) < 0.999 ? new Vector3D(0, 1, 0) : new Vector3D(1, 0, 0);
            Vector3D tangent = Vector3D.CrossProduct(helper, unitAxis);
            tangent.Normalize();
            Vector3D bitangent = Vector3D.CrossProduct(unitAxis, tangent);

            double minCos = Math.Cos(halfAngleRadians);
            double cosTheta = 1 - random.NextDouble() * (1 - minCos);
            double sinTheta = Math.Sqrt(Math.Max(0, 1 - cosTheta * cosTheta));
            double phi = random.NextDouble() * 2 * Math.PI;
            return tangent * (sinTheta * Math.Cos(phi))
                + bitangent * (sinTheta * Math.Sin(phi))
                + unitAxis * cosTheta;
        }

        public static void CreateRandomRotation(Random random, out double x, out double y, out double z, out double w)
        {
            // Shoemake 方法：在单位四元数球面上均匀取样，保证整体随机朝向无偏。
            double u1 = random.NextDouble();
            double u2 = random.NextDouble() * 2 * Math.PI;
            double u3 = random.NextDouble() * 2 * Math.PI;
            double sqrtU1 = Math.Sqrt(u1);
            double sqrtOneMinusU1 = Math.Sqrt(1 - u1);
            x = sqrtOneMinusU1 * Math.Sin(u2);
            y = sqrtOneMinusU1 * Math.Cos(u2);
            z = sqrtU1 * Math.Sin(u3);
            w = sqrtU1 * Math.Cos(u3);
        }

        public static Vector3D Rotate(Vector3D vector, double qx, double qy, double qz, double qw)
        {
            Vector3D axis = new(qx, qy, qz);
            Vector3D t = Vector3D.CrossProduct(axis, vector) * 2;
            return vector + t * qw + Vector3D.CrossProduct(axis, t);
        }

        /// <summary>按轮廓采样点叠加倍率、抖动、法向厚度、中心抖动与可选朝向，生成整场初始粒子。</summary>
        public static IReadOnlyList<ParticleState> CreateParticles(IReadOnlyList<Vector3D> samples,
            VelocityFieldSettings velocity, double scale, int seed)
        {
            Random random = new(seed);
            bool randomizeOrientation = velocity.RandomizeOrientation;
            double qx = 0, qy = 0, qz = 0, qw = 1;
            if (randomizeOrientation)
            {
                CreateRandomRotation(random, out qx, out qy, out qz, out qw);
            }
            double normalSpeed = velocity.NormalThickness * velocity.BaseSpeed;
            double jitterSpeed = velocity.VelocityJitter * velocity.BaseSpeed;
            ParticleState[] particles = new ParticleState[velocity.ParticleCount];
            for (int i = 0; i < particles.Length; i++)
            {
                double speedFactor = 1 + (random.NextDouble() * 2 - 1) * velocity.SpeedVariation;
                Vector3D velocityVector = samples[i] * scale * speedFactor;
                Vector3D jitterDirection = RandomUnitVector(random);
                velocityVector += jitterDirection * (random.NextDouble() * jitterSpeed);
                velocityVector.Z += (random.NextDouble() * 2 - 1) * normalSpeed;
                Vector3D position = RandomUnitVector(random) * (Math.Cbrt(random.NextDouble()) * velocity.CenterJitter);
                if (randomizeOrientation)
                {
                    velocityVector = Rotate(velocityVector, qx, qy, qz, qw);
                    position = Rotate(position, qx, qy, qz, qw);
                }
                particles[i] = new ParticleState
                {
                    Position = position,
                    Velocity = velocityVector,
                    Age = 0,
                };
            }
            return particles;
        }
    }
}
