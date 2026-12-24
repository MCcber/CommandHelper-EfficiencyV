namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>
    /// 光标所在逻辑命令与当前输入片段的只读快照。
    /// </summary>
    public sealed class McFunctionDocumentSnapshot
    {
        public string Text { get; init; } = "";

        public string Prefix { get; init; } = "";

        public string TypingContent { get; init; } = "";

        public int TypingStartOffset { get; init; }

        public int CaretOffset { get; init; }

        public bool IsCommentLine { get; init; }

        public bool IsMacroLine { get; init; }

        public bool IsEmpty { get; init; }
    }
}
