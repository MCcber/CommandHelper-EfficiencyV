using System;
using System.Collections.Generic;
using System.Windows;

namespace CBHK.Utility.Common
{
    /// <summary>
    /// 一次动态文本解析请求：优先使用模板键，其次调用方给出的中文原文模板，最后原文兜底。
    /// </summary>
    public sealed class TextLocalizationRequest
    {
        #region Property
        /// <summary>资源键（Message.*）；为空表示只走术语表/原文兜底。</summary>
        public string Key { get; init; }

        /// <summary>调用方给出的中文原文模板（可含命名占位符）。</summary>
        public string FallbackTemplate { get; init; }

        /// <summary>最终原文兜底（可能已经是拼接好的完整文本）。</summary>
        public string RawText { get; init; }

        public ILocalizationLookup Lookup { get; init; }

        /// <summary>上游（模板资源源）已解析出的模板文本；为空表示尚未解析到模板。</summary>
        public string TemplateText { get; init; }

        /// <summary>术语表可以翻译的模板候选：已解析模板优先，其次调用方的中文原文模板；不包含纯原文兜底。</summary>
        public string TemplateCandidate => !string.IsNullOrEmpty(TemplateText)
            ? TemplateText
            : !string.IsNullOrEmpty(FallbackTemplate) ? FallbackTemplate : null;
        #endregion

        #region Method
        public TextLocalizationRequest WithTemplateText(string templateText)
        {
            return new TextLocalizationRequest
            {
                Key = Key,
                FallbackTemplate = FallbackTemplate,
                RawText = RawText,
                Lookup = Lookup,
                TemplateText = templateText
            };
        }
        #endregion
    }

    /// <summary>
    /// 拼接文本解析源抽象（Chain of Responsibility）：每个源尝试解析，无法处理时装给下一个源。
    /// </summary>
    public interface ITextLocalizationSource
    {
        ITextLocalizationSource Next { get; }

        ITextLocalizationSource SetNext(ITextLocalizationSource next);

        string Resolve(TextLocalizationRequest request);
    }

    /// <summary>解析源骨架：固定「自己处理 → 处理不了交给下一个」的链接逻辑。</summary>
    public abstract class TextLocalizationSourceBase : ITextLocalizationSource
    {
        #region Property
        public ITextLocalizationSource Next { get; private set; }
        #endregion

        #region Method
        public ITextLocalizationSource SetNext(ITextLocalizationSource next)
        {
            Next = next;
            return next;
        }

        public string Resolve(TextLocalizationRequest request)
        {
            if (request is null)
            {
                return string.Empty;
            }

            string result = ResolveCore(request);
            if (result is not null)
            {
                return result;
            }

            return Next?.Resolve(request) ?? string.Empty;
        }

        /// <summary>处理请求；返回 null 表示交给下一个解析源。</summary>
        protected abstract string ResolveCore(TextLocalizationRequest request);
        #endregion
    }

    /// <summary>
    /// 模板资源源：优先从 LocalizationService（当前语言资源，英文缺键自动回退中文底层）查模板键；
    /// 命中则把模板继续交给后续的术语表源（英文缺键得到中文模板时仍可做术语替换），未命中则顺延。
    /// </summary>
    public sealed class TemplateResourceLocalizationSource : TextLocalizationSourceBase
    {
        protected override string ResolveCore(TextLocalizationRequest request)
        {
            if (!string.IsNullOrEmpty(request.Key)
                && request.Lookup is not null
                && request.Lookup.TryGetString(request.Key, out string template)
                && !string.IsNullOrEmpty(template))
            {
                return Next is null
                    ? template
                    : Next.Resolve(request.WithTemplateText(template));
            }
            return null;
        }
    }

    /// <summary>
    /// 术语表源（Decorator 式转换）：仅在英文界面把模板里的固定中文术语替换为英文资源值；
    /// 中文界面直接返回原文。只处理模板/中文原文模板，原文兜底（含用户数据）不在此处翻译。
    /// </summary>
    public sealed class GlossaryTextLocalizationSource : TextLocalizationSourceBase
    {
        private readonly LocalizationGlossary glossary;

