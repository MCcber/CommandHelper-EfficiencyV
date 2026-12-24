using System;
using System.Windows;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>缩放对话框：输入 50–200 的百分比。</summary>
    public partial class WrittenBookZoomDialog
    {
        public double Result { get; private set; } = 100;

        public WrittenBookZoomDialog()
        {
            InitializeComponent();
        }

        public static double? Show(Window owner, double currentPercent)
        {
            WrittenBookZoomDialog dialog = new();
            WrittenBookDialog.Configure(dialog, owner);
            dialog.PercentInput.Value = (decimal)Math.Clamp(currentPercent, 50, 200);
            return dialog.ShowDialog() == true ? dialog.Result : null;
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            Result = Math.Clamp((double)PercentInput.Value, 50, 200);
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
