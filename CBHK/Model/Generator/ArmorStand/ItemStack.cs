namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 槽位里的一件物品。
    /// <para>
    /// <c>Components</c> 是物品数据的原始文本：1.20.5 之前它是 <c>tag</c> 段的内容，
    /// 之后是组件段的内容。域模型只负责保管它，不解释、不拆解——同一个键在两个版本里
    /// 长得不一样，把写法焊进域模型就等于让域模型跟着版本走。
    /// </para>
    /// <para>
    /// 项目内部用来记"这是哪个物品"的 <c>oldID</c> 不属于物品数据，写命令前必须剥掉。
    /// </para>
    /// </summary>
    public sealed record ItemStack(string ItemId, int Count, string Components)
    {
        /// <summary>只要 id 和数量、不带任何数据的物品。</summary>
        public static ItemStack Of(string itemId, int count = 1) => new(itemId, count, "");

        public bool HasComponents => !string.IsNullOrEmpty(Components);
    }
}
