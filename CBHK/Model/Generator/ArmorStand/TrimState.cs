using System.Collections.Immutable;
using System.Linq;

namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 六个槽位上各自的纹饰。
    /// <para>
    /// 纹饰在命令里是物品数据的一部分（1.20–1.20.4 是 <c>Trim</c> 标签，1.20.5 起是 <c>minecraft:trim</c> 组件），
    /// 但在这个生成器里它是独立的一次选择：它有自己的编辑页，换一件同槽位的装备不该顺手把选好的纹饰扔掉。
    /// 纹饰与装备一起进撤销（<see cref="ArmorStandState"/> 的 Equipment / Trims 都在快照里），
    /// 所以状态里单占一个字段，写出时才按版本写法落到物品上。
    /// </para>
    /// <para>
    /// 条目顺序固定按 <see cref="EquipmentSlot"/> 的声明序，空槽用缺席表达，
    /// 与 <see cref="EquipmentState"/> 同一个前提：同一份状态只有一种写法，比较与撤销都靠它。
    /// </para>
    /// </summary>
    public sealed record TrimState(ImmutableArray<TrimEntry> Entries)
    {
        #region Property
        /// <summary>六个槽位都没有纹饰。</summary>
        public static TrimState Empty { get; } = new(ImmutableArray<TrimEntry>.Empty);

        public bool IsEmpty => Entries.IsDefaultOrEmpty;
        #endregion

        #region 方法
        /// <summary>取某个槽位的纹饰；没有纹饰返回 <c>null</c>。</summary>
        public ArmorTrim Get(EquipmentSlot slot)
        {
            if (Entries.IsDefaultOrEmpty)
            {
                return null;
            }

            foreach (TrimEntry entry in Entries)
            {
                if (entry.Slot == slot)
                {
                    return entry.Trim;
                }
            }
            return null;
        }

        public bool TryGet(EquipmentSlot slot, out ArmorTrim trim)
        {
            trim = Get(slot);
            return trim is not null;
        }

        /// <summary>给某个槽位定一个纹饰。花纹或材质缺一个的"半截纹饰"不收，按清掉处理。</summary>
        public TrimState With(EquipmentSlot slot, ArmorTrim trim)
        {
            return Rebuild(slot, trim is not null && trim.IsComplete ? trim : null);
        }

        /// <summary>抹掉某个槽位的纹饰，其余槽位不动。</summary>
        public TrimState Without(EquipmentSlot slot)
        {
            return Rebuild(slot, null);
        }

        /// <summary>
        /// 按固定的槽位顺序重建列表。与 <see cref="EquipmentState.Rebuild"/> 同一个做法，
        /// 保证"先定靴子再定头盔"和"先定头盔再定靴子"得到同一个状态。
        /// </summary>
        private TrimState Rebuild(EquipmentSlot slot, ArmorTrim replacement)
        {
            ImmutableArray<EquipmentSlot> order = EquipmentSlots.CanonicalOrder;
            ImmutableArray<TrimEntry>.Builder builder = ImmutableArray.CreateBuilder<TrimEntry>(order.Length);
            foreach (EquipmentSlot each in order)
            {
                ArmorTrim trim = each == slot ? replacement : Get(each);
                if (trim is not null)
                {
                    builder.Add(new TrimEntry(each, trim));
                }
            }
            return this with { Entries = builder.ToImmutable() };
        }

        /// <summary>
        /// 按内容比较。默认的记录相等性比的是 <see cref="ImmutableArray{T}"/> 的底层数组引用，
        /// 那样"内容一样的两份状态"会被判成不同，撤销栈会塞进一堆假改动。
        /// </summary>
        public bool Equals(TrimState other)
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