using MinecraftLanguageServer.Completion;
using System.Threading;
using System.Threading.Tasks;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>请求指定文档前缀的语法补全分析结果；失败时返回 null，不向编辑器抛异常。</summary>
    public interface IMcFunctionCompletionSource
    {
        Task<McFunctionCompletionResponse> RequestAsync(string prefix, string version, CancellationToken cancellationToken);
    }
}
