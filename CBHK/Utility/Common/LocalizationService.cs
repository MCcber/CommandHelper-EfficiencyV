using CBHK.Model.Constant;
using System;
using System.Linq;
using System.Windows;

namespace CBHK.Utility.Common
{
    /// <summary>
    /// 界面语言切换与代码侧文案查询。
    /// 中文资源字典始终作为基础层合并，英文作为稀疏覆盖层叠加：
    /// 英文缺键时 WPF 资源解析自动回退中文，不需要在英文文件里重复相同文本。
    /// 控件通过 DynamicResource 取值；代码侧通过 GetString / LocalizedText 取值。
    /// </summary>
    public sealed class LocalizationService : ILocalizationLookup
    {
        #region Field
        private string appliedLanguage;
        #endregion

        #region Property
        /// <summary>DI 单例入口，供 XAML 转换器与静态辅助类取用。</summary>
        public static LocalizationService Instance { get; private set; }

        /// <summary>当前生效的语言标识（zh-CN / en-US）。</summary>
        public string CurrentLanguage { get; private set; } = LocalizationConstants.ChineseLanguage;

        public string this[string key] => GetString(key);
        #endregion

        #region Event
        /// <summary>本地化字典被替换后触发，供代码侧列表/文案刷新使用。</summary>
        public event Action LanguageChanged;
        #endregion

        #region Method
        public LocalizationService()
        {
            Instance = this;
        }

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
        /// 切换到指定语言。中文基础层始终合并，英文只叠加覆盖层；相同语言不重建。
        /// </summary>
        public void ApplyLanguage(string language)
        {
            string normalized = NormalizeLanguage(language);

            if (Application.Current is null)
            {
                CurrentLanguage = normalized;
                return;
            }

            if (string.Equals(appliedLanguage, normalized, StringComparison.Ordinal))
            {
                CurrentLanguage = normalized;
                return;
            }

            var dictionaries = Application.Current.Resources.MergedDictionaries;

            // 只换本地化字典，不动主题与控件样式字典；不能写顶层资源，否则会遮蔽后续语言字典。
            var existingLocalization = dictionaries
                .Where(DictionaryHasLocalizationSource)
                .ToList();

            foreach (ResourceDictionary dictionary in existingLocalization)
            {
                dictionaries.Remove(dictionary);
            }

            dictionaries.Add(CreateResourceDictionary(LocalizationConstants.ChineseResource));
            if (normalized == LocalizationConstants.EnglishLanguage)
            {
                dictionaries.Add(CreateResourceDictionary(LocalizationConstants.EnglishResource));
            }

            appliedLanguage = normalized;
            CurrentLanguage = normalized;
            LanguageChanged?.Invoke();
        }

        public bool TryGetString(string key, out string value)
        {
            value = null;
            if (string.IsNullOrEmpty(key) || Application.Current is null)
            {
                return false;
            }

            if (Application.Current.TryFindResource(key) is string text)
            {
                value = text;
                return true;
            }

            return false;
        }

        /// <summary>查不到键时返回 fallbackText；fallbackText 也为空则返回键本身。</summary>
        public string GetString(string key, string fallbackText = null)
        {
            if (TryGetString(key, out string value))
            {
                return value;
            }

            if (!string.IsNullOrEmpty(fallbackText))
            {
                return fallbackText;
            }

            return key ?? string.Empty;
        }

        private static bool DictionaryHasLocalizationSource(ResourceDictionary dictionary)
        {
            return dictionary.Source is not null
                && dictionary.Source.OriginalString.Contains(LocalizationConstants.ResourceFileMarker, StringComparison.Ordinal);
        }

        private static ResourceDictionary CreateResourceDictionary(string uri)
        {
            return new ResourceDictionary
            {
                Source = new Uri(uri, UriKind.RelativeOrAbsolute)
            };
        }
        #endregion
    }
}
