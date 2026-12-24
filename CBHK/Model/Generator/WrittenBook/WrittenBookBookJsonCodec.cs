using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>
    /// 成书数据 JSON 编解码门面：解析见 WrittenBookTextComponentParser，编码与 schema 转换见 WrittenBookJsonSchemaConverter。
    /// 保持原有公开静态方法签名不变。
    /// </summary>
    public sealed class WrittenBookBookJsonParseResult
    {
        private readonly List<WrittenBookPage> pages = [];
        private readonly Dictionary<Guid, JToken> pageTokens = [];
        private readonly Dictionary<Guid, string> pageSignatures = [];

        public bool IsValid { get; set; }
        public IReadOnlyList<WrittenBookPage> Pages => pages;
        public List<string> Warnings { get; } = [];
        public string TitlePlain { get; set; } = string.Empty;
        public string AuthorPlain { get; set; } = string.Empty;
        public JObject Root { get; set; } = new JObject();
        public bool HasPagesArray { get; set; }
        public IReadOnlyDictionary<Guid, JToken> PageTokens => pageTokens;
        public IReadOnlyDictionary<Guid, string> PageSignatures => pageSignatures;

        /// <summary>页面结构编辑已由所有者同步迁移元数据，采用新结果时不再重复匹配。</summary>
        internal bool PagesPrepared { get; set; }

        /// <summary>解析时由模型页序注入了页面身份；此时页身份以解析结果为准，不再按内容猜测。</summary>
        internal bool PageOrderSupplied { get; set; }

        internal List<WrittenBookPage> MutablePages => pages;

        internal void SetPageIndex(Guid pageId, JToken token, string signature)
        {
            pageTokens[pageId] = token;
            pageSignatures[pageId] = signature;
        }

        internal void ReplacePageIndex(Guid[] ids, JToken[] tokens, string[] signatures)
        {
            pageTokens.Clear();
            pageSignatures.Clear();
            for (int i = 0; i < ids.Length; i++)
            {
                pageTokens[ids[i]] = tokens[i];
                pageSignatures[ids[i]] = signatures[i];
            }
        }
    }

    public static class WrittenBookBookJsonCodec
    {
        public static WrittenBookBookJsonParseResult Parse(string json, string versionText, IReadOnlyList<WrittenBookPage> existingPages = null)
        {
            return WrittenBookTextComponentParser.Parse(json, versionText, existingPages);
        }

        public static string GetEntryPlainText(JToken entryToken)
        {
            return WrittenBookTextComponentParser.GetEntryPlainText(entryToken);
        }

        public static string ComputeSignature(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs, WrittenBookVersionProfile profile)
        {
            return WrittenBookJsonSchemaConverter.ComputeSignature(paragraphs, profile);
        }

        public static string ComputeSignature(WrittenBookPage page, string versionText)
        {
            return WrittenBookJsonSchemaConverter.ComputeSignature(page, versionText);
        }

        public static string ComputeModelSignature(IReadOnlyList<WrittenBookParagraphSnapshot> paragraphs)
        {
            return WrittenBookJsonSchemaConverter.ComputeModelSignature(paragraphs);
        }

        public static string ComputeModelSignature(WrittenBookPage page)
        {
            return WrittenBookJsonSchemaConverter.ComputeModelSignature(page);
        }

        public static bool TryParseColor(string text, out Color color)
        {
            return WrittenBookComponentStyleJson.TryParseColor(text, out color);
        }

        public static JObject CreateSeedRoot(string title, string author)
        {
            return WrittenBookJsonSchemaConverter.CreateSeedRoot(title, author);
        }

        public static JObject EncodeBook(
            JObject sourceRoot,
            IReadOnlyList<WrittenBookPage> pages,
            string versionText,
            string titlePlain,
            string authorPlain,
            IReadOnlyDictionary<Guid, JToken> pageTokens = null,
            IReadOnlyDictionary<Guid, string> pageSignatures = null)
        {
            return WrittenBookJsonSchemaConverter.EncodeBook(sourceRoot, pages, versionText, titlePlain, authorPlain, pageTokens, pageSignatures);
        }

        /// <summary>
        /// 按页下标取出组件数组，自动解包 .raw 过滤包装。
        /// List 外的单 Entry 页（结构化 schema 下页面为单个文本组件）返回只含该 Entry 的单元素数组副本（只读视图，写回由 Entry 编码器展开）。
        /// </summary>
        public static bool TryGetPageEntries(JObject root, int pageIndex, out JArray entries, WrittenBookVersionProfile schema = null)
        {
            entries = null;
            JToken token = WrittenBookJsonPath.Resolve(root, WrittenBookNodePath.PagePath(pageIndex));
            if (token is JObject wrapper && wrapper.Property("raw", StringComparison.OrdinalIgnoreCase) is JProperty rawProperty)
            {
                token = rawProperty.Value;
            }
            if (token is JArray array)
            {
                entries = array;
                return true;
            }
            if ((schema ?? WrittenBookVersionProfile.EditorProfile).UsesStructuredTextPages
                && WrittenBookEntryMirror.IsSingleEntryToken(token))
            {
                entries = new JArray(token.DeepClone());
                return true;
            }
            return false;
        }

        public static JToken NormalizePageTokenForEditor(JToken token)
        {
            return WrittenBookJsonSchemaConverter.NormalizePageTokenForEditor(token);
        }

        public static JToken ConvertPageTokenForSchema(JToken token, WrittenBookVersionProfile schemaProfile)
        {
            return WrittenBookJsonSchemaConverter.ConvertPageTokenForSchema(token, schemaProfile);
        }

        public static string NormalizeBookJsonForSchema(string json, WrittenBookVersionProfile schemaProfile)
        {
            return WrittenBookJsonSchemaConverter.NormalizeBookJsonForSchema(json, schemaProfile);
        }

        public static JToken ConvertPageTokenForGeneration(JToken pageToken, WrittenBookVersionProfile profile)
        {
            return WrittenBookJsonSchemaConverter.ConvertPageTokenForGeneration(pageToken, profile);
        }
    }
}
