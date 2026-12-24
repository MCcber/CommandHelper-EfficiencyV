using CBHK.Model.Generator.WrittenBook;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>应用样式选择窗口：从样式库中选一个样式应用到成书树当前选中的 Entry。</summary>
    public partial class WrittenBookStylePickerDialog
    {
        public WrittenBookTextStyle Result { get; private set; }

        public WrittenBookStylePickerDialog()
        {
            InitializeComponent();
        }

        public static WrittenBookTextStyle Show(Window owner, IEnumerable<WrittenBookTextStyle> styles, WrittenBookTextStyle current = null)
        {
            IReadOnlyList<WrittenBookTextStyle> filtered = (styles ?? Enumerable.Empty<WrittenBookTextStyle>())
                .Where(style => style is not null)
                .ToList();
            return ShowCore(owner, filtered, current);
        }

        private static WrittenBookTextStyle ShowCore(Window owner, IReadOnlyList<WrittenBookTextStyle> styles, WrittenBookTextStyle current)
        {
            WrittenBookStylePickerDialog dialog = new();
            WrittenBookDialog.Configure(dialog, owner);
            List<WrittenBookTextStyle> list = styles.ToList();
            dialog.StyleList.ItemsSource = list;
            dialog.StyleList.SelectedItem = current is not null && list.Contains(current) ? current : list.FirstOrDefault();
            return dialog.ShowDialog() == true ? dialog.Result : null;
        }

        private void ConfirmSelection()
        {
            if (StyleList.SelectedItem is WrittenBookTextStyle selected)
            {
                Result = selected;
                DialogResult = true;
            }
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            ConfirmSelection();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void StyleList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            ConfirmSelection();
        }
    }
}
