using System;
using System.Collections.Generic;

namespace CBHK.Lighting
{
    public readonly record struct LightColor(byte R, byte G, byte B)
    {
        public static LightColor White => new(255, 255, 255);
    }

    /// <summary>一个灯种通道：键只用于调用方映射，颜色决定烘焙进图集的光色，MaxLevel 是该灯种的滑块上限。</summary>
    public sealed record LightChannel(string Key, LightColor Color, int MaxLevel);

    /// <summary>与场景通道顺序对齐的不可变等级快照。</summary>
    public sealed class LightLevels
    {
        private readonly int[] levels;

        public LightLevels(IReadOnlyList<int> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            levels = new int[values.Count];
            for (int i = 0; i < levels.Length; i++)
            {
                levels[i] = values[i];
            }
        }

        public int Count => levels.Length;

        public int this[int channel] => levels[channel];

        internal int EffectiveLevel(int channel, int maxLevel)
        {
            int upper = Math.Min(maxLevel, LightingRules.MaxPropagationLevel);
            return Math.Clamp(levels[channel], 0, Math.Max(0, upper));
        }
    }
}
