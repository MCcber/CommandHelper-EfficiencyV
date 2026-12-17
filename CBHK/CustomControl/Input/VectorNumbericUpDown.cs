using CBHK.Model.Constant;
using CBHK.Utility.Visual;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CBHK.CustomControl.Input
{
    public class VectorNumbericUpDown : Control
    {
        #region Field
        private bool isSyncing;
        #endregion

        #region Property
        public decimal Value
        {
            get { return (decimal)GetValue(ValueProperty); }
            set { SetValue(ValueProperty, value); }
        }

        public static readonly DependencyProperty ValueProperty =
            DependencyProperty.Register(nameof(Value), typeof(decimal), typeof(VectorNumbericUpDown), new PropertyMetadata(default(decimal), OnValueChanged));

        public string DisplayText
        {
            get { return (string)GetValue(DisplayTextProperty); }
            set { SetValue(DisplayTextProperty, value); }
        }

        public static readonly DependencyProperty DisplayTextProperty =
            DependencyProperty.Register(nameof(DisplayText), typeof(string), typeof(VectorNumbericUpDown), new PropertyMetadata(default(string)));

        public string Text
        {
            get { return (string)GetValue(TextProperty); }
            set { SetValue(TextProperty, value); }
        }

        public static readonly DependencyProperty TextProperty =
            DependencyProperty.Register(nameof(Text), typeof(string), typeof(VectorNumbericUpDown), new FrameworkPropertyMetadata(default(string), FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnTextPropertyChanged));

        public string WaterMarkerText
        {
            get { return (string)GetValue(WaterMarkerTextProperty); }
            set { SetValue(WaterMarkerTextProperty, value); }
        }

        public static readonly DependencyProperty WaterMarkerTextProperty =
            DependencyProperty.Register("WaterMarkerText", typeof(string), typeof(VectorNumbericUpDown), new PropertyMetadata(default(string), OnWaterMarkerTextChanged));

        public Brush WaterMarkerBrush
        {
            get { return (Brush)GetValue(WaterMarkerBrushProperty); }
            set { SetValue(WaterMarkerBrushProperty, value); }
        }

        public static readonly DependencyProperty WaterMarkerBrushProperty =
            DependencyProperty.Register("WaterMarkerBrush", typeof(Brush), typeof(VectorNumbericUpDown), new PropertyMetadata(default(Brush)));

        public Thickness WaterMarkerMargin
        {
            get { return (Thickness)GetValue(WaterMarkerMarginProperty); }
            set { SetValue(WaterMarkerMarginProperty, value); }
        }

        public static readonly DependencyProperty WaterMarkerMarginProperty =
            DependencyProperty.Register("WaterMarkerMargin", typeof(Thickness), typeof(VectorNumbericUpDown), new PropertyMetadata(default(Thickness)));

        public Brush LocateLineBrush
        {
            get { return (Brush)GetValue(LocateLineBrushProperty); }
            set { SetValue(LocateLineBrushProperty, value); }
        }

        public static readonly DependencyProperty LocateLineBrushProperty =
            DependencyProperty.Register("LocateLineBrush", typeof(Brush), typeof(VectorNumbericUpDown), new PropertyMetadata(default(Brush)));

        public Brush ThemeBackground
        {
            get { return (Brush)GetValue(ThemeBackgroundProperty); }
            set { SetValue(ThemeBackgroundProperty, value); }
        }

        public static readonly DependencyProperty ThemeBackgroundProperty =
            DependencyProperty.Register("ThemeBackground", typeof(Brush), typeof(VectorNumbericUpDown), new PropertyMetadata(default(Brush)));

        public bool HasText => (bool)GetValue(HasTextPropertyKey.DependencyProperty);

        private static readonly DependencyPropertyKey HasTextPropertyKey =
            DependencyProperty.RegisterReadOnly("HasText", typeof(bool), typeof(VectorNumbericUpDown), new PropertyMetadata(false));
        #endregion

        #region Method
        public VectorNumbericUpDown()
        {
            SetResourceReference(ThemeBackgroundProperty, Theme.CommonBackground);
            Loaded += VectorNumbericUpDown_Loaded;
        }

        public void UpdateBorderColorByBackgroundColor()
        {
            if (ThemeBackground is SolidColorBrush themeBrush)
            {
                Background = new SolidColorBrush(themeBrush.Color);
                WaterMarkerBrush = ColorTool.GetWatermarkBrush(themeBrush);
                BorderBrush = LocateLineBrush = new SolidColorBrush(ColorTool.Darken(themeBrush.Color, 0.2f));
            }
        }

        private string GetResultNumberText(decimal currentValue)
        {
            string number = FormatNumber(currentValue);
            return string.IsNullOrWhiteSpace(WaterMarkerText) ? number : WaterMarkerText + ':' + number;
        }

        private static string FormatNumber(decimal value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static bool TryParseNumber(string text, out decimal value)
        {
            string raw = text?.Trim() ?? "";
            return decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || decimal.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        }

        private string StripWaterMarker(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "";
            }
            string prefix = WaterMarkerText + ':';
            return !string.IsNullOrEmpty(WaterMarkerText) && text.StartsWith(prefix, StringComparison.Ordinal)
                ? text.Substring(prefix.Length)
                : text;
        }

        private string FormatDisplay(string number)
        {
            if (string.IsNullOrEmpty(number))
            {
                return "";
            }
            return string.IsNullOrWhiteSpace(WaterMarkerText) ? number : WaterMarkerText + ':' + number;
        }

        private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            VectorNumbericUpDown control = (VectorNumbericUpDown)d;
            if (control.isSyncing)
            {
                return;
            }
            decimal value = (decimal)e.NewValue;
            control.isSyncing = true;
            control.SetCurrentValue(TextProperty, FormatNumber(value));
            control.SetCurrentValue(DisplayTextProperty, control.GetResultNumberText(value));
            control.isSyncing = false;
            control.SetValue(HasTextPropertyKey, true);
        }

        private static void OnTextPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            VectorNumbericUpDown control = (VectorNumbericUpDown)d;
            if (control.isSyncing)
            {
                return;
            }
            string text = e.NewValue as string ?? "";
            control.isSyncing = true;
            if (TryParseNumber(text, out decimal value))
            {
                control.SetCurrentValue(ValueProperty, value);
            }
            string number = string.IsNullOrWhiteSpace(text) ? FormatNumber(control.Value) : text;
            control.SetCurrentValue(DisplayTextProperty, control.IsKeyboardFocusWithin ? number : control.FormatDisplay(number));
            control.isSyncing = false;
            control.SetValue(HasTextPropertyKey, number.Length > 0);
        }

        private static void OnWaterMarkerTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            VectorNumbericUpDown control = (VectorNumbericUpDown)d;
            if (control.isSyncing)
            {
                return;
            }
            string number = TryParseNumber(control.Text, out decimal value) ? control.Text : FormatNumber(control.Value);
            control.isSyncing = true;
            control.SetCurrentValue(DisplayTextProperty, control.IsKeyboardFocusWithin ? number : control.FormatDisplay(number));
            control.isSyncing = false;
        }

        private void SyncDisplayFromState()
        {
            decimal value = Value;
            string number = FormatNumber(value);
            if (TryParseNumber(Text, out decimal textValue))
            {
                value = textValue;
                number = Text;
            }
            isSyncing = true;
            SetCurrentValue(ValueProperty, value);
            SetCurrentValue(TextProperty, number);
            SetCurrentValue(DisplayTextProperty, GetResultNumberText(value));
            isSyncing = false;
            SetValue(HasTextPropertyKey, number.Length > 0);
        }
        #endregion

        #region Event
        private void VectorNumbericUpDown_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateBorderColorByBackgroundColor();
        }

        public void VectorNumbericUpDownTextBox_Loaded(object sender, RoutedEventArgs e)
        {
            SyncDisplayFromState();
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if(e.Property == ThemeBackgroundProperty)
            {
                UpdateBorderColorByBackgroundColor();
            }
        }

        public void VectorNumbericUpDown_GotFocus(object sender, RoutedEventArgs e)
        {
            string number = TryParseNumber(Text, out decimal textValue) ? Text : FormatNumber(Value);
            isSyncing = true;
            SetCurrentValue(DisplayTextProperty, number);
            isSyncing = false;
            SetValue(HasTextPropertyKey, number.Length > 0);
        }

        public void VectorNumbericUpDown_LostFocus(object sender, RoutedEventArgs e)
        {
            string input = sender is TextBox textBox ? textBox.Text : DisplayText;
            string raw = StripWaterMarker(input);
            if (!TryParseNumber(raw, out decimal currentValue))
            {
                currentValue = Value;
            }
            isSyncing = true;
            SetCurrentValue(ValueProperty, currentValue);
            SetCurrentValue(TextProperty, FormatNumber(currentValue));
            SetCurrentValue(DisplayTextProperty, GetResultNumberText(currentValue));
            isSyncing = false;
            SetValue(HasTextPropertyKey, true);
        }

        public void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            string input = sender is TextBox textBox ? textBox.Text : DisplayText;
            string raw = StripWaterMarker(input);
            SetValue(HasTextPropertyKey, raw.Length > 0);
            if (isSyncing)
            {
                return;
            }
            isSyncing = true;
            if (TryParseNumber(raw, out decimal result) && Value != result)
            {
                SetCurrentValue(ValueProperty, result);
            }
            if (!string.Equals(Text, raw, StringComparison.Ordinal))
            {
                SetCurrentValue(TextProperty, raw);
            }
            isSyncing = false;
        }

        private void Step(decimal delta)
        {
            decimal next = Value + delta;
            isSyncing = true;
            SetCurrentValue(ValueProperty, next);
            SetCurrentValue(TextProperty, FormatNumber(next));
            SetCurrentValue(DisplayTextProperty, GetResultNumberText(next));
            isSyncing = false;
            SetValue(HasTextPropertyKey, true);
        }

        public void OnIncrease_Click(object sender,RoutedEventArgs e)
        {
            Step(1);
        }

        public void OnDecrease_Click(object sender, RoutedEventArgs e)
        {
            Step(-1);
        }
        #endregion
    }
}
