using CBHK.CustomControl.VectorComboBox;
using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace CBHK.Utility.Common
{
    /// <summary>一条本地化选项定义：稳定 Id + 本地化文本值对象。</summary>
    public sealed record LocalizedOptionDefinition(string ItemId, LocalizedText Text);

    /// <summary>
    /// 下拉选项统一工厂：选项层只接收稳定 Id 与 LocalizedText，显示文本由这里按当前语言解析，
    /// 并放进可随语言刷新的 <see cref="LocalizedOptionCollection{T}"/>。
    /// </summary>
    public static class LocalizedOptionFactory
    {
        #region Method
        public static LocalizedOptionItem CreateText(string itemId, LocalizedText text)
        {
            return new LocalizedOptionItem(itemId, text);
        }

        public static LocalizedOptionItem CreateText(string itemId, string key, string fallbackText)
        {
            return CreateText(itemId, LocalizedText.From(key, fallbackText));
        }

        public static LocalizedIconOptionItem CreateIconText(string itemId, LocalizedText text, ImageSource image)
        {
            return new LocalizedIconOptionItem(itemId, text, image);
        }

        public static LocalizedOptionCollection<VectorTextComboBoxItem> CreateTextCollection(IEnumerable<LocalizedOptionItem> items)
        {
            return new LocalizedOptionCollection<VectorTextComboBoxItem>(items);
        }

        public static LocalizedOptionCollection<VectorTextComboBoxItem> CreateTextCollection(IEnumerable<LocalizedOptionDefinition> definitions)
        {
            List<LocalizedOptionItem> items = [];
            if (definitions is not null)
            {
                foreach (LocalizedOptionDefinition definition in definitions)
                {
                    if (definition is null || string.IsNullOrEmpty(definition.ItemId))
                    {
                        continue;
                    }
                    items.Add(CreateText(definition.ItemId, definition.Text));
                }
            }
            return new LocalizedOptionCollection<VectorTextComboBoxItem>(items);
        }

        /// <summary>按枚举类型创建下拉选项：ItemID 为枚举名，Text 按 Enum.&lt;类型&gt;.&lt;成员&gt; 解析。</summary>
        public static LocalizedOptionCollection<VectorTextComboBoxItem> CreateEnumOptions(Type enumType)
        {
            List<LocalizedOptionItem> items = [];
            foreach (LocalizedOptionDefinition definition in EnumDisplayAdapter.GetOptionDefinitions(enumType))
            {
                items.Add(CreateText(definition.ItemId, definition.Text));
            }
            return new LocalizedOptionCollection<VectorTextComboBoxItem>(items);
        }
        #endregion
    }
}
