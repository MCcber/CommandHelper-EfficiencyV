using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Text;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>成书工程里的命名书签，锚定在选区起点所在的文本片段上。</summary>
    public partial class WrittenBookBookmark : ObservableObject
    {
        public Guid Id { get; init; } = Guid.NewGuid();

        [ObservableProperty]
        private string name = "书签";

        [ObservableProperty]
        private Guid? pageId;

        [ObservableProperty]
        private int pageNumber;

        [ObservableProperty]
        private bool isValid;

        public string DisplayText => (string.IsNullOrWhiteSpace(Name) ? "书签" : Name)
            + (IsValid && PageNumber > 0 ? "（第 " + PageNumber.ToString() + " 页）" : "（失效）");

        partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayText));
        partial void OnPageNumberChanged(int value) => OnPropertyChanged(nameof(DisplayText));
        partial void OnIsValidChanged(bool value) => OnPropertyChanged(nameof(DisplayText));
    }

    /// <summary>可在审阅列表中定位的项（批注或修订）。</summary>
    public interface IWrittenBookReviewLocation
    {
        Guid PageId { get; }
        int Start { get; }
        int Length { get; }
    }

    /// <summary>本地批注：跟随文字选区；锚点丢失后标记为孤立待处理。</summary>
    public partial class WrittenBookComment : ObservableObject, IWrittenBookReviewLocation
    {
        internal WrittenBookDisplayOffsetMap DisplayOffsets { get; set; } = WrittenBookDisplayOffsetMap.Empty;
        internal int DisplayStart => DisplayOffsets.Map(Start, true);
        internal int DisplayEnd => DisplayOffsets.Map(Start + Length, false);

        public Guid Id { get; init; } = Guid.NewGuid();

        [ObservableProperty]
        private string author = string.Empty;

        [ObservableProperty]
        private string text = string.Empty;

        [ObservableProperty]
        private Guid pageId;

        [ObservableProperty]
        private int start;

        [ObservableProperty]
        private int length;

        [ObservableProperty]
        private string anchorText = string.Empty;

        [ObservableProperty]
        private DateTime createdAtUtc = DateTime.UtcNow;

        [ObservableProperty]
        private bool isOrphaned;

        public string DisplayText => (IsOrphaned ? "[孤立待处理] " : "") + Author + "：" + Text;

        partial void OnAuthorChanged(string value) => OnPropertyChanged(nameof(DisplayText));
        partial void OnTextChanged(string value) => OnPropertyChanged(nameof(DisplayText));
        partial void OnIsOrphanedChanged(bool value) => OnPropertyChanged(nameof(DisplayText));
    }

    public enum WrittenBookRevisionKind
    {
        Insert,
        Delete,
        Replace,
        Style,
        Event
    }

    /// <summary>
    /// 修订建议：接受前正文保持原样；接受才把修改合并进正文，拒绝只丢弃建议。
    /// 页面结构变更不进入修订。
    /// </summary>
    public partial class WrittenBookRevision : ObservableObject, IWrittenBookReviewLocation
    {
        internal WrittenBookRevision AtRange(int offset, int count)
        {
            return new WrittenBookRevision
            {
                Kind = Kind, Start = offset, Length = count, NewText = NewText,
                NewBold = NewBold, NewItalic = NewItalic, NewColor = NewColor,
                NewUnderlined = NewUnderlined, NewStrikethrough = NewStrikethrough, NewObfuscated = NewObfuscated,
                NewHasClickEvent = NewHasClickEvent, NewClickEventActionItem = NewClickEventActionItem,
                NewClickEventValue = NewClickEventValue, NewHasHoverEvent = NewHasHoverEvent,
                NewHoverEventActionItem = NewHoverEventActionItem, NewHoverEventValue = NewHoverEventValue,
                NewHasInsertion = NewHasInsertion, NewInsertionValue = NewInsertionValue
            };
        }

        public Guid Id { get; init; } = Guid.NewGuid();

        [ObservableProperty]
        private WrittenBookRevisionKind kind = WrittenBookRevisionKind.Replace;

        [ObservableProperty]
        private string author = string.Empty;

        [ObservableProperty]
        private Guid pageId;

        [ObservableProperty]
        private int start;

        [ObservableProperty]
        private int length;

        [ObservableProperty]
        private string originalText = string.Empty;

        [ObservableProperty]
        private string newText = string.Empty;

        [ObservableProperty]
        private DateTime createdAtUtc = DateTime.UtcNow;

        [ObservableProperty]
        private bool isOrphaned;

        [ObservableProperty]
        private bool isConflicting;

        // 样式/事件修订携带的目标值（文本修订不使用）
        [ObservableProperty]
        private bool newBold;

        [ObservableProperty]
        private bool newItalic;

        [ObservableProperty]
        private bool newUnderlined;

        [ObservableProperty]
        private bool newStrikethrough;

        [ObservableProperty]
        private bool newObfuscated;

        [ObservableProperty]
        private string newColor = "#FF000000";

        [ObservableProperty]
        private bool newHasClickEvent;

        [ObservableProperty]
        private string newClickEventActionItem = "运行命令";

        [ObservableProperty]
        private string newClickEventValue = string.Empty;

        [ObservableProperty]
        private bool newHasHoverEvent;

        [ObservableProperty]
        private string newHoverEventActionItem = "显示文本";

        [ObservableProperty]
        private string newHoverEventValue = string.Empty;

        [ObservableProperty]
        private bool newHasInsertion;

        [ObservableProperty]
        private string newInsertionValue = string.Empty;

        public string KindDisplay => Kind switch
        {
            WrittenBookRevisionKind.Insert => "插入",
            WrittenBookRevisionKind.Delete => "删除",
            WrittenBookRevisionKind.Replace => "替换",
            WrittenBookRevisionKind.Style => "格式",
            WrittenBookRevisionKind.Event => "事件",
            _ => Kind.ToString()
        };

        public string Summary
        {
            get
            {
                string body = Kind switch
                {
                    WrittenBookRevisionKind.Insert => "+" + (NewText ?? string.Empty),
                    WrittenBookRevisionKind.Delete => "-" + (OriginalText ?? string.Empty),
                    WrittenBookRevisionKind.Replace => (OriginalText ?? string.Empty) + " → " + (NewText ?? string.Empty),
                    WrittenBookRevisionKind.Style => "格式修改：" + (OriginalText ?? string.Empty),
                    WrittenBookRevisionKind.Event => "事件修改：" + (OriginalText ?? string.Empty),
                    _ => string.Empty
                };
                string flags = "";
                if (IsConflicting)
                {
                    flags += "[冲突] ";
                }
                if (IsOrphaned)
                {
                    flags += "[孤立待处理] ";
                }
                return flags + "[" + KindDisplay + "] " + body + "（" + Author + "）";
            }
        }

        partial void OnKindChanged(WrittenBookRevisionKind value) => OnPropertyChanged(nameof(Summary));
        partial void OnAuthorChanged(string value) => OnPropertyChanged(nameof(Summary));
        partial void OnOriginalTextChanged(string value) => OnPropertyChanged(nameof(Summary));
        partial void OnNewTextChanged(string value) => OnPropertyChanged(nameof(Summary));
        partial void OnIsOrphanedChanged(bool value) => OnPropertyChanged(nameof(Summary));
        partial void OnIsConflictingChanged(bool value) => OnPropertyChanged(nameof(Summary));
    }
}
