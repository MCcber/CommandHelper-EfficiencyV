using CBHK.Model.Generator.WrittenBook;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>样式成员的新建/编辑窗口：名称、是否标题样式、粗体/斜体/下划线/删除线/混淆字符与颜色。</summary>
    public partial class WrittenBookStyleDialog
    {
        private Guid editId = Guid.NewGuid();

        public WrittenBookTextStyle Result { get; private set; }

        public WrittenBookStyleDialog()
        {
            InitializeComponent();
        }

        public static WrittenBookTextStyle Show(Window owner, WrittenBookTextStyle initial)
        {
            return ShowCore(owner, initial);
        }

        private static WrittenBookTextStyle ShowCore(Window owner, WrittenBookTextStyle initial)
        {
            WrittenBookStyleDialog dialog = new()
            {
                Title = initial is null ? "新建样式" : "编辑样式"
            };
            WrittenBookDialog.Configure(dialog, owner);
            dialog.TitleText.Text = dialog.Title;
            WrittenBookTextStyle source = initial is null
                ? new WrittenBookTextStyle { Name = "新样式", Color = Colors.Black }
                : initial.Clone();
            dialog.LoadFrom(source);
            return dialog.ShowDialog() == true ? dialog.Result : null;
        }

        private void LoadFrom(WrittenBookTextStyle style)
        {
            editId = style.Id;
            NameBox.Text = style.Name ?? string.Empty;
            TitleStyleCheck.IsChecked = style.IsTitle;
            BoldCheck.IsChecked = style.Bold;
            ItalicCheck.IsChecked = style.Italic;
            UnderlineCheck.IsChecked = style.Underlined;
            StrikeCheck.IsChecked = style.Strikethrough;
            ObfuscatedCheck.IsChecked = style.Obfuscated;
            ColorPicker.SelectedColor = style.Color;
            UpdatePreview();
        }

        private void Option_Changed(object sender, RoutedEventArgs e)
        {
            UpdatePreview();
        }

        private void ColorPicker_SelectedColorChanged()
        {
            UpdatePreview();
        }

        private void NameBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            if (PreviewText is null || NameBox is null || ColorPicker is null)
            {
                return;
            }
            string name = NameBox.Text?.Trim() ?? string.Empty;
            PreviewText.Text = (name.Length == 0 ? "示例文字" : name + "：示例文字") + " Aa 123";
            PreviewText.FontWeight = BoldCheck.IsChecked == true ? FontWeights.Bold : FontWeights.Normal;
            PreviewText.FontStyle = ItalicCheck.IsChecked == true ? FontStyles.Italic : FontStyles.Normal;
            PreviewText.Foreground = new SolidColorBrush(ColorPicker.SelectedColor);
            PreviewText.TextDecorations = WrittenBookTextStyleDecorations.Create(UnderlineCheck.IsChecked == true, StrikeCheck.IsChecked == true);
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            string name = NameBox.Text?.Trim() ?? string.Empty;
            if (name.Length == 0)
            {
                NameBox.Focus();
                return;
            }
            Result = new WrittenBookTextStyle
            {
                Id = editId,
                Name = name,
                IsTitle = TitleStyleCheck.IsChecked == true,
                Bold = BoldCheck.IsChecked == true,
                Italic = ItalicCheck.IsChecked == true,
                Underlined = UnderlineCheck.IsChecked == true,
                Strikethrough = StrikeCheck.IsChecked == true,
                Obfuscated = ObfuscatedCheck.IsChecked == true,
                Color = ColorPicker.SelectedColor
            };
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
