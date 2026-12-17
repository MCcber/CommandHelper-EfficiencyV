using System;
using CBHK.Utility.Data;

namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 一条盔甲架命令的版本档案：版本 → 书写形态、纹饰写法与装备段落形态的唯一出口。
    /// <para>
    /// 1.13 – 1.19.4 与 1.20 – 1.20.4 共用 <see cref="ArmorStandOutputFormat.SummonLegacyItems"/>，
    /// 但前者根本没有纹饰：<see cref="TrimSyntax"/> 必须是 <see cref="TrimSyntax.None"/>，
    /// 不能再从书写形态反推，否则老版本会被写进它不认识的 <c>Trim</c> 标签。
    /// </para>
    /// </summary>
    /// <param name="Format">命令书写形态。</param>
    /// <param name="TrimSyntax">物品数据里的纹饰写法。</param>
    /// <param name="UsesComponents">物品用 <c>count</c>/<c>components</c>（1.20.5+）还是 <c>Count</c>/<c>tag</c>。</param>
    /// <param name="WritesEquipmentSection">装备写成单个 <c>equipment</c> 复合标签（1.21.5+）。</param>
    /// <param name="UsesInlineTextComponent">CustomName 写成 SNBT 内联文本组件（1.21.5+）。</param>
    public sealed record ArmorStandOutputProfile(
        ArmorStandOutputFormat Format,
        TrimSyntax TrimSyntax,
        bool UsesComponents,
        bool WritesEquipmentSection,
        bool UsesInlineTextComponent)
    {
        /// <summary>版本号 → 档案。认不出的版本号直接抛，不退回旧形态。</summary>
        public static ArmorStandOutputProfile ForVersion(string gameVersion)
        {
            if (string.IsNullOrWhiteSpace(gameVersion))
            {
                throw new ArgumentException("版本号不能为空", nameof(gameVersion));
            }
            if (!VersionRangeChecker.IsInRange("", gameVersion))
            {
                throw new ArgumentException("认不出的版本号：" + gameVersion, nameof(gameVersion));
            }
            if (VersionRangeChecker.IsInRange("1.21.5+", gameVersion))
            {
                return new ArmorStandOutputProfile(ArmorStandOutputFormat.SummonEquipment, TrimSyntax.Component, true, true, true);
            }
            if (VersionRangeChecker.IsInRange("1.20.5+", gameVersion))
            {
                return new ArmorStandOutputProfile(ArmorStandOutputFormat.SummonComponents, TrimSyntax.Component, true, false, false);
            }
            if (VersionRangeChecker.IsInRange("1.20+", gameVersion))
            {
                return new ArmorStandOutputProfile(ArmorStandOutputFormat.SummonLegacyItems, TrimSyntax.Tag, false, false, false);
            }
            if (VersionRangeChecker.IsInRange("1.13+", gameVersion))
            {
                return new ArmorStandOutputProfile(ArmorStandOutputFormat.SummonLegacyItems, TrimSyntax.None, false, false, false);
            }
            return new ArmorStandOutputProfile(ArmorStandOutputFormat.LegacySignCommandBlock, TrimSyntax.None, false, false, false);
        }

        /// <summary>版本号 → 纹饰写法，界面与探针共用。空/认不出按最保守的一侧（不写）处理。</summary>
        public static TrimSyntax TrimSyntaxFor(string gameVersion)
        {
            if (string.IsNullOrWhiteSpace(gameVersion))
            {
                return TrimSyntax.None;
            }
            if (!VersionRangeChecker.IsInRange("", gameVersion))
            {
                return TrimSyntax.None;
            }
            return ForVersion(gameVersion).TrimSyntax;
        }
    }
}
