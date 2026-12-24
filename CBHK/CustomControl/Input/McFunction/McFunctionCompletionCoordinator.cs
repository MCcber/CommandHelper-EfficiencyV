using MinecraftLanguageServer.Completion;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>
    /// 一次补全请求的编排：决定是否需要语言服务器，随后把分析结果、全量事实与目录快照交给纯解析器。
    /// </summary>
    public sealed class McFunctionCompletionCoordinator
    {
        private readonly IMcFunctionCompletionSource completionSource;
        private readonly string version;
        private readonly McFunctionDocumentFactsScanner factsScanner = new();
        private readonly McFunctionCompletionResolver resolver = new();
        private static readonly Regex CompletedMacroRegex = new(@"\$\([^()\s]+\)", RegexOptions.Compiled);

        public McFunctionCompletionCoordinator(IMcFunctionCompletionSource completionSource, string version = null)
        {
            this.completionSource = completionSource;
            this.version = version;
        }

        public async Task<McFunctionCompletionResult> AnalyzeAsync(
            McFunctionDocumentSnapshot snapshot,
            McFunctionCompletionCatalog catalog,
            CancellationToken cancellationToken)
        {
            if (snapshot == null)
            {
                return new McFunctionCompletionResult();
            }
            McFunctionCompletionResponse response = null;
            bool needsLanguageServer = !snapshot.IsCommentLine
                && !McFunctionCompletionResolver.IsMacroContext(snapshot)
                && completionSource != null;
            if (needsLanguageServer)
            {
                string analysisPrefix = BuildAnalysisPrefix(snapshot);
                response = await completionSource.RequestAsync(analysisPrefix, version, cancellationToken);
                response = await RetryWithoutTypingTokenAsync(snapshot, analysisPrefix, response, cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            McFunctionDocumentFacts facts = await Task.Run(() => factsScanner.Scan(snapshot.Text), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return resolver.Resolve(snapshot, facts, response, catalog);
        }

        private async Task<McFunctionCompletionResponse> RetryWithoutTypingTokenAsync(
            McFunctionDocumentSnapshot snapshot,
            string analysisPrefix,
            McFunctionCompletionResponse response,
            CancellationToken cancellationToken)
        {
            if (response == null)
            {
                return response;
            }
            bool retryComplete = response.Status == McFunctionCompletionStatus.Complete;
            bool retryTokenless = response.Status == McFunctionCompletionStatus.Incomplete && HasNoExpectedToken(response);
            if (!retryComplete && !retryTokenless)
            {
                return response;
            }
            string typing = snapshot.TypingContent ?? string.Empty;
            if (typing.Length == 0 || string.IsNullOrEmpty(analysisPrefix) || !analysisPrefix.EndsWith(typing, StringComparison.Ordinal))
            {
                return response;
            }
            string basePrefix = analysisPrefix.Substring(0, analysisPrefix.Length - typing.Length);
            if (basePrefix == analysisPrefix)
            {
                return response;
            }
            McFunctionCompletionResponse retried = await completionSource.RequestAsync(basePrefix, version, cancellationToken);
            if (retried == null)
            {
                return response;
            }
            if (retryComplete)
            {
                return retried.Status == McFunctionCompletionStatus.Incomplete ? retried : response;
            }
            return HasCompletionContent(retried) ? retried : response;
        }

        private static bool HasNoExpectedToken(McFunctionCompletionResponse response)
        {
            if (response.Selector != null || response.Coordinate != null)
            {
                return false;
            }
            if (response.ExpectedTokens == null)
            {
                return true;
            }
            foreach (McFunctionExpectedToken token in response.ExpectedTokens)
            {
                if (token == null)
                {
                    continue;
                }
                if (token.Kind == McFunctionExpectedTokenKind.Eof)
                {
                    continue;
                }
                if (token.Kind == McFunctionExpectedTokenKind.Symbol && IsPlaceholderSymbol(token.Symbol))
                {
                    continue;
                }
                return false;
            }
            return true;
        }

        private static bool HasCompletionContent(McFunctionCompletionResponse response)
        {
            if (response.Selector != null || response.Coordinate != null)
            {
                return true;
            }
            if (response.ExpectedTokens == null)
            {
                return false;
            }
            foreach (McFunctionExpectedToken token in response.ExpectedTokens)
            {
                if (token == null || token.Kind == McFunctionExpectedTokenKind.Eof)
                {
                    continue;
                }
                if (token.Kind == McFunctionExpectedTokenKind.Symbol && IsPlaceholderSymbol(token.Symbol))
                {
                    continue;
                }
                return true;
            }
            return false;
        }

        private static bool IsPlaceholderSymbol(string symbol)
        {
            return string.IsNullOrEmpty(symbol)
                || string.Equals(symbol, "WS", StringComparison.OrdinalIgnoreCase)
                || string.Equals(symbol, "Unknown", StringComparison.OrdinalIgnoreCase)
                || string.Equals(symbol, "EOF", StringComparison.OrdinalIgnoreCase);
        }

        private static string BuildAnalysisPrefix(McFunctionDocumentSnapshot snapshot)
        {
            string prefix = snapshot.Prefix ?? string.Empty;
            if (snapshot.IsMacroLine && prefix.StartsWith("$", StringComparison.Ordinal))
            {
                prefix = prefix.Substring(1);
            }
            if (prefix.IndexOf("$(", StringComparison.Ordinal) >= 0)
            {
                prefix = CompletedMacroRegex.Replace(prefix, "macro");
            }
            return prefix;
        }
    }
}
