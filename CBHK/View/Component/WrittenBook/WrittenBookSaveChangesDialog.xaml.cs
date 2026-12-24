using CBHK.ViewModel.Generator;
using System.Windows;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>
    /// 关闭窗体或替换工程前的保存确认窗口：保存、不保存或取消。
    /// </summary>
    public partial class WrittenBookSaveChangesDialog
    {
        public WrittenBookSaveChangesChoice Choice { get; private set; } = WrittenBookSaveChangesChoice.Cancel;

        public WrittenBookSaveChangesDialog()
        {
            InitializeComponent();
        }

        public static WrittenBookSaveChangesChoice Show(Window owner, string title, string message)
        {
            WrittenBookSaveChangesDialog dialog = new()
            {
                Title = title
            };
            WrittenBookDialog.Configure(dialog, owner);
            dialog.TitleText.Text = title;
            dialog.MessageText.Text = message;
            return dialog.ShowDialog() == true ? dialog.Choice : WrittenBookSaveChangesChoice.Cancel;
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            Choice = WrittenBookSaveChangesChoice.Save;
            DialogResult = true;
        }

        private void DontSaveButton_Click(object sender, RoutedEventArgs e)
        {
            Choice = WrittenBookSaveChangesChoice.DontSave;
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            Choice = WrittenBookSaveChangesChoice.Cancel;
            DialogResult = false;
        }
    }
}
