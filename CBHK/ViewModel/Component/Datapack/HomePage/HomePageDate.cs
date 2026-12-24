using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CBHK.ViewModel.Component.Datapack.HomePage
{
    internal static class HomePageDate
    {
        private const string GitHub = "https://api.github.com/repos/MCcber/CommandHelper-EfficiencyV/releases/latest";
        private const string Gitee = "https://gitee.com/api/v5/repos/honghuangtaichu/CommandHelper-EfficiencyV/releases/latest";
        private static readonly Lazy<HttpClient> Client = new(CreateClient);

        internal static string GetLocalDate()
        {
            string path = Path.Combine(AppContext.BaseDirectory, "CBHK.exe");
            try
            {
                if (File.Exists(path))
                {
                    return $"{File.GetCreationTime(path):yyyy年M月d日 HH:mm}  ·  CBHK.exe 创建时间";
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning("读取 CBHK.exe 创建时间失败：{0}", error.Message);
            }
            return "CBHK.exe 创建时间不可用";
        }

        private sealed record Release(DateTimeOffset? PublishedAt, DateTimeOffset? CreatedAt, bool Draft, bool Prerelease);
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
        };

        private static HttpClient CreateClient()
        {
            HttpClientHandler handler = new()
            {
                UseProxy = true,
                Proxy = WebRequest.GetSystemWebProxy()
            };
            HttpClient client = new(handler)
            {
                Timeout = TimeSpan.FromSeconds(5),
                MaxResponseContentBufferSize = 1024 * 1024
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("CBHK");
            return client;
        }

        internal static async Task<string> GetRemoteDateAsync(CancellationToken token)
        {
            try
            {
                if (!token.IsCancellationRequested && NetworkInterface.GetIsNetworkAvailable())
                {
                    return await ReadLatestReleaseAsync(Client.Value, token).ConfigureAwait(false);
                }
            }
            catch (Exception error) when (error is WebException or System.ComponentModel.Win32Exception)
            {
                System.Diagnostics.Trace.TraceInformation("网络或代理不可用：{0}", error.Message);
            }
            return null;
        }

        internal static async Task<string> ReadLatestReleaseAsync(HttpClient client, CancellationToken token)
        {
            foreach ((string source, string url) in new[] { ("GitHub", GitHub), ("Gitee", Gitee) })
            {
                if (token.IsCancellationRequested)
                {
                    break;
                }
                try
                {
                    byte[] response = await client.GetByteArrayAsync(url, token).ConfigureAwait(false);
                    Release release = JsonSerializer.Deserialize<Release>(response, JsonOptions);
                    if (release is not { Draft: false, Prerelease: false })
                    {
                        continue;
                    }
                    // Gitee 的 Release 仅提供 created_at，GitHub 则需区分创建和发布的时间。
                    DateTimeOffset? published = release.PublishedAt ?? (url == Gitee ? release.CreatedAt : null);
                    if (published.HasValue)
                    {
                        return $"{published.Value.LocalDateTime:yyyy年M月d日 HH:mm}  ·  最新版本发布（{source}）";
                    }
                }
                catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
                {
                    System.Diagnostics.Trace.TraceInformation("读取 {0} 最新版本发布日期失败：{1}", source, error.Message);
                }
            }
            return null;
        }
    }
}
