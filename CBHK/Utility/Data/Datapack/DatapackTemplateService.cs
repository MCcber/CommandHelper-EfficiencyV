using CBHK.Model.Datapack;
using CBHK.Utility.Common;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CBHK.Utility.Data.Datapack
{
    /// <summary>
    /// 数据包模板来源：读取本地 Template 目录（.sln 描述 JSON + 同名文件夹），
    /// 以及从 Modrinth、CurseForge、Smithed、GitHub 搜索并下载模板包。
    /// </summary>
    public class DatapackTemplateService
    {
        private const string UserAgent = "CommandHelper-EfficiencyV/26.4";
        private const string ModrinthApi = "https://api.modrinth.com/v2";
        private const string SmithedApi = "https://api.smithed.dev/v2";
        private const string GitHubApi = "https://api.github.com";
        private const string CurseForgeApi = "https://api.curseforge.com/v1";
        private const int MaxIconBytes = 5 * 1024 * 1024;

        private static readonly HttpClient Client = CreateClient();
        private readonly ConcurrentDictionary<string, string> smithedIconUrls = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, byte[]> iconCache = new(StringComparer.OrdinalIgnoreCase);

        public string TemplateFolder { get; } = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resource", "Configs", "Datapack", "Data", "Template");

        private static HttpClient CreateClient()
        {
            HttpClient client = new()
            {
                Timeout = TimeSpan.FromSeconds(60)
            };
            return client;
        }

        /// <summary>按平台读取模板列表；网络或解析错误以异常上抛，由页面显示在状态区。</summary>
        public async Task<List<DatapackTemplateDescriptor>> BrowseAsync(DatapackTemplatePlatform platform, string minecraftVersion, string query, CancellationToken cancellationToken)
        {
            string version = minecraftVersion?.Trim() ?? "";
            string keyword = query?.Trim() ?? "";
            switch (platform)
            {
                case DatapackTemplatePlatform.Local:
                    return ReadLocalTemplates();
                case DatapackTemplatePlatform.Modrinth:
                    return await BrowseModrinthAsync(version, keyword, cancellationToken).ConfigureAwait(false);
                case DatapackTemplatePlatform.CurseForge:
                    return await BrowseCurseForgeAsync(version, keyword, cancellationToken).ConfigureAwait(false);
                case DatapackTemplatePlatform.Smithed:
                    return await BrowseSmithedAsync(keyword, cancellationToken).ConfigureAwait(false);
                case DatapackTemplatePlatform.GitHub:
                    return await BrowseGitHubAsync(keyword, cancellationToken).ConfigureAwait(false);
                default:
                    throw new NotSupportedException("不支持的模板平台：" + platform);
            }
        }

        /// <summary>下载远程模板并解压到缓存目录，写出 Setup 页可用的本地 .sln 描述文件；本地模板直接返回原路径。</summary>
        public async Task<string> DownloadAsync(DatapackTemplateDescriptor descriptor, string minecraftVersion, string cacheDirectory, CancellationToken cancellationToken)
        {
            if (descriptor is null)
            {
                throw new ArgumentNullException(nameof(descriptor));
            }
            if (descriptor.Platform == DatapackTemplatePlatform.Local)
            {
                return descriptor.Uid;
            }
            if (string.IsNullOrWhiteSpace(descriptor.ProjectId))
            {
                throw new InvalidOperationException("模板缺少项目标识，无法下载。");
            }

            string version = minecraftVersion?.Trim() ?? "";
            string downloadUrl = await ResolveDownloadUrlAsync(descriptor, version, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(cacheDirectory);
            string baseName = BuildCacheName(descriptor);
            string finalFolder = Path.Combine(cacheDirectory, baseName);
            string templatePath = Path.Combine(cacheDirectory, baseName + ".sln");
            string stagingFolder = Path.Combine(cacheDirectory, ".staging_" + Guid.NewGuid().ToString("N"));
            string zipPath = Path.Combine(Path.GetTempPath(), "CBHK-" + Guid.NewGuid().ToString("N") + ".zip");
            bool cacheTouched = false;
            try
            {
                await DownloadZipAsync(downloadUrl, descriptor, zipPath, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(stagingFolder);
                int extractedCount = ExtractZip(zipPath, stagingFolder);
                if (extractedCount == 0)
                {
                    throw new InvalidDataException("模板压缩包为空。");
                }
                cancellationToken.ThrowIfCancellationRequested();
                cacheTouched = true;
                if (Directory.Exists(finalFolder))
                {
                    Directory.Delete(finalFolder, true);
                }
                Directory.Move(stagingFolder, finalFolder);
                cancellationToken.ThrowIfCancellationRequested();

                string packFormat = DatapackMinecraftVersions.GetPackFormat(version);
                JObject metadata = new()
                {
                    ["Datapacks"] = new JArray(),
                    ["Description"] = descriptor.Description ?? "",
                    ["Developer"] = descriptor.Developer ?? "",
                    ["Name"] = string.IsNullOrWhiteSpace(descriptor.Name) ? baseName : descriptor.Name,
                    ["SolutionVersion"] = string.IsNullOrWhiteSpace(descriptor.SolutionVersion) ? "v1.0" : descriptor.SolutionVersion,
                    ["Version"] = string.IsNullOrWhiteSpace(packFormat) ? descriptor.Version ?? "" : packFormat,
                    ["Type"] = string.IsNullOrWhiteSpace(descriptor.Type)
                        ? DatapackTemplateCategoryResolver.FallbackCategory
                        : descriptor.Type
                };
                File.WriteAllText(templatePath, metadata.ToString(Formatting.None), new UTF8Encoding(false));
                cancellationToken.ThrowIfCancellationRequested();
                return templatePath;
            }
            catch
            {
                // 下载被取消或失败时，清理已经就位或写过一半的缓存，避免留下半成品。
                if (cacheTouched)
                {
                    TryDeleteDirectory(finalFolder);
                    TryDeleteFile(templatePath);
                }
                throw;
            }
            finally
            {
                TryDeleteDirectory(stagingFolder);
                TryDeleteFile(zipPath);
            }
        }

        /// <summary>删除指定远程模板的本地下载缓存（解压目录与 .sln 描述文件）。</summary>
        public void DeleteCachedTemplate(DatapackTemplateDescriptor descriptor)
        {
            if (descriptor is null || descriptor.Platform == DatapackTemplatePlatform.Local)
            {
                return;
            }
            string baseName = BuildCacheName(descriptor);
            TryDeleteFile(Path.Combine(TemplateFolder, baseName + ".sln"));
            TryDeleteDirectory(Path.Combine(TemplateFolder, baseName));
        }

        /// <summary>读取远程模板自身的图标。Smithed 列表不含图标，需按需读取项目详情中的 display.icon；无图标或读取失败返回 null。</summary>
        public async Task<byte[]> GetIconAsync(DatapackTemplateDescriptor descriptor, CancellationToken cancellationToken)
        {
            if (descriptor is null || descriptor.Platform == DatapackTemplatePlatform.Local)
            {
                return null;
            }
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            CancellationToken iconToken = timeout.Token;
            string iconUrl = descriptor.IconUrl;
            if (string.IsNullOrWhiteSpace(iconUrl) && descriptor.Platform == DatapackTemplatePlatform.Smithed && !string.IsNullOrWhiteSpace(descriptor.ProjectId))
            {
                if (!smithedIconUrls.TryGetValue(descriptor.ProjectId, out iconUrl))
                {
                    using HttpRequestMessage detailRequest = new(HttpMethod.Get, SmithedApi + "/packs/" + Uri.EscapeDataString(descriptor.ProjectId));
                    ApplyStandardHeaders(detailRequest);
                    string detailBody = await ReadStringAsync(detailRequest, iconToken).ConfigureAwait(false);
                    JObject pack = JObject.Parse(detailBody);
                    iconUrl = pack.SelectToken("display.icon")?.Value<string>();
                    if (!string.IsNullOrWhiteSpace(iconUrl))
                    {
                        smithedIconUrls[descriptor.ProjectId] = iconUrl;
                    }
                }
                descriptor.IconUrl = iconUrl ?? "";
            }
            if (string.IsNullOrWhiteSpace(iconUrl) || !Uri.TryCreate(iconUrl.Trim(), UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return null;
            }
            string cacheKey = iconUrl.Trim();
            if (iconCache.TryGetValue(cacheKey, out byte[] cachedIcon))
            {
                return cachedIcon;
            }
            // Smithed 的图标多托管在 raw.githubusercontent.com / github.com blob 地址，这些地址在部分网络不可达；
            // 优先通过 api.github.com 的 contents 接口读取同一文件的 base64 内容，失败时再直接下载原始地址。
            byte[] data = null;
            if (TryBuildGitHubContentsUrl(uri, out string contentsUrl))
            {
                data = await TryGetGitHubContentsAsync(contentsUrl, iconToken).ConfigureAwait(false);
            }
            if (data == null)
            {
                using HttpRequestMessage request = new(HttpMethod.Get, uri);
                request.Headers.UserAgent.ParseAdd(UserAgent);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("image/*"));
                using HttpResponseMessage response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, iconToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }
                long? length = response.Content.Headers.ContentLength;
                if (length.HasValue && length.Value > MaxIconBytes)
                {
                    return null;
                }
                data = await response.Content.ReadAsByteArrayAsync(iconToken).ConfigureAwait(false);
            }
            if (data.Length == 0 || data.Length > MaxIconBytes)
            {
                return null;
            }
            iconCache[cacheKey] = data;
            return data;
        }

        private static async Task<byte[]> TryGetGitHubContentsAsync(string contentsUrl, CancellationToken cancellationToken)
        {
            try
            {
                using HttpRequestMessage request = new(HttpMethod.Get, contentsUrl);
                ApplyStandardHeaders(request);
                ApplyGitHubHeaders(request);
                string body = await ReadStringAsync(request, cancellationToken).ConfigureAwait(false);
                JObject file = JObject.Parse(body);
                string encoding = file.Value<string>("encoding");
                string content = file.Value<string>("content");
                if (!string.Equals(encoding, "base64", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(content))
                {
                    return null;
                }
                byte[] data = Convert.FromBase64String(content);
                return data.Length == 0 || data.Length > MaxIconBytes ? null : data;
            }
            catch (Exception error) when (error is HttpRequestException or JsonException or FormatException or IOException)
            {
                Trace.TraceInformation("通过 GitHub API 读取图标失败 {0}：{1}", contentsUrl, error.Message);
                return null;
            }
        }

        private static bool TryBuildGitHubContentsUrl(Uri uri, out string contentsUrl)
        {
            contentsUrl = null;
            bool isRawHost = string.Equals(uri.Host, "raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase);
            bool isGitHubHost = string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(uri.Host, "www.github.com", StringComparison.OrdinalIgnoreCase);
            if (!isRawHost && !isGitHubHost)
            {
                return false;
            }
            string[] segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 4)
            {
                return false;
            }
            string owner = Uri.UnescapeDataString(segments[0]);
            string repo = Uri.UnescapeDataString(segments[1]);
            string refName;
            int pathIndex;
            if (isRawHost)
            {
                if (segments.Length >= 6 && segments[2] == "refs" && segments[3] == "heads")
                {
                    refName = Uri.UnescapeDataString(segments[4]);
                    pathIndex = 5;
                }
                else
                {
                    refName = Uri.UnescapeDataString(segments[2]);
                    pathIndex = 3;
                }
            }
            else
            {
                if (segments.Length < 5 || (segments[2] != "blob" && segments[2] != "raw"))
                {
                    return false;
                }
                refName = Uri.UnescapeDataString(segments[3]);
                pathIndex = 4;
            }
            if (string.IsNullOrWhiteSpace(refName) || pathIndex >= segments.Length)
            {
                return false;
            }
            string path = string.Join("/", segments.Skip(pathIndex).Select(segment => Uri.EscapeDataString(Uri.UnescapeDataString(segment))));
            contentsUrl = GitHubApi + "/repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(repo) + "/contents/" + path + "?ref=" + Uri.EscapeDataString(refName);
            return true;
        }

        private List<DatapackTemplateDescriptor> ReadLocalTemplates()
        {
            List<DatapackTemplateDescriptor> result = [];
            if (!Directory.Exists(TemplateFolder))
            {
                return result;
            }

            string[] files = Directory.GetFiles(TemplateFolder, "*.sln");
            // 远程模板下载后也会在 Template 目录写出 Remote_*.sln 描述文件，它们只供下载后的 Setup 使用，不属于本地模板。
            files = files
                .Where(path => !Path.GetFileName(path).StartsWith("Remote_", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            Array.Sort(files, new SolutionNameComparer());
            foreach (string path in files)
            {
                try
                {
                    JObject data = JObject.Parse(File.ReadAllText(path));
                    string type = data.Value<string>("Type") ?? "";
                    string iconPath = Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + ".png");
                    DatapackTemplateDescriptor descriptor = new()
                    {
                        Platform = DatapackTemplatePlatform.Local,
                        IsRemote = false,
                        Uid = path,
                        Name = data.Value<string>("Name") ?? Path.GetFileNameWithoutExtension(path),
                        Description = data.Value<string>("Description") ?? "",
                        Developer = data.Value<string>("Developer") ?? "",
                        Version = data.Value<string>("Version") ?? "",
                        SolutionVersion = data.Value<string>("SolutionVersion") ?? "",
                        Type = type,
                        Tags = SplitTags(type),
                        IconPath = File.Exists(iconPath) ? iconPath : null
                    };
                    result.Add(descriptor);
                }
                catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
                {
                    Trace.TraceWarning("读取本地模板描述失败 {0}：{1}", path, error.Message);
                }
            }
            return result;
        }

        private async Task<List<DatapackTemplateDescriptor>> BrowseModrinthAsync(string minecraftVersion, string keyword, CancellationToken cancellationToken)
        {
            StringBuilder url = new(ModrinthApi + "/search?limit=20&facets=");
            url.Append(Uri.EscapeDataString("[[\"project_type:datapack\"]]"));
            if (keyword.Length > 0)
            {
                url.Append("&query=").Append(Uri.EscapeDataString(keyword));
            }

            using HttpRequestMessage request = new(HttpMethod.Get, url.ToString());
            ApplyStandardHeaders(request);
            string body = await ReadStringAsync(request, cancellationToken).ConfigureAwait(false);
            JObject root = JObject.Parse(body);
            JArray hits = root["hits"] as JArray ?? [];
            List<DatapackTemplateDescriptor> result = [];
            foreach (JToken token in hits)
            {
                if (token is not JObject hit)
                {
                    continue;
                }
                string projectId = hit.Value<string>("project_id") ?? "";
                if (projectId.Length == 0)
                {
                    continue;
                }
                if (minecraftVersion.Length > 0 && !ContainsString(hit["versions"] as JArray, minecraftVersion))
                {
                    continue;
                }

                List<string> rawCategories = [];
                if (hit["categories"] is JArray categories)
                {
                    foreach (JToken category in categories)
                    {
                        rawCategories.Add(category.Value<string>());
                    }
                }
                List<string> tags = [.. DatapackTemplateCategoryResolver.ResolveModrinth(rawCategories)];
                result.Add(new DatapackTemplateDescriptor
                {
                    Platform = DatapackTemplatePlatform.Modrinth,
                    IsRemote = true,
                    Uid = "modrinth:" + projectId,
                    ProjectId = projectId,
                    Name = hit.Value<string>("title") ?? projectId,
                    Description = hit.Value<string>("description") ?? "",
                    Developer = hit.Value<string>("author") ?? "",
                    Type = tags[0],
                    Tags = tags,
                    IconUrl = hit.Value<string>("icon_url") ?? ""
                });
            }
            return result;
        }

        private async Task<string> ResolveModrinthDownloadUrlAsync(DatapackTemplateDescriptor descriptor, string minecraftVersion, CancellationToken cancellationToken)
        {
            string url = ModrinthApi + "/project/" + Uri.EscapeDataString(descriptor.ProjectId) + "/version?loaders=" + Uri.EscapeDataString("[\"datapack\"]");
            if (minecraftVersion.Length > 0)
            {
                url += "&game_versions=" + Uri.EscapeDataString("[\"" + minecraftVersion + "\"]");
            }
            using HttpRequestMessage request = new(HttpMethod.Get, url);
            ApplyStandardHeaders(request);
            string body = await ReadStringAsync(request, cancellationToken).ConfigureAwait(false);
            JArray versions = JArray.Parse(body);
            foreach (JToken token in versions)
            {
                if (token is not JObject version)
                {
                    continue;
                }
                JArray loaders = version["loaders"] as JArray;
                if (loaders is { Count: > 0 } && !ContainsString(loaders, "datapack"))
                {
                    continue;
                }
                JObject selectedFile = null;
                if (version["files"] is JArray files)
                {
                    foreach (JToken fileToken in files)
                    {
                        if (fileToken is not JObject file)
                        {
                            continue;
                        }
                        string fileName = file.Value<string>("filename") ?? "";
                        if (!fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        if (file.Value<bool?>("primary") == true)
                        {
                            selectedFile = file;
                            break;
                        }
                        selectedFile ??= file;
                    }
                }
                string downloadUrl = selectedFile?.Value<string>("url");
                if (!string.IsNullOrWhiteSpace(downloadUrl))
                {
                    return downloadUrl;
                }
            }
            throw new InvalidOperationException(minecraftVersion.Length > 0
                ? "Modrinth 项目 " + descriptor.Name + " 没有适用于 Minecraft " + minecraftVersion + " 的数据包版本。"
                : "Modrinth 项目 " + descriptor.Name + " 没有可下载的数据包 zip 文件。");
        }

        private async Task<List<DatapackTemplateDescriptor>> BrowseCurseForgeAsync(string minecraftVersion, string keyword, CancellationToken cancellationToken)
        {
            string apiKey = GetCurseForgeApiKey();
            StringBuilder url = new(CurseForgeApi + "/mods/search?gameId=432&classId=6945&pageSize=20&sortField=2&sortOrder=desc");
            if (minecraftVersion.Length > 0)
            {
                url.Append("&gameVersion=").Append(Uri.EscapeDataString(minecraftVersion));
            }
            if (keyword.Length > 0)
            {
                url.Append("&searchFilter=").Append(Uri.EscapeDataString(keyword));
            }

            using HttpRequestMessage request = new(HttpMethod.Get, url.ToString());
            ApplyStandardHeaders(request);
            request.Headers.TryAddWithoutValidation("x-api-key", apiKey);
            string body = await ReadStringAsync(request, cancellationToken).ConfigureAwait(false);
            JObject root = JObject.Parse(body);
            JArray mods = root["data"] as JArray ?? [];
            List<DatapackTemplateDescriptor> result = [];
            foreach (JToken token in mods)
            {
                if (token is not JObject mod)
                {
                    continue;
                }
                string projectId = mod["id"]?.ToString() ?? "";
                if (projectId.Length == 0)
                {
                    continue;
                }
                List<string> rawCategories = [];
                if (mod["categories"] is JArray categories)
                {
                    foreach (JToken category in categories)
                    {
                        rawCategories.Add(category.Value<string>("name"));
                    }
                }
                List<string> tags = [.. DatapackTemplateCategoryResolver.ResolveCurseForge(rawCategories)];
                List<string> authorNames = [];
                if (mod["authors"] is JArray authors)
                {
                    foreach (JToken author in authors)
                    {
                        AddDistinctTag(authorNames, author.Value<string>("name"));
                    }
                }
                string logoUrl = mod.SelectToken("logo.thumbnailUrl")?.Value<string>();
                if (string.IsNullOrWhiteSpace(logoUrl))
                {
                    logoUrl = mod.SelectToken("logo.url")?.Value<string>();
                }
                result.Add(new DatapackTemplateDescriptor
                {
                    Platform = DatapackTemplatePlatform.CurseForge,
                    IsRemote = true,
                    Uid = "curseforge:" + projectId,
                    ProjectId = projectId,
                    Name = mod.Value<string>("name") ?? projectId,
                    Description = mod.Value<string>("summary") ?? "",
                    Developer = string.Join("、", authorNames.Take(3)),
                    Type = tags[0],
                    Tags = tags,
                    IconUrl = logoUrl ?? ""
                });
            }
            return result;
        }

        private async Task<string> ResolveCurseForgeDownloadUrlAsync(DatapackTemplateDescriptor descriptor, string minecraftVersion, CancellationToken cancellationToken)
        {
            string apiKey = GetCurseForgeApiKey();
            string url = CurseForgeApi + "/mods/" + Uri.EscapeDataString(descriptor.ProjectId) + "/files?pageSize=50";
            using HttpRequestMessage request = new(HttpMethod.Get, url);
            ApplyStandardHeaders(request);
            request.Headers.TryAddWithoutValidation("x-api-key", apiKey);
            string body = await ReadStringAsync(request, cancellationToken).ConfigureAwait(false);
            JObject root = JObject.Parse(body);
            JArray files = root["data"] as JArray ?? [];
            JObject bestFile = null;
            DateTime bestDate = DateTime.MinValue;
            foreach (JToken token in files)
            {
                if (token is not JObject file)
                {
                    continue;
                }
                if (file.Value<int?>("releaseType") != 1)
                {
                    continue;
                }
                string fileName = file.Value<string>("fileName") ?? "";
                if (!fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (minecraftVersion.Length > 0 && !ContainsString(file["gameVersions"] as JArray, minecraftVersion))
                {
                    continue;
                }
                DateTime fileDate = DateTime.MinValue;
                string dateText = file.Value<string>("fileDate");
                if (!string.IsNullOrEmpty(dateText))
                {
                    DateTime.TryParse(dateText, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out fileDate);
                }
                if (bestFile is null || fileDate >= bestDate)
                {
                    bestFile = file;
                    bestDate = fileDate;
                }
            }
            if (bestFile is null)
            {
                throw new InvalidOperationException(minecraftVersion.Length > 0
                    ? "CurseForge 项目 " + descriptor.Name + " 没有适用于 Minecraft " + minecraftVersion + " 的正式版数据包 zip 文件。"
                    : "CurseForge 项目 " + descriptor.Name + " 没有可下载的正式版数据包 zip 文件。");
            }
            string downloadUrl = bestFile.Value<string>("downloadUrl");
            if (!string.IsNullOrWhiteSpace(downloadUrl))
            {
                return downloadUrl;
            }
            string fileId = bestFile["id"]?.ToString() ?? "";
            return CurseForgeApi + "/mods/" + Uri.EscapeDataString(descriptor.ProjectId) + "/files/" + Uri.EscapeDataString(fileId) + "/download";
        }

        private async Task<List<DatapackTemplateDescriptor>> BrowseSmithedAsync(string keyword, CancellationToken cancellationToken)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, SmithedApi + "/packs?limit=20");
            ApplyStandardHeaders(request);
            string body = await ReadStringAsync(request, cancellationToken).ConfigureAwait(false);
            JArray packs = JArray.Parse(body);
            List<DatapackTemplateDescriptor> result = [];
            foreach (JToken token in packs)
            {
                if (token is not JObject pack)
                {
                    continue;
                }
                string packId = pack.Value<string>("id") ?? "";
                string displayName = pack.Value<string>("displayName") ?? packId;
                if (packId.Length == 0)
                {
                    continue;
                }
                if (keyword.Length > 0 && !displayName.Contains(keyword, StringComparison.OrdinalIgnoreCase) && !packId.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                List<string> fallbackTags = [.. DatapackTemplateCategoryResolver.ResolveSmithed(null)];
                result.Add(new DatapackTemplateDescriptor
                {
                    Platform = DatapackTemplatePlatform.Smithed,
                    IsRemote = true,
                    Uid = "smithed:" + packId,
                    ProjectId = packId,
                    Name = displayName,
                    Description = "来自 Smithed 的数据包模板",
                    Developer = "Smithed",
                    Type = fallbackTags[0],
                    Tags = fallbackTags
                });
            }
            if (result.Count == 0)
            {
                return result;
            }
            using SemaphoreSlim gate = new(6);
            List<Task> detailTasks = [];
            foreach (DatapackTemplateDescriptor descriptor in result)
            {
                detailTasks.Add(LoadSmithedDetailsAsync(descriptor, gate, cancellationToken));
            }
            await Task.WhenAll(detailTasks).ConfigureAwait(false);
            return result;
        }

        /// <summary>读取 Smithed 包详情中的分类与图标；单个包读取失败时保留“其他”分类，不影响整页浏览。</summary>
        private async Task LoadSmithedDetailsAsync(DatapackTemplateDescriptor descriptor, SemaphoreSlim gate, CancellationToken cancellationToken)
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using HttpRequestMessage request = new(HttpMethod.Get, SmithedApi + "/packs/" + Uri.EscapeDataString(descriptor.ProjectId));
                ApplyStandardHeaders(request);
                string body = await ReadStringAsync(request, cancellationToken).ConfigureAwait(false);
                JObject pack = JObject.Parse(body);
                List<string> rawCategories = [];
                if (pack["categories"] is JArray categories)
                {
                    foreach (JToken category in categories)
                    {
                        rawCategories.Add(category.Value<string>());
                    }
                }
                List<string> tags = [.. DatapackTemplateCategoryResolver.ResolveSmithed(rawCategories)];
                descriptor.Type = tags[0];
                descriptor.Tags = tags;
                string iconUrl = pack.SelectToken("display.icon")?.Value<string>();
                if (!string.IsNullOrWhiteSpace(iconUrl))
                {
                    descriptor.IconUrl = iconUrl;
                    smithedIconUrls[descriptor.ProjectId] = iconUrl;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                Trace.TraceWarning("读取 Smithed 模板 {0} 的详情失败：{1}", descriptor.ProjectId, error.Message);
            }
            finally
            {
                gate.Release();
            }
        }

        private async Task<string> ResolveSmithedDownloadUrlAsync(DatapackTemplateDescriptor descriptor, string minecraftVersion, CancellationToken cancellationToken)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, SmithedApi + "/packs/" + Uri.EscapeDataString(descriptor.ProjectId));
            ApplyStandardHeaders(request);
            string body = await ReadStringAsync(request, cancellationToken).ConfigureAwait(false);
            JObject pack = JObject.Parse(body);
            JArray versions = pack["versions"] as JArray ?? [];
            for (int index = versions.Count - 1; index >= 0; index--)
            {
                if (versions[index] is not JObject version)
                {
                    continue;
                }
                if (minecraftVersion.Length > 0 && !ContainsString(version["supports"] as JArray, minecraftVersion))
                {
                    continue;
                }
                string downloadUrl = version.SelectToken("downloads.datapack")?.Value<string>();
                if (!string.IsNullOrWhiteSpace(downloadUrl))
                {
                    return downloadUrl;
                }
            }
            throw new InvalidOperationException(minecraftVersion.Length > 0
                ? "Smithed 项目 " + descriptor.Name + " 没有适用于 Minecraft " + minecraftVersion + " 的数据包版本。"
                : "Smithed 项目 " + descriptor.Name + " 没有可下载的数据包文件。");
        }

        private async Task<List<DatapackTemplateDescriptor>> BrowseGitHubAsync(string keyword, CancellationToken cancellationToken)
        {
            string searchQuery = "topic:minecraft-datapack" + (keyword.Length > 0 ? " " + keyword : "");
            string url = GitHubApi + "/search/repositories?q=" + Uri.EscapeDataString(searchQuery) + "&sort=stars&order=desc&per_page=20";
            using HttpRequestMessage request = new(HttpMethod.Get, url);
            ApplyStandardHeaders(request);
            ApplyGitHubHeaders(request);
            string body = await ReadStringAsync(request, cancellationToken).ConfigureAwait(false);
            JObject root = JObject.Parse(body);
            JArray items = root["items"] as JArray ?? [];
            List<DatapackTemplateDescriptor> result = [];
            foreach (JToken token in items)
            {
                if (token is not JObject item)
                {
                    continue;
                }
                string fullName = item.Value<string>("full_name") ?? "";
                if (fullName.Length == 0)
                {
                    continue;
                }
                List<string> rawTopics = [];
                if (item["topics"] is JArray topics)
                {
                    foreach (JToken topic in topics)
                    {
                        rawTopics.Add(topic.Value<string>());
                    }
                }
                List<string> tags = [.. DatapackTemplateCategoryResolver.ResolveGitHub(rawTopics)];
                result.Add(new DatapackTemplateDescriptor
                {
                    Platform = DatapackTemplatePlatform.GitHub,
                    IsRemote = true,
                    Uid = "github:" + fullName,
                    ProjectId = fullName,
                    Name = item.Value<string>("name") ?? fullName,
                    Description = item.Value<string>("description") ?? "",
                    Developer = item.SelectToken("owner.login")?.Value<string>() ?? "",
                    DownloadHint = item.Value<string>("default_branch") ?? "main",
                    Type = tags[0],
                    Tags = tags,
                    IconUrl = item.SelectToken("owner.avatar_url")?.Value<string>() ?? ""
                });
            }
            return result;
        }

        private static string BuildGitHubZipballUrl(DatapackTemplateDescriptor descriptor)
        {
            string[] segments = descriptor.ProjectId.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 2)
            {
                throw new InvalidOperationException("GitHub 项目标识无效：" + descriptor.ProjectId);
            }
            string repositoryPath = Uri.EscapeDataString(segments[0]) + "/" + Uri.EscapeDataString(segments[1]);
            string branch = string.IsNullOrWhiteSpace(descriptor.DownloadHint) ? "main" : descriptor.DownloadHint.Trim();
            return GitHubApi + "/repos/" + repositoryPath + "/zipball/" + Uri.EscapeDataString(branch);
        }

        private async Task<string> ResolveDownloadUrlAsync(DatapackTemplateDescriptor descriptor, string minecraftVersion, CancellationToken cancellationToken)
        {
            switch (descriptor.Platform)
            {
                case DatapackTemplatePlatform.Modrinth:
                    return await ResolveModrinthDownloadUrlAsync(descriptor, minecraftVersion, cancellationToken).ConfigureAwait(false);
                case DatapackTemplatePlatform.CurseForge:
                    return await ResolveCurseForgeDownloadUrlAsync(descriptor, minecraftVersion, cancellationToken).ConfigureAwait(false);
                case DatapackTemplatePlatform.Smithed:
                    return await ResolveSmithedDownloadUrlAsync(descriptor, minecraftVersion, cancellationToken).ConfigureAwait(false);
                case DatapackTemplatePlatform.GitHub:
                    return BuildGitHubZipballUrl(descriptor);
                default:
                    throw new NotSupportedException("不支持的模板平台：" + descriptor.Platform);
            }
        }

        private static async Task DownloadZipAsync(string url, DatapackTemplateDescriptor descriptor, string zipPath, CancellationToken cancellationToken)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, url);
            ApplyStandardHeaders(request);
            if (descriptor.Platform == DatapackTemplatePlatform.GitHub)
            {
                ApplyGitHubHeaders(request);
            }
            else if (descriptor.Platform == DatapackTemplatePlatform.CurseForge &&
                Uri.TryCreate(url, UriKind.Absolute, out Uri downloadUri) &&
                string.Equals(downloadUri.Host, "api.curseforge.com", StringComparison.OrdinalIgnoreCase))
            {
                request.Headers.TryAddWithoutValidation("x-api-key", GetCurseForgeApiKey());
            }

            using HttpResponseMessage response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                string errorBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                throw new HttpRequestException("下载模板失败：HTTP " + (int)response.StatusCode + " " + response.ReasonPhrase + "：" + Excerpt(errorBody));
            }
            using Stream remote = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using FileStream file = new(zipPath, FileMode.Create, FileAccess.Write, FileShare.None);
            await remote.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
        }

        private static async Task<string> ReadStringAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using HttpResponseMessage response = await Client.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException("HTTP " + (int)response.StatusCode + " " + response.ReasonPhrase + "：" + Excerpt(body));
            }
            return body;
        }

        private static void ApplyStandardHeaders(HttpRequestMessage request)
        {
            request.Headers.UserAgent.ParseAdd(UserAgent);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        }

        private static void ApplyGitHubHeaders(HttpRequestMessage request)
        {
            request.Headers.Accept.Clear();
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            string token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
            if (string.IsNullOrWhiteSpace(token))
            {
                token = GetConfigurationValue("GitHubToken");
            }
            if (!string.IsNullOrWhiteSpace(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
            }
        }

        private static string GetCurseForgeApiKey()
        {
            string key = Environment.GetEnvironmentVariable("CURSEFORGE_API_KEY");
            if (!string.IsNullOrWhiteSpace(key))
            {
                return key.Trim();
            }
            key = GetConfigurationValue("CurseForgeApiKey");
            if (!string.IsNullOrWhiteSpace(key))
            {
                return key.Trim();
            }
            throw new InvalidOperationException("未配置 CurseForge API Key：请在 Configuration.json 中填写 CurseForgeApiKey，或设置环境变量 CURSEFORGE_API_KEY。");
        }

        private static string GetConfigurationValue(string key)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Configuration.json");
            if (!File.Exists(path))
            {
                return null;
            }
            try
            {
                JObject configuration = JObject.Parse(File.ReadAllText(path));
                return configuration.Value<string>(key);
            }
            catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("读取 Configuration.json 的 {0} 失败：{1}", key, error.Message);
                return null;
            }
        }

        private static bool ContainsString(JArray array, string expected)
        {
            if (array is null)
            {
                return false;
            }
            foreach (JToken item in array)
            {
                string value = item?.Value<string>();
                if (string.Equals(value, expected, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static void AddDistinctTag(List<string> tags, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }
            string trimmed = value.Trim();
            if (!tags.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
            {
                tags.Add(trimmed);
            }
        }

        private static List<string> SplitTags(string type)
        {
            List<string> tags = [];
            if (string.IsNullOrWhiteSpace(type))
            {
                return tags;
            }
            foreach (string part in type.Split([',', '，', ';', '；', '/'], StringSplitOptions.RemoveEmptyEntries))
            {
                AddDistinctTag(tags, part);
            }
            return tags;
        }

        private static string Excerpt(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "（无响应内容）";
            }
            string singleLine = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
            return singleLine.Length <= 240 ? singleLine : singleLine[..240] + "…";
        }

        private static string BuildCacheName(DatapackTemplateDescriptor descriptor)
        {
            string identity = string.IsNullOrWhiteSpace(descriptor.ProjectId) ? descriptor.Name : descriptor.ProjectId;
            string raw = "Remote_" + descriptor.Platform + "_" + identity;
            HashSet<char> invalid = [.. Path.GetInvalidFileNameChars()];
            invalid.Add('/');
            invalid.Add('\\');
            invalid.Add(':');
            StringBuilder builder = new();
            foreach (char character in raw)
            {
                builder.Append(invalid.Contains(character) ? '_' : character);
            }
            string name = builder.ToString().Trim().TrimEnd('.');
            if (name.Length > 80)
            {
                name = name[..80];
            }
            return name.Length == 0 ? "Remote_" + Guid.NewGuid().ToString("N") : name;
        }

        private static int ExtractZip(string zipPath, string destinationFolder)
        {
            string destinationRoot = Path.GetFullPath(destinationFolder);
            if (!destinationRoot.EndsWith(Path.DirectorySeparatorChar))
            {
                destinationRoot += Path.DirectorySeparatorChar;
            }
            using ZipArchive archive = ZipFile.OpenRead(zipPath);
            List<ZipArchiveEntry> fileEntries = archive.Entries
                .Where(entry => !string.IsNullOrEmpty(entry.Name) && !entry.FullName.EndsWith("/") && !entry.FullName.EndsWith("\\"))
                .ToList();
            string commonRoot = FindCommonRoot(fileEntries);
            int count = 0;
            foreach (ZipArchiveEntry entry in fileEntries)
            {
                string name = entry.FullName.Replace('\\', '/').TrimStart('/');
                if (commonRoot is not null && name.StartsWith(commonRoot, StringComparison.Ordinal))
                {
                    name = name[commonRoot.Length..];
                }
                name = name.Replace('/', Path.DirectorySeparatorChar);
                if (name.Length == 0)
                {
                    continue;
                }
                string targetPath = Path.GetFullPath(Path.Combine(destinationRoot, name));
                if (!targetPath.StartsWith(destinationRoot, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("模板压缩包包含非法路径：" + entry.FullName);
                }
                string parentFolder = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(parentFolder))
                {
                    Directory.CreateDirectory(parentFolder);
                }
                entry.ExtractToFile(targetPath, true);
                count++;
            }
            return count;
        }

        private static string FindCommonRoot(List<ZipArchiveEntry> entries)
        {
            string commonRoot = null;
            foreach (ZipArchiveEntry entry in entries)
            {
                string name = entry.FullName.Replace('\\', '/').TrimStart('/');
                int slash = name.IndexOf('/');
                if (slash <= 0)
                {
                    return null;
                }
                string root = name[..(slash + 1)];
                if (commonRoot is null)
                {
                    commonRoot = root;
                }
                else if (!string.Equals(commonRoot, root, StringComparison.Ordinal))
                {
                    return null;
                }
            }
            return commonRoot;
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("清理模板临时目录失败 {0}：{1}", path, error.Message);
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("清理模板临时文件失败 {0}：{1}", path, error.Message);
            }
        }
    }
}
