using CBHK.Model.Generator.WrittenBook;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>批注角标弹层的悬停/固定状态机：悬停临时展开，点击固定，再次点击或离开收起。</summary>
    public sealed class WrittenBookCommentPopupState
    {
        public WrittenBookComment HoverComment { get; private set; }
        public WrittenBookComment PinnedComment { get; private set; }
        public WrittenBookComment OpenComment { get; private set; }
        public bool IsOpen => OpenComment is not null;
        public bool IsPinned(WrittenBookComment comment) => comment is not null && ReferenceEquals(PinnedComment, comment);

        /// <summary>登记悬停；若已固定其他批注返回 false，否则返回 true 需要展开该批注弹层。</summary>
        public bool Hover(WrittenBookComment comment)
        {
            if (comment is null) return false;
            HoverComment = comment;
            return PinnedComment is null || ReferenceEquals(PinnedComment, comment);
        }

        /// <summary>登记离开；返回 true 表示应关闭当前弹层。</summary>
        public bool Leave(WrittenBookComment comment)
        {
            if (ReferenceEquals(HoverComment, comment)) HoverComment = null;
            if (PinnedComment is not null) return false;
            return comment is null || ReferenceEquals(OpenComment, comment);
        }

        /// <summary>点击固定/取消固定；返回 true 表示这次点击取消了固定并应关闭弹层，false 表示应展开并固定。</summary>
        public bool TogglePin(WrittenBookComment comment)
        {
            if (IsOpen && ReferenceEquals(PinnedComment, comment))
            {
                PinnedComment = null;
                return true;
            }
            PinnedComment = comment;
            return false;
        }

        public void MarkOpen(WrittenBookComment comment) => OpenComment = comment;

        public void MarkClosed() => OpenComment = null;

        public void Reset()
        {
            HoverComment = null;
            PinnedComment = null;
            OpenComment = null;
        }
    }
}
