using System;

namespace CBHK.Utility.Common
{
    /// <summary>
    /// 本地化文本查询抽象。静态 XAML 走 ResourceDictionary，代码侧动态数据走此接口。
    /// </summary>
    public interface ILocalizationLookup
    {
        #region Property
        string CurrentLanguage { get; }
        #endregion

        #region Event
        event Action LanguageChanged;
        #endregion

        #region Method
        bool TryGetString(string key, out string value);
        string GetString(string key, string fallbackText = null);
        #endregion
    }
}
