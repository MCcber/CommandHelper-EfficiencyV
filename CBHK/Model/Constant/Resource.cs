using CBHK.Domain.DataContext;
using CBHK.Utility.Data.Mcdoc;
using MinecraftLanguageModelLibrary.Data;
using MinecraftLanguageModelLibrary.Utility;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CBHK.Model.Constant
{
    public enum McdocIndexStatus { NotStarted, Building, Completed, Partial, Failed }

    public class Resource
    {
        #region Field
        private string configurationPath = AppDomain.CurrentDomain.BaseDirectory + @"Configuration.json";
        /// <summary>Configuration.json 缺失时用的注册表目录（仓里 Resource 下就带这一份）。</summary>
        private static readonly string DefaultRegistriesDirectoryPath = "Resource" + Path.DirectorySeparatorChar + "Registries";
        private readonly Dictionary<string, ImageSource> generatorIconCache = [];
        private readonly object generatorIconLock = new();
        private readonly object initializationLock = new();
        private Task<int> registriesTask;
        private Task mcdocIndexTask;
        private string registryDirectoryPath;
        private string configurationNote;
        private string registryNote;
        private bool configurationLoaded;
        #endregion

        #region Property
        public RegexService RegexService { get; set; } = new();
        public Dictionary<string, string> GenertorConfiguration { get; private set; }
        public JObject RunningDataObject { get;private set; } = [];
        /// <summary>图标目录（ImageSet）的绝对路径，带尾部目录分隔符，可直接拼文件名。</summary>
        public string ImageSetDirectoryPath { get; set; } = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resource", "ImageSet") + Path.DirectorySeparatorChar;
        /// <summary>生成器图标的内嵌资源目录（项目 Resource\CBHK\Image\Generator，文件名 = 生成器 Id）。</summary>
        public const string GeneratorIconBasePath = "pack://application:,,,/CBHK;component/Resource/CBHK/Image/Generator/";
        public string MCDocumentLeadingPath { get; set; } = "Resource" + Path.DirectorySeparatorChar + "vanilla-mcdoc" + Path.DirectorySeparatorChar + "java";
        public string MCDocumentBasePath { get; set; } = @"::java";
        /// <summary>
        /// 新 mcdoc 求值管线的符号索引（由 MCDocumentFile.TypeDefList 建立）。
        /// </summary>
        public McdocTypeIndex McdocTypes { get; } = new();

        /// <summary>
        /// 建索引时取不到的 mcdoc 文档（语言服务器没返回 / 返回空）。
        /// 一个文档缺失会让别处对它的引用全部退化，所以必须能在界面上看见，而不是静默残缺。
        /// </summary>
        public IReadOnlyCollection<string> McdocIndexFailures { get; private set; } = [];
        private readonly TaskCompletionSource indexCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile McdocIndexStatus indexStatus;
        public McdocIndexStatus IndexStatus => indexStatus;
        internal Task IndexCompletion => indexCompletion.Task;
        #endregion

        #region Method
        /// <summary>
        /// 按生成器 Id 取项目内嵌图标（Resource\CBHK\Image\Generator\&lt;id&gt;.png），生成器页面与结果提示统一走这里。
        /// 缺图或加载失败时返回 null。
        /// </summary>
        public ImageSource GetGeneratorIcon(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }
            lock (generatorIconLock)
            {
                if (generatorIconCache.TryGetValue(id, out ImageSource cached))
                {
                    return cached;
                }
                ImageSource result = null;
                try
                {
                    BitmapImage image = new();
                    image.BeginInit();
                    image.UriSource = new Uri(GeneratorIconBasePath + id + ".png", UriKind.Absolute);
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.EndInit();
                    image.Freeze();
                    result = image;
                }
                catch (Exception exception) when (exception is IOException or NotSupportedException or UriFormatException or InvalidOperationException or System.Runtime.InteropServices.COMException)
                {
                    result = null;
                }
                generatorIconCache[id] = result;
                return result;
            }
        }

        /// <summary>
        /// 载入一个目录下的全部注册表数据（Registries/*.json）：文件名当版本键，内容并进 RunningDataObject。
        /// Init 与探针共用这一份：探针不走 Init，但没有这批数据时 #[id] 字段会全部退化成文本框。
        /// </summary>
        /// <returns>读到的版本文件数；目录不存在返回 0。</returns>
        public int LoadRegistries(string directoryPath)
        {
            if (string.IsNullOrEmpty(directoryPath) || !Directory.Exists(directoryPath))
            {
                return 0;
            }

            string[] files = Directory.GetFiles(directoryPath, "*.json");
            if (files.Length == 0)
            {
                return 0;
            }

            // 各版本文件互不依赖：并行解析 29 MB JSON，最后统一并进 RunningDataObject
            JObject[] parsed = new JObject[files.Length];
            Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8) }, i =>
            {
                parsed[i] = JObject.Parse(File.ReadAllText(files[i]));
            });
            for (int i = 0; i < files.Length; i++)
            {
                //创建/覆盖版本节点
                RunningDataObject[Path.GetFileNameWithoutExtension(files[i])] = parsed[i];
            }
            return files.Length;
        }

        /// <summary>
        /// 从对应版本的注册表数据里取指定注册表的成员，按英文字母 A-Z 排序。
        /// 不缓存副本：版本缺失时沿用 GetRegistriesData 的“回退到最高可用版本”规则。
        /// </summary>
        /// <summary>
        /// 建页期间下拉候选（#[id] 注册表成员表）被取用的规模：CBHK.Probe 的 --render-window 读这三个值，
        /// 用来确认「打开页面不会去灌全量注册表成员」，以及将来的 UI 改动有没有把这笔开销带回来。
        /// </summary>
        public static int PerfGetIdsCalls;
        public static long PerfGetIdsTicks;
        public static readonly Dictionary<string, int> PerfGetIdsByRegistry = new(StringComparer.Ordinal);
        public static readonly Dictionary<string, long> PerfGetIdsMsByRegistry = new(StringComparer.Ordinal);

        public static void PerfResetGetIds()
        {
            PerfGetIdsCalls = 0;
            PerfGetIdsTicks = 0;
            PerfGetIdsByRegistry.Clear();
            PerfGetIdsMsByRegistry.Clear();
        }

        public IReadOnlyList<string> GetIds(string registry, string version)
        {
            var perfWatch = Stopwatch.StartNew();
            JToken idsToken = null;
            if (!string.IsNullOrWhiteSpace(registry) && GetRegistriesData(version) is { } data)
            {
                // dispatcher registry 名不总是等于注册表键：minecraft:entity 的成员在 entity_type 里。
                // 先按原名查，查不到再试 <name>_type；直接传 entity_type 也仍然可用。
                var key = registry.Replace("minecraft:", "", StringComparison.Ordinal);
                idsToken = data.SelectToken(key);
                if (idsToken is not JArray && data.SelectToken(key + "_type") is JArray typedIds)
                {
                    idsToken = typedIds;
                }
            }
            if (idsToken is not JArray resultArray)
            {
                PerfNoteGetIds(registry, perfWatch);
                return [];
            }
            var perfResult = resultArray
                .Select(item => item?.ToString())
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            PerfNoteGetIds(registry, perfWatch);
            return perfResult;
        }

        // 单次取用的记账：调用次数 + 累计耗时 + 逐个注册表。没开统计也会走，代价是两次 Stopwatch 读取
        private static void PerfNoteGetIds(string registry, Stopwatch watch)
        {
            watch.Stop();
            var key = registry ?? "<null>";
            PerfGetIdsCalls++;
            PerfGetIdsTicks += watch.ElapsedTicks;
            PerfGetIdsByRegistry.TryGetValue(key, out int calls);
            PerfGetIdsByRegistry[key] = calls + 1;
            PerfGetIdsMsByRegistry.TryGetValue(key, out long ms);
            PerfGetIdsMsByRegistry[key] = ms + watch.ElapsedMilliseconds;
        }

        /// <summary>
        /// 取指定版本的注册表数据：版本键不存在时回退到最高可用版本。
        /// 不回退的话所有 #[id=...] 枚举都会空掉——界面上表现为一个只剩 "- unset -" 的下拉框加红色告警。
        /// </summary>
        public JToken GetRegistriesData(string version)
        {
            if (RunningDataObject is null)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(version) && RunningDataObject.TryGetValue(version, out JToken exactVersionData))
            {
                return exactVersionData;
            }

            string latestVersionKey = RunningDataObject.Properties()
                .Select(property => property.Name)
                .OrderByDescending(ParseVersionKey)
                .FirstOrDefault();

            return string.IsNullOrEmpty(latestVersionKey) ? null : RunningDataObject[latestVersionKey];
        }

        private static Version ParseVersionKey(string key)
            => Version.TryParse(key, out Version parsedVersion) ? parsedVersion : new Version(0, 0);

        /// <summary>
        /// 提前开始加载注册表（只需加载一次）：在 WPF 外壳构造期间就并行解析 JSON，
        /// 把这段时间藏进窗口出现之前的耗时里。
        /// </summary>
        public void StartRegistryPreload()
        {
            lock (initializationLock)
            {
                if (registriesTask is not null)
                {
                    return;
                }
                EnsureConfigurationLoaded();
                string directoryPath = registryDirectoryPath;
                registriesTask = Task.Run(() => LoadRegistries(directoryPath));
            }
        }

        private void EnsureConfigurationLoaded()
        {
            if (configurationLoaded)
            {
                return;
            }
            configurationLoaded = true;
            // Configuration.json 是可选的（仓里没有这一份）：缺文件不改变这条管线本身（注册表/符号表都还在仓里 Resource 下）
            JObject configuration = null;
            if (File.Exists(configurationPath))
            {
                try
                {
                    configuration = JObject.Parse(File.ReadAllText(configurationPath));
                }
                catch (Exception error)
                {
                    configurationNote = "Configuration.json 读取失败，已按默认路径继续：" + error.Message;
                }
            }
            string registriesDirectoryPath = configuration?["Registries"]?.Value<string>();
            if (string.IsNullOrEmpty(registriesDirectoryPath))
            {
                registriesDirectoryPath = DefaultRegistriesDirectoryPath;
            }
            GenertorConfiguration = configuration?["Generator"]?.ToObject<Dictionary<string, string>>() ?? [];
            registryDirectoryPath = AppDomain.CurrentDomain.BaseDirectory + registriesDirectoryPath;
        }

        /// <summary>等待注册表数据就绪（窗口骨架只需要这一份数据）。</summary>
        public async Task Init(IProgress<(int Done, int Total)> progress = null)
        {
            StartRegistryPreload();
            try
            {
                await registriesTask;
            }
            catch (Exception e)
            {
                // 注册表坏了也不能退出应用：把原因摆到状态栏，页面照常打开
                registryNote = "注册表加载失败：" + e.Message;
                CBHK.Utility.Data.Mcdoc.McdocWriteTrace.Error("mcdoc 索引构建", e);
                McdocIndexFailures = MergeIndexFailures(["mcdoc 索引构建失败：" + e.Message]);
                MessageBox.Show(e.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 在主页显示之后再启动 mcdoc 索引（单飞）：不阻塞骨架屏，真正并行地走语言服务器。
        /// 失败只落到 McdocIndexFailures，不向调用方抛异常。
        /// </summary>
        public Task EnsureMcdocIndexAsync(IProgress<(int Done, int Total)> progress = null)
        {
            lock (initializationLock)
            {
                EnsureConfigurationLoaded();
                if (mcdocIndexTask is null)
                {
                    indexStatus = McdocIndexStatus.Building;
                    mcdocIndexTask = Task.Run(() => RunMcdocIndexAsync(progress));
                }
                return mcdocIndexTask;
            }
        }

        private async Task RunMcdocIndexAsync(IProgress<(int Done, int Total)> progress)
        {
            try
            {
                StartRegistryPreload();
                await registriesTask.ConfigureAwait(false);
                await BuildMcdocIndexAsync(progress).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                CBHK.Utility.Data.Mcdoc.McdocWriteTrace.Error("mcdoc 索引构建", error);
                McdocIndexFailures = MergeIndexFailures(["mcdoc 索引构建失败：" + error.Message]);
            }
            finally
            {
                CompleteMcdocIndex();
            }
        }

        /// <summary>语言服务器构建和进程内加载共享同一个最终发布点。</summary>
        internal void CompleteMcdocIndex()
        {
            indexStatus = McdocTypes.TypeDefCount == 0 || RunningDataObject is not { Count: > 0 }
                ? McdocIndexStatus.Failed
                : McdocIndexFailures.Count == 0 ? McdocIndexStatus.Completed : McdocIndexStatus.Partial;
            indexCompletion.TrySetResult();
        }

        private IReadOnlyCollection<string> MergeIndexFailures(IEnumerable<string> failures)
        {
            List<string> all = [.. failures];
            if (configurationNote is not null)
            {
                all.Add(configurationNote);
            }
            if (registryNote is not null)
            {
                all.Add(registryNote);
            }
            return all.ToArray();
        }

        /// <summary>
        /// 语言服务器就位后把 mcdoc 目录下所有文档解析成类型索引。
        /// 单个文档失败只记账；服务器不可用 / 语料缺失 / 超预算都落到 McdocIndexFailures，不抛异常。
        /// </summary>
        private async Task BuildMcdocIndexAsync(IProgress<(int Done, int Total)> progress)
        {
            // 起进程 + 等就绪都是阻塞的（最长 15s）；本方法本来就跑在后台任务里，不会冻住 UI
            MinecraftLanguageServerStatus serverStatus = MinecraftLanguageServerHost.Shared.EnsureRunning(
                AppDomain.CurrentDomain.BaseDirectory, TimeSpan.FromSeconds(15));
            if (!serverStatus.IsRunning)
            {
                // 不抛不退出：页面照常打开，#[id] 退化但带诊断，状态栏能看到原因
                McdocIndexFailures = MergeIndexFailures(["语言服务器不可用：" + serverStatus.Reason]);
                return;
            }

            // 语料缺失以前在这里直接抛，异常被外层吞掉就变成"所有类型都查不到"，界面一片空白却看不出是缺文件。
            // 现在先校验，把缺哪个路径原样交给状态栏。
            if (!McdocCorpus.TryResolve(AppDomain.CurrentDomain.BaseDirectory, MCDocumentLeadingPath,
                out string fullDirectoryPath, out string[] fileEntryArray, out string corpusError))
            {
                McdocIndexFailures = MergeIndexFailures([corpusError]);
                return;
            }
            string directorySeparatorString = Path.DirectorySeparatorChar.ToString();

            var indexFailures = new ConcurrentBag<string>();
            int documentTotal = fileEntryArray.Length;
            int documentDone = 0;
            progress?.Report((0, documentTotal));
            // 整批给一个总预算：服务器半死不活时宁可残缺也要把流程放出去（骨架屏必须能收起）
            using CancellationTokenSource budget = new(TimeSpan.FromSeconds(90));
            try
            {
                // 并发由通信器的连接池上限约束：连接复用（一根管道连续问多个文档）+ 服务器端限流，
                // 不会像"每文档一条新管道"那样把服务器压垮。
                await Parallel.ForEachAsync(fileEntryArray,
                    new ParallelOptions { MaxDegreeOfParallelism = MinecraftLanguageCommunicator.MaxConcurrentRequests, CancellationToken = budget.Token },
                    async (fileEntry, cancellationToken) =>
                    {
                        try
                        {
                            if (!File.Exists(fileEntry))
                            {
                                return;
                            }

                            string fullDirectoryName = Path.GetDirectoryName(fileEntry);
                            string fileName = "::" + Path.GetFileNameWithoutExtension(fileEntry);
                            string mcdocFilePath = fullDirectoryName.Replace(fullDirectoryPath, "");
                            string mcdocFileReferencePath = mcdocFilePath.Replace(directorySeparatorString, "::");
                            string documentFilePath = MCDocumentBasePath + mcdocFileReferencePath;
                            if (fileName == "::mod")
                            {
                                fileName = "";
                            }
                            MCDocumentFile file;
                            try
                            {
                                // 主页只需要类型索引（UsePathList + TypeDefList），让服务器跳过整套 UI 模板 DTO 构建
                                var response = await MinecraftLanguageCommunicator.AnalysisMCDocumentFileOrContentWithRaw(
                                    fileEntry, documentFilePath + fileName, cancellationToken, MinecraftLanguageDocumentMode.IndexOnly);
                                file = response.File;
                            }
                            catch (Exception error)
                            {
                                // 单个文档失败只记账，不拖垮整张符号表
                                indexFailures.Add(documentFilePath + fileName + "：" + error.Message);
                                return;
                            }
                            if (file is null)
                            {
                                indexFailures.Add(documentFilePath + fileName + "：语言服务器没有返回内容");
                                return;
                            }
                            // 新求值管线的类型索引；mod.mcdoc 的文件名是空串
                            string typeDefBasePath = documentFilePath.TrimEnd(':') + fileName;
                            // 模块 → use 列表：引用解析的第二优先级（绝对路径 → 当前模块 → use 别名 → …）
                            if (file.UsePathList is { Count: > 0 })
                            {
                                McdocTypes.RegisterUsePaths(typeDefBasePath, file.UsePathList);
                            }
                            if (file.TypeDefList is { Count: > 0 })
                            {
                                McdocTypes.RegisterAll(file.TypeDefList
                                    .Where(typeDef => typeDef is not null)
                                    .Select(typeDef => (typeDefBasePath + "::" + (typeDef.Name ?? typeDef.MetaTypeName ?? ""), typeDef)));
                            }
                        }
                        finally
                        {
                            int done = Interlocked.Increment(ref documentDone);
                            progress?.Report((done, documentTotal));
                        }
                    });
            }
            catch (OperationCanceledException)
            {
                indexFailures.Add("索引超过 90 秒预算，已停止；剩余文档未载入");
            }
            if (indexFailures.Count > 0)
            {
                // 页面上状态栏只放得下前两条；完整失败原因落盘，便于排查权限/协议/单文档解析问题
                CBHK.Utility.Data.Mcdoc.McdocWriteTrace.Error(
                    "mcdoc 索引失败（" + indexFailures.Count + " 项）",
                    new InvalidOperationException(string.Join(Environment.NewLine, indexFailures.Take(20))));
            }
            McdocIndexFailures = MergeIndexFailures(indexFailures);
        }
        #endregion
    }
}
