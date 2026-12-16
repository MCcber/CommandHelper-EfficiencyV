namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 一个"槽位里有东西"的事实。
    /// 空槽不产生条目——"没有物品"用缺席表达，不用 <c>null</c>，
    /// 这样 <see cref="EquipmentState"/> 里不可能出现"一格是 null 但又在列表里"的第三种状态。
    /// </summary>
    public readonly record struct EquipmentEntry(EquipmentSlot Slot, ItemStack Item);
}
