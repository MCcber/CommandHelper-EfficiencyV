using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>可复用的文字样式数据（五项开关与颜色）。</summary>
    public sealed record WrittenBookTextStyleData(bool Bold, bool Italic, bool Underlined, bool Strikethrough, bool Obfuscated, Color Color)
    {
        public static WrittenBookTextStyleData Plain { get; } = new(false, false, false, false, false, Colors.Black);
    }

    /// <summary>一次点击或悬停事件的动作标签与载荷值。</summary>
    public sealed record WrittenBookEventData(string ActionItem, string Value);
}
