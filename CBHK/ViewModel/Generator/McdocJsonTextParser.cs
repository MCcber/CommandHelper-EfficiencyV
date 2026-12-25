using CBHK.Utility.Data.Mcdoc;

namespace CBHK.ViewModel.Generator
{
    /// <summary>归一化 + 严格解析的结果（三个入口各自决定如何写回编辑器与状态栏）。</summary>
    internal sealed class McdocJsonTextParseResult
    {
        public string Text = "";
        public int ReplacedInvisible;
        public bool Parsed;
        public McdocJsonValue Value;
        public McdocJsonParser.SyntaxError SyntaxError;
    }

    /// <summary>
    /// 编辑器文本的三个入口（DigestEditorText / SyncTextToTree / LoadMcdocTreeCore）共用的
    /// “不可见空白归一 + 严格解析”部分。只共享这一步与状态文案/日志构造；归一后的写回、状态置位、
    /// 焦点延后与整篇物化差异都留在各自入口。
    /// </summary>
    internal static class McdocJsonTextParser
    {
        public static McdocJsonTextParseResult NormalizeAndParse(string text, string logSource = null,
            string parseStageName = null)
        {
            McdocJsonTextParseResult result = new McdocJsonTextParseResult();
            result.Text = McdocJsonParser.NormalizeInvisible(text, out int replaced);
            result.ReplacedInvisible = replaced;
            // 归一化日志必须在解析之前落（与三个入口原来的日志顺序一致）。
            if (replaced > 0)
            {
                LogNormalize(replaced, logSource);
            }
            if (string.IsNullOrEmpty(parseStageName))
            {
                result.Parsed = McdocJsonParser.TryParse(result.Text, out result.Value, out result.SyntaxError);
            }
            else
            {
                using (McdocWriteTrace.Stage(parseStageName))
                {
                    result.Parsed = McdocJsonParser.TryParse(result.Text, out result.Value, out result.SyntaxError);
                }
            }
            return result;
        }

        public static string NormalizeStatus(int replaced, bool treeFollowsNormalizedText)
        {
            string status = "已把 " + replaced + " 个不可见字符（BOM / 不换行空格 / 全角空格）按空格处理";
            return treeFollowsNormalizedText ? status + "，树按归一后的文本更新" : status;
        }

        public static void LogNormalize(int replaced, string source = null)
        {
            string detail = "replaced=" + replaced;
            if (!string.IsNullOrEmpty(source))
            {
                detail += " 来源=" + source;
            }
            McdocWriteTrace.Log("文本含不可见空白字符，按空格归一", null, detail);
        }
    }
}
