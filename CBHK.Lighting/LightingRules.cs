using System;

namespace CBHK.Lighting
{
    /// <summary>平滑光照的公共数值规则；预览侧实时灯光也可复用这里的等级曲线与白昼缩光比例。</summary>
    public static class LightingRules
    {
        /// <summary>方块光传播的等级上限，也用于把采样等级归一到 0..1。</summary>
        public const int MaxPropagationLevel = 15;

        /// <summary>自然光开启时人工光（含烘焙光与视口实时光）的缩放。</summary>
        public const double DaylightArtificialLightScale = 0.35;
    }

    /// <summary>等级到线性光增益的感知曲线：gain = (level / maxLevel) ^ 2.2。</summary>
    public static class LightLevelCurve
    {
        public const double Gamma = 2.2;

        public static double Gain(int level, int maxLevel)
        {
            if (maxLevel <= 0)
            {
                return 1.0;
            }
            double ratio = Math.Clamp(level, 0, maxLevel) / (double)maxLevel;
            return Math.Pow(ratio, Gamma);
        }
    }
}
