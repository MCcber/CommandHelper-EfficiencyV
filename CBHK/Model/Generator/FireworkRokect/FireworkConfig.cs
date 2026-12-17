using System;
using System.Collections.Generic;

namespace CBHK.Model.Generator.FireworkRokect
{
    /// <summary>烟花的形状、颜色与轨迹静态配置，取代原 Configs/FireworkRocket/Data 下的 ini。</summary>
    public static class FireworkConfig
    {
        #region Field
        public static readonly string[] ShapeNames = ["small_ball", "large_ball", "star", "creeper", "burst"];
        public static readonly string[] ShapeLabels = ["球形", "大球形", "星形", "苦力怕形", "零散形"];
        public static readonly IReadOnlyDictionary<string, string> Colors = new Dictionary<string, string>
        {
            ["#000000"] = "black",
            ["#20207C"] = "blue",
            ["#63300C"] = "brown",
            ["#226183"] = "cyan",
            ["#838383"] = "gray",
            ["#00FF00"] = "green",
            ["#8EB7F4"] = "light_blue",
            ["#9E9EB1"] = "light_gray",
            ["#75C517"] = "lime",
            ["#CA69C4"] = "magenta",
            ["#F4B141"] = "orange",
            ["#ECA5CA"] = "pink",
            ["#A254CD"] = "purple",
            ["#FF0000"] = "red",
            ["#FFFFFF"] = "white",
            ["#E6E62E"] = "yellow",
        };
        public static readonly IReadOnlyDictionary<string, string> Trajectories = new Dictionary<string, string>
        {
            ["Flicker"] = "闪烁",
            ["Trail"] = "拖尾",
        };
        #endregion

        #region 方法
        public static int NormalizeShape(int index) => index >= 0 && index < ShapeNames.Length ? index : 0;

        /// <summary>飞行时长对应 NBT byte，统一截断到 1..127。</summary>
        public static int NormalizeDuration(double value)
        {
            if (!double.IsFinite(value) || value <= 1)
            {
                return 1;
            }
            if (value >= 127)
            {
                return 127;
            }
            return (int)Math.Truncate(value);
        }

        /// <summary>Life/LifeTime 非有限或非正时返回 0（省略字段），否则截断到 int 范围。</summary>
        public static int NormalizeCount(double value)
        {
            if (!double.IsFinite(value) || value <= 0)
            {
                return 0;
            }
            if (value >= int.MaxValue)
            {
                return int.MaxValue;
            }
            return (int)Math.Truncate(value);
        }
        #endregion
    }
}
