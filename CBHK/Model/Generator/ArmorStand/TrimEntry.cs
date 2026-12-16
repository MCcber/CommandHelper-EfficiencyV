namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 一个槽位上有纹饰的事实。没有纹饰的槽位不产生条目——与 <see cref="EquipmentState"/> 同一条规矩：
    /// "没有"用缺席表达，不留第三种状态。
    /// </summary>
    public readonly record struct TrimEntry(EquipmentSlot Slot, ArmorTrim Trim);
}