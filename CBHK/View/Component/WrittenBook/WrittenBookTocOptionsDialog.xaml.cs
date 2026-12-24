using CBHK.CustomControl.VectorComboBox;
using CBHK.Model.Generator.WrittenBook;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>自定义目录选项窗口：显示页码、页码右对齐、制表符前导符。</summary>
    public partial class WrittenBookTocOptionsDialog
    {
        private static readonly List<(WrittenBookTocLeader Leader, string Text)> LeaderOptions =
        [
            (WrittenBookTocLeader.None, "无"),
            (WrittenBookTocLeader.Dot, "点"),
            (WrittenBookTocLeader.Dash, "短划线"),
            (WrittenBookTocLeader.SolidLine, "实线")
        ];

        public WrittenBookTocOptions Result { get; private set; }

        public WrittenBookTocOptionsDialog()
        {
            InitializeComponent();
            LeaderCombo.ItemsSource = LeaderOptions
                .Select(option => new VectorTextComboBoxItem { ItemID = option.Leader.ToString(), Text = option.Text })
                .ToList();
        }

        public static WrittenBookTocOptions Show(Window owner, WrittenBookTocOptions current)
        {
            WrittenBookTocOptions effective = current ?? WrittenBookTocOptions.Default;
            WrittenBookTocOptionsDialog dialog = new();
            WrittenBookDialog.Configure(dialog, owner);
            dialog.ShowPageNumbersCheck.IsChecked = effective.ShowPageNumbers;
            dialog.RightAlignCheck.IsChecked = effective.RightAlignPageNumbers;
            dialog.RightAlignCheck.IsEnabled = effective.ShowPageNumbers;
            string leaderKey = effective.Leader.ToString();
            dialog.LeaderCombo.SelectedItem = dialog.LeaderCombo.ItemsSource is IEnumerable<VectorTextComboBoxItem> items
                ? items.FirstOrDefault(item => item.ItemID == leaderKey) ?? items.FirstOrDefault(item => item.ItemID == nameof(WrittenBookTocLeader.Dot))
                : null;
            return dialog.ShowDialog() == true ? dialog.Result : null;
        }

        private void ShowPageNumbersCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (RightAlignCheck is null)
            {
                return;
            }
            RightAlignCheck.IsEnabled = ShowPageNumbersCheck.IsChecked == true;
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            WrittenBookTocLeader leader = WrittenBookTocLeader.Dot;
            if (LeaderCombo.SelectedItem is VectorTextComboBoxItem item && item.ItemID is not null && System.Enum.TryParse(item.ItemID, true, out WrittenBookTocLeader parsed))
            {
                leader = parsed;
            }
            Result = new WrittenBookTocOptions
            {
                ShowPageNumbers = ShowPageNumbersCheck.IsChecked == true,
                RightAlignPageNumbers = RightAlignCheck.IsChecked == true,
                Leader = leader
            };
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
