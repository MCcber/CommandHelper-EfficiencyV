using System;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// Minecraft 命名空间 ID 的值对象：把“补前缀 / 剥前缀”的规则收在一处，
    /// 生成器、纹饰、物品解析与预览渲染都问它，不再各写一份字符串切片。
    /// <para>
    /// 默认命名空间只有 <c>minecraft:</c>。带了冒号的 id（含模组命名空间）原样保留，
    /// 不再往前面叠一层 <c>minecraft:</c>。
    /// </para>
    /// </summary>
    public readonly record struct MinecraftId(string Value)
    {
        public const string NamespacePrefix = "minecraft:";

        #region 方法
        /// <summary>没有冒号就补上默认命名空间；空值原样返回。</summary>
        public static string WithNamespace(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return id;
            }
            return id.Contains(':') ? id : NamespacePrefix + id;
        }

        /// <summary>命令里的物品 id：空白回退成 <c>minecraft:air</c>，去首尾空白后补全命名空间。</summary>
        public static string NormalizeItemId(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                return "minecraft:air";
            }
            return WithNamespace(itemId.Trim());
        }

        /// <summary>只剥 <c>minecraft:</c> 这一个前缀（Ordinal），其它命名空间不动；null 原样返回。</summary>
        public static string StripNamespace(string id)
        {
            return id is not null && id.StartsWith(NamespacePrefix, StringComparison.Ordinal)
                ? id[NamespacePrefix.Length..]
                : id;
        }

        /// <summary>把一段 id 文本包成值对象（补全默认命名空间）。</summary>
        public static MinecraftId Parse(string id)
        {
            return new MinecraftId(WithNamespace(id ?? ""));
        }
        #endregion

        /// <summary>去掉默认命名空间后的短名。</summary>
        public string Short => StripNamespace(Value);
    }
}
