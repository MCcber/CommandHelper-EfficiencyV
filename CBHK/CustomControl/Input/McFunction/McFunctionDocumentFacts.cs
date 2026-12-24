using System.Collections.Generic;

namespace CBHK.CustomControl.Input.McFunction
{
    public sealed class McFunctionMacroParameter
    {
        public string Name { get; init; } = "";

        public string Description { get; init; } = "";
    }

    /// <summary>
    /// 当前文档中已声明、可在补全中直接复用的数据事实。
    /// </summary>
    public sealed class McFunctionDocumentFacts
    {
        public static McFunctionDocumentFacts Empty { get; } = new();

        public IReadOnlyList<McFunctionMacroParameter> MacroParameters { get; init; } = [];

        public IReadOnlyList<string> Bossbars { get; init; } = [];

        public IReadOnlyList<string> Storages { get; init; } = [];

        public IReadOnlyList<string> Objectives { get; init; } = [];

        public IReadOnlyList<string> Tags { get; init; } = [];

        public IReadOnlyList<string> Teams { get; init; } = [];
    }
}
