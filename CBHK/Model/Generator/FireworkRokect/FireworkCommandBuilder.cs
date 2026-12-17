using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using CBHK.Utility.Data;

namespace CBHK.Model.Generator.FireworkRokect
{
    /// <summary>
    /// 烟花生成命令的业务规则：按游戏版本、给予/召唤和烟花/烟火之星选择组件写法或旧版 NBT 写法。
    /// </summary>
    public static class FireworkCommandBuilder
    {
        private static readonly string[] ComponentShapeNames = FireworkConfig.ShapeNames;

        #region 方法
        /// <summary>按请求参数拼装完整的 give/summon 命令。</summary>
        public static string Build(FireworkGenerationRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);
            string version = request.Version ?? "";
            bool legacy = VersionRangeChecker.IsLessThan(version, "1.13");
            bool useComponents = VersionRangeChecker.IsInRange("1.20.5+", version);
            return useComponents ? BuildComponentCommand(request) : BuildLegacyCommand(request, legacy);
        }

        /// <summary>1.20.5+ 组件形态的形状 id；下标与旧版 Type 数值一一对应。</summary>
        public static string GetShapeName(int shapeIndex)
            => shapeIndex >= 0 && shapeIndex < ComponentShapeNames.Length ? ComponentShapeNames[shapeIndex] : ComponentShapeNames[0];

        /// <summary>按形状 id 查回旧版数值下标；未知时返回 -1。</summary>
        public static int FindShapeIndex(string shapeName)
            => Array.IndexOf(ComponentShapeNames, shapeName);

        private static string BuildComponentCommand(FireworkGenerationRequest request)
        {
            string explosion = BuildExplosionComponent(request);
            if (request.Give)
            {
                if (!request.GenerateFireworkStar)
                {
                    string fireworks = "{flight_duration:" + request.NormalizedDuration + "b,explosions:[" + explosion + "]}";
                    return "give @p minecraft:firework_rocket[fireworks=" + fireworks + "] 1";
                }
                return "give @p minecraft:firework_star[firework_explosion=" + explosion + "] 1";
            }
            if (!request.GenerateFireworkStar)
            {
                string fireworks = "{flight_duration:" + request.NormalizedDuration + "b,explosions:[" + explosion + "]}";
                string entityTag = (BuildLifeTime(request) + BuildLife(request) + BuildFlyAngle(request)
                    + "FireworksItem:{id:\"minecraft:firework_rocket\",count:1,components:{\"minecraft:fireworks\":" + fireworks + "}}").Trim(',');
                return "summon minecraft:firework_rocket ~ ~ ~ {" + entityTag + "}";
            }
            return "summon item ~ ~ ~ {Item:{id:\"minecraft:firework_star\",count:1,components:{\"minecraft:firework_explosion\":" + explosion + "}}}";
        }

        private static string BuildExplosionComponent(FireworkGenerationRequest request)
        {
            List<string> fields = [];
            if (request.MainColors.Count > 0)
            {
                fields.Add("colors:[I;" + string.Join(',', request.MainColors.Select(ToRgbValue)) + "]");
            }
            if (request.FadeColors.Count > 0)
            {
                fields.Add("fade_colors:[I;" + string.Join(',', request.FadeColors.Select(ToRgbValue)) + "]");
            }
            if (request.Trail)
            {
                fields.Add("has_trail:1b");
            }
            if (request.Flicker)
            {
                fields.Add("has_twinkle:1b");
            }
            fields.Add("shape:\"" + GetShapeName(request.NormalizedShapeIndex) + "\"");
            return "{" + string.Join(",", fields) + "}";
        }

        private static string BuildLegacyCommand(FireworkGenerationRequest request, bool legacy)
        {
            string explosionsData = BuildLegacyShape(request) + BuildLegacyTrajectory(request)
                + BuildLegacyColors(request.MainColors, "Colors") + BuildLegacyColors(request.FadeColors, "FadeColors");
            if (explosionsData.Length > 0)
            {
                if (!request.GenerateFireworkStar)
                {
                    explosionsData = "Explosions:[{" + explosionsData.Trim(',') + "}],";
                }
                else
                {
                    explosionsData = "Explosion:{" + explosionsData.Trim(',') + "},";
                }
            }

            if (request.Give)
            {
                string explosionTag = explosionsData.Trim(',');
                if (!request.GenerateFireworkStar)
                {
                    string fireworksTag = (explosionTag.Length > 0 ? explosionTag + "," : "") + BuildDuration(request);
                    return legacy
                        ? "give @p minecraft:fireworks 1 0 {Fireworks:{" + fireworksTag + "}}"
                        : "give @p minecraft:firework_rocket{Fireworks:{" + fireworksTag + "}} 1";
                }
                return legacy
                    ? "give @p minecraft:firework_charge 1 0 {" + explosionTag + "}"
                    : "give @p minecraft:firework_star{" + explosionTag + "} 1";
            }

            string explosionTagSummon = explosionsData.Trim(',');
            if (!request.GenerateFireworkStar)
            {
                string fireworksTag = (explosionTagSummon.Length > 0 ? explosionTagSummon + "," : "") + BuildDuration(request);
                string itemId = legacy ? "minecraft:fireworks" : "minecraft:firework_rocket";
                string entityTag = (BuildLifeTime(request) + BuildLife(request) + BuildFlyAngle(request)
                    + "FireworksItem:{id:\"" + itemId + "\",Count:1b,tag:{Fireworks:{" + fireworksTag + "}}}").Trim(',');
                string entityId = legacy ? "minecraft:fireworks_rocket" : "minecraft:firework_rocket";
                return "summon " + entityId + " ~ ~ ~ {" + entityTag + "}";
            }
            string starId = legacy ? "minecraft:firework_charge" : "minecraft:firework_star";
            return "summon item ~ ~ ~ {Item:{id:\"" + starId + "\",Count:1b,tag:{" + explosionTagSummon + "}}}";
        }

        private static string BuildLegacyShape(FireworkGenerationRequest request) => "Type:" + request.NormalizedShapeIndex + "b,";

        private static string BuildLegacyTrajectory(FireworkGenerationRequest request)
            => (request.Flicker ? "Flicker:1b," : "") + (request.Trail ? "Trail:1b," : "");

        private static string BuildLegacyColors(IReadOnlyList<Color> colors, string prefix)
        {
            if (colors.Count == 0)
            {
                return "";
            }
            return prefix + ":[I;" + string.Join(',', colors.Select(ToRgbValue)) + "],";
        }

        private static string BuildDuration(FireworkGenerationRequest request) => "Flight:" + request.NormalizedDuration + "b";

        private static string BuildLife(FireworkGenerationRequest request)
            => request.NormalizedLife > 0 ? "Life:" + request.NormalizedLife.ToString(CultureInfo.InvariantCulture) + "," : "";

        private static string BuildLifeTime(FireworkGenerationRequest request)
            => request.NormalizedLifeTime > 0 ? "LifeTime:" + request.NormalizedLifeTime.ToString(CultureInfo.InvariantCulture) + "," : "";

        private static string BuildFlyAngle(FireworkGenerationRequest request)
            => request.FlyAngle ? "ShotAtAngle:1b," : "";

        private static string ToRgbValue(Color color) => ((color.R << 16) | (color.G << 8) | color.B).ToString(CultureInfo.InvariantCulture);
        #endregion
    }
}