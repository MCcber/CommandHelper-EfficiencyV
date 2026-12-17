using System.Collections.Generic;
using System.Windows.Media.Media3D;
using CBHK.Utility.Visual.FireworkRocket.Configuration;

namespace CBHK.Interface.Visual.FireworkRocket
{
    /// <summary>
    /// 星形轮廓采样策略：在闭合轮廓上生成按顺序排列的采样点（相对爆炸中心，默认 XY 平面）。
    /// </summary>
    public interface IStarContourSampler
    {
        /// <summary>
        /// 沿星形轮廓按弧长均匀采样。
        /// </summary>
        /// <param name="settings">星角数量、外半径与内外半径比例。</param>
        /// <param name="sampleCount">采样点数量，必须大于 0。</param>
        IReadOnlyList<Vector3D> Sample(StarContourSettings settings, int sampleCount);
    }
}
