using CBHK.Utility.Visual.FireworkRocket.Configuration;
using CBHK.Utility.Visual.FireworkRocket.Models;

namespace CBHK.Interface.Visual.FireworkRocket
{
    /// <summary>
    /// 单个粒子的运动积分策略：根据当前速度、阻尼与重力推进一帧。
    /// </summary>
    public interface IParticleIntegrator
    {
        /// <summary>
        /// 原地推进一个粒子；dt &lt;= 0 时不改变粒子状态。
        /// </summary>
        void Step(ref ParticleState particle, in ParticleMotionSettings motion, double dt);
    }
}
