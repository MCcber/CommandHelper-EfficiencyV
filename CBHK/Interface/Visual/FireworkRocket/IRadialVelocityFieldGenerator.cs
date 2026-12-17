using System.Collections.Generic;
using CBHK.Utility.Visual.FireworkRocket.Models;

namespace CBHK.Interface.Visual.FireworkRocket
{
    /// <summary>
    /// 径向初速度场生成策略：为每个粒子生成爆炸起点的初始位置与初速度。
    /// </summary>
    public interface IRadialVelocityFieldGenerator<TSettings> where TSettings : class
    {
        /// <summary>
        /// 生成一组粒子初始状态；同一 settings 与 seed 必须得到相同结果。
        /// </summary>
        IReadOnlyList<ParticleState> Generate(TSettings settings, int seed);
    }
}
