using System;

namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// <c>DisabledSlots</c> 的位掩码。
    /// <para>
    /// 位值以 Minecraft 实际实现为准，分三组、每组 8 位：
    /// 低组 2^0..2^5 禁"放入或更换"，中组 2^8..2^13 禁"取出或更换"，高组 2^16..2^21 禁"放入"。
    /// 每组内依次是主手、靴、腿、胸、头、副手；每组的第 6、7 位（以及更高的空位）未使用。
    /// </para>
    /// <para>
    /// 注意：mcdoc 里 <c>DisabledSlots</c> 枚举写的是 1..18 的连续编号，与这里的位值不是同一套，
    /// 从 mcdoc 生成复选框时必须按名字映射，不能把枚举值直接当位号。
    /// </para>
    /// </summary>
    [Flags]
    public enum DisabledSlotsMask
    {
        None = 0,

        AddOrChangeMainHand = 1 << 0,
        AddOrChangeFeet = 1 << 1,
        AddOrChangeLegs = 1 << 2,
        AddOrChangeChest = 1 << 3,
        AddOrChangeHead = 1 << 4,
        AddOrChangeOffHand = 1 << 5,

        RemoveOrChangeMainHand = 1 << 8,
        RemoveOrChangeFeet = 1 << 9,
        RemoveOrChangeLegs = 1 << 10,
        RemoveOrChangeChest = 1 << 11,
        RemoveOrChangeHead = 1 << 12,
        RemoveOrChangeOffHand = 1 << 13,

        AddMainHand = 1 << 16,
        AddFeet = 1 << 17,
        AddLegs = 1 << 18,
        AddChest = 1 << 19,
        AddHead = 1 << 20,
        AddOffHand = 1 << 21,
    }
}
