using System.Collections.Generic;
using System.Windows.Media.Media3D;
using CBHK.Utility.Visual.FireworkRocket.Configuration;

namespace CBHK.Interface.Visual.FireworkRocket
{
    /// <summary>
    /// 苦力怕面部轮廓采样策略：对各特征闭合轮廓按弧长重采样，输出默认位于 XY 平面的方向点。
    /// </summary>
    public interface ICreeperContourSampler
    {
        /// <summary>
        /// 沿所有特征轮廓按周长比例分配并重采样。
        /// </summary>
        /// <param name="settings">苦力怕面部轮廓配置。</param>
        /// <param name="sampleCount">采样点总数，必须不少于特征数量。</param>
        IReadOnlyList<Vector3D> Sample(CreeperContourSettings settings, int sampleCount);
    }
}
