using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;

namespace CBHK.Utility.Common
{
    /// <summary>
    /// 枚举 → 稳定 ItemID + 本地化文本的适配器。
    /// 枚举名是业务稳定值（ItemID）；显示文本走资源键，缺键时回退成员上的 [Description] 或枚举名。
    /// </summary>
    public static class EnumDisplayAdapter
    {
        #region Field
        public const string EnumKeyPrefix = "Enum";
        #endregion

        #region Method
        public static string GetItemId(Enum value)
        {
            return value?.ToString() ?? string.Empty;
        }

        /// <summary>
        /// 生成枚举成员的本地化文本。includeTypeName 为 true 时键为
        /// <c>{prefix}.{枚举类型名}.{成员名}</c>（设置页的 Enum.* 约定），否则为 <c>{prefix}.{成员名}</c>。
        /// </summary>
        public static LocalizedText CreateText(Enum value, string keyPrefix, bool includeTypeName)
        {
            if (value is null)
            {
                return LocalizedText.From(keyPrefix ?? string.Empty, string.Empty);
            }

            string memberName = value.ToString();
            string key = includeTypeName
                ? $"{keyPrefix}.{value.GetType().Name}.{memberName}"
                : $"{keyPrefix}.{memberName}";
            return LocalizedText.From(key, GetFallbackText(value));
        }

        public static string GetFallbackText(Enum value)
        {
            if (value is null)
            {
                return string.Empty;
            }

            string memberName = value.ToString();
            FieldInfo field = value.GetType().GetField(memberName);
            DescriptionAttribute description = field?.GetCustomAttribute<DescriptionAttribute>();
            return string.IsNullOrEmpty(description?.Description) ? memberName : description.Description;
        }

        public static IEnumerable<LocalizedOptionDefinition> GetOptionDefinitions(Type enumType)
        {
            if (enumType is null || !enumType.IsEnum)
            {
                throw new ArgumentException("Type must be an Enum", nameof(enumType));
            }

            foreach (Enum value in Enum.GetValues(enumType).Cast<Enum>())
            {
                yield return new LocalizedOptionDefinition(GetItemId(value), CreateText(value, EnumKeyPrefix, includeTypeName: true));
            }
        }
        #endregion
    }
}
