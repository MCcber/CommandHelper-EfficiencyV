using CBHK.Utility.Common;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>可复用的 Entry 文本样式（标题/正文变体）：一组文本属性 + 是否标题样式（生成目录时识别为标题）。</summary>
    public partial class WrittenBookTextStyle : ObservableObject
    {
        private readonly Action languageRefreshHandler;

        public WrittenBookTextStyle()
        {
            languageRefreshHandler = HandleLanguageChanged;
            LocalizationLanguageMonitor.Register(languageRefreshHandler);
        }

        public Guid Id { get; init; } = Guid.NewGuid();

        [ObservableProperty]
        private string name = string.Empty;

        [ObservableProperty]
        private bool isTitle;

        /// <summary>是否为内置「正文」样式（不可从样式库删除，可用于清除格式后的关联）。</summary>
        [ObservableProperty]
        private bool isBody;

        [ObservableProperty]
        private bool bold;

        [ObservableProperty]
        private bool italic;

        [ObservableProperty]
        private bool underlined;

        [ObservableProperty]
        private bool strikethrough;

        [ObservableProperty]
        private bool obfuscated;

        [ObservableProperty]
        private Color color = Colors.Black;

        /// <summary>工程侧关联到该样式的 Entry 数量（仅运行时统计，不持久化）。</summary>
        [ObservableProperty]
        private int instanceCount;

        public string UpdateMenuHeader => LocalizedMessageFacade.Format(
            "Message.WrittenBook.UpdateStyleMenuHeader",
            "更新“{name}”以匹配所选内容",
            ("name", Name));

        public string SelectInstancesMenuHeader => LocalizedMessageFacade.Format(
            "Message.WrittenBook.SelectInstancesMenuHeader",
            "选择所有 {count} 个实例",
            ("count", InstanceCount));

        partial void OnNameChanged(string value) => OnPropertyChanged(nameof(UpdateMenuHeader));

        partial void OnInstanceCountChanged(int value) => OnPropertyChanged(nameof(SelectInstancesMenuHeader));

        private void HandleLanguageChanged()
        {
            OnPropertyChanged(nameof(UpdateMenuHeader));
            OnPropertyChanged(nameof(SelectInstancesMenuHeader));
        }

        public WrittenBookTextStyle Clone()
        {
            return new WrittenBookTextStyle
            {
                Id = Id,
                Name = Name,
                IsTitle = IsTitle,
                IsBody = IsBody,
                Bold = Bold,
                Italic = Italic,
                Underlined = Underlined,
                Strikethrough = Strikethrough,
                Obfuscated = Obfuscated,
                Color = Color
            };
        }

        public void CopyFrom(WrittenBookTextStyle other)
        {
            if (other is null) return;
            Name = other.Name;
            IsTitle = other.IsTitle;
            Bold = other.Bold;
            Italic = other.Italic;
            Underlined = other.Underlined;
            Strikethrough = other.Strikethrough;
            Obfuscated = other.Obfuscated;
            Color = other.Color;
        }
    }

    /// <summary>标题预设以颜色区分，均参与目录识别。正文不附加文字格式。</summary>
    public static class WrittenBookTextStylePresets
    {
        public static List<WrittenBookTextStyle> CreateDefaults()
        {
            return
            [
                new WrittenBookTextStyle { Name = "标题一", IsTitle = true, Color = Color.FromRgb(0xAA, 0x00, 0x00) },
                new WrittenBookTextStyle { Name = "标题二", IsTitle = true, Color = Color.FromRgb(0x00, 0x00, 0xAA) },
                new WrittenBookTextStyle { Name = "标题三", IsTitle = true, Color = Color.FromRgb(0x00, 0xAA, 0x00) },
                new WrittenBookTextStyle { Name = "标题四", IsTitle = true, Color = Color.FromRgb(0xAA, 0x00, 0xAA) },
                new WrittenBookTextStyle { Name = "标题五", IsTitle = true, Color = Color.FromRgb(0x00, 0x80, 0x80) },
                new WrittenBookTextStyle { Name = "标题六", IsTitle = true, Color = Color.FromRgb(0xA6, 0x4B, 0x00) },
                new WrittenBookTextStyle { Name = "正文", IsBody = true, Color = Colors.Black }
            ];
        }
    }
}
