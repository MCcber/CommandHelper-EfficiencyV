using System.Windows;
using System.Windows.Controls;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>按候选与命中区间生成补全列表的 WPF 显示内容。</summary>
    public sealed class McFunctionCompletionRenderer
    {
        private readonly McFunctionEditorPalette palette;

        public McFunctionCompletionRenderer(McFunctionEditorPalette palette)
        {
            this.palette = palette ?? McFunctionEditorPalette.Default;
        }

        public object Render(McFunctionCompletionCandidate candidate, McFunctionCompletionHighlight highlight)
        {
            string text = candidate != null && candidate.DisplayText != null ? candidate.DisplayText : string.Empty;
            StackPanel panel = new()
            {
                Orientation = Orientation.Horizontal,
                Background = palette.TransparentBrush
            };
            int index = highlight.Start;
            int length = highlight.Length;
            if (index >= 0 && length > 0 && index < text.Length)
            {
                if (index + length > text.Length)
                {
                    length = text.Length - index;
                }
                if (index > 0)
                {
                    panel.Children.Add(CreateTextBlock(text.Substring(0, index), false));
                }
                panel.Children.Add(CreateTextBlock(text.Substring(index, length), true));
                int tailStart = index + length;
                if (tailStart < text.Length)
                {
                    panel.Children.Add(CreateTextBlock(text.Substring(tailStart), false));
                }
            }
            else
            {
                panel.Children.Add(CreateTextBlock(text, false));
            }
            return panel;
        }

        private TextBlock CreateTextBlock(string text, bool isMatch)
        {
            TextBlock block = new()
            {
                Text = text,
                Foreground = isMatch ? palette.LightBlueBrush : palette.WhiteBrush,
                FontWeight = isMatch ? FontWeights.Bold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            return block;
        }
    }
}

