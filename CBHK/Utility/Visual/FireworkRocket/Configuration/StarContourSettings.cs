namespace CBHK.Utility.Visual.FireworkRocket.Configuration
{
    /// <summary>
    /// 星形轮廓参数：平面星形时外顶点与内凹顶点交替组成闭合多边形；
    /// 立体花瓣模式时由三片竖直平面内的星形外轮廓（中心重合于爆炸中心、绕竖直轴按 120° 平分）组成。
    /// </summary>
    public sealed record StarContourSettings
    {
        /// <summary>每片星形轮廓的星角数量（立体花瓣模式下固定为三片，每片均为该角数的星形外轮廓），至少为 3；5 即五角星。</summary>
        public int StarPoints { get; init; } = 5;

        /// <summary>外顶点到爆炸中心的半径，必须是大于 0 的有限数。</summary>
        public double OuterRadius { get; init; } = 1.0;

        /// <summary>内凹顶点半径相对 OuterRadius 的比例，取值范围 (0, 1)；正五角星取 (3 - √5) / 2 ≈ 0.381966。</summary>
        public double InnerRadiusRatio { get; init; } = 0.45;

        /// <summary>是否使用立体三瓣星形轮廓（三片五角星外轮廓中心重合于爆炸中心，各平面与水平面垂直并绕竖直轴按 120° 平分）；默认 false 保持平面星形。</summary>
        public bool ThreeDimensionalPetals { get; init; } = false;
    }
}
