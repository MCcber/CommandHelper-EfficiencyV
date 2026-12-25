using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CBHK.Utility.Data.Mcdoc
{
    /// <summary>
    /// 数字文本的失焦收口。行模板里的 TextBox 在 McdocRows.xaml（DataTemplate，无 code-behind），
    /// 于是按控件类挂一次钩子：只认真身是节点的框，其余 TextBox 一律放过。
    /// 草稿原文仍存在节点字段上（NumberText 双向绑定每敲一个字符都要读写它），这里只放提交与钩子状态。
    /// </summary>
    internal static class McdocNumberTextCommitter
    {
        #region Field
        private static bool numberCommitHookInstalled;
        #endregion

        #region 方法
        /// <summary>末尾是小数点/正负号/指数符号：decimal 已经解析成功，但用户显然还要继续敲。</summary>
        internal static bool IsIncompleteNumberText(string text)
        {
            return text.Length > 0 && text[text.Length - 1] is '.' or '+' or '-' or 'e' or 'E';
        }

        /// <summary>数字框失焦：收掉"正在敲"的原文，回到规范化文本（"0." → "0"、".5" → "0.5"）。</summary>
        internal static void CommitNumberText(McdocTreeNode node)
        {
            if (node?.numberDraft is null)
            {
                return;
            }
            node.numberDraft = null;
            node.OnPropertyChanged(nameof(McdocTreeNode.NumberText));
        }

        /// <summary>
        /// 数字框失焦的收口。行模板里的 TextBox 在 McdocRows.xaml（DataTemplate，无 code-behind），
        /// 于是按控件类挂一次钩子：只认真身是节点的框，其余 TextBox 一律放过。
        /// </summary>
        internal static void EnsureNumberCommitHook()
        {
            if (numberCommitHookInstalled)
            {
                return;
            }
            numberCommitHookInstalled = true;
            EventManager.RegisterClassHandler(
                typeof(TextBox),
                UIElement.LostKeyboardFocusEvent,
                new KeyboardFocusChangedEventHandler(OnNumberEditorLostKeyboardFocus),
                handledEventsToo: true);
        }

        private static void OnNumberEditorLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs args)
        {
            if ((sender as FrameworkElement)?.DataContext is McdocTreeNode node)
            {
                CommitNumberText(node);
            }
        }
        #endregion
    }
}
