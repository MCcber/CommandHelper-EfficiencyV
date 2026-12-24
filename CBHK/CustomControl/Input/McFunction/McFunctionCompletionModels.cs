using System.Collections.Generic;

namespace CBHK.CustomControl.Input.McFunction
{
    public enum McFunctionCompletionKind
    {
        Literal,
        Reference,
        Value,
        Snippet,
        Region,
        Macro,
        Coordinate,
        SelectorParameter,
        Boolean
    }

    public sealed class McFunctionCompletionCandidate
    {
        public string InsertText { get; init; } = "";

        public string DisplayText { get; init; } = "";

        public string FilterText { get; init; } = "";

        public string Description { get; init; } = "";

        public McFunctionCompletionKind Kind { get; init; }

        public bool MoveCaretBackOne { get; init; }

        public bool IsCoordinate { get; init; }
    }

    public sealed class McFunctionCompletionResult
    {
        public IReadOnlyList<McFunctionCompletionCandidate> Items { get; init; } = [];

        public int TypingStartOffset { get; init; }
    }
}
