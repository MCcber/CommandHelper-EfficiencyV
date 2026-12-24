using System.Windows;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>成书本地对话框统一外壳设置：不可见 owner 不设归属，并按是否拥有 owner 居中。</summary>
    public static class WrittenBookDialog
    {
        public static void Configure(Window dialog, Window owner)
        {
            dialog.Owner = owner is { IsVisible: true } ? owner : null;
            if (owner?.DataContext is CBHK.ViewModel.Generator.WrittenBookViewModel vm && dialog.DataContext == null)
                dialog.DataContext = vm;
            dialog.WindowStartupLocation = dialog.Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        }
    }
}
