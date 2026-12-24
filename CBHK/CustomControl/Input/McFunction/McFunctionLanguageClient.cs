using CBHK.Domain.DataContext;
using MinecraftLanguageServer.Completion;
using MinecraftLanguageServer.Service;
using System;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>
    /// 通过本机命名管道向语言服务器按帧请求补全分析；复用统一宿主启动 LS，失败时短暂冷却并返回 null。
    /// </summary>
    public sealed class McFunctionLanguageClient : IMcFunctionCompletionSource
    {
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan FailureCooldown = TimeSpan.FromSeconds(5);
        private readonly object gate = new();
        private DateTime cooldownUntilUtc = DateTime.MinValue;

        public async Task<McFunctionCompletionResponse> RequestAsync(string prefix, string version, CancellationToken cancellationToken)
        {
            lock (gate)
            {
                if (DateTime.UtcNow < cooldownUntilUtc)
                {
                    return null;
                }
            }
            try
            {
                MinecraftLanguageServerStatus status = await Task.Run(() => MinecraftLanguageServerHost.Shared.EnsureRunning(), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (!status.IsRunning)
                {
                    MarkFailure();
                    return null;
                }

                using (NamedPipeClientStream pipe = new(".", MinecraftLanguageServerHost.FunctionPipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
                using (CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeoutSource.CancelAfter(RequestTimeout);
                    await pipe.ConnectAsync(timeoutSource.Token);
                    McFunctionCompletionRequest request = new()
                    {
                        Prefix = prefix ?? string.Empty,
                        Version = string.IsNullOrWhiteSpace(version) ? null : version
                    };
                    byte[] payload = JsonSerializer.SerializeToUtf8Bytes(request, McFunctionCompletionJson.Options);
                    await FramedPipeIO.WriteFrameAsync(pipe, payload, timeoutSource.Token);
                    byte[] frame = await FramedPipeIO.ReadFrameAsync(pipe, timeoutSource.Token);
                    if (frame == null)
                    {
                        MarkFailure();
                        return null;
                    }
                    McFunctionCompletionResponse response = JsonSerializer.Deserialize<McFunctionCompletionResponse>(frame, McFunctionCompletionJson.Options);
                    if (response == null)
                    {
                        MarkFailure();
                        return null;
                    }
                    lock (gate)
                    {
                        cooldownUntilUtc = DateTime.MinValue;
                    }
                    return response;
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                MarkFailure();
                return null;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                MarkFailure();
                return null;
            }
        }

        private void MarkFailure()
        {
            lock (gate)
            {
                cooldownUntilUtc = DateTime.UtcNow + FailureCooldown;
            }
        }
    }
}
