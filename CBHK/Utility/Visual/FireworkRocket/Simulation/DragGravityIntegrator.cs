using System;
using System.Windows.Media.Media3D;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;
using CBHK.Utility.Visual.FireworkRocket.Models;

namespace CBHK.Utility.Visual.FireworkRocket.Simulation
{
    /// <summary>
    /// 阻尼 + 重力积分器：先对速度施加指数阻尼，再叠加重力，最后用更新后的速度做半隐式欧拉位移。
    /// </summary>
    public sealed class DragGravityIntegrator : IParticleIntegrator
    {
        /// <inheritdoc />
        public void Step(ref ParticleState particle, in ParticleMotionSettings motion, double dt)
        {
            if (motion is null)
            {
                throw new ArgumentNullException(nameof(motion));
            }
            if (!double.IsFinite(motion.Drag) || motion.Drag < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(motion), "Drag 必须为非负有限值。");
            }
            if (!double.IsFinite(motion.Gravity) || motion.Gravity < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(motion), "Gravity 必须为非负有限值。");
            }
            if (!double.IsFinite(dt) || dt <= 0)
            {
                return;
            }

            Vector3D velocity = particle.Velocity * Math.Exp(-motion.Drag * dt);
            if (motion.GravityEnabled)
            {
                velocity.Y -= motion.Gravity * dt;
            }

            particle.Velocity = velocity;
            particle.Position += velocity * dt;
            particle.Age += dt;
        }
    }
}
