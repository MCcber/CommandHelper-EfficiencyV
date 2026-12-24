using CBHK.Model.Constant;
using System;
using System.Linq;
using System.Windows;

namespace CBHK.Utility.Common
{
    /// <summary>
    /// 界面语言切换。中文/英文文案分别放在 ChineseLocalizationResource.xaml 与
    /// EnglishLocalizationResource.xaml，切换时把当前合并着的那份本地化字典换掉。
    /// 控件通过 DynamicResource 取值，字典替换后已加载的界面自动刷新。
    /// </summary>
    public sealed class LocalizationService
    {
        #region Field
        private string currentResourceUri;
        #endregion

        #region Property
        /// <summary>当前生效的语言标识（zh-CN / en-US）。</summary>
        public string CurrentLanguage { get; private set; } = LocalizationConstants.ChineseLanguage;
        #endregion

        #region Event
        /// <summary>本地化字典被替换后触发，供代码侧文案刷新使用。</summary>
        public event Action LanguageChanged;
        #endregion

        #region Method
        /// <summary>
        /// 把语言标识规范化成受支持的取值：英文返回 en-US，其余（含空值与未知值）回退中文。
        /// </summary>
        public static string NormalizeLanguage(string language)
        {
            if (string.IsNullOrWhiteSpace(language))
            {
                return LocalizationConstants.ChineseLanguage;
            }

            string trimmed = language.Trim();
            if (string.Equals(trimmed, LocalizationConstants.EnglishLanguage, StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "en", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "English", StringComparison.OrdinalIgnoreCase))
            {
                return LocalizationConstants.EnglishLanguage;
            }

            return LocalizationConstants.ChineseLanguage;
        }

        /// <summary>
        /// 切换到指定语言的资源字典。同一份字典已合并时直接返回，不重建。
        /// </summary>
        public void ApplyLanguage(string language)
        {
            string normalized = NormalizeLanguage(language);
            string targetUri = normalized == LocalizationConstants.EnglishLanguage
                ? LocalizationConstants.EnglishResource
                : LocalizationConstants.ChineseResource;

            if (!string.IsNullOrEmpty(currentResourceUri)
                && string.Equals(currentResourceUri, targetUri, StringComparison.Ordinal))
            {
                CurrentLanguage = normalized;
                return;
            }

            if (Application.Current is null)
            {
                return;
            }

            var dictionaries = Application.Current.Resources.MergedDictionaries;

            // 只换本地化字典，不动主题与控件样式字典；不能写顶层资源，否则会遮蔽后续语言字典。
            var existingLocalization = dictionaries
                .Where(dictionary => dictionary.Source is not null
                    && dictionary.Source.OriginalString.Contains(LocalizationConstants.ResourceFileMarker, StringComparison.Ordinal))
                .ToList();

            foreach (ResourceDictionary dictionary in existingLocalization)
            {
                dictionaries.Remove(dictionary);
            }

            dictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(targetUri, UriKind.RelativeOrAbsolute)
            });

            currentResourceUri = targetUri;
            CurrentLanguage = normalized;
            LanguageChanged?.Invoke();
        }
        #endregion
    }
}
