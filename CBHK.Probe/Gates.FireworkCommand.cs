using System;
using System.Windows.Media;
using CBHK.Model.Generator.FireworkRokect;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>烟花命令数值边界与三版本写法（阻断2/重要4回归门禁）。</summary>
        public static int FireworkCommandGate()
        {
            Checks checks = new();
            Color red = Color.FromRgb(255, 0, 0);

            string component = FireworkCommandBuilder.Build(new FireworkGenerationRequest
            {
                Version = "1.21.5", Give = true, Duration = 128, ShapeIndex = 99,
                MainColors = [red]
            });
            checks.That(component.Contains("flight_duration:127b"), "1.21.5 Duration=128 夹紧到 127b", component);
            checks.That(component.Contains("shape:\"small_ball\""), "1.21.5 越界形状回退 small_ball", component);
            checks.That(component.Contains("colors:[I;16711680]"), "1.21.5 主色按 RGB 整数写出", component);

            string[] badDurations = ["NaN", "-5", "1.9"];
            foreach (double bad in new[] { double.NaN, -5, 1.9 })
            {
                string built = FireworkCommandBuilder.Build(new FireworkGenerationRequest { Version = "1.20.5", Give = true, Duration = bad });
                checks.That(built.Contains("flight_duration:1b"), "1.20.5 Duration=" + bad + " 规范化为 1b", built);
            }

            string componentSummon = FireworkCommandBuilder.Build(new FireworkGenerationRequest
            {
                Version = "1.20.5", Give = false, Duration = 1, Life = 3.7, LifeTime = 25.9
            });
            checks.That(componentSummon.Contains("Life:3,"), "1.20.5 召唤 Life 截断为整数", componentSummon);
            checks.That(componentSummon.Contains("LifeTime:25,"), "1.20.5 召唤 LifeTime 截断为整数", componentSummon);

            string legacy = FireworkCommandBuilder.Build(new FireworkGenerationRequest
            {
                Version = "1.12.0", Give = true, Duration = 200, Life = 2.9, LifeTime = 12.7, ShapeIndex = 99
            });
            checks.That(legacy.Contains("Flight:127b"), "1.12 Flight 夹紧到 127b", legacy);
            checks.That(legacy.Contains("Type:0b"), "1.12 越界 Type 回退 0b", legacy);

            string legacySummon = FireworkCommandBuilder.Build(new FireworkGenerationRequest
            {
                Version = "1.12.0", Give = false, Duration = 200, Life = 2.9, LifeTime = 12.7, ShapeIndex = 99
            });
            checks.That(legacySummon.Contains("Life:2,"), "1.12 召唤 Life 截断为整数", legacySummon);
            checks.That(legacySummon.Contains("LifeTime:12,"), "1.12 召唤 LifeTime 截断为整数", legacySummon);

            string badLegacy = FireworkCommandBuilder.Build(new FireworkGenerationRequest
            {
                Version = "1.13", Give = false, GenerateFireworkStar = false,
                Duration = double.NaN, Life = double.PositiveInfinity, LifeTime = double.NegativeInfinity, ShapeIndex = -1
            });
            checks.That(!badLegacy.Contains("Flight:-2147483648"), "1.13 非有限 Duration 不写出溢出值", badLegacy);
            checks.That(badLegacy.Contains("Flight:1b"), "1.13 非有限 Duration 回退 1b", badLegacy);
            checks.That(!badLegacy.Contains("Life:") && !badLegacy.Contains("LifeTime:"), "1.13 无效 Life/LifeTime 省略", badLegacy);
            checks.That(badLegacy.Contains("Type:0b"), "1.13 负形状下标回退 0b", badLegacy);

            return checks.Finish("firework-command");
        }
    }
}
