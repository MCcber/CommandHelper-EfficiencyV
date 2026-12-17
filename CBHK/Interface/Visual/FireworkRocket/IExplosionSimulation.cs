using System.Collections.Generic;
using CBHK.Utility.Visual.FireworkRocket.Models;

namespace CBHK.Interface.Visual.FireworkRocket
{
    /// <summary>烟花粒子场仿真：读取粒子状态、重置并按帧推进。</summary>
    public interface IExplosionSimulation
    {
        IReadOnlyList<ParticleState> Particles { get; }
        void Reset();
        void Update(double dt);
    }
}
