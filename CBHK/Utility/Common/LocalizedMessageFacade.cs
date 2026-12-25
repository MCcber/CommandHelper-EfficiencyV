using System;
using System.Collections.Generic;

namespace CBHK.Utility.Common
{
    /// <summary>
    /// 可重算的消息描述对象：保存模板键 + 中文原文模板 + 命名参数 + 原文兜底。
    /// 界面不直接缓存最终字符串，而是在显示或语言切换时调用 <see cref="Resolve"/> 重新按当前语言解析。
    /// </summary>
    public sealed class LocalizedMessage
    {
        #region Property
        public string Key { get; }
        public string FallbackTemplate { get; }
        public string RawText { get; }
        public IReadOnlyDictionary<string, string> Arguments { get; }
        #endregion

        #region Method
        public LocalizedMessage(
            string key,
            string fallbackTemplate = null,
            IReadOnlyDictionary<string, string> arguments = null,
            string rawText = null)
        {
            Key = key;
            FallbackTemplate = fallbackTemplate;
            Arguments = arguments;
            RawText = rawText;
        }

        /// <summary>消息模板：资源键 + 调用方中文原文模板（可含 {name} 占位符）。</summary>
        public static LocalizedMessage Template(string key, string fallbackTemplate)
        {
            return new LocalizedMessage(key, fallbackTemplate);
        }

        public static LocalizedMessage Template(string key, string fallbackTemplate, params (string Name, object Value)[] arguments)
        {
            return new LocalizedMessage(key, fallbackTemplate, LocalizationTemplateFormatter.CreateArguments(arguments));
        }

        public static LocalizedMessage Template(string key, string fallbackTemplate, IReadOnlyDictionary<string, string> arguments)
        {
            return new LocalizedMessage(key, fallbackTemplate, arguments);
        }

        /// <summary>仅保存原文（例如其它模块抛出的运行时说明），不参与术语替换，也不翻译用户数据。</summary>
        public static LocalizedMessage Raw(string rawText)
        {
            return new LocalizedMessage(null, null, null, rawText);
        }

        /// <summary>用已有稳定键文本构造可重算消息。</summary>
        public static LocalizedMessage From(LocalizedText text)
        {
            return text is null ? new LocalizedMessage(null) : new LocalizedMessage(text.Key, text.FallbackText);
        }

        public string Resolve(ILocalizationLookup lookup = null)
        {
            return LocalizedMessageFacade.Resolve(this, lookup);
        }

        public override string ToString()
        {
            return Resolve();
        }
        #endregion
    }

    /// <summary>
    /// 动态/拼接消息本地化统一入口（Facade）。
    /// 解析顺序：模板键（当前语言资源，英文缺键自动回退中文底层）→ 术语表替换（仅英文）→ 调用方中文原文模板/原文兜底；
    /// 占位符替换在术语替换之后进行，因此参数中的用户数据不会被翻译。
    /// 每次调用从 <see cref="LocalizationService.Instance"/> 取当前 lookup，语言切换后新调用自动使用新语言。
    /// </summary>
    public static class LocalizedMessageFacade
    {
        #region Field
        private static readonly ITextLocalizationSource Chain = BuildChain();
        #endregion

        #region Method
        /// <summary>解析模板键 + 命名参数；资源缺失时回退中文原文模板。</summary>
        public static string Format(string key, string fallbackTemplate)
        {
            return Resolve(new LocalizedMessage(key, fallbackTemplate));
        }

        public static string Format(string key, string fallbackTemplate, params (string Name, object Value)[] arguments)
        {
            return Resolve(LocalizedMessage.Template(key, fallbackTemplate, arguments));
        }

        public static string Format(string key, string fallbackTemplate, IReadOnlyDictionary<string, string> arguments)
        {
            return Resolve(new LocalizedMessage(key, fallbackTemplate, arguments));
        }

        /// <summary>术语表回退：英文界面把已知中文固定术语替换为英文资源值，中文界面返回原文。</summary>
        public static string Translate(string rawText)
        {
            return Translate(rawText, LocalizationService.Instance);
        }

        public static string Translate(string rawText, ILocalizationLookup lookup)
        {
            return LocalizationGlossary.Default.Translate(rawText, lookup ?? LocalizationService.Instance);
        }

        /// <summary>按当前语言解析稳定键文本。</summary>
        public static string Resolve(LocalizedText text, ILocalizationLookup lookup = null)
        {
            if (text is null)
            {
                return string.Empty;
            }
            return text.Resolve(lookup ?? LocalizationService.Instance);
        }

        /// <summary>按当前语言解析可重算消息描述对象。</summary>
        public static string Resolve(LocalizedMessage message, ILocalizationLookup lookup = null)
        {
            if (message is null)
            {
                return string.Empty;
            }

            TextLocalizationRequest request = new()
            {
                Key = message.Key,
                FallbackTemplate = message.FallbackTemplate,
                RawText = message.RawText,
                Lookup = lookup ?? LocalizationService.Instance
            };
            string template = Chain.Resolve(request);
            if (message.Arguments is null || message.Arguments.Count == 0)
            {
                return template;
            }
            return LocalizationTemplateFormatter.Instance.Format(template, message.Arguments);
        }

        private static ITextLocalizationSource BuildChain()
        {
            TextLocalizationSourceBase templateSource = new TemplateResourceLocalizationSource();
            TextLocalizationSourceBase glossarySource = new GlossaryTextLocalizationSource();
            TextLocalizationSourceBase literalSource = new RawFallbackTextLocalizationSource();
            templateSource.SetNext(glossarySource).SetNext(literalSource);
            return new CachingTextLocalizationSource(templateSource);
        }
        #endregion
    }
}
