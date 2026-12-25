using CBHK.Utility.Common;
using System.Collections.Immutable;
using System.ComponentModel;

namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 盔甲架身上能放东西的六个槽位。
    /// 顺序就是 NBT 里 ArmorItems / equipment 的书写顺序，命令写出层依赖它。
    /// </summary>
    public enum EquipmentSlot
    {
        [Description("头部")]
        Head,
        [Description("身体")]
        Chest,
        [Description("腿部")]
        Legs,
        [Description("脚部")]
        Feet,
        [Description("主手")]
        MainHand,
        [Description("副手")]
        OffHand,
    }

    /// <summary>
    /// 六个槽位的规范顺序与显示名。状态重建、界面标签都走这一张表，
    /// 以前 TrimState / EquipmentState / 视图模型各抄过一份。
    /// </summary>
    public static class EquipmentSlots
    {
        public const string LocalizationKeyPrefix = "Data.EquipmentSlot";

        /// <summary>固定顺序：头、胸、腿、脚、主手、副手。</summary>
        public static ImmutableArray<EquipmentSlot> CanonicalOrder { get; } =
        [
            EquipmentSlot.Head,
            EquipmentSlot.Chest,
            EquipmentSlot.Legs,
            EquipmentSlot.Feet,
            EquipmentSlot.MainHand,
            EquipmentSlot.OffHand,
        ];

        public static string LocalizationKeyOf(EquipmentSlot slot)
            => $"{LocalizationKeyPrefix}.{slot}";

        public static LocalizedText LocalizedTitleOf(EquipmentSlot slot)
            => LocalizedText.From(LocalizationKeyOf(slot), EnumDisplayAdapter.GetFallbackText(slot));

        /// <summary>槽位在界面上的显示名（按当前语言解析）。</summary>
        public static string TitleOf(EquipmentSlot slot)
            => LocalizedTitleOf(slot).Resolve();
    }
}
