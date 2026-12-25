using CBHK.CustomControl.VectorComboBox;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace CBHK.Utility.Common
{
    /// <summary>
    /// 本地化选项集合：订阅一次语言变更，统一刷新集合内所有
    /// <see cref="ILocalizedOption"/> 的显示文本。ItemID 保持不变，选中项对象也不变，
    /// 因此语言切换不会丢选中态。
    /// </summary>
    public class LocalizedOptionCollection<T> : ObservableCollection<T>, IDisposable where T : VectorTextComboBoxItem
    {
        #region Field
        private readonly IDisposable localizationSubscription;
        #endregion

        #region Method
        public LocalizedOptionCollection(IEnumerable<T> items) : base(items ?? Array.Empty<T>())
        {
            localizationSubscription = LocalizationObserver.Subscribe(RefreshTexts);
            RefreshTexts();
        }

        public void RefreshTexts()
        {
            foreach (T item in this)
            {
                if (item is ILocalizedOption option)
                {
                    option.RefreshText();
                }
            }
        }

        public void Dispose()
        {
            localizationSubscription?.Dispose();
        }
        #endregion
    }
}
