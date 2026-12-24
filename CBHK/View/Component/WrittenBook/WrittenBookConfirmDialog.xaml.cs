using System.Windows;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>
    /// 本地样式的确认窗口：用于生成前检查告警等需要用户确认的场景。
    /// </summary>
    public partial class WrittenBookConfirmDialog
    {
        public WrittenBookConfirmDialog()
        {
            InitializeComponent();
        }

        public static bool Show(Window owner, string title, string message, string confirmText = "跳过告警继续")
        {
            WrittenBookConfirmDialog dialog = new()
            {
                Title = title
            };
            WrittenBookDialog.Configure(dialog, owner);
            dialog.TitleText.Text = title;
            dialog.MessageText.Text = message;
            dialog.ConfirmButton.Text = confirmText;
            return dialog.ShowDialog() == true;
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
