using CBHK.CustomControl.VectorComboBox;
using System;
using System.Windows.Media;

namespace CBHK.Utility.Common
{
    /// <summary>可随语言切换刷新显示文本的下拉选项。</summary>
    public interface ILocalizedOption
    {
        #region Property
        LocalizedText TextLocalization { get; }
        #endregion

        #region Method
        void RefreshText();
        #endregion
    }

    /// <summary>文本选项：稳定 ItemID + 可解析的本地化文本，Text 变化会通知绑定。</summary>
    public class LocalizedOptionItem : VectorTextComboBoxItem, ILocalizedOption
    {
        #region Field
        private readonly LocalizedText localizedText;
        #endregion

        #region Property
        public LocalizedText TextLocalization => localizedText;
        public string LocalizationKey => localizedText.Key;
        public string FallbackText => localizedText.FallbackText;
        #endregion

        #region Method
        public LocalizedOptionItem(string itemId, LocalizedText localizedText)
        {
            ItemID = itemId;
            this.localizedText = localizedText ?? throw new ArgumentNullException(nameof(localizedText));
            Text = localizedText.Resolve();
        }

        public void RefreshText()
        {
            Text = localizedText.Resolve();
        }
        #endregion
    }

    /// <summary>图标 + 文本选项：文本的本地化与刷新方式同 <see cref="LocalizedOptionItem"/>。</summary>
    public class LocalizedIconOptionItem : VectorIconTextComboBoxItem, ILocalizedOption
    {
        #region Field
        private readonly LocalizedText localizedText;
        #endregion

        #region Property
        public LocalizedText TextLocalization => localizedText;
        public string LocalizationKey => localizedText.Key;
        public string FallbackText => localizedText.FallbackText;
        #endregion

        #region Method
        public LocalizedIconOptionItem(string itemId, LocalizedText localizedText, ImageSource image)
        {
            ItemID = itemId;
            Image = image;
            this.localizedText = localizedText ?? throw new ArgumentNullException(nameof(localizedText));
            Text = localizedText.Resolve();
        }

        public void RefreshText()
        {
            Text = localizedText.Resolve();
        }
        #endregion
    }
}
