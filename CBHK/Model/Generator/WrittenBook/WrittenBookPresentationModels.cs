using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>Web 版式视图的只读页面卡片：复用预编译的只读 FlowDocument 文档。</summary>
    public sealed class WrittenBookWebPage
    {
        public int PageIndex { get; init; }
        public string Header { get; init; } = string.Empty;
        public FlowDocument Document { get; init; }
        public IReadOnlyList<WrittenBookComment> Comments { get; init; } = [];
        public WrittenBookComment FocusedComment { get; init; }
    }

    /// <summary>草稿视图的纯文本页面卡片：不保留颜色、样式、事件与动画。</summary>
    public sealed class WrittenBookDraftPage
    {
        public int PageIndex { get; init; }
        public string Header { get; init; } = string.Empty;
        public string Text { get; init; } = string.Empty;
    }

    /// <summary>大纲视图条目：目录/书签分组或条目、页节点与段落子节点。</summary>
    public sealed class WrittenBookOutlineItem
    {
        public int PageIndex { get; init; } = -1;
        public int ParagraphIndex { get; init; } = -1;
        public string Title { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
        public bool IsGroup { get; init; }
        public bool IsClickable { get; init; } = true;
        public Thickness Margin { get; init; }
        public FontWeight TitleWeight { get; init; } = FontWeights.Normal;
        public double TitleFontSize { get; init; } = 13;
        public Brush Foreground { get; init; } = Brushes.Black;
    }

    /// <summary>导航窗格条目：页与其目录条目/有效书签。</summary>
    public sealed class WrittenBookNavigationItem
    {
        public int PageIndex { get; init; }
        public int ParagraphIndex { get; init; } = -1;
        public string Title { get; init; } = string.Empty;
        public string Detail { get; init; } = string.Empty;
        public Thickness Margin { get; init; }
        public FontWeight TitleWeight { get; init; } = FontWeights.Normal;
    }

    public sealed class WrittenBookSymbolCategory
    {
        public string Name { get; init; } = string.Empty;
        public ObservableCollection<string> Symbols { get; init; } = [];
    }

    public sealed class WrittenBookNumberingOption
    {
        public string Key { get; init; } = string.Empty;
        public string Label { get; init; } = string.Empty;
    }

    /// <summary>只读预览右缘的批注编号标记。</summary>
    public sealed class WrittenBookCommentMarkerItem
    {
        public int Number { get; init; }
        public WrittenBookComment Comment { get; init; }
        public string ToolTipText { get; init; } = string.Empty;
    }
}
