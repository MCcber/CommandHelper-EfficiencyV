namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 纹饰的两种写法。版本 → 写法的判断只在输出档案（<c>ArmorStandOutputProfile.TrimSyntaxFor</c>）。
    /// </summary>
    public enum TrimSyntax
    {
        /// <summary>1.20 之前没有盔甲纹饰，这一侧什么都不写。</summary>
        None,
        /// <summary>1.20 到 1.20.4：物品数据的 <c>Trim</c> 标签。</summary>
        Tag,
        /// <summary>1.20.5 起：<c>minecraft:trim</c> 组件。</summary>
        Component,
    }

    /// <summary>
    /// 一件盔甲上的纹饰：花纹 + 材质。
    /// <para>
    /// 两个 id 都按注册表里的裸名保存（<c>silence</c> / <c>gold</c>），
    /// 写进命令时再补 <c>minecraft:</c> 命名空间——界面下拉给的就是裸名。
    /// </para>
    /// </summary>
    public sealed record ArmorTrim(string Pattern, string Material)
    {
        public bool IsComplete => !string.IsNullOrWhiteSpace(Pattern) && !string.IsNullOrWhiteSpace(Material);

        /// <summary>给界面看的一行：花纹 · 材质。</summary>
        public string Text => IsComplete ? Pattern + " · " + Material : "";
    }
}
