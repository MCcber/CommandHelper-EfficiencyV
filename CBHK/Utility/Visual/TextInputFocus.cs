using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CBHK.Utility.Visual
{
    /// <summary>
    /// 键盘焦点落没落在文本输入控件里。
    /// 撤销/重做快捷键按「文本框优先」：焦点在文本框里时让文本框自己撤销，盔甲架状态不动。
    /// </summary>
    public static class TextInputFocus
    {
        /// <summary>当前键盘焦点是否在文本输入控件（TextBox / RichTextBox 及其子类）里。</summary>
        public static bool IsEditingCurrent => IsEditing(Keyboard.FocusedElement as DependencyObject);

        /// <summary>
        /// 从这个元素往上找，看它自己或某一层祖先是不是文本输入控件。
        /// 数字框、NBT 标签框、文本风格编辑器这些自定义控件的焦点都落在它们内部的 TextBox / RichTextBox 上，
        /// 所以从焦点元素本身往上判断就够了。
        /// </summary>
        public static bool IsEditing(DependencyObject focused)
        {
            for (DependencyObject node = focused; node is not null; )
            {
                if (node is TextBoxBase)
                {
                    return true;
                }

                node = node is System.Windows.Media.Visual or Visual3D
                    ? VisualTreeHelper.GetParent(node)
                    : LogicalTreeHelper.GetParent(node);
            }
            return false;
        }
    }
}
