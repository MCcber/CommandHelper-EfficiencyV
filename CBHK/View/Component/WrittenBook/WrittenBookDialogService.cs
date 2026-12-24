using CBHK.Model.Generator.WrittenBook;
using CBHK.ViewModel.Generator;
using System.Collections.Generic;
using System.Windows;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>成书 ViewModel 的生产对话框实现：把交互请求转发到实际 WPF 窗口。</summary>
    public sealed class WrittenBookDialogService : IWrittenBookDialogService
    {
        public string ShowInput(string title, string prompt, string initialText)
        {
            return WrittenBookInputDialog.Show(FindOwner(), title, prompt, initialText);
        }

        public string ShowNumber(string title, string prompt, string initialText, int minimum, int maximum)
        {
            return WrittenBookInputDialog.ShowNumber(FindOwner(), title, prompt, initialText, minimum, maximum);
        }

        public WrittenBookTextStyle ShowStyle(WrittenBookTextStyle initial)
        {
            return WrittenBookStyleDialog.Show(FindOwner(), initial);
        }

        public WrittenBookTextStyle ShowStylePicker(IEnumerable<WrittenBookTextStyle> styles, WrittenBookTextStyle current)
        {
            return WrittenBookStylePickerDialog.Show(FindOwner(), styles, current);
        }

        public WrittenBookSaveChangesChoice ConfirmSaveChanges(string title, string message)
        {
            return WrittenBookSaveChangesDialog.Show(FindOwner(), title, message);
        }

        public bool Confirm(string title, string message, string confirmText)
        {
            return WrittenBookConfirmDialog.Show(FindOwner(), title, message, confirmText);
        }

        public WrittenBookTocOptions ShowTocOptions(WrittenBookTocOptions current)
        {
            return WrittenBookTocOptionsDialog.Show(FindOwner(), current);
        }

        public double? ShowZoom(double currentPercent)
        {
            return WrittenBookZoomDialog.Show(FindOwner(), currentPercent);
        }

        public void SetOwnerDialogResult(bool result)
        {
            Window owner = FindOwner();
            if (owner is not null)
            {
                owner.DialogResult = result;
            }
        }

        private static Window FindOwner()
        {
            return WrittenBookDialogHost.FindOwner(null, null);
        }
    }
}
