using CBHK.Model.Generator.WrittenBook;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>文本输入弹窗请求。</summary>
    public sealed record WrittenBookInputRequest(string Title, string Prompt, string InitialText);

    /// <summary>数字输入弹窗请求。</summary>
    public sealed record WrittenBookNumberRequest(string Title, string Prompt, string InitialText, WrittenBookNumberRange Range);

    /// <summary>新建 / 编辑样式弹窗请求（Initial 为 null 表示新建）。</summary>
    public sealed record WrittenBookStyleRequest(WrittenBookTextStyle Initial);

    /// <summary>应用样式选择弹窗请求：候选样式与当前选中样式。</summary>
    public sealed record WrittenBookStylePickerRequest(IReadOnlyList<WrittenBookTextStyle> Styles, WrittenBookTextStyle Current);

    /// <summary>成书对话框的窗口归属查找；交互本身由 IWrittenBookDialogService 承担。</summary>
    public static class WrittenBookDialogHost
    {
        internal static Window FindOwner(DependencyObject surface, DependencyObject tree)
        {
            return (surface == null ? null : Window.GetWindow(surface))
                ?? (tree == null ? null : Window.GetWindow(tree))
                ?? Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive)
                ?? Application.Current?.MainWindow;
        }
    }
}
