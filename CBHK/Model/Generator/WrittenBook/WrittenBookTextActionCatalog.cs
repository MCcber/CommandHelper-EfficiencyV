using System;
using System.Collections.Generic;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>文本点击/悬停动作的单一事实来源：规范名、界面标签、JSON 载荷键与预览支持范围。</summary>
    public sealed record WrittenBookTextActionSpec(
        string Canonical,
        string Label,
        bool IsClick,
        IReadOnlyList<string> PayloadKeys,
        IReadOnlyList<string> LegacyPayloadKeys = null);

    public static class WrittenBookTextActionCatalog
    {
        public static IReadOnlyList<WrittenBookTextActionSpec> ClickActions { get; } =
        [
            new("run_command", "运行命令", true, ["command", "value"]),
            new("suggest_command", "建议命令", true, ["command", "value"]),
            new("open_url", "打开链接", true, ["url", "value"]),
            new("change_page", "换页", true, ["page", "value"]),
            new("copy_to_clipboard", "复制到剪贴板", true, ["value", "text"])
        ];

        public static IReadOnlyList<WrittenBookTextActionSpec> HoverActions { get; } =
        [
            new("show_text", "显示文本", false, ["contents", "value", "text"]),
            new("show_item", "显示物品", false, ["contents", "value"], ["id", "count", "components", "tag"]),
            new("show_entity", "显示实体", false, ["contents", "value"], ["type", "id", "name", "uuid"])
        ];

        public static bool TryGetClick(string canonicalOrLabel, out WrittenBookTextActionSpec spec)
            => TryGet(ClickActions, canonicalOrLabel, out spec);

        public static bool TryGetHover(string canonicalOrLabel, out WrittenBookTextActionSpec spec)
            => TryGet(HoverActions, canonicalOrLabel, out spec);

        private static bool TryGet(IReadOnlyList<WrittenBookTextActionSpec> specs, string canonicalOrLabel, out WrittenBookTextActionSpec spec)
        {
            spec = null;
            if (string.IsNullOrWhiteSpace(canonicalOrLabel))
            {
                return false;
            }
            string key = canonicalOrLabel.Trim();
            foreach (WrittenBookTextActionSpec candidate in specs)
            {
                if (string.Equals(candidate.Canonical, key, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(candidate.Label, key, StringComparison.Ordinal))
                {
                    spec = candidate;
                    return true;
                }
            }
            return false;
        }

        public static string GetClickLabel(string action) => GetLabel(ClickActions, action);
        public static string GetHoverLabel(string action) => GetLabel(HoverActions, action);
        private static string GetLabel(IReadOnlyList<WrittenBookTextActionSpec> specs, string action)
        {
            if (string.IsNullOrWhiteSpace(action))
            {
                return string.Empty;
            }
            string key = action.Trim();
            foreach (WrittenBookTextActionSpec spec in specs)
            {
                if (string.Equals(spec.Canonical, key, StringComparison.OrdinalIgnoreCase))
                {
                    return spec.Label;
                }
            }
            return key;
        }

        public static string NormalizeClickAction(string actionItem)
        {
            if (string.IsNullOrWhiteSpace(actionItem))
            {
                return string.Empty;
            }
            string trimmed = actionItem.Trim();
            return TryGetClick(trimmed, out WrittenBookTextActionSpec spec) ? spec.Canonical : trimmed;
        }

        public static string NormalizeHoverAction(string actionItem)
        {
            if (string.IsNullOrWhiteSpace(actionItem))
            {
                return string.Empty;
            }
            string trimmed = actionItem.Trim();
            return TryGetHover(trimmed, out WrittenBookTextActionSpec spec) ? spec.Canonical : trimmed;
        }
    }
}
