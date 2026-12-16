namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 一条盔甲架命令的书写形态。版本差异只在这四种形态之间切换，
    /// 状态模型本身与版本无关。
    /// </summary>
    public enum ArmorStandOutputFormat
    {
        /// <summary>≤1.12：`give` 告示牌，clickEvent 里塞命令方块转 `summon`。</summary>
        LegacySignCommandBlock,

        /// <summary>1.13 – 1.20.4：`summon` + `ArmorItems`/`HandItems`，物品用旧 NBT `tag`。</summary>
        SummonLegacyItems,

        /// <summary>1.20.5 – 1.21.4：`summon` + `ArmorItems`/`HandItems`，物品用组件。</summary>
        SummonComponents,

        /// <summary>≥1.21.5：`summon` + `equipment`，物品用组件。</summary>
        SummonEquipment,
    }
}