        public GlossaryTextLocalizationSource(LocalizationGlossary glossary = null)
        {
            this.glossary = glossary ?? LocalizationGlossary.Default;
        }

        protected override string ResolveCore(TextLocalizationRequest request)
        {
            string candidate = request.TemplateCandidate;
            if (string.IsNullOrEmpty(candidate))
            {
                return null;
            }
            return glossary.Translate(candidate, request.Lookup ?? LocalizationService.Instance);
        }
    }

    /// <summary>原文兜底源（链末端）：返回调用方给出的原始拼接文本或模板原文，不再做任何翻译。</summary>
    public sealed class RawFallbackTextLocalizationSource : TextLocalizationSourceBase
    {
        protected override string ResolveCore(TextLocalizationRequest request)
        {
            if (!string.IsNullOrEmpty(request.RawText))
            {
                return request.RawText;
            }
            if (!string.IsNullOrEmpty(request.FallbackTemplate))
            {
                return request.FallbackTemplate;
            }
            return request.Key ?? string.Empty;
        }
    }

    /// <summary>
    /// 缓存装饰器：按「当前语言 + 模板键 + 中文原文模板 + 原文兜底」缓存解析出的模板文本，
    /// 订阅当前 lookup 的 LanguageChanged 后清空缓存；参数替换在缓存之外进行，因此不影响带参数的调用。
    /// </summary>
    public sealed class CachingTextLocalizationSource : ITextLocalizationSource
    {
        private readonly ITextLocalizationSource inner;
        private readonly Dictionary<string, string> cache = new(StringComparer.Ordinal);
        private readonly object gate = new();
        private ILocalizationLookup observedLookup;

        public CachingTextLocalizationSource(ITextLocalizationSource inner)
        {
            this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        public ITextLocalizationSource Next => inner;

        public ITextLocalizationSource SetNext(ITextLocalizationSource next)
        {
            return inner.SetNext(next);
        }

        public string Resolve(TextLocalizationRequest request)
        {
            if (request is null)
            {
                return string.Empty;
            }

            // 纯原文兜底（例如运行时异常说明）不做缓存，避免动态文本无限增长
            if (string.IsNullOrEmpty(request.Key) && string.IsNullOrEmpty(request.FallbackTemplate))
            {
                return inner.Resolve(request) ?? string.Empty;
            }

            // 应用资源尚未就绪（Application.Current 为空）时无法查资源字典，直接解析不缓存，避免缓存到临时兜底文本
            if (Application.Current is null)
            {
                return inner.Resolve(request) ?? string.Empty;
            }

            EnsureObservedLookup(request.Lookup);
            string cacheKey = string.Concat(
                request.Lookup?.CurrentLanguage ?? string.Empty,
                "\u001f", request.Key ?? string.Empty,
                "\u001f", request.FallbackTemplate ?? string.Empty,
                "\u001f", request.RawText ?? string.Empty);

            lock (gate)
            {
                if (cache.TryGetValue(cacheKey, out string cached))
                {
                    return cached;
                }
            }

            string value = inner.Resolve(request) ?? string.Empty;
            lock (gate)
            {
                cache[cacheKey] = value;
            }
            return value;
        }

        private void EnsureObservedLookup(ILocalizationLookup lookup)
        {
            if (ReferenceEquals(observedLookup, lookup))
            {
                return;
            }

            if (observedLookup is not null)
            {
                observedLookup.LanguageChanged -= ClearCache;
            }
            observedLookup = lookup;
            if (observedLookup is not null)
            {
                observedLookup.LanguageChanged += ClearCache;
            }
            lock (gate)
            {
                cache.Clear();
            }
        }

        private void ClearCache()
        {
            lock (gate)
            {
                cache.Clear();
            }
        }
    }
}
