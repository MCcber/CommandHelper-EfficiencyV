using System.Collections.Immutable;
using System.Linq;

namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 一只盔甲架的完整状态，也是这个生成器唯一的数据真相。
    /// 视口、属性页、NBT 页、命令写出都从它读、往它写；它不认识 WPF，也不认识版本。
    /// </summary>
    public sealed record ArmorStandState(
        PoseState Pose,
        EquipmentState Equipment,
        TrimState Trims,
        EntityFlags Flags,
        NameState Name,
        ImmutableArray<string> Tags,
        DisabledSlotsMask Disabled)
    {
        #region Property
        public static ArmorStandState Empty { get; } = new(
            PoseState.Default,
            EquipmentState.Empty,
            TrimState.Empty,
            EntityFlags.None,
            NameState.Empty,
            ImmutableArray<string>.Empty,
            DisabledSlotsMask.None);

        public bool HasTags => !Tags.IsDefaultOrEmpty;
        #endregion

        #region 方法
        /// <summary>
        /// 按内容比较。Tags 是 <see cref="ImmutableArray{T}"/>，默认的记录相等性比的是底层数组引用，
        /// 那样"内容相同的两份状态"会被判成不同——撤销栈与"值未变不入栈"都依赖这里按值比。
        /// </summary>
        public bool Equals(ArmorStandState other)
        {
            return other is not null
                && Pose == other.Pose
                && Equipment == other.Equipment
                && Trims == other.Trims
                && Flags == other.Flags
                && Name == other.Name
                && Disabled == other.Disabled
                && Tags.SequenceEqual(other.Tags);
        }

        public override int GetHashCode()
        {
            return System.HashCode.Combine(Pose, Equipment, Trims, Flags, Name, Disabled, Tags.IsDefaultOrEmpty ? 0 : Tags.Length);
        }
        #endregion
    }
}
