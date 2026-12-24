using MinecraftLanguageModelLibrary.Data;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace CBHK.Domain.DataContext
{
    /// <summary>语言服务器不可用 / 往返失败。调用方按"这一个文档失败"处理，不要让它掀翻整张符号表。</summary>
    public sealed class MinecraftLanguageServerException : Exception
    {
        public MinecraftLanguageServerException(string message, Exception? inner = null) : base(message, inner) { }
    }

    /// <summary>向语言服务器要一份文档时想要的产物。</summary>
    public enum MinecraftLanguageDocumentMode
    {
        /// <summary>完整文档：UsePathList + RootList（UI 模板 DTO）+ TypeDefList。</summary>
        Full,
        /// <summary>只要 UsePathList + TypeDefList：服务器跳过整套 UI 模板 DTO 构建。</summary>
        IndexOnly
    }

    public class MinecraftLanguageCommunicator
    {
        private static readonly JsonSerializerOptions DeserializeOptions = new() { PropertyNameCaseInsensitive = true };

        /// <summary>连不上管道就等这么久。没超时的话服务器没起时 Init 会永久挂起（骨架屏不消失）。</summary>
        public static TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>单次请求的读写预算：服务器中途死掉时不会把 UI 线程挂住。</summary>
        public static TimeSpan IoTimeout { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>同时在途的请求数（也是最多保活的管道连接数）：服务器是 CPU 密集解析，并发开太高只会互相抢核。</summary>
        public static int MaxConcurrentRequests { get; } = Math.Clamp(Environment.ProcessorCount, 4, 8);
        private static readonly SemaphoreSlim ConcurrencyGate = new(MaxConcurrentRequests);
        // 复用空闲连接：省掉每个文档重新建一条命名管道的开销。每条连接同一时刻只属于一个请求
        private static readonly ConcurrentBag<NamedPipeClientStream> IdlePipes = [];

        #region Method
        public static async Task<MCDocumentFile?> AnalysisMCDocumentFileOrContent(
            string filePathOrContent,
            string baseDocumentPath,
            CancellationToken cancellationToken = default,
            MinecraftLanguageDocumentMode mode = MinecraftLanguageDocumentMode.Full)
            => (await AnalysisMCDocumentFileOrContentWithRaw(filePathOrContent, baseDocumentPath, cancellationToken, mode)).File;

        /// <summary>
        /// 同上，但把服务器**原始 JSON** 一起交出去（存档 / 调试用）。没有响应时 Raw 为 null。
        /// </summary>
        public static async Task<(MCDocumentFile File, string Raw)> AnalysisMCDocumentFileOrContentWithRaw(
            string filePathOrContent,
            string baseDocumentPath,
            CancellationToken cancellationToken = default,
            MinecraftLanguageDocumentMode mode = MinecraftLanguageDocumentMode.Full)
        {
            try
            {
                return await SendAsync(filePathOrContent, baseDocumentPath, mode, cancellationToken);
            }
            catch (Exception error) when (error is IOException or TimeoutException && !cancellationToken.IsCancellationRequested)
            {
                // 服务器可能没起 / 刚崩：拉一次再重试。二次失败交给调用方记账。
                MinecraftLanguageServerStatus status = MinecraftLanguageServerHost.Shared.EnsureRunning();
                if (!status.IsRunning)
                {
                    throw new MinecraftLanguageServerException(status.Reason, error);
                }

                return await SendAsync(filePathOrContent, baseDocumentPath, mode, cancellationToken);
            }
        }

        private static async Task<(MCDocumentFile File, string Raw)> SendAsync(
            string filePathOrContent,
            string baseDocumentPath,
            MinecraftLanguageDocumentMode mode,
            CancellationToken cancellationToken)
        {
            if (filePathOrContent is null)
            {
                throw new ArgumentNullException(nameof(filePathOrContent));
            }

            if (baseDocumentPath is null || baseDocumentPath.Contains('+') || filePathOrContent.Contains('+'))
            {
                // 服务端按第一个 '+' 切帧，路径里带 '+' 会被静默截断，这里直接拒绝
                throw new ArgumentException("文档路径里不能出现 '+'（会破坏管道帧格式）", nameof(baseDocumentPath));
            }

            string frame = baseDocumentPath + '+' + filePathOrContent;
            if (mode == MinecraftLanguageDocumentMode.IndexOnly)
            {
                // 服务器把第一行当模式前缀；不带前缀的帧（含所有旧客户端）一律按完整模式处理
                frame = "index\n" + frame;
            }
            byte[] contentBytes = Encoding.UTF8.GetBytes(frame);
            byte[] lengthBytes = BitConverter.GetBytes(contentBytes.Length);
            // 池里取来的连接可能因服务器重启而过期：第一次 IO 失败就丢掉它、换一条新连接重发一次
            // （同一文档重发是幂等的）。新连接也失败则把异常交给上层 EnsureRunning + 重试。
            for (int attempt = 0; ; attempt++)
            {
                await ConcurrencyGate.WaitAsync(cancellationToken);
                NamedPipeClientStream? pipe = null;
                bool reused = false;
                try
                {
                    if (attempt == 0 && IdlePipes.TryTake(out NamedPipeClientStream? idle))
                    {
                        pipe = idle;
                        reused = true;
                        if (!pipe.IsConnected)
                        {
                            pipe.Dispose();
                            pipe = null;
                            reused = false;
                        }
                    }
                    pipe ??= await ConnectAsync(cancellationToken);
                    var result = await ExchangeAsync(pipe, lengthBytes, contentBytes, cancellationToken);
                    // 完好归还池里，留给下一个请求复用
                    IdlePipes.Add(pipe);
                    pipe = null;
                    return result;
                }
                catch (Exception error) when (reused && pipe is not null && attempt == 0 && error is IOException && !cancellationToken.IsCancellationRequested)
                {
                    pipe.Dispose();
                    pipe = null;
                    if (!MinecraftLanguageServerHost.Shared.IsDocumentPipeListening())
                    {
                        // 服务器进程没了，池里的连接全部作废：交给上层 EnsureRunning 重启服务器后再试
                        throw;
                    }
                    // 服务器还在听，只是这条连接过期了：下一轮强制新建连接
                }
                finally
                {
                    pipe?.Dispose();
                    ConcurrencyGate.Release();
                }
            }
        }

        private static async Task<NamedPipeClientStream> ConnectAsync(CancellationToken cancellationToken)
        {
            NamedPipeClientStream pipe = new(".", MinecraftLanguageServerHost.DocumentPipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            using CancellationTokenSource connectSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectSource.CancelAfter(ConnectTimeout);
            try
            {
                await pipe.ConnectAsync(connectSource.Token);
                return pipe;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                pipe.Dispose();
                throw new TimeoutException("连接语言服务器超时（" + (int)ConnectTimeout.TotalSeconds + " 秒）");
            }
            catch
            {
                pipe.Dispose();
                throw;
            }
        }

        private static async Task<(MCDocumentFile File, string Raw)> ExchangeAsync(
            NamedPipeClientStream pipe,
            byte[] lengthBytes,
            byte[] contentBytes,
            CancellationToken cancellationToken)
        {
            using CancellationTokenSource ioSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            ioSource.CancelAfter(IoTimeout);
            try
            {
                await pipe.WriteAsync(lengthBytes, ioSource.Token);
                await pipe.WriteAsync(contentBytes, ioSource.Token);
                await pipe.FlushAsync(ioSource.Token);

                byte[] lenBuf = new byte[4];
                await pipe.ReadExactlyAsync(lenBuf, ioSource.Token);
                int resultLength = BitConverter.ToInt32(lenBuf, 0);
                if (resultLength <= 0)
                {
                    throw new MinecraftLanguageServerException("语言服务器返回了空响应");
                }

                byte[] resultArray = new byte[resultLength];
                await pipe.ReadExactlyAsync(resultArray, ioSource.Token);

                string json = Encoding.UTF8.GetString(resultArray);
                return (JsonSerializer.Deserialize<MCDocumentFile>(json, DeserializeOptions), json);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("语言服务器响应超时（" + (int)IoTimeout.TotalSeconds + " 秒）");
            }
        }
        #endregion
    }
}
