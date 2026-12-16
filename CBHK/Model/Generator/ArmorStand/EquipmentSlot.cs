using System.Collections.Immutable;

namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 盔甲架身上能放东西的六个槽位。
    /// 顺序就是 NBT 里 ArmorItems / equipment 的书写顺序，命令写出层依赖它。
    /// </summary>
    public enum EquipmentSlot
    {
        Head,
        Chest,
        Legs,
        Feet,
        MainHand,
        OffHand,
    }

    /// <summary>
    /// 六个槽位的规范顺序与显示名。状态重建、界面标签都走这一张表，
    /// 以前 TrimState / EquipmentState / 视图模型各抄过一份。
    /// </summary>
    public static class EquipmentSlots
    {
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

        /// <summary>槽位在界面上的显示名。</summary>
        public static string TitleOf(EquipmentSlot slot)
        {
            return slot switch
            {
                EquipmentSlot.Head => "头部",
                EquipmentSlot.Chest => "身体",
                EquipmentSlot.Legs => "腿部",
                EquipmentSlot.Feet => "脚部",
                EquipmentSlot.MainHand => "主手",
                EquipmentSlot.OffHand => "副手",
                _ => slot.ToString(),
            };
        }
    }
}
