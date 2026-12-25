using CBHK.Model.Constant;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CBHK.Utility.Common
{
    /// <summary>
    /// 术语词条：中文源词 + 英文资源值（通过稳定键查询，中文源词本身作为兜底）。
    /// </summary>
    public sealed class GlossaryTerm
    {
        #region Property
        /// <summary>界面原文中出现的中文固定术语。</summary>
        public string SourceTerm { get; }

        /// <summary>术语译文；中文界面解析结果仍是中文源词。</summary>
        public LocalizedText Translation { get; }
        #endregion

        #region Method
        public GlossaryTerm(string sourceTerm, string resourceKey)
            : this(sourceTerm, LocalizedText.From(resourceKey, sourceTerm))
        {
        }

        public GlossaryTerm(string sourceTerm, LocalizedText translation)
        {
            SourceTerm = sourceTerm ?? string.Empty;
            Translation = translation ?? LocalizedText.From(string.Empty, SourceTerm);
        }

        public string Resolve(ILocalizationLookup lookup)
        {
            return Translation.Resolve(lookup);
        }
        #endregion
    }

    /// <summary>
    /// 术语表：仅在英文界面把已知中文固定术语替换成英文资源值，中文界面直接保留原文。
    /// 词条按中文源词长度降序整词替换，避免短词先替换后破坏长词（例如“解决方案”先于“方案”类词条）。
    /// 只应用于模板/固定文案，不应用于调用方传入的用户数据、文件名、命令或路径。
    /// </summary>
    public sealed class LocalizationGlossary
    {
        #region Property
        public static LocalizationGlossary Default { get; } = CreateDefault();

        public IReadOnlyList<GlossaryTerm> Terms { get; }
        #endregion

        #region Method
        public LocalizationGlossary(IEnumerable<GlossaryTerm> terms)
        {
            Terms = terms is null
                ? []
                : [.. terms
                    .Where(term => term is not null && !string.IsNullOrEmpty(term.SourceTerm))
                    .OrderByDescending(term => term.SourceTerm.Length)
                    .ThenBy(term => term.SourceTerm, StringComparer.Ordinal)];
        }

        /// <summary>英文界面下替换已知中文术语；中文界面或未知语言返回原文。</summary>
        public string Translate(string text, ILocalizationLookup lookup)
        {
            if (string.IsNullOrEmpty(text)
                || lookup is null
                || !string.Equals(lookup.CurrentLanguage, LocalizationConstants.EnglishLanguage, StringComparison.OrdinalIgnoreCase))
            {
                return text;
            }

            List<KeyValuePair<string, string>> replacements = [];
            foreach (GlossaryTerm term in Terms)
            {
                string localized = term.Resolve(lookup);
                if (!string.IsNullOrEmpty(localized) && !string.Equals(localized, term.SourceTerm, StringComparison.Ordinal))
                {
                    replacements.Add(new KeyValuePair<string, string>(term.SourceTerm, localized));
                }
            }

            if (replacements.Count == 0)
            {
                return text;
            }

            // 单遍扫描 + 边界补空格：既保证长词优先，也避免相邻译文粘连（如“解决方案场景”→“solution scene”）。
            StringBuilder builder = new(text.Length + 16);
            int index = 0;
            while (index < text.Length)
            {
                KeyValuePair<string, string> matched = default;
                bool found = false;
                foreach (KeyValuePair<string, string> pair in replacements)
                {
                    if (index + pair.Key.Length <= text.Length
                        && string.CompareOrdinal(text, index, pair.Key, 0, pair.Key.Length) == 0)
                    {
                        matched = pair;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    builder.Append(text[index]);
                    index++;
                    continue;
                }

                char nextChar = index + matched.Key.Length < text.Length
                    ? text[index + matched.Key.Length]
                    : '\0';
                AppendTranslation(builder, matched.Value, nextChar);
                index += matched.Key.Length;
            }

            return builder.ToString();
        }

        private static void AppendTranslation(StringBuilder builder, string translation, char nextChar)
        {
            if (builder.Length > 0 && NeedsSpaceBetween(builder[builder.Length - 1], translation[0]))
            {
                builder.Append(' ');
            }

            builder.Append(translation);

            if (nextChar != '\0' && NeedsSpaceBetween(translation[translation.Length - 1], nextChar))
            {
                builder.Append(' ');
            }
        }

        private static bool NeedsSpaceBetween(char left, char right)
        {
            bool leftWord = IsAsciiWordChar(left);
            bool rightWord = IsAsciiWordChar(right);
            return (leftWord && (rightWord || IsCjkChar(right)))
                || (IsCjkChar(left) && rightWord);
        }

        private static bool IsAsciiWordChar(char value)
        {
            return (value >= 'a' && value <= 'z')
                || (value >= 'A' && value <= 'Z')
                || (value >= '0' && value <= '9');
        }

        private static bool IsCjkChar(char value)
        {
            return value >= '\u4e00' && value <= '\u9fff';
        }

        /// <summary>内置高频术语表，资源键位于 Glossary.Common.*，中文资源为中文源词、英文资源为英文术语。</summary>
        public static LocalizationGlossary CreateDefault()
        {
            return new LocalizationGlossary(new GlossaryTerm[]
            {
                new("生成器", "Glossary.Common.Generator"),
                new("解决方案", "Glossary.Common.Solution"),
                new("场景", "Glossary.Common.Scene"),
                new("模板", "Glossary.Common.Template"),
                new("物品", "Glossary.Common.Item"),
                new("实体", "Glossary.Common.Entity"),
                new("版本", "Glossary.Common.Version"),
                new("页面", "Glossary.Common.Page"),
                new("段落", "Glossary.Common.Paragraph"),
                new("字节", "Glossary.Common.Byte"),
                new("文件", "Glossary.Common.File"),
                new("路径", "Glossary.Common.Path"),
                new("节点", "Glossary.Common.Node"),
                new("标签", "Glossary.Common.Tag")
            });
        }
        #endregion
    }
}
