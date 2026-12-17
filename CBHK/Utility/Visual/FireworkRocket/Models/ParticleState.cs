using System.Windows.Media.Media3D;

namespace CBHK.Utility.Visual.FireworkRocket.Models
{
    /// <summary>
    /// 单个粒子的运行时状态。
    /// </summary>
    public struct ParticleState
    {
        /// <summary>世界坐标位置。</summary>
        public Vector3D Position;

        /// <summary>瞬时速度（世界单位/秒）。</summary>
        public Vector3D Velocity;

        /// <summary>已存活时间（秒）。</summary>
        public double Age;
    }
}
