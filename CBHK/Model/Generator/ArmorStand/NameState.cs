namespace CBHK.Model.Generator.ArmorStand
{
    /// <summary>
    /// 自定义名称与它的可见性。两者必须同行：只写名字不写可见性等于名字在游戏里看不见。
    /// </summary>
    public sealed record NameState(string CustomName, bool Visible)
    {
        public static NameState Empty { get; } = new("", false);

        public bool HasName => !string.IsNullOrEmpty(CustomName);
    }
}
