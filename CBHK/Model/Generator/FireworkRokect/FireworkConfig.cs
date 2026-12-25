using CBHK.Utility.Common;
using System;
using System.Collections.Generic;

namespace CBHK.Model.Generator.FireworkRokect
{
    /// <summary>烟花的形状、颜色与轨迹静态配置，取代原 Configs/FireworkRocket/Data 下的 ini。</summary>
    public static class FireworkConfig
    {
        #region Field
        public const string ShapeKeyPrefix = "Data.Firework.Shape";
        public const string TrajectoryKeyPrefix = "Data.Firework.Trajectory";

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

        /// <summary>形状下拉的稳定 Id（small_ball 等）与本地化文本定义。</summary>
        public static readonly IReadOnlyList<LocalizedOptionDefinition> ShapeOptions = CreateShapeOptions();

        public static readonly IReadOnlyList<LocalizedOptionDefinition> TrajectoryOptions = CreateTrajectoryOptions();
        #endregion

        #region 方法
        private static IReadOnlyList<LocalizedOptionDefinition> CreateShapeOptions()
        {
            LocalizedOptionDefinition[] definitions = new LocalizedOptionDefinition[ShapeNames.Length];
            for (int i = 0; i < ShapeNames.Length; i++)
            {
                definitions[i] = new LocalizedOptionDefinition(ShapeNames[i], ShapeTextAt(i));
            }
            return definitions;
        }

        private static IReadOnlyList<LocalizedOptionDefinition> CreateTrajectoryOptions()
        {
            List<LocalizedOptionDefinition> definitions = [];
            foreach (string id in Trajectories.Keys)
            {
                definitions.Add(new LocalizedOptionDefinition(id, TrajectoryText(id)));
            }
            return definitions;
        }

        public static LocalizedText ShapeTextAt(int index)
        {
            int normalized = NormalizeShape(index);
            return LocalizedText.From($"{ShapeKeyPrefix}.{ShapeNames[normalized]}", ShapeLabels[normalized]);
        }

        public static string ShapeText(int index) => ShapeTextAt(index).Resolve();

        public static LocalizedText TrajectoryText(string trajectoryId)
        {
            string fallback = trajectoryId is not null && Trajectories.TryGetValue(trajectoryId, out string label)
                ? label
                : trajectoryId;
            return LocalizedText.From($"{TrajectoryKeyPrefix}.{trajectoryId}", fallback);
        }

        public static string TrajectoryLabel(string trajectoryId) => TrajectoryText(trajectoryId).Resolve();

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
