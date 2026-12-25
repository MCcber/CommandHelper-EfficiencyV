using System;

namespace CBHK.Utility.Common
{
    /// <summary>
    /// 动态数据的本地化文本值对象：稳定键 + 中文原文兜底。
    /// 数据层只保存 Key 与 FallbackText，真正显示时再按当前语言解析。
    /// </summary>
    public sealed class LocalizedText : IEquatable<LocalizedText>
    {
        #region Property
        public string Key { get; }
        public string FallbackText { get; }
        #endregion

        #region Method
        public LocalizedText(string key, string fallbackText = null)
        {
            Key = key;
            FallbackText = fallbackText;
        }

        public static LocalizedText From(string key, string fallbackText = null)
        {
            return new LocalizedText(key, fallbackText);
        }

        /// <summary>按指定查询器解析；查询器为空或找不到键时返回中文兜底原文。</summary>
        public string Resolve(ILocalizationLookup lookup)
        {
            if (lookup is not null)
            {
                return lookup.GetString(Key, FallbackText);
            }

            return string.IsNullOrEmpty(FallbackText) ? Key : FallbackText;
        }

        public string Resolve()
        {
            return Resolve(LocalizationService.Instance);
        }

        public override string ToString()
        {
            return Resolve();
        }

        public bool Equals(LocalizedText other)
        {
            return other is not null
                && string.Equals(Key, other.Key, StringComparison.Ordinal)
                && string.Equals(FallbackText, other.FallbackText, StringComparison.Ordinal);
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as LocalizedText);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Key, FallbackText);
        }
        #endregion
    }
}
