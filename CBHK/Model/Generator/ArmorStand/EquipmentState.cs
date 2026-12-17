using System.Collections.Immutable;
using System.Linq;

namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 六个槽位里放了什么。只有放了东西的槽位才有条目，顺序固定按 <see cref="EquipmentSlot"/> 的声明序，
    /// 这样同一个状态永远只有一种写法，命令写出与撤销比较都靠这个前提。
    /// </summary>
    public sealed record EquipmentState(ImmutableArray<EquipmentEntry> Entries)
    {
        #region Property
        /// <summary>六个槽位全空。</summary>
        public static EquipmentState Empty { get; } = new(ImmutableArray<EquipmentEntry>.Empty);

        public bool IsEmpty => Entries.IsDefaultOrEmpty;
        #endregion

        #region 方法
        /// <summary>取某个槽位的物品；空槽返回 <c>null</c>。</summary>
        public ItemStack Get(EquipmentSlot slot)
        {
            if (Entries.IsDefaultOrEmpty)
            {
                return null;
            }

            foreach (EquipmentEntry entry in Entries)
            {
                if (entry.Slot == slot)
                {
                    return entry.Item;
                }
            }
            return null;
        }

        public bool TryGet(EquipmentSlot slot, out ItemStack item)
        {
            item = Get(slot);
            return item is not null;
        }

        /// <summary>把某一件物品放进槽位（原有物品被替换），其余槽位不动。</summary>
        public EquipmentState With(EquipmentSlot slot, ItemStack item)
        {
            return Rebuild(slot, item);
        }

        /// <summary>清空某个槽位，其余槽位不动。</summary>
        public EquipmentState Without(EquipmentSlot slot)
        {
            return Rebuild(slot, null);
        }

        /// <summary>
        /// 按固定的槽位顺序重建列表。替换与清空共用它，
        /// 保证"先放靴子再放头盔"和"先放头盔再放靴子"得到同一个状态。
        /// </summary>
        private EquipmentState Rebuild(EquipmentSlot slot, ItemStack replacement)
        {
            ImmutableArray<EquipmentSlot> order = EquipmentSlots.CanonicalOrder;
            ImmutableArray<EquipmentEntry>.Builder builder = ImmutableArray.CreateBuilder<EquipmentEntry>(order.Length);
            foreach (EquipmentSlot each in order)
            {
                ItemStack item = each == slot ? replacement : Get(each);
                if (item is not null)
                {
                    builder.Add(new EquipmentEntry(each, item));
                }
            }
            return this with { Entries = builder.ToImmutable() };
        }

        /// <summary>
        /// 按内容比较。默认的记录相等性比的是 <see cref="ImmutableArray{T}"/> 的底层数组引用，
        /// 那样"内容一样的两份状态"会被判成不同，撤销栈会塞进一堆假改动。
        /// </summary>
        public bool Equals(EquipmentState other)
        {
            return other is not null && Entries.SequenceEqual(other.Entries);
        }

        public override int GetHashCode()
        {
            return Entries.IsDefaultOrEmpty ? 0 : Entries.Length;
        }
        #endregion
    }
}
