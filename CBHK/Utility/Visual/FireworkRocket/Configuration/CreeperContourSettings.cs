using System.Collections.Generic;
using CBHK.Utility.Visual.FireworkRocket.Contour;

namespace CBHK.Utility.Visual.FireworkRocket.Configuration
{
    /// <summary>
    /// 苦力怕面部轮廓参数：一组独立闭合的特征轮廓与归一化尺寸。
    /// </summary>
    public sealed record CreeperContourSettings
    {
        /// <summary>苦力怕面部特征轮廓，默认使用经典 8x8 脸部预设。</summary>
        public IReadOnlyList<CreeperFeatureContour> Features { get; init; } = CreeperFacePreset.CreateDefault();

        /// <summary>归一化轮廓的基准半径（等价于星形的 OuterRadius），必须大于 0。</summary>
        public double Scale { get; init; } = 1.0;
    }
}
