using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>样式成员显示用：把样式定义的颜色转成冻结画刷。</summary>
    public sealed class WrittenBookTextStyleBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is Color color)
            {
                SolidColorBrush brush = new(color);
                brush.Freeze();
                return brush;
            }
            return Brushes.Black;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    /// <summary>样式成员显示用：把下划线与删除线开关合成文本装饰集合。</summary>
    public sealed class WrittenBookTextStyleDecorationConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            bool underlined = values.Length > 0 && values[0] is true;
            bool strikethrough = values.Length > 1 && values[1] is true;
            return WrittenBookTextStyleDecorations.Create(underlined, strikethrough);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
