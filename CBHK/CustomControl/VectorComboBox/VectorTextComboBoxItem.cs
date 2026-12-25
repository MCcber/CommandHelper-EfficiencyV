using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace CBHK.CustomControl.VectorComboBox
{
    public class VectorTextComboBoxItem : INotifyPropertyChanged
    {
        #region Field
        private string itemID;
        private string text;
        private bool isSelected;
        private FontFamily fontFamily;
        #endregion

        #region Property
        public string ItemID
        {
            get => itemID;
            set => SetField(ref itemID, value);
        }

        public string Text
        {
            get => text;
            set => SetField(ref text, value);
        }

        public bool IsSelected
        {
            get => isSelected;
            set => SetField(ref isSelected, value);
        }

        public FontFamily FontFamily
        {
            get => fontFamily;
            set => SetField(ref fontFamily, value);
        }

        public event PropertyChangedEventHandler PropertyChanged;
        #endregion

        #region Method
        /// <summary>
        /// 身份口径：有 ItemID 用 ItemID，没有就用 Text。
        /// 以前 ItemID 为空时会拿"对方的 ItemID"去比"自己的 Text"，结果连自己都不等于自己，
        /// Selector 的 Items.IndexOf 恒为 -1 —— 选中项设得进去、界面却显示空（下拉永远显示不出当前值）。
        /// </summary>
        public override bool Equals(object obj)
            => obj is VectorTextComboBoxItem other && string.Equals(Key, other.Key, System.StringComparison.Ordinal);

        public override int GetHashCode() => Key?.GetHashCode() ?? 0;

        protected bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
            {
                return false;
            }
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private string Key => string.IsNullOrEmpty(ItemID) ? Text : ItemID;
        #endregion
    }
}