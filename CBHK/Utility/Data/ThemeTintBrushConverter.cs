using CBHK.Model.Data;
using CBHK.Utility.Visual;
using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 把主题基础画刷按 ColorTool 的深浅/去饱和算法派生成偏淡（或偏深）的本地画刷。
    /// ConverterParameter 形如 Lighten:0.82、Darken:0.4、Desaturate:0.3；数值省略时默认 0.8。
    /// </summary>
    public sealed class ThemeTintBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            Color baseColor = Colors.White;
            if (value is SolidColorBrush solid)
            {
                baseColor = solid.Color;
            }
            else if (value is Color color)
            {
                baseColor = color;
            }
            else if (value is string hex && TryParseHex(hex, out Color parsed))
            {
                baseColor = parsed;
            }
            string spec = parameter as string ?? string.Empty;
            string[] parts = spec.Split([':'], StringSplitOptions.RemoveEmptyEntries);
            string mode = parts.Length > 0 ? parts[0] : "Lighten";
            float factor = 0.8f;
            if (parts.Length > 1 && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedFactor))
            {
                factor = Math.Clamp(parsedFactor, 0f, 1f);
            }
            Color result;
            if (string.Equals(mode, "Darken", StringComparison.OrdinalIgnoreCase))
            {
                result = ColorTool.ModifyColorBrightness(baseColor, factor, ColorModifyMode.Darken);
            }
            else if (string.Equals(mode, "Desaturate", StringComparison.OrdinalIgnoreCase))
            {
                result = ColorTool.Desaturate(baseColor, factor);
            }
            else
            {
                result = ColorTool.ModifyColorBrightness(baseColor, factor, ColorModifyMode.Lighten);
            }
            SolidColorBrush brush = new(result);
            brush.Freeze();
            return brush;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;

        private static bool TryParseHex(string hex, out Color color)
        {
            color = Colors.White;
            if (string.IsNullOrWhiteSpace(hex))
            {
                return false;
            }
            try
            {
                color = (Color)ColorConverter.ConvertFromString(hex.Trim());
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
