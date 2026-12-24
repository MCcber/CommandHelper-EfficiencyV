using System.Windows;
using System.Windows.Documents;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>下划线/删除线开关到 WPF TextDecorationCollection 的统一合成。</summary>
    public static class WrittenBookTextStyleDecorations
    {
        public static TextDecorationCollection Create(bool underlined, bool strikethrough)
        {
            if (!underlined && !strikethrough) return null;
            TextDecorationCollection decorations = new();
            if (underlined) decorations.Add(TextDecorations.Underline[0]);
            if (strikethrough) decorations.Add(TextDecorations.Strikethrough[0]);
            return decorations;
        }
    }
}
