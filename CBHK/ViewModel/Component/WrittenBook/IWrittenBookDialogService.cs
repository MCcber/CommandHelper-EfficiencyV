using CBHK.Model.Generator.WrittenBook;
using System.Collections.Generic;

namespace CBHK.ViewModel.Generator
{
    /// <summary>关闭或替换工程前，用户对未保存更改作出的选择。</summary>
    public enum WrittenBookSaveChangesChoice
    {
        Save,
        DontSave,
        Cancel
    }

    /// <summary>成书编辑所需的交互式对话框；ViewModel 只依赖该接口，不直接操作窗口。</summary>
    public interface IWrittenBookDialogService
    {
        string ShowInput(string title, string prompt, string initialText);

        string ShowNumber(string title, string prompt, string initialText, int minimum, int maximum);

        WrittenBookTextStyle ShowStyle(WrittenBookTextStyle initial);

        WrittenBookTextStyle ShowStylePicker(IEnumerable<WrittenBookTextStyle> styles, WrittenBookTextStyle current);

        WrittenBookSaveChangesChoice ConfirmSaveChanges(string title, string message);

        bool Confirm(string title, string message, string confirmText);

        WrittenBookTocOptions ShowTocOptions(WrittenBookTocOptions current);

        double? ShowZoom(double currentPercent);

        void SetOwnerDialogResult(bool result);
    }
}
