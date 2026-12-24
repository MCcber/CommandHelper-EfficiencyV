using CBHK.Model.Generator.WrittenBook;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>本地样式的单行文本 / 数字输入窗口（目录库名称、Entry 换行数等）。</summary>
    public partial class WrittenBookInputDialog
    {
        private WrittenBookNumberRange? numberRange;

        public string Result { get; private set; } = string.Empty;

        public WrittenBookInputDialog()
        {
            InitializeComponent();
        }

        public static string Show(Window owner, string title, string prompt, string initialText)
        {
            return ShowCore(owner, title, prompt, initialText, null);
        }

        /// <summary>数字输入模式：使用数字框并只接受 [min, max] 内的整数。</summary>
        public static string ShowNumber(Window owner, string title, string prompt, string initialText, int min, int max)
        {
            return ShowCore(owner, title, prompt, initialText, new WrittenBookNumberRange(min, max));
        }

        private static string ShowCore(Window owner, string title, string prompt, string initialText, WrittenBookNumberRange? range)
        {
            WrittenBookInputDialog dialog = CreateDialog(owner, title, prompt, initialText);
            if (range is WrittenBookNumberRange numericRange)
            {
                dialog.numberRange = numericRange;
                dialog.InputBox.Visibility = Visibility.Collapsed;
                dialog.NumberBox.Visibility = Visibility.Visible;
                decimal initialValue = decimal.TryParse(initialText, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal parsed) ? parsed : numericRange.Min;
                dialog.NumberBox.Value = numericRange.Clamp((int)Math.Clamp(initialValue, int.MinValue, int.MaxValue));
                dialog.Loaded += (_, _) => dialog.FocusNumberBox();
            }
            else
            {
                dialog.Loaded += (_, _) =>
                {
                    dialog.InputBox.Focus();
                    dialog.InputBox.SelectAll();
                };
            }
            return dialog.ShowDialog() == true ? dialog.Result : null;
        }

        private static WrittenBookInputDialog CreateDialog(Window owner, string title, string prompt, string initialText)
        {
            WrittenBookInputDialog dialog = new()
            {
                Title = title
            };
            WrittenBookDialog.Configure(dialog, owner);
            dialog.TitleText.Text = title;
            dialog.PromptText.Text = prompt;
            dialog.InputBox.Text = initialText ?? string.Empty;
            return dialog;
        }

        private void FocusNumberBox()
        {
            NumberBox.ApplyTemplate();
            if (FindVisualDescendant<TextBox>(NumberBox) is TextBox textBox)
            {
                textBox.Focus();
                textBox.SelectAll();
                return;
            }
            NumberBox.Focus();
            Keyboard.Focus(NumberBox);
        }

        private static T FindVisualDescendant<T>(DependencyObject root) where T : DependencyObject
        {
            return CBHK.Utility.VisualTreeSearch.FindDescendant<T>(root);
        }

        private void NumberBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                Confirm();
                e.Handled = true;
            }
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            Confirm();
        }

        private void Confirm()
        {
            if (numberRange is WrittenBookNumberRange range)
            {
                if (!range.TryNormalize(NumberBox.Value, out string numberResult))
                {
                    FocusNumberBox();
                    return;
                }
                Result = numberResult;
                DialogResult = true;
                return;
            }
            if (string.IsNullOrWhiteSpace(InputBox.Text))
            {
                InputBox.Focus();
                return;
            }
            Result = InputBox.Text.Trim();
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
