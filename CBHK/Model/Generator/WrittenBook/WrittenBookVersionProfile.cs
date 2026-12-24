using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>
    /// 单个目标正式版的命令语法档案。所有版本差异集中在这里，编辑器内部模型不绑定版本。
    /// 分档依据 Minecraft Wiki 与版本更新记录：
    /// 1.8-1.12 旧 give 数字参数 + NBT；1.13-1.20.4 物品 NBT；1.20.5-1.21.4 物品组件 + JSON 文本；
    /// 1.21.5+ 物品组件 + SNBT 文本组件、snake_case 事件字段。
    /// </summary>
    public sealed class WrittenBookVersionProfile
    {
        public string VersionText { get; private set; } = "1.21.5";

        public Version Version { get; private set; } = new(1, 21, 5);

        /// <summary>版本号无法解析而回退到 1.21.5 时为 true（用于预检告警）。</summary>
        public bool IsFallbackVersion { get; private set; }

        /// <summary>1.8-1.12：give @p written_book 1 0 {NBT}</summary>
        public bool IsLegacyGive => Version < new Version(1, 13);


        /// <summary>1.16-1.21.4 的 hoverEvent 使用 contents 字段。</summary>
        public bool HoverUsesContents => Version >= new Version(1, 16) && Version < new Version(1, 21, 5);

        public bool SupportsHexColor => Version >= new Version(1, 16);

        /// <summary>change_page 在成书里按既有约定从 1.13 起写出。</summary>
        public bool SupportsChangePage => Version >= new Version(1, 13);

        public bool SupportsCopyToClipboard => Version >= new Version(1, 12);

        /// <summary>文本样式 shadow_color 自 1.21.4 起可用。</summary>
        public bool SupportsShadowColor => Version >= new Version(1, 21, 4);

        /// <summary>文本样式 font 自 1.16 起可用。</summary>
        public bool SupportsFont => Version >= new Version(1, 16);

        /// <summary>translate 组件的 fallback 字段自 1.19.4 起可用。</summary>
        public bool SupportsTranslateFallback => Version >= new Version(1, 19, 4);

        /// <summary>点击事件 show_dialog/custom 自 1.21.6 起可用。</summary>
        public bool SupportsShowDialogCustom => Version >= new Version(1, 21, 6);

        /// <summary>sprite/player 文本组件自 1.21.9 起可用。</summary>
        public bool SupportsSpritePlayerText => Version >= new Version(1, 21, 9);

        /// <summary>NormalText 的 type:"text" 字段自 1.20.3 起可用。</summary>
        public bool SupportsTextTypeField => Version >= new Version(1, 20, 3);

        /// <summary>1.21.5+ 的成书页 schema 是结构化 Text；更早版本（含 1.20.5-1.21.4）的页是 JSON 文本组件字符串。</summary>
        public bool UsesStructuredTextPages => Version >= new Version(1, 21, 5);

        /// <summary>1.20.5+ 的成书 schema 是数据组件 written_book_content；更早版本是物品 NBT written_book。</summary>
        public bool UsesDataComponentSchema => Version >= new Version(1, 20, 5);

        /// <summary>点击事件动作在目标版本是否可写出（change_page / copy_to_clipboard / show_dialog / custom）。</summary>
        public bool SupportsClickAction(string action)
        {
            return action switch
            {
                "change_page" => SupportsChangePage,
                "copy_to_clipboard" => SupportsCopyToClipboard,
                "show_dialog" or "custom" => SupportsShowDialogCustom,
                _ => true
            };
        }

        /// <summary>悬停事件载荷字段在目标版本是否可用：tag 与 components 互斥，contents 与 value 随版本切换。</summary>
        public bool SupportsHoverField(string fieldName)
        {
            return fieldName?.Trim().ToLowerInvariant() switch
            {
                "tag" => !UsesDataComponentSchema,
                "components" => UsesDataComponentSchema,
                "contents" => HoverUsesContents,
                "value" => !HoverUsesContents,
                _ => true
            };
        }

        public string SchemaRegistry => UsesDataComponentSchema ? "minecraft:data_component" : "minecraft:item";

        public string SchemaEntry => UsesDataComponentSchema ? "written_book_content" : "written_book";

        /// <summary>编辑器内部固定的现代成书 schema 版本；不随目标生成版本变化。</summary>
        public const string EditorVersionText = "26.3";

        public static readonly WrittenBookVersionProfile EditorProfile = Parse(EditorVersionText);

        /// <summary>把版本号当作 mcdoc schema 版本解析；空白回退到编辑器固定档案。</summary>
        public static WrittenBookVersionProfile ParseSchemaVersion(string versionText)
        {
            string normalized = NormalizeVersionText(versionText);
            if (normalized.Length == 0)
            {
                normalized = EditorVersionText;
            }
            return Parse(normalized);
        }

        public static WrittenBookVersionProfile Parse(string versionText)
        {
            string normalized = NormalizeVersionText(versionText);
            if (normalized.Length == 0)
            {
                return new WrittenBookVersionProfile
                {
                    VersionText = "1.21.5",
                    Version = new Version(1, 21, 5),
                    IsFallbackVersion = false
                };
            }
            if (!Version.TryParse(normalized, out Version parsed))
            {
                return new WrittenBookVersionProfile
                {
                    VersionText = normalized,
                    Version = new Version(1, 21, 5),
                    IsFallbackVersion = true
                };
            }
            return new WrittenBookVersionProfile
            {
                VersionText = normalized,
                Version = parsed,
                IsFallbackVersion = false
            };
        }

        public static string NormalizeVersionText(string versionText)
        {
            if (string.IsNullOrWhiteSpace(versionText))
            {
                return string.Empty;
            }
            string trimmed = versionText.Trim();
            if (trimmed.EndsWith("+", StringComparison.Ordinal))
            {
                trimmed = trimmed[..^1].Trim();
            }
            return trimmed;
        }
    }

    /// <summary>
    /// 成书生成器版本列表：1.8-1.13.2 使用内置正式版常量，1.14 起读取公用注册表目录里的版本键。
    /// 不修改公用注册表，也不把内置旧版本写进进度/维度页面。
    /// </summary>
    public static class WrittenBookVersionCatalog
    {
        public static readonly string[] BuiltInLegacyVersions =
        [
            "1.8", "1.8.1", "1.8.2", "1.8.3", "1.8.4", "1.8.5", "1.8.6", "1.8.7", "1.8.8", "1.8.9",
            "1.9", "1.9.1", "1.9.2", "1.9.3", "1.9.4",
            "1.10", "1.10.1", "1.10.2",
            "1.11", "1.11.1", "1.11.2",
            "1.12", "1.12.1", "1.12.2",
            "1.13", "1.13.1", "1.13.2"
        ];

        /// <summary>返回降序排列的 Java 正式版版本号列表。</summary>
        public static List<string> CollectAvailableVersions()
        {
            HashSet<string> versions = new(StringComparer.OrdinalIgnoreCase);
            foreach (string version in BuiltInLegacyVersions)
            {
                versions.Add(version);
            }
            string registriesDirectory = Path.Combine(AppContext.BaseDirectory ?? string.Empty, "Resource", "Registries");
            if (Directory.Exists(registriesDirectory))
            {
                foreach (string file in Directory.GetFiles(registriesDirectory, "*.json"))
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    if (Version.TryParse(name, out _))
                    {
                        versions.Add(name);
                    }
                }
            }
            if (!versions.Any(item => Version.TryParse(item, out Version parsed) && parsed >= new Version(1, 20, 5)))
            {
                versions.Add("1.21.5");
            }
            return versions
                .Select(item => new { Text = item, Parsed = Version.TryParse(item, out Version parsed) ? parsed : new Version(0, 0) })
                .OrderByDescending(item => item.Parsed)
                .ThenByDescending(item => item.Text, StringComparer.Ordinal)
                .Select(item => item.Text)
                .ToList();
        }
    }
}
