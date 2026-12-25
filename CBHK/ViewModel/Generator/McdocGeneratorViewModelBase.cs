using CBHK.Model.Constant;
using CBHK.Model.Data;
using CBHK.Utility.Data.JsonText;
using CBHK.Utility.Data.Mcdoc;
using CommunityToolkit.Mvvm.ComponentModel;
using MinecraftLanguageModelLibrary.Data;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace CBHK.ViewModel.Generator
{
    /// <summary>
    /// 生成器页面 VM 的公共骨架：引擎就位后，各页面只差一个 dispatcher 入口名。
    /// 负责：建会话（符号索引来自 Resource）+ 默认 JSON + 行投影 + 值/结构回写。
    /// </summary>
    public abstract partial class McdocGeneratorViewModelBase : ObservableObject, IMcdocJsonEditorHost, IMcdocDocumentActions
    {
        #region Field
        private readonly Resource resource;
        private readonly McdocRowProjector projector = new();
        private McdocTypeIndex sessionSymbols;
        private McdocType sessionRootType;

        private McdocTreeDocument document;
        protected McdocJsonValue CurrentTreeRoot => document?.RootJson;
        /// <summary>同步时序（结构变更 / 物化不动点 / 定向重建）的唯一实现，探针跑同一份。</summary>
        private McdocPipeline pipeline;

        private McdocTextSyncCoordinator syncCoordinator;
        private McdocDocumentSessionFactory sessionFactory;

        /// <summary>版本下拉的选中项：改它就换版本重新求值（misode 的版本选择器同款），文档内容保留。</summary>
        [ObservableProperty]
        private EnumMember selectedGameVersionOption;

        [ObservableProperty]
        private string mdocStatus = "";

        /// <summary>当前 JSON 文本：编辑器输入会触发重建，树上编辑也会回写这里。</summary>
        [ObservableProperty]
        private string jsonText = "";

        /// <summary>配置给的是目录时，里面优先取这个名字（旧管线就是"目录 + empty.json"）。</summary>
        private const string EntryFileName = "empty.json";

        /// <summary>这份默认文档是在"运行数据没就绪"的情况下求出来的（等数据到了要重生成）。</summary>
        private bool defaultDocumentDegraded;

        /// <summary>
        /// 这份文档是在运行数据（注册表/符号表）就绪**之前**建起来的：那时 #[id] 候选为空，
        /// 必选判别键会被落成空串（现场：loot_table 的 entries[].type = ""，行上却显示着候选）。
        /// 数据到位后必须按同一份来源重来一次 —— 只认 defaultDocumentDegraded 时，从入口文件载入的
        /// 那份文档永远不会重来，空串就留在 JSON 里（"有的能落盘有的不行"就是这么来的）。
        /// </summary>
        private bool needsRuntimeRefresh;

        /// <summary>最近一次生成默认文档的文本：用来判断用户有没有动过内容（动过就不许顶掉）。</summary>
        private string defaultDocumentText;

        /// <summary>
        /// 入口文档的显式路径（同 <see cref="TryLoadEntryDocument"/> 的语义：文件，或目录则拼 empty.json）。
        /// 默认 null，按 <c>Configuration.json</c> 的 <c>Generator.&lt;EntryId&gt;</c> 查。同一页有多种入口时由页面设定：
        /// 世界生成页的 EntryId 恒为 minecraft:resource，模板却散在各生成器目录下，配置表里没法表达。
        /// </summary>
        protected string EntryDocumentPathOverride { get; set; }

        #endregion

        #region Property
        /// <summary>视图绑定这个集合（可见节点投影成的行）。</summary>
        public McdocRowCollection Rows => projector.Rows;

        /// <summary>最近一次文本通道的结果摘要（探针与状态栏调试后缀都读它）。</summary>
        public string SyncDebugSuffix => syncCoordinator?.SyncDebugSuffix ?? "";

        public int SyncFastCount => syncCoordinator?.SyncFastCount ?? 0;

        public int SyncFallbackCount => syncCoordinator?.SyncFallbackCount ?? 0;

        /// <summary>文本通道此刻处于哪个阶段（只读派生，不改变任何既有闸门的行为）。</summary>
        public McdocSyncPhase SyncPhase => syncCoordinator?.SyncPhase ?? McdocSyncPhase.Idle;

        /// <summary>dispatcher 入口名（如 advancement / dimension_type / loot_table）。</summary>
        public string EntryId { get; private set; }

        /// <summary>
        /// 没选过版本时的兜底：注册表一个都没读到时（<c>Resource.Init</c> 失败或资产缺失）页面也得按
        /// 当前资产所处的版本求值 —— 退回 1.20.5 会让 #[until] 的老字段出现、#[since] 的新字段静默消失。
        /// </summary>
        private const string DefaultGameVersion = "26.3";

        /// <summary>
        /// 当前版本名：**唯一状态是 <see cref="SelectedGameVersionOption"/>**，这里只是它的投影。
        /// #[since]/#[until] 过滤、pack_format 默认值、注册表取数都按它走；换版本只走下拉 setter。
        /// </summary>
        private string SelectedGameVersionName => SelectedGameVersionOption?.Name ?? DefaultGameVersion;

        /// <summary>页面 chrome 的版本下拉候选（运行数据里实际可用的注册表版本，倒序）。</summary>
        public ObservableCollection<EnumMember> GameVersionOptions { get; } = [];

        /// <summary>跟随跳转带过来的资源名：另存为时的默认文件名（misode 的 ?preset=）。</summary>
        public string SuggestedFileName { get; private set; } = "";
        #endregion

        #region Method
        /// <summary>
        /// 换版本：重建会话（McdocAttributeRegistry 与 pack_format 默认值都按下拉选中项走），
        /// 再用同一份 JSON 重新建树 —— misode 切版本时也不重置用户文档。
        /// </summary>
        private void ApplyGameVersion(string version)
        {
            // 同一版本不重建：判据是**文档现在用的版本**（版本状态只存在下拉选中项里）
            if (string.IsNullOrWhiteSpace(version) || string.Equals(version, document?.GameVersion, StringComparison.Ordinal))
            {
                return;
            }
            var text = JsonText;
            CreateDocument();
            if (string.IsNullOrWhiteSpace(text))
            {
                LoadDefault();
                return;
            }
            try
            {
                LoadMcdocTree(text);
                // 新版本 schema 里没有的键：整份值原样留在文档里（只数不删，也不回写文本）。
                // 切到声明它的版本时，同一份 JSON 整树重建就能把子树就地建出来 —— 数据从没丢过。
                var kept = document.CountUnknownFields();
                MdocStatus = "已切换到 " + version + " | mcdoc | " + EntryId
                    + " | 字段 " + document.Nodes.Count + " 个顶层"
                    + (kept > 0 ? " | 保留了 " + kept + " 个当前版本不存在的键（左侧黄色 !，导出会带上）" : "");
            }
            catch (Exception error)
            {
                // 文本正在编辑中（非法 JSON）时切版本不能把页面打崩：保住旧树，只报状态
                McdocWriteTrace.Error("切换版本 " + version, error);
                MdocStatus = "切换到 " + version + " 失败：" + error.Message;
            }
        }

        /// <summary>版本下拉候选：注册表数据里有的版本（降序），当前版本不在其中时补在最前，保证不出现空下拉。</summary>
        private void FillGameVersionOptions()
        {
            GameVersionOptions.Clear();
            var versions = new List<string>();
            foreach (var property in resource?.RunningDataObject?.Properties() ?? Enumerable.Empty<JProperty>())
            {
                if (Version.TryParse(property.Name, out _) && !versions.Contains(property.Name))
                {
                    versions.Add(property.Name);
                }
            }
            versions.Sort((left, right) => Version.Parse(right).CompareTo(Version.Parse(left)));
            versions = NarrowByEntryVersionRange(versions);
            // 默认版本跟注册表走：写死 1.21 会把 #[since="1.21.x"] 的字段静默隐掉（页面看起来"少字段"）
            var desired = SelectedGameVersionOption?.Name;
            if (versions.Count > 0 && (string.IsNullOrEmpty(desired) || !versions.Contains(desired)))
            {
                desired = versions[0];
            }
            if (!string.IsNullOrEmpty(desired) && !versions.Contains(desired))
            {
                versions.Insert(0, desired);
            }
            foreach (var version in versions)
            {
                GameVersionOptions.Add(new EnumMember
                {
                    Name = version,
                    Value = new MetaValue { LiteralValue = version },
                });
            }
            // 直接落字段 + 手工通知：建树期（document 还是 null）走属性会触发一次多余的重建
            selectedGameVersionOption = GameVersionOptions.FirstOrDefault(item => item.Name == desired);
            OnPropertyChanged(nameof(SelectedGameVersionOption));
            // ItemsSource 走 EnumMemberToTextComboBoxItemConverter，它给的是一份快照集合；
            // 集合填充如果晚于绑定求值，下拉会是空的 —— 这里补一次通知，让转换器重跑
            OnPropertyChanged(nameof(GameVersionOptions));
        }

        /// <summary>
        /// 按当前入口重算版本下拉。基类只在会话重置时填一次（见 ResetMcdocSession 的注释），
        /// 一页收多个 dispatcher 入口时（数据包变种资源）各入口的 #[since] 不同，页面切入口后要自己再算一遍。
        /// </summary>
        protected void RefreshGameVersionOptions() => FillGameVersionOptions();

        /// <summary>
        /// 入口 dispatch 语句上的版本注解（#[since] / #[until]）：banner_pattern 就是 #[since=1.20.5]，
        /// 更早的版本里这条 dispatch 根本不存在 —— 下拉里摆着老版本，只会让人选出一个整页 any 的版本。
        /// 返回 (Since, Until)，null 表示该侧无约束；入口不是 dispatcher、或符号表还没到时返回 (null, null)。
        /// </summary>
        private (string Since, string Until) ReadEntryVersionRange()
        {
            var root = CurrentRootType();
            var symbols = sessionSymbols ?? resource?.McdocTypes;
            if (root is null || root.Kind != McdocTypeKind.Dispatcher || symbols is null)
            {
                return (null, null);
            }
            var index = root.Indices?.FirstOrDefault(item => item is { Kind: McdocIndexKind.Static })?.Value;
            if (string.IsNullOrEmpty(index))
            {
                return (null, null);
            }
            // 不传版本：这里要的是 dispatch 语句自己的注解，成员表本身不带版本过滤
            var members = symbols.GetDispatcherMembers(root.Registry, null);
            if (members is null || !members.TryGetValue(index, out var member) || member?.Attributes is null)
            {
                return (null, null);
            }
            return McdocVersionRange.FromAttributes(member.Attributes);
        }

        /// <summary>mcdoc 的口径：since 含下限、until 不含上限（与 McdocAttributeRegistry 的过滤器同一套比较）。</summary>
        private static bool IsInEntryVersionRange(string version, string since, string until)
            => McdocVersionRange.Contains(version, since, until);

        /// <summary>
        /// 版本下拉收窄到入口 dispatch 的版本区间：区间内一个版本都没有时原样返回
        /// （空下拉比多摆几个版本更糟 —— 宁可让用户自己看见这一版没有这个入口）。
        /// </summary>
        private List<string> NarrowByEntryVersionRange(List<string> versions)
        {
            if (versions.Count == 0)
            {
                return versions;
            }
            var (since, until) = ReadEntryVersionRange();
            if (string.IsNullOrEmpty(since) && string.IsNullOrEmpty(until))
            {
                return versions;
            }
            var kept = versions.Where(version => IsInEntryVersionRange(version, since, until)).ToList();
            if (kept.Count == 0)
            {
                McdocWriteTrace.Trace("entry-version-range",
                    "entry=" + EntryId + " since=" + since + " until=" + until + " kept=0 原样保留");
                return versions;
            }
            McdocWriteTrace.Trace("entry-version-range",
                "entry=" + EntryId + " since=" + since + " until=" + until
                + " kept=" + kept.Count + " 首=" + kept[0] + " 末=" + kept[kept.Count - 1]);
            return kept;
        }

        /// <summary>
        /// 明确要落的版本落在区间外（旧文档带着老版本号）时夹到最近的合法版本：
        /// 那条 dispatch 在那个版本里不存在，页面只会是一个空壳。区间里没有版本时原样返回。
        /// </summary>
        private string ClampToEntryVersionRange(string version)
        {
            var (since, until) = ReadEntryVersionRange();
            if (IsInEntryVersionRange(version, since, until))
            {
                return version;
            }
            if (GameVersionOptions.Count == 0)
            {
                return version;
            }
            // 下拉是倒序：比 since 还老 → 取最老的合法项（末项）；比 until 还新 → 取最新的合法项（首项）
            var belowSince = !string.IsNullOrEmpty(since) && McdocAttributeRegistry.CompareVersions(version, since) < 0;
            var fallback = belowSince ? GameVersionOptions[GameVersionOptions.Count - 1]?.Name : GameVersionOptions[0]?.Name;
            if (string.IsNullOrWhiteSpace(fallback))
            {
                return version;
            }
            McdocWriteTrace.Trace("entry-version-clamp", "entry=" + EntryId + " from=" + version + " to=" + fallback);
            return fallback;
        }
        /// <summary>
        /// 把版本落到下拉选中项上（唯一状态），**不触发重建**：调用方随后自己 CreateDocument。
        /// 候选里没有这个版本时补一个，保证下拉不空。
        /// </summary>
        private void AdoptGameVersion(string version)
        {
            if (string.IsNullOrWhiteSpace(version))
            {
                return;
            }
            version = ClampToEntryVersionRange(version);
            if (!GameVersionOptions.Any(option => string.Equals(option?.Name, version, StringComparison.Ordinal)))
            {
                GameVersionOptions.Insert(0, new EnumMember
                {
                    Name = version,
                    Value = new MetaValue { LiteralValue = version },
                });
            }
            var option = GameVersionOptions.FirstOrDefault(item => string.Equals(item?.Name, version, StringComparison.Ordinal));
            if (ReferenceEquals(option, selectedGameVersionOption))
            {
                return;
            }
            selectedGameVersionOption = option;
            OnPropertyChanged(nameof(SelectedGameVersionOption));
        }

        private bool IsRuntimeReady() => (sessionSymbols != null && !ReferenceEquals(sessionSymbols, resource?.McdocTypes))
            || McdocRuntimeCoordinator.IsUsable(resource);

        protected void CancelRuntimeRefresh()
        {
            EnsureCollaborators();
            sessionFactory.CancelRuntimeRefresh();
        }

        protected void ScheduleRuntimeRefresh()
        {
            EnsureCollaborators();
            sessionFactory.ScheduleRuntimeRefresh();
        }

        private void RefreshWithReadyRuntime()
        {
            EnsureCollaborators();
            sessionFactory.RefreshWithReadyRuntime();
        }

        private void EnsureCollaborators()
        {
            if (syncCoordinator is not null)
            {
                return;
            }
            HostAdapter hostAdapter = new HostAdapter(this);
            syncCoordinator = new McdocTextSyncCoordinator(hostAdapter);
            sessionFactory = new McdocDocumentSessionFactory(hostAdapter, syncCoordinator);
        }

        private void SyncJsonText()
        {
            EnsureCollaborators();
            syncCoordinator.SyncJsonText();
        }

        private void EnsureProjectionMatchesDocument(McdocTreeNode from = null)
        {
            EnsureCollaborators();
            syncCoordinator.EnsureProjectionMatchesDocument(from);
        }

        /// <summary>
        /// 编辑器文本 → VM 的通道。AvalonEdit 的 Text 不是依赖属性，没法用 Binding，
        /// 由 McdocJsonEditorHost 在 Attach 时挂 TextChanged 回调进来。
        /// </summary>
        public void OnJsonEditorTextChanged(string text)
        {
            EnsureCollaborators();
            syncCoordinator.OnJsonEditorTextChanged(text);
        }

        /// <summary>
        /// 文本 → 树的唯一出口（防抖 tick 与门禁探针共用）：解析 + 差量同步 + 投影收敛。
        /// 返回 false = 文本还是语法错误（树按设计一动不动）。
        /// </summary>
        public bool SyncTextToTree()
        {
            EnsureCollaborators();
            return syncCoordinator.SyncTextToTree();
        }

        /// <summary>页面把 JSON 编辑器交给 VM：之后值编辑只重排文本，不整树重建。</summary>
        public void AttachJsonEditor(JsonTextEditor editor)
        {
            EnsureCollaborators();
            syncCoordinator.AttachJsonEditor(editor);
        }

        protected void PushJsonText(string text)
        {
            EnsureCollaborators();
            syncCoordinator.PushJsonText(text);
        }

        /// <summary>被别的页"跟随"过来时调用。</summary>
        public void ApplyPreset(string value)
        {
            SuggestedFileName = (value ?? "").StartsWith("minecraft:", StringComparison.Ordinal)
                ? value.Substring("minecraft:".Length)
                : value ?? "";
            if (!string.IsNullOrEmpty(SuggestedFileName))
            {
                MdocStatus = "已带入资源名：" + SuggestedFileName;
            }
        }

        /// <summary>复制当前 JSON（misode 的 SourcePanel 里"复制"那一档）。</summary>
        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public void CopyJson()
        {
            if (string.IsNullOrWhiteSpace(JsonText))
            {
                return;
            }
            // 复制出去的必须是"屏幕这一代"：先补跑因焦点/输入被推迟的文本消化与重建，
            // 再让投影与文档对账。否则右侧 JSON 已经是新结构、左侧树还停在上一代，
            // 复制动作反而把这份不一致暴露给用户（"点了复制才出现结构，树里没有"）。
            FlushDeferredRebuild();
            EnsureProjectionMatchesDocument();

            const int MaxRetries = 10;
            const int RetryDelayMs = 50;

            for (int i = 0; i < MaxRetries; i++)
            {
                try
                {
                    Clipboard.SetText(JsonText);
                    MdocStatus = "已复制 JSON (长度 " + JsonText.Length + ")";
                    return; // 成功则直接返回
                }
                catch (COMException ex) when (ex.HResult == unchecked((int)0x800401D0))
                {
                    // 是剪贴板被占用的异常，则进行重试
                    if (i == MaxRetries - 1)
                    {
                        // 最后一次仍然失败，可选择通知用户或记录日志
                        MdocStatus = "复制失败：剪贴板被其他程序占用";
                        // 可选：MessageBox.Show("复制失败，请稍后重试。");
                    }
                    else
                    {
                        System.Threading.Thread.Sleep(RetryDelayMs);
                    }
                }
            }
        }

        /// <summary>另存为 JSON。</summary>
        [CommunityToolkit.Mvvm.Input.RelayCommand]
        private void SaveJson()
        {
            // 与复制同一条"导出 = 屏幕"：先把被推迟的文本/重建补跑，再写文件
            FlushDeferredRebuild();
            EnsureProjectionMatchesDocument();
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "JSON|*.json",
                FileName = (string.IsNullOrEmpty(SuggestedFileName) ? EntryId : SuggestedFileName) + ".json",
            };
            if (dialog.ShowDialog() == true && WriteJsonFile(dialog.FileName))
            {
                MdocStatus = "已保存：" + dialog.FileName;
            }
        }

        // [RelayCommand] 生成的是 IRelayCommand，接口要求 ICommand，这里显式转发
        System.Windows.Input.ICommand IMcdocDocumentActions.CopyJsonCommand => CopyJsonCommand;
        System.Windows.Input.ICommand IMcdocDocumentActions.SaveJsonCommand => SaveJsonCommand;

        /// <summary>
        /// 清空"当前版本不存在"的遗留键：全层级扫描 → 弹窗确认（文案列数量）→
        /// 按路径从活文档里逐个删键 → 整篇重建、回写文本。
        /// **不走文本消化**（不调用 McdocSyncEngine）：文本由模型反推并压回显，
        /// 删掉的键不会被"再解析一遍右侧文本"装回来。
        /// </summary>
        [CommunityToolkit.Mvvm.Input.RelayCommand]
        public void ClearUnknownFields()
        {
            // 点按钮这一拍先补跑被推迟的消化：扫的必须是"屏幕这一代"的树
            FlushDeferredRebuild();
            var target = document;
            if (target is null)
            {
                return;
            }
            var leftovers = target.FindUnknownFields();
            if (leftovers.Count == 0)
            {
                MdocStatus = "当前版本不存在的键：0 个";
                return;
            }
            var listed = string.Join("、", leftovers.Take(8).Select(node => node.JsonPath ?? node.FieldName ?? "?"));
            if (leftovers.Count > 8)
            {
                listed += " 等";
            }
            var confirmed = MessageBox.Show(
                "将要清理 " + leftovers.Count + " 个当前版本不支持的遗留键：\n" + listed
                + "\n\n这些键会从右侧 JSON 里删除（不可撤销）。",
                "清空当前版本不存在节点",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK;
            if (!confirmed)
            {
                return;
            }

            bool wasLoading = syncCoordinator.IsLoading;
            syncCoordinator.IsLoading = true;
            int removed;
            try
            {
                // 父路径从活的 RootJson 解析（不认节点缓存的那份父级 JSON）
                removed = target.RemoveAllUnknownFields();
            }
            finally
            {
                syncCoordinator.IsLoading = wasLoading;
            }
            // 整篇重建：一次删干净之后树/投影/文本必须是同一代
            target.Load(CurrentRootType(), target.RootJson);
            projector.Reset(target.ProjectionRoots);
            SyncJsonText();
            EnsureProjectionMatchesDocument();
            var left = target.CountUnknownFields();
            MdocStatus = "已清理 " + removed + " 个当前版本不存在的键"
                + (left > 0 ? "，仍有 " + left + " 个的位置解析不到（保留在 JSON 里）" : "");
        }


        /// <summary>把当前 JSON 写到指定路径；探针走这条，避免依赖剪贴板/对话框。</summary>
        public bool WriteJsonFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(JsonText))
            {
                return false;
            }
            File.WriteAllText(path, JsonText);
            return true;
        }

        protected McdocGeneratorViewModelBase(Resource resource, string entryId)
        {
            this.resource = resource;
            EntryId = entryId;
            InitializeBaseSession(null, null);
        }

        /// <summary>
        /// 简化构造重载：Resource 已经带版本、符号表和实体 ID；这里只需要 dispatcher 名和初始化 JSON。
        /// dispatcherName 按原始 dispatcher registry 解释（如 minecraft:entity），
        /// 默认 index 取 Resource.EntityIds 排序后的第一个；真实实体切换后仍走
        /// OpenMcdocTreeFromDispatcher 重置。
        /// </summary>
        protected McdocGeneratorViewModelBase(Resource resource, string dispatcherName, string json)
        {
            this.resource = resource;
            EntryId = string.IsNullOrWhiteSpace(dispatcherName) ? "mcdoc" : dispatcherName;
            sessionSymbols = resource?.McdocTypes;
            if (!string.IsNullOrWhiteSpace(dispatcherName))
            {
                var defaultEntityId = resource?.GetIds(dispatcherName.Replace("minecraft:",""), null).FirstOrDefault();
                sessionRootType = new McdocType
                {
                    Kind = McdocTypeKind.Dispatcher,
                    Registry = dispatcherName,
                    Indices = string.IsNullOrEmpty(defaultEntityId)
                        ? []
                        : [McdocIndex.Static(defaultEntityId)]
                };
            }
            InitializeBaseSession(null, json);
        }

        private void InitializeBaseSession(string gameVersion, string json)
        {
            EnsureCollaborators();
            // 懒建节点第一次展开时补一次物化：判别键落盘后，相邻的派发器 spread 才解得出来
            projector.AfterChildrenBuilt = OnChildrenBuilt;
            // 折叠状态是页面级静态表：换入口必须清掉，否则上一个页面的展开状态会串过来
            McdocExpandState.BeginSession(EntryId, this);
            McdocKeyMemory.Reset();
            FillGameVersionOptions();
            AdoptGameVersion(gameVersion);
            if (json is not null)
            {
                // 构造期直接灌数据：不读入口配置，按当前 root 求值这一份 JSON
                CreateDocument();
                LoadMcdocTree(json);
            }
            else
            {
                LoadDefault();
            }
        }

        /// <summary>当前会话的根类型：外部入口可覆盖，否则按入口名解析。</summary>
        private McdocType CurrentRootType()
            => sessionRootType ?? McdocHelpers.GetRootType(EntryId);

        /// <summary>
        /// 用指定入口名 + 符号 Index 重新建立 mcdoc 树会话。
        /// 供实体/物品等生成器复用：不复制 CreateDocument / 默认值 / 文本同步。
        /// </summary>
        public void OpenMcdocTree(string gameVersion, string dispatcherName,
            McdocTypeIndex dispatcherSymbols, string json = null)
        {
            if (string.IsNullOrWhiteSpace(dispatcherName))
            {
                throw new ArgumentException("dispatcherName 不能为空", nameof(dispatcherName));
            }
            ResetMcdocSession(gameVersion, dispatcherName, dispatcherSymbols,
                McdocHelpers.GetRootType(dispatcherName), json);
        }

        /// <summary>
        /// 用原始 dispatcher registry + McdocIndex 建立会话；dispatcherSymbols 为空时使用 Resource 的符号表。
        /// </summary>
        public void OpenMcdocTreeFromDispatcher(string gameVersion, string dispatcherRegistry,
            McdocIndex dispatcherIndex, McdocTypeIndex dispatcherSymbols = null, string json = null)
        {
            if (string.IsNullOrWhiteSpace(dispatcherRegistry))
            {
                throw new ArgumentException("dispatcherRegistry 不能为空", nameof(dispatcherRegistry));
            }
            var root = new McdocType
            {
                Kind = McdocTypeKind.Dispatcher,
                Registry = dispatcherRegistry,
                Indices = dispatcherIndex is null ? [] : [dispatcherIndex]
            };
            ResetMcdocSession(gameVersion, dispatcherRegistry, dispatcherSymbols, root, json);
        }

        private void ResetMcdocSession(string gameVersion, string entryId,
            McdocTypeIndex symbols, McdocType rootType, string json)
        {
            sessionSymbols = symbols ?? resource?.McdocTypes;
            defaultDocumentText = null;
            defaultDocumentDegraded = false;
            sessionRootType = rootType;
            EntryId = entryId;
            // 版本候选只在第一次建立；之后切实体/切 dispatcher 不能清空重填：
            // XAML 的版本下拉会在 Clear/Repopulate 期间连续触发 SelectionChanged，
            // 页面侧会跟着清实体列表，表现就是启动/切换时"假死"。
            if (GameVersionOptions.Count == 0)
            {
                FillGameVersionOptions();
            }
            // 版本只是"选中项"，这里落值不触发重建（紧接着就会 CreateDocument + Load）
            AdoptGameVersion(gameVersion);
            McdocExpandState.BeginSession(EntryId, this);
            McdocKeyMemory.Reset();
            CreateDocument();
            if (json is not null)
            {
                LoadMcdocTree(json);
            }
            else
            {
                LoadDefault();
            }
        }

        /// <summary>建一个会话（符号索引 + 版本 + 回写回调）。换版本时只换这一层，不重建文档内容。</summary>
        private void CreateDocument()
        {
            EnsureCollaborators();
            sessionFactory.CreateDocument();
        }

        /// <summary>
        /// 物化跑到不动点：每一轮写入都会重建一次文档，重建又会把派发器/动态索引解出新的必填字段
        /// （type_specific.type → ...entity_sub_predicate[[type]] → BoatPredicate.variant），
        /// 只跑一轮就会停在"解出来了但没落盘"。上限防环，超限必须留痕。
        /// </summary>
        private int MaterializeUntilStable(bool includeDisplayedDefaults = false, int maxPasses = 3)
        {
            return pipeline?.Materializer.MaterializeUntilStable(includeDisplayedDefaults, maxPasses) ?? 0;
        }

        /// <summary>
        /// 懒建节点第一次展开时补物化：刚建出来的子级里若有"必填 + 闭合候选"的字段（往往正是派发器的判别键），
        /// 立刻落盘再排一次重建，否则依赖它的兄弟 spread 会一直停在没有成员的状态。
        /// 这里只写值不重载（正在投影中），重建交给 ScheduleRebuild 延后一拍。
        /// </summary>
        private void OnChildrenBuilt(McdocTreeNode node)
        {
            if (syncCoordinator?.IsLoading == true || node is null)
            {
                return;
            }
            // 闸门内不丢弃、只登记：闸门结束后由管线补跑一次（McdocPipeline.DrainPendingChildBuilds）。
            // 丢弃会让新子树里的必填判别键永远不落盘 —— 表现是"加了元素，同层调度器成员一个都不出现"。
            pipeline?.NoteChildrenBuilt(node);
        }


        /// <summary>
        /// 文档根 JSON → 命令里那段 NBT：压成单行、剥掉最外层花括号、把"本来就合法"的键去引号。
        /// 物品页与实体页共用这一份 —— 之前各自抄，抄漏一处就是"填了内容生成出来还是裸对象"。
        /// </summary>
        protected static string BuildNbtBody(string json)
        {
            string text = (json ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                return string.Empty;
            }
            try
            {
                using System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(text);
                // 默认编码器会把引号/中文写成 \u0022、\u4E2D —— 那不是 SNBT 的转义，命令里会变成乱码。
                // UnsafeRelaxedJsonEscaping 只保留 JSON 必需的 \" 与 \\，中文原样带出去。
                text = System.Text.Json.JsonSerializer.Serialize(document.RootElement, CompactJsonOptions);
            }
            catch (System.Text.Json.JsonException)
            {
                // 右侧正在编辑、暂时还不是合法 JSON：只把换行压掉，别在这里抛
                text = text.Replace("\r", " ").Replace("\n", " ");
            }
            // SNBT 里普通标识符不需要引号；带冒号/空格的键（如 "minecraft:custom_model_data"）必须留着引号
            text = NbtKeyPattern.Replace(text, "$1$2$3");
            if (text.Length >= 2 && text[0] == '{' && text[^1] == '}')
            {
                text = text[1..^1];
            }
            return text;
        }

        private static readonly System.Text.Json.JsonSerializerOptions CompactJsonOptions = new()
        {
            WriteIndented = false,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        /// <summary>能直接裸写进 SNBT 的键：字母或下划线开头，只含字母数字下划线。</summary>
        private static readonly System.Text.RegularExpressions.Regex NbtKeyPattern =
            new("([{,])\"([A-Za-z_][A-Za-z0-9_]*)\"(\\s*:)", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>焦点离开行视图时把被推迟的重建 / 文本同步补跑一次（行视图与定时器都走这里）。</summary>
        public void FlushDeferredRebuild()
        {
            EnsureCollaborators();
            syncCoordinator.FlushDeferredRebuild();
        }

        /// <summary>
        /// 符号表残缺必须在界面上看得见：缺一份文档会让别处对它的引用与 #[id] 候选整片退化，
        /// 而这类失败以前只写进 Resource.McdocIndexFailures，没人读。
        /// </summary>
        private string IndexFailureSuffix()
        {
            var failures = resource?.McdocIndexFailures;
            var suffix = "";
            if (failures is { Count: > 0 })
            {
                // 低完整性级别进程连不上中完整性的语言服务器管道时，247 个文档会全部报同一句 Access denied；
                // 状态栏只显示前两条，必须先给出可操作的归因，不能让人误以为是 mcdoc 语法坏了。
                bool pipeAccessDenied = failures.Any(failure =>
                    !string.IsNullOrEmpty(failure)
                    && (failure.Contains("Access to the path is denied", StringComparison.OrdinalIgnoreCase)
                        || failure.Contains("拒绝访问", StringComparison.Ordinal)));
                suffix = pipeAccessDenied
                    ? " | ⚠ 索引失败 " + failures.Count + "：语言服务器管道访问被拒绝（当前进程完整性级别低于语言服务器；请检查工作区目录权限/完整性标签）"
                    : " | ⚠ 索引失败 " + failures.Count + "：" + string.Join("；", failures.Take(2));
            }
            // 符号表为空 = 任何 schema 都解不出来（页面只剩一份空文档）：这条必须看得见，
            // 否则"载入后没有内容"永远归因不到数据源上
            if (resource?.McdocTypes is { TypeDefCount: 0 })
            {
                suffix += " | ⚠ 符号表为空：mcdoc 索引还没建好（字段与候选都不可用）";
            }
            return suffix;
        }

        /// <summary>
        /// 起一份默认文档。文档从哪来由配置说了算（<c>Generator.&lt;EntryId&gt;</c>）：
        /// 配了入口文件就用它，没配 / 读不到才退回"代数按声明类型算出的默认值"。
        /// </summary>
        public void LoadDefault()
        {
            CreateDocument();
            // 运行数据（注册表 + 符号表）没就绪时求出来的默认文档只是降级品（调度器解不开 → any → {}）：
            // 记下来，等数据到位由 ScheduleRuntimeRefresh 重生成一次，否则页面会一直停在"没有内容"
            defaultDocumentDegraded = !IsRuntimeReady();
            var sourceNote = "";
            try
            {
                var entryAccepted = false;
                if (TryLoadEntryDocument(out var entryText, out var entrySource))
                {
                    // 入口文件的**根形状**必须与声明一致：模板数据坏了（现场：loot_table 的模板是一份
                    // "函数数组"，而根声明是 struct）时，整页会退化成 any 原始行，看着像"求解/渲染坏了"。
                    // 这种情形不许拿坏数据建树 —— 退回代数默认值并把原因摆在状态栏。
                    if (EntryDocumentMatchesRoot(entryText, out var mismatch))
                    {
                        // 入口文件就是这份文档本身：树/文本/默认值快照都按它来
                        defaultDocumentText = entryText;
                        LoadMcdocTree(entryText);
                        sourceNote = "入口文件：" + entrySource;
                        entryAccepted = true;
                    }
                    else
                    {
                        defaultDocumentDegraded = true;
                        sourceNote = "入口文件根形状与声明不符（" + mismatch + "，来自 " + entrySource + "），已按代数默认值生成";
                    }
                }
                if (!entryAccepted)
                {
                    var root = CurrentRootType();
                    // 求值与默认值生成必须共用同一个 runtime：misode 的 getDefault 在 struct 字段 / list 项 /
                    // tuple 项上也会先 simplifyType，否则 union 字段按"声明类型"取到的是被版本门控滤掉的成员（结果是 null）
                    var runtime = document.CreateRuntime();
                    // 默认文档与"缺省字段 ⊕ / 列表追加 / 动态键提交"同一个出口：写出来的就是代数对该类型的解。
                    // 解不出可物化的值（null）时也绝不写进文档：整份文档变 null 就是"载入后没有内容"
                    var value = McdocDefaults.Resolve(root, runtime);
                    defaultDocumentText = McdocJsonFormatter.Format(
                        McdocDefaults.CanMaterialize(value) ? value : McdocJsonValue.Object());
                    LoadMcdocTree(defaultDocumentText);
                    if (sourceNote.Length == 0)
                    {
                        sourceNote = "已按代数默认值生成";
                    }
                }
            }
            catch (Exception error)
            {
                defaultDocumentDegraded = true;
                McdocWriteTrace.Error("建树", error);
                MdocStatus = "建树失败：" + error.Message;
                return;
            }
            // 初次投影可能补全必填字段或调整缩进，用实际展示的文本识别是否仍是默认文档。
            defaultDocumentText = JsonText;
            // 文档来源必须摆在状态栏：只看到"没有内容"却不知道它本该从哪个文件来，等于没归因
            if (sourceNote.Length > 0)
            {
                MdocStatus = MdocStatus.Length > 0 ? sourceNote + " | " + MdocStatus : sourceNote;
            }
        }

        /// <summary>
        /// 入口文件的根形状是否与声明一致：结构要对象、列表/元组/原始数组要数组、any/解不开不判。
        /// 只做形状判（读文档第一层），不看字段 —— 目的是拦住"模板本身就是另一种资源"这类坏数据。
        /// </summary>
        private bool EntryDocumentMatchesRoot(string text, out string mismatch)
        {
            mismatch = "";
            var declared = McdocDefaults.ResolveType(CurrentRootType(),
                document?.CreateRuntime(), McdocDefaults.DefaultNode());
            if (declared is null || declared.Kind is McdocTypeKind.Any or McdocTypeKind.Unsafe)
            {
                return true;
            }
            if (!MdococJsonTryParse(text, out var parsed))
            {
                return true;   // 解析不了交给 LoadMcdocTree 去报语法错
            }
            return McdocHelpers.RootShapeMatches(parsed, declared, out mismatch);
        }

        private static bool MdococJsonTryParse(string text, out McdocJsonValue value)
        {
            value = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }
            try
            {
                value = CBHK.Utility.Data.Mcdoc.McdocJsonTextParser.Parse(text).Root;
                return value is not null;
            }
            catch (Exception)
            {
                return false;
            }
        }


        /// <summary>
        /// 入口文件：<c>Configuration.json</c> 的 <c>Generator</c> 段按"每个生成器一个键"给出初始文档位置
        /// —— 键 = <see cref="EntryId"/>（大小写不敏感），值 = 相对 BaseDirectory 的文件，
        /// 或"里面取 <see cref="EntryFileName"/>"的目录。
        /// 每次建默认文档都重新读配置文件：改完配置重开窗口即生效，不用重启。
        /// </summary>
        private bool TryLoadEntryDocument(out string text, out string source)
        {
            text = null;
            // 页面显式给的路径优先（世界生成页按选中的生成器切模板），否则查配置表
            var configured = string.IsNullOrWhiteSpace(EntryDocumentPathOverride)
                ? LookupEntryPath(EntryId)
                : EntryDocumentPathOverride;
            if (string.IsNullOrWhiteSpace(configured))
            {
                source = "入口文件未配置（Generator." + EntryId + "）";
                return false;
            }
            var full = Path.IsPathRooted(configured)
                ? configured
                : Path.Combine(AppContext.BaseDirectory ?? "", configured);
            if (Directory.Exists(full))
            {
                full = Path.Combine(full, EntryFileName);
            }
            source = ShowPath(full);
            if (!File.Exists(full))
            {
                source = "入口文件不存在：" + source;
                return false;
            }
            try
            {
                var raw = File.ReadAllText(full);
                // 0 字节的 empty.json 只是占位模板：它按"空文本 = {}"解析出来比代数默认值还空
                // （damage_type 会凭空多两条"缺少必填键"）。空文件按"没配"处理，真要空文档就显式写 {}。
                if (string.IsNullOrWhiteSpace(raw))
                {
                    source = "入口文件是空文件（按未配置处理）：" + source;
                    return false;
                }
                // 入口文件是"文档本身"：坏文本不许把页面顶成半成品（单根 + 可解析才收）
                if (!McdocJsonParser.TryParse(raw, out var parsed, out var syntaxError))
                {
                    source = "入口文件不是合法的单个 JSON 根：" + source + "（" + syntaxError?.Message + "）";
                    return false;
                }
                text = McdocJsonFormatter.Format(parsed);
                return true;
            }
            catch (Exception error)
            {
                McdocWriteTrace.Error("入口文件读取 " + source, error);
                source = "入口文件读取失败：" + source + "（" + error.Message + "）";
                return false;
            }
        }

        /// <summary>
        /// 取 <c>Generator</c> 段里这个入口的路径：**每次都从文件读**（配置改了立即生效），
        /// 配置文件不在了才退回 Init 已经解析好的那一份。
        /// </summary>
        private string LookupEntryPath(string entryId)
        {
            var entries = ReadGeneratorSection() ?? resource?.GenertorConfiguration;
            if (entries is null || entries.Count == 0)
            {
                return null;
            }
            if (entries.TryGetValue(entryId, out var exact) && !string.IsNullOrWhiteSpace(exact))
            {
                return exact;
            }
            // 入口名大小写各页面写法不一（旧管线按 ToLowerInvariant 存键），大小写不敏感地再找一次
            foreach (var pair in entries)
            {
                if (!string.IsNullOrWhiteSpace(pair.Value)
                    && string.Equals(pair.Key, entryId, StringComparison.OrdinalIgnoreCase))
                {
                    return pair.Value;
                }
            }
            return null;
        }

        /// <summary>读配置文件的 <c>Generator</c> 段；文件缺失/坏了返回 null（调用方退回 Init 解析的那一份）。</summary>
        private static Dictionary<string, string> ReadGeneratorSection()
        {
            try
            {
                var configPath = Path.Combine(AppContext.BaseDirectory ?? "", "Configuration.json");
                if (!File.Exists(configPath))
                {
                    return null;
                }
                return JObject.Parse(File.ReadAllText(configPath))["Generator"]?.ToObject<Dictionary<string, string>>();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>状态栏里显示"相对 BaseDirectory"的路径（用户对着资源目录找得到）。</summary>
        private static string ShowPath(string fullPath)
        {
            var baseDirectory = AppContext.BaseDirectory;
            if (string.IsNullOrEmpty(fullPath) || string.IsNullOrEmpty(baseDirectory))
            {
                return fullPath;
            }
            return fullPath.StartsWith(baseDirectory, StringComparison.OrdinalIgnoreCase)
                ? fullPath.Substring(baseDirectory.Length)
                : fullPath;
        }




        /// <summary>从文本重建树（切换版本 / 载入草稿时用）。</summary>
        public void LoadMcdocTree(string text)
        {
            EnsureCollaborators();
            syncCoordinator.LoadMcdocTree(text);
        }
        /// <summary>两个协作者访问页面私有状态的唯一通道（嵌套类可访问外层私有成员，接口本身保持 internal）。</summary>
        private sealed class HostAdapter : IMcdocTextSyncHost, IMcdocDocumentSessionHost
        {
            private readonly McdocGeneratorViewModelBase owner;

            public HostAdapter(McdocGeneratorViewModelBase owner)
            {
                this.owner = owner;
            }

            public Resource Resource => owner.resource;

            public McdocTypeIndex ActiveSymbols => owner.sessionSymbols ?? owner.resource.McdocTypes;

            public string EntryId => owner.EntryId;

            public string SelectedGameVersionName => owner.SelectedGameVersionName;

            public McdocTreeDocument Document
            {
                get => owner.document;
                set => owner.document = value;
            }

            public McdocPipeline Pipeline
            {
                get => owner.pipeline;
                set => owner.pipeline = value;
            }

            public McdocRowProjector Projector => owner.projector;

            public string JsonText
            {
                get => owner.JsonText;
                set => owner.JsonText = value;
            }

            public string MdocStatus
            {
                get => owner.MdocStatus;
                set => owner.MdocStatus = value;
            }

            public bool NeedsRuntimeRefresh
            {
                get => owner.needsRuntimeRefresh;
                set => owner.needsRuntimeRefresh = value;
            }

            public bool DefaultDocumentDegraded
            {
                get => owner.defaultDocumentDegraded;
                set => owner.defaultDocumentDegraded = value;
            }

            public string DefaultDocumentText
            {
                get => owner.defaultDocumentText;
                set => owner.defaultDocumentText = value;
            }

            public McdocType CurrentRootType()
            {
                return owner.CurrentRootType();
            }

            public bool IsRuntimeReady()
            {
                return owner.IsRuntimeReady();
            }

            public void RefreshWithReadyRuntime()
            {
                owner.RefreshWithReadyRuntime();
            }

            public void CancelRuntimeRefresh()
            {
                owner.CancelRuntimeRefresh();
            }

            public void ScheduleRuntimeRefresh()
            {
                owner.ScheduleRuntimeRefresh();
            }

            public int MaterializeUntilStable(bool includeDisplayedDefaults = false, int maxPasses = 3)
            {
                return owner.MaterializeUntilStable(includeDisplayedDefaults, maxPasses);
            }

            public string IndexFailureSuffix()
            {
                return owner.IndexFailureSuffix();
            }

            public void FillGameVersionOptions()
            {
                owner.FillGameVersionOptions();
            }

            public void LoadDefault()
            {
                owner.LoadDefault();
            }
        }

        #endregion

        #region Event
        partial void OnSelectedGameVersionOptionChanged(EnumMember value)
        {
            if (value?.Name is { Length: > 0 } version)
            {
                ApplyGameVersion(version);
            }
        }

        /// <summary>编辑器里改了文本：防抖 300ms 后重建树。</summary>
        partial void OnJsonTextChanged(string value)
        {
            if (syncCoordinator != null && syncCoordinator.SuppressReload)
            {
                return;
            }
            syncCoordinator?.ScheduleReload();
        }
        #endregion
    }
}
