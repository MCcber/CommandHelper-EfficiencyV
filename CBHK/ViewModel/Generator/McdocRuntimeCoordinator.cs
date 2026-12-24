using CBHK.Model.Constant;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace CBHK.ViewModel.Generator
{
    /// <summary>只取消本会话的等待，不能取消其他窗口共享的索引构建。</summary>
    internal sealed class McdocRuntimeCoordinator
    {
        private CancellationTokenSource pending;

        internal static bool IsUsable(Resource resource) =>
            resource?.IndexStatus is McdocIndexStatus.Completed or McdocIndexStatus.Partial;

        public void Cancel()
        {
            pending?.Cancel();
            pending?.Dispose();
            pending = null;
        }

        public void Observe(Task completion, Action refresh, Action<Exception> failed)
        {
            if (pending != null) return;
            pending = new CancellationTokenSource();
            _ = WaitForIndexAsync(completion, Dispatcher.CurrentDispatcher, pending.Token, refresh, failed);
        }

        private async Task WaitForIndexAsync(Task completion, Dispatcher dispatcher, CancellationToken token,
            Action refresh, Action<Exception> failed)
        {
            try
            {
                await completion.WaitAsync(token).ConfigureAwait(false);
                await dispatcher.InvokeAsync(() =>
                {
                    if (token.IsCancellationRequested) return;
                    pending.Dispose();
                    pending = null;
                    try { refresh(); }
                    catch (Exception error) { failed(error); }
                }, DispatcherPriority.Background, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested || dispatcher.HasShutdownStarted) { }
        }
    }
}
