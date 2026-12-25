using CBHK.Model.Data;
using CBHK.Utility.Data.JsonText;
using CBHK.Utility.Data.Mcdoc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace CBHK.ViewModel.Generator
{
    /// <summary>文本同步协调器只通过这份窄契约访问页面状态（document / pipeline / 投影 / 状态栏等）。</summary>
    internal interface IMcdocTextSyncHost
    {
        string EntryId { get; }
        string JsonText { get; set; }
        string MdocStatus { get; set; }
        McdocTreeDocument Document { get; }
        McdocPipeline Pipeline { get; }
        McdocRowProjector Projector { get; }
        McdocType CurrentRootType();
        bool IsRuntimeReady();
        bool NeedsRuntimeRefresh { get; }
        bool DefaultDocumentDegraded { get; }
        void RefreshWithReadyRuntime();
        void CancelRuntimeRefresh();
        void ScheduleRuntimeRefresh();
        int MaterializeUntilStable(bool includeDisplayedDefaults = false, int maxPasses = 3);
        string IndexFailureSuffix();
    }

    /// <summary>
    /// 编辑器 ↔ 树文本同步、波浪线、防抖定时器、同步门控旗标与定向重建的唯一实现。
    /// 原先都长在 McdocGeneratorViewModelBase 里；搬移保持原有执行顺序、旗标语义与状态栏文案。
    /// </summary>
    internal sealed class McdocTextSyncCoordinator
    {
        #region Field
        private readonly IMcdocTextSyncHost host;

        private System.Windows.Threading.DispatcherTimer reloadTimer;
        /// <summary>回写文本时置位，避免"文本变化 → 重建 → 回写 → 再重建"的环。</summary>
        private bool suppressReload;

        /// <summary>
        /// 建树 / 局部重建期间置位。构建期给节点赋值（枚举默认项、bool 初值、union 分支镜像）也会触发
        /// NodeValueChanged，此时若按"用户编辑"回写，就会把可选字段凭空插进用户的 JSON。
        /// </summary>
        private bool loading;

        /// <summary>最近一次"树 ↔ 文本"已经同步过的文本：编辑器回调命中它就直接返回（抑制环 + 省一次 diff）。</summary>
        private string lastSyncedText;

        /// <summary>编辑器里还有树没消化的文本（用户正在打字 / 防抖还没跑）。</summary>
        private bool textPendingSync;

        /// <summary>上一次解析失败（右侧 JSON 现在是语法错误）。</summary>
        private bool textParseFailed;

        /// <summary>正在把编辑器文本吃进树：期间的树侧回写不再触发二次消化。</summary>
        private bool digestingText;

        /// <summary>树 → 文本：不走防抖，直接回写（并抑制反向重建）。</summary>
        private JsonTextEditor jsonEditor;
        /// <summary>JSON 语法错误的波浪线（复用 WaveUnderlineBackgroundRenderer）。</summary>
        private McdocJsonSyntaxErrorOverlay syntaxOverlay;

        /// <summary>整篇写回串行化：写回过程中又被请求时只记下来，外层收尾时补跑一次（取最后一次状态）。</summary>
        private bool syncInFlight;
        private bool syncPending;

        /// <summary>
        /// AST 与文本必须同代：不同代就按当前文本重解析（并留痕）。这是"重解析只能来自当前文本"的执行点。
        /// </summary>
        private int lastTextGeneration = -1;
        private int lastProjectionGeneration = -1;

        /// <summary>文本通道走了多少次快路径 / 回落（常开计数，状态栏与探针共用）。</summary>
        private int syncFastCount;
        private int syncFallbackCount;
        private string syncDebugSuffix = "";

        /// <summary>正在把"右侧脏区域"对齐成合法文本：期间不再触发新的修复/同步。</summary>
        private bool resolvingText;

        private bool rebuildScheduled;

        /// <summary>因为"正在打字"被推迟的重建：失焦时补跑一次。</summary>
        private bool rebuildDeferred;

        private System.Windows.Threading.DispatcherTimer deferredFlushTimer;

        /// <summary>焦点在行内编辑器里被推迟的"文本 → 树"同步。</summary>
        private bool syncDeferred;

        private McdocTreeNode pendingRebuildAnchor;

        private McdocTreeNode lastSplicedNode;
        #endregion

        internal McdocTextSyncCoordinator(IMcdocTextSyncHost host)
        {
            this.host = host;
        }

        #region Property
        /// <summary>最近一次文本通道的结果摘要（探针与状态栏调试后缀都读它）。</summary>
        public string SyncDebugSuffix => syncDebugSuffix;

        public int SyncFastCount => syncFastCount;

        public int SyncFallbackCount => syncFallbackCount;

        /// <summary>文本通道此刻处于哪个阶段（只读派生，不改变任何既有闸门的行为）。</summary>
        public McdocSyncPhase SyncPhase
        {
            get
            {
                if (syncInFlight || digestingText)
                {
                    return McdocSyncPhase.Digesting;
                }
                if (loading || rebuildScheduled)
                {
                    return McdocSyncPhase.Rebuilding;
                }
                if (syncDeferred || rebuildDeferred || textPendingSync)
                {
                    return McdocSyncPhase.Deferred;
                }
                if (suppressReload || resolvingText)
                {
                    return McdocSyncPhase.Pushing;
                }
                return McdocSyncPhase.Idle;
            }
        }

        internal bool IsLoading
        {
            get => loading;
            set => loading = value;
        }

        internal bool SuppressReload
        {
            get => suppressReload;
            set => suppressReload = value;
        }

        internal JsonTextEditor Editor => jsonEditor;

        internal bool IsTextReady => !textPendingSync && !textParseFailed && !digestingText;

        internal bool HasPendingText => textParseFailed || textPendingSync;

        internal bool IsDigestingText => digestingText;
        #endregion

        #region Method
        /// <summary>
        /// 编辑器文本 → VM 的通道。AvalonEdit 的 Text 不是依赖属性，没法用 Binding，
        /// 由 McdocJsonEditorHost 在 Attach 时挂 TextChanged 回调进来。
        /// </summary>
        public void OnJsonEditorTextChanged(string text)
        {
            if (suppressReload)
            {
                return;
            }
            if (text == host.JsonText)
            {
                return;
            }
            if (text == lastSyncedText)
            {
                textPendingSync = false;
                return;
            }
            // 用户输入还没被树消化：这期间树侧任何"整篇重排"都会把它顶回去
            textPendingSync = true;
            PushJsonText(text);      // 置 suppressReload，避免 OnJsonTextChanged 重复调度
            ScheduleReload();
        }

        /// <summary>
        /// 把编辑器里挂着的文本吃进树（树侧要写文本之前先调它）。
        /// 返回 false = 文本现在是语法错误，树侧必须放弃这次回写，不许把旧 JSON 顶回去。
        /// </summary>
        private bool DigestEditorText()
        {
            if (jsonEditor is null || digestingText)
            {
                return !textParseFailed;
            }
            string text = jsonEditor.Text;
            // 粘贴常常带进"看不见的空白"（BOM / 不换行空格 / 全角空格）：它们会让严格解析直接判非法，
            // 现象就是"粘贴了一大段合法 JSON，左侧树一动不动"。这里先归一再解析，并把归一后的文本写回编辑器
            // （只动空白类字符，不碰任何值，状态栏说明发生了归一化）。
            McdocJsonTextParseResult parse = McdocJsonTextParser.NormalizeAndParse(text);
            if (parse.ReplacedInvisible > 0)
            {
                text = parse.Text;
                bool wasSuppressed = suppressReload;
                suppressReload = true;
                try
                {
                    PushJsonText(text);
                    jsonEditor.Reload(text);
                }
                finally
                {
                    suppressReload = wasSuppressed;
                }
                host.MdocStatus = McdocJsonTextParser.NormalizeStatus(parse.ReplacedInvisible, true);
            }
            if (!parse.Parsed)
            {
                textParseFailed = true;
                textPendingSync = true;
                ShowSyntaxError(parse.SyntaxError);
                return false;
            }
            textParseFailed = false;
            bool wasDigesting = digestingText;
            digestingText = true;
            try
            {
                ApplyTextToTree(text, null);
            }
            finally
            {
                digestingText = wasDigesting;
            }
            return true;
        }

        internal void ScheduleReload()
        {
            if (reloadTimer is null && !EnsureTimer())
            {
                return;
            }
            // 小文档 120ms 就够；大文档（连续输入 + 长文本）放宽到 300ms，避免每次击键都 diff 整篇
            reloadTimer.Interval = TimeSpan.FromMilliseconds((host.JsonText?.Length ?? 0) > 40000 ? 300 : 120);
            reloadTimer.Stop();
            reloadTimer.Start();
        }

        /// <summary>
        /// 文本 → 树：先校验（调用方已做），再走增量同步（值快路径 / 子树重建）。
        /// 差量不可用（补丁过多、路径对不上）时回退整树重建。
        /// </summary>
        private void ApplyTextToTree(string text, McdocJsonValue parsedText)
        {
            McdocTreeDocument document = host.Document;
            if (document is null)
            {
                LoadMcdocTree(text);
                return;
            }
            // 文本没有真的变（树编辑回写引起的排版）：不要重解析，更不要换 AST
            if (text == lastSyncedText)
            {
                return;
            }
            McdocJsonValue newRoot = parsedText;
            if (jsonEditor is not null)
            {
                syntaxOverlay?.Clear();
                // 快照可能落后于编辑器（防抖 tick 读的是 VM 副本）：绝不能用旧文本覆盖编辑器/AST，
                // 一律以编辑器当前文本为准重解析 —— "重解析只能来自当前文本"
                string liveText = jsonEditor.Text ?? "";
                if (!string.Equals(liveText, text, StringComparison.Ordinal))
                {
                    McdocWriteTrace.Log("消化文本快照过期", null,
                        "快照=" + (text?.Length ?? 0) + " 编辑器=" + liveText.Length + "，以编辑器为准");
                    text = liveText;
                }
                // 增量优先：只重解析改动落点所在的顶层成员，其余 AST 原样复用；
                // 跨成员 / 换形状 / 整篇替换由它自己回落成整篇解析
                bool incrementalOk;
                using (McdocWriteTrace.Stage("sync.incremental"))
                {
                    incrementalOk = jsonEditor.State.TryIncrementalReparse(text);
                }
                if (!incrementalOk)
                {
                    using (McdocWriteTrace.Stage("sync.reparse"))
                    {
                        jsonEditor.State.Reparse();
                    }
                }
                newRoot = jsonEditor.State.Root;
            }

            McdocSyncStats stats;
            bool applied;
            // 根层成员差分会在同步期间**新建节点**（新键 / 未声明键）：那些 Prepare 里的赋值不是用户编辑，
            // 不许写回文本（"建树期不能回写文本"）。整段用 loading 压住，跟 RebuildTargeted 一致。
            bool wasSyncLoading = loading;
            loading = true;
            try
            {
                applied = McdocSyncEngine.TryApply(document, newRoot, out stats) && !stats.Fallback;
            }
            finally
            {
                loading = wasSyncLoading;
            }
            if (applied)
            {
                bool wasLoading = loading;
                loading = true;
                List<McdocTreeNode> dependents = new List<McdocTreeNode>();
                int parentRebuilds = 0;
                int droppedDerivedContainers = 0;
                try
                {
                    document.Validate();
                    // 值补丁只改 node.Json，靠这个键求值的兄弟子树不会自己重新求值：
                    // 右侧把 block 改成 "" 之后，左侧 properties 还按旧方块渲染（键↔行双射当场破）。
                    // 必须在投影之前跑，投影才量得到新子树。
                    dependents = host.Pipeline?.RebuildDependents(stats.PatchedNodes,
                        out parentRebuilds, out droppedDerivedContainers) ?? dependents;
                }
                finally
                {
                    loading = wasLoading;
                }
                foreach (McdocTreeNode node in stats.PatchedNodes)
                {
                    host.Projector.Find(node)?.RefreshHead();
                }
                foreach (McdocTreeNode node in dependents)
                {
                    host.Projector.Find(node)?.RefreshHead();
                }
                McdocProjectionSync.Apply(host.Projector, document, stats);
                if (parentRebuilds > 0 || droppedDerivedContainers > 0)
                {
                    // 派生容器/父级形状换了：局部拼接不足以换掉已展开子行与行命令，整表对账。
                    host.Projector.Reset(document.ProjectionRoots);
                }
                textPendingSync = false;
                textParseFailed = false;
                if (dependents.Count > 0)
                {
                    // 重建会物化判别键（往文档里写值）：屏幕上的文本必须整篇对齐这一代，
                    // 只 Push 一份快照会让两侧不同代（复制/保存导出的是上一份）
                    SyncJsonText();
                }
                else
                {
                    // 消化过程中树侧可能已经整篇回写过（物化必填键 / 重建后重排）：以编辑器当前文本为准，
                    // 拿进来时的快照回写会让 JsonText 与屏幕上的 JSON 不同代（复制/保存导出的是上一份）
                    PushJsonText(jsonEditor?.Text ?? text);
                    lastSyncedText = host.JsonText;
                }
                RecordSync(stats);
                return;
            }
            RecordSync(stats);
            LoadMcdocTree(text);
            lastSyncedText = host.JsonText;
        }

        /// <summary>文本通道结果记账：常开计数 + 一行可读摘要（回落原因不再只藏在 trace 里）。</summary>
        private void RecordSync(McdocSyncStats stats)
        {
            if (stats is null)
            {
                return;
            }
            if (stats.Fallback)
            {
                syncFallbackCount++;
            }
            else
            {
                syncFastCount++;
            }
            syncDebugSuffix = "sync fast#" + syncFastCount + " fallback#" + syncFallbackCount
                + " anchors#" + stats.StructureAnchors + " rebuilt#" + stats.RebuiltNodes
                + " item#" + stats.ItemOps + " member#" + stats.MemberOps
                + " patch#" + stats.ValuePatches + " unbuilt#" + stats.UnbuiltPatches
                + " ms#" + stats.ElapsedMs + " phase=" + SyncPhase
                + (stats.Fallback && !string.IsNullOrEmpty(stats.FallbackReason) ? " why=" + stats.FallbackReason : "");
            McdocWriteTrace.Log("sync 结果", null, syncDebugSuffix);
            if (McdocWriteTrace.StatsEnabled)
            {
                host.MdocStatus = syncDebugSuffix;
            }
        }

        private bool EnsureTimer()
        {
            reloadTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(120)
            };
            reloadTimer.Tick += (_, _) =>
            {
                reloadTimer.Stop();
                try
                {
                    SyncTextToTree();
                }
                catch (Exception error)
                {
                    McdocWriteTrace.Error("解析文本", error);
                    host.MdocStatus = "解析失败：" + error.Message;
                }
            };
            return true;
        }

        /// <summary>
        /// 文本 → 树的唯一出口（防抖 tick 与门禁探针共用）：解析 + 差量同步 + 投影收敛。
        /// 返回 false = 文本还是语法错误（树按设计一动不动）。
        /// </summary>
        public bool SyncTextToTree()
        {
            // 优先读编辑器当前文本：VM 的 JsonText 副本可能落后（落后就会用旧文本重解析）
            string text = jsonEditor is not null ? jsonEditor.Text : host.JsonText;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }
            // 粘贴带进的"看不见的空白"（BOM / 不换行空格 / 全角空格）在这里**必须**先归一：
            // 防抖 tick 走的就是这个出口（OnJsonEditorTextChanged → ScheduleReload → SyncTextToTree），
            // 严格解析会直接判非法 → 树按契约冻死 → 用户看到的是"粘贴整篇，左侧一动不动"。
            // 归一后写回编辑器：否则屏幕留着脏字符、模型是归一文本，下一次比对又判"不同代"。
            McdocJsonTextParseResult parse = McdocJsonTextParser.NormalizeAndParse(text, "SyncTextToTree", "sync.parse");
            if (parse.ReplacedInvisible > 0)
            {
                text = parse.Text;
                if (jsonEditor is not null)
                {
                    bool wasSuppressed = suppressReload;
                    suppressReload = true;
                    try
                    {
                        PushJsonText(text);
                        jsonEditor.Reload(text);
                    }
                    finally
                    {
                        suppressReload = wasSuppressed;
                    }
                }
                host.MdocStatus = McdocJsonTextParser.NormalizeStatus(parse.ReplacedInvisible, true);
            }
            // 语法检查用 System.Text.Json（TryParse 里就是它）：错误就只画波浪线 + 状态，树一动不动
            if (!parse.Parsed)
            {
                ShowSyntaxError(parse.SyntaxError);
                return false;
            }
            // 焦点还在行内编辑器里：这一刻只验证语法，别把树拼回去 —— 拼接/重建会把承载光标的行换掉
            // （用户"每敲一个字符就丢焦点"）。改由焦点离开时的补跑接手。
            if (IsTextEditorFocused())
            {
                syncDeferred = true;
                ArmDeferredFlush();
                return false;
            }
            syntaxOverlay?.Clear();
            using (McdocWriteTrace.Stage("sync.applyText"))
            {
                ApplyTextToTree(text, parse.Value);
            }
            // 消化完最后一次落地：AST 与文本、投影与文档都必须同代
            EnsureTextGeneration();
            EnsureProjectionMatchesDocument();
            return true;
        }

        private void ShowSyntaxError(McdocJsonParser.SyntaxError error)
        {
            if (error is null)
            {
                return;
            }
            syntaxOverlay?.Show(error);
            host.MdocStatus = "JSON 语法错误：第 " + error.Line + " 行第 " + error.Column + " 列 — " + error.Message;
        }

        /// <summary>页面把 JSON 编辑器交给 VM：之后值编辑只重排文本，不整树重建。</summary>
        public void AttachJsonEditor(JsonTextEditor editor)
        {
            if (!ReferenceEquals(jsonEditor, editor))
            {
                host.CancelRuntimeRefresh();
                if (jsonEditor != null)
                {
                    jsonEditor.Unloaded -= RuntimeEditorUnloaded;
                    jsonEditor.Loaded -= RuntimeEditorLoaded;
                }
                editor.Unloaded += RuntimeEditorUnloaded;
                editor.Loaded += RuntimeEditorLoaded;
                syntaxOverlay?.Clear();
                syntaxOverlay = null;
            }
            jsonEditor = editor;
            syntaxOverlay ??= new McdocJsonSyntaxErrorOverlay(editor);
            // 挂载时把当前 JSON 灌进编辑器（原来靠 Binding 的单向推送，现在改为显式）
            if (!string.IsNullOrEmpty(host.JsonText))
            {
                suppressReload = true;
                try
                {
                    if (editor.Text != host.JsonText)
                    {
                        editor.Reload(host.JsonText);
                    }
                }
                finally
                {
                    suppressReload = false;
                }
            }
            // 运行数据可能刚到位：先把降级的默认文档重生成一次（内部已经建过树），别再按旧文本建第二遍
            if (host.IsRuntimeReady() && (host.NeedsRuntimeRefresh || host.DefaultDocumentDegraded))
            {
                host.RefreshWithReadyRuntime();
            }
            else if (!string.IsNullOrEmpty(host.JsonText))
            {
                // 编辑器已经解析了一份 AST：让树改用同一份，否则树上改的值与文本里的 JSON 是两棵树，
                // Reformat 输出永远是挂载那一刻的内容
                LoadMcdocTree(host.JsonText);
            }
            else
            {
                SyncJsonText();
            }
            host.ScheduleRuntimeRefresh();
        }

        private void RuntimeEditorUnloaded(object sender, RoutedEventArgs args)
        {
            host.CancelRuntimeRefresh();
        }

        private void RuntimeEditorLoaded(object sender, RoutedEventArgs args)
        {
            host.ScheduleRuntimeRefresh();
        }

        /// <summary>树 → 文本：一拍内只允许一次整篇写回，写回过程中再来的请求合并到收尾那一次。</summary>
        public void SyncJsonText()
        {
            if (syncInFlight)
            {
                syncPending = true;
                return;
            }
            syncInFlight = true;
            try
            {
                SyncJsonTextOnce();
                if (!syncPending)
                {
                    return;
                }
                syncPending = false;
                SyncJsonTextOnce();
            }
            finally
            {
                syncInFlight = false;
                syncPending = false;
            }
        }

        /// <summary>写回之后文本必须仍是一个根：不许靠事后修，必须留痕。</summary>
        private void EnsureTextGeneration()
        {
            if (jsonEditor is null)
            {
                return;
            }
            // 没换代就不可能不同代：O(1) 跳过（大文档上每次防抖都扫全树是纯浪费）
            if (jsonEditor.State.Generation == lastTextGeneration)
            {
                return;
            }
            lastTextGeneration = jsonEditor.State.Generation;
            if (jsonEditor.State.IsInStepWithDocument)
            {
                return;
            }
            McdocWriteTrace.Log("AST 与文本不同代，按当前文本重解析", null,
                "AST文本长=" + (jsonEditor.State.RootText?.Length ?? 0) + " 编辑器=" + (jsonEditor.Text ?? "").Length);
            jsonEditor.State.Reparse();
        }

        private void VerifyJsonTextGeneration(string source)
        {
            if (!McdocWriteTrace.Enabled)
            {
                return;   // 诊断：不进生产热路径
            }
            if (string.IsNullOrWhiteSpace(host.JsonText))
            {
                return;
            }
            if (McdocJsonParser.TryParse(host.JsonText, out _, out McdocJsonParser.SyntaxError syntaxError))
            {
                return;
            }
            host.MdocStatus = "文本与树不同代（" + source + "）：" + syntaxError.Message;
            McdocWriteTrace.Log(source + " 写回后文本不可解析", null,
                syntaxError.Message + " | 长度=" + host.JsonText.Length);
        }

        private void SyncJsonTextOnce()
        {
            using (McdocWriteTrace.Stage("text.sync"))
            {
                // 树 → 文本：这一刻两边是一致的，记下来（用户输入不会被误判成"已同步"）
                if (jsonEditor is not null)
                {
                    EnsureTextGeneration();
                    // 有未消化的输入：先吃进树再回写；吃不进去（语法错误）就放弃 ——
                    // 以前这里无条件 Reformat，用户删掉整行 + 末尾逗号的编辑会被旧 JSON 立刻顶回去
                    if ((textPendingSync || textParseFailed) && !DigestEditorText())
                    {
                        host.MdocStatus = "右侧 JSON 有语法错误，已跳过同步（改对后会自动接上）";
                        return;
                    }
                    // 自己重排文本不是"用户在编辑器里输入"：整段压住回写通道。
                    // 否则 Reformat 抬起的 TextChanged 会撞上旧的 JsonText → 防抖重建，
                    // 把行实例整批换掉（滚动/展开/选中全丢，ui-gate S3 的行原位断言直接红）。
                    suppressReload = true;
                    try
                    {
                        // 整篇替换会让语法波浪线的锚点失效（下一次绘制直接抛异常），先摘掉
                        syntaxOverlay?.Clear();
                        // 结构编辑只脏一层子树时，只重排那段子树、只替换它自己那段字符（1MB 档整篇格式化是 5.4 万个节点）
                        if (TrySpliceDirtySubtree())
                        {
                            host.JsonText = jsonEditor.Text;
                            lastSyncedText = host.JsonText;
                            EnsureProjectionMatchesDocument(lastSplicedNode);
                            lastSplicedNode = null;
                            VerifyJsonTextGeneration("SyncJsonText(子树)");
                            return;
                        }
                        // 模型根被**整篇替换**过时（根 union 切支 / 根标量编辑走 ReplaceRoot），
                        // 编辑器里还是上一代 AST —— 直接 Reformat 只会把旧文本重排一遍，右侧就停在旧形状上。
                        // 这里按"视图同代"先对账：不一致就先把模型这一代灌进编辑器。
                        string modelText;
                        // 同一遍输出顺带拿到"每个节点在目标文本里的区间"：写回时靠它把锚点落到正确位置，
                        // 不用写完再全文解析一遍
                        Dictionary<McdocJsonValue, McdocJsonSpan> modelSpans = new Dictionary<McdocJsonValue, McdocJsonSpan>();
                        using (McdocWriteTrace.Stage("text.format"))
                        {
                            modelText = McdocJsonFormatter.Format(host.Document.RootJson, 2, modelSpans);
                        }
                        // 模型这一代格式化后与"上次落到屏幕上的那份文本"逐字相同 ⇒ 右侧已经是同代文本，
                        // 不必再全文 Parse 一遍对账、也不必 Reformat（实测这两步占每次交互 2–7ms）。
                        if (jsonEditor.State.IsInStepWithDocument
                            && string.Equals(modelText, lastSyncedText, StringComparison.Ordinal))
                        {
                            host.JsonText = jsonEditor.Text;
                            EnsureProjectionMatchesDocument();
                            return;
                        }
                        bool reconciled = false;
                        using (McdocWriteTrace.Stage("text.reconcile"))
                        {
                            // 锚点就是坐标：编辑器 AST 与模型是同一批对象、文本也与 AST 同代 ⇒ 两边必然同代。
                            // 不再整篇 Parse 一遍比文本（1MB 档那是 80ms + 5.4 万条区间）。
                            reconciled = !ReferenceEquals(jsonEditor.State.Root, host.Document.RootJson)
                                || !jsonEditor.State.IsInStepWithDocument;
                        }
                        if (reconciled)
                        {
                            // 编辑器这一代已经不代表模型（形状不同）：写同步 + 把状态的 Root 直接指向模型
                            McdocWriteTrace.Log("编辑器文本落后于模型，按模型整篇同步", null, "model=" + modelText.Length);
                            jsonEditor.AdoptModel(host.Document.RootJson, modelText, modelSpans);
                        }
                        else
                        {
                            // 只换真正变过的那一段：其余文本、锚点、波浪线、滚动位置全部原地不动
                            using (McdocWriteTrace.Stage("text.splice"))
                            {
                                jsonEditor.SpliceModelText(modelText, modelSpans);
                            }
                        }
                        host.JsonText = jsonEditor.Text;
                    }
                    finally
                    {
                        suppressReload = false;
                    }
                    lastSyncedText = host.JsonText;
                    EnsureProjectionMatchesDocument();
                    VerifyJsonTextGeneration("SyncJsonText");
                    McdocWriteTrace.LogText("SyncJsonText 编辑器文本",
                        host.JsonText, true);
                    McdocWriteTrace.LogText("SyncJsonText document.RootJson 键",
                        McdocWriteTrace.Keys(host.Document.RootJson));
                    return;
                }
                PushJsonText(McdocJsonFormatter.Format(host.Document.RootJson));
                lastSyncedText = host.JsonText;
            }
        }

        /// <summary>
        /// 子树级写回：结构编辑（加一条列表项、切一个分支）只脏一层子树时，只重排那段子树、只替换它自己那段字符。
        /// 前置条件任一不成立（没有脏标记 / 物化写到了别处 / 锚点不在 / 编辑器文本不同代）就返回 false，
        /// 调用方照旧走整篇格式化 —— 那条路永远是正确性兜底，只是贵。
        /// </summary>
        private bool TrySpliceDirtySubtree()
        {
            McdocTreeDocument document = host.Document;
            if (jsonEditor is null || document is null)
            {
                return false;
            }
            McdocTreeNode dirty = document.TakeTextDirtyNode(out McdocJsonValue removedItem);
            if (dirty is null)
            {
                return false;
            }
            JsonTextState state = jsonEditor.State;
            // 条目级：列表尾部增/删一条时文本里只需要插入或抹掉这一条 —— 重排整个数组在 1MB 档就是一次全文格式化
            if (dirty.Json is not null)
            {
                if (removedItem is not null && state.SpliceItemDelete(document.RootJson, dirty.Json, removedItem))
                {
                    lastSplicedNode = dirty;
                    McdocWriteTrace.Log("条目级写回命中", null, "path=" + (dirty.JsonPath ?? "?") + " 删除一条");
                    return true;
                }
                if (state.SpliceItemInsert(document.RootJson, dirty.Json))
                {
                    lastSplicedNode = dirty;
                    McdocWriteTrace.Log("条目级写回命中", null, "path=" + (dirty.JsonPath ?? "?") + " 追加一条");
                    return true;
                }
            }
            // 脏节点自己可能刚被重建（换成了新的 AST 对象，还没有锚点）：往上爬到最近一个有锚点的祖先，
            // 那一层的文本区间一定包含这次变化
            McdocTreeNode node = dirty;
            while (node is not null && node.Json is not null
                && !state.TryGetCurrentSpan(node.Json, out _, out _))
            {
                node = node.Parent;
            }
            if (node?.Json is null)
            {
                return false;
            }
            if (!state.SpliceSubtree(document.RootJson, node.Json))
            {
                return false;
            }
            lastSplicedNode = node;
            McdocWriteTrace.Log("子树写回命中", null,
                "path=" + (node.JsonPath ?? "?") + " dirty=" + (dirty.JsonPath ?? "?"));
            return true;
        }

        /// <summary>
        /// 树侧操作撞上右侧语法错误时的唯一修复出口（README §2.7 的契约）：
        /// 定位"能包含住脏区域的最小完整结构"→ 用左侧（模型）里同一份结构整段替换 → 严格解析验收 → 整篇写回 → 排版。
        /// 不猜字符、不补逗号引号；定位不到可替换的结构就返回 false（调用方保持"只动模型、不动文本"的旧行为）。
        /// 值编辑必须在调用前先把值落进模型（ApplyNodeValue），否则替换出去的还是旧值。
        /// </summary>
        internal bool TryResolveDirtyText(McdocTreeNode edited)
        {
            if (jsonEditor is null || resolvingText || loading)
            {
                return false;
            }
            if (!textParseFailed && !textPendingSync)
            {
                return false;
            }
            // 用户正在右侧打字：这一刻不动他的文本（与"推迟重建"同一条政策）
            if (IsTextEditorFocused())
            {
                return false;
            }
            string text = jsonEditor.Text ?? "";
            // 文本其实是合法的（只是还没消化）：交给既有的消化/同步通道
            if (McdocJsonParser.TryParse(text, out _, out McdocJsonParser.SyntaxError error))
            {
                return false;
            }

            int offset = error is null ? text.Length : McdocJsonRegions.OffsetOf(text, error.Line, error.Column);
            McdocJsonRegion dirty;
            if (!McdocJsonRegions.TryFindEnclosing(text, offset, out dirty))
            {
                return false;
            }

            // 本次改动落在脏容器里 → 只换这一段（容器外的用户文本原样保留）；
            // 落在外面 → 整篇以模型为准（两侧只能二选一，硬拼会写出半成品）。
            List<object> editedSegments = SegmentsOf(edited);
            bool localMerge = McdocJsonRegions.CommonPrefixLength(dirty.Segments, editedSegments) == dirty.Segments.Count;
            string resolved = null;
            if (localMerge)
            {
                McdocJsonValue replacement = McdocJsonRegions.Resolve(host.Document.RootJson, dirty.Segments);
                if (replacement is not null)
                {
                    resolved = McdocJsonRegions.Splice(text, dirty, replacement);
                }
            }
            resolved ??= McdocJsonFormatter.Format(host.Document.RootJson);
            // 写出去之前再验收一次：宁可不动，也不给用户一份半成品
            if (!McdocJsonParser.TryParse(resolved, out _, out _))
            {
                return false;
            }

            resolvingText = true;
            try
            {
                // 整篇替换会杀掉语法波浪线的锚点，先摘掉
                syntaxOverlay?.Clear();
                suppressReload = true;
                try
                {
                    jsonEditor.Reload(resolved);      // 换一代 AST；写完校验与锚点重建都在 WriteWholeText 里
                }
                finally
                {
                    suppressReload = false;
                }
                host.JsonText = jsonEditor.Text;
                textPendingSync = false;
                textParseFailed = false;
                bool wasLoading = loading;
                loading = true;
                try
                {
                    using (McdocWriteTrace.Stage("vm.dirtyReload"))
                    {
                        host.Document.Load(host.CurrentRootType(), jsonEditor.State.Root);
                    }
                }
                finally
                {
                    loading = wasLoading;
                }
                host.MaterializeUntilStable();
                host.Projector.Reset(host.Document.ProjectionRoots);
                SyncJsonText();     // 最后排版：Reformat 一次并记下"已同步的那一代"
                EnsureProjectionMatchesDocument();
                host.MdocStatus = "右侧 JSON 有语法错误，已按左侧对齐脏区域（" + dirty.Path + "）并排版";
                McdocWriteTrace.Log("右侧脏区域已对齐", edited,
                    "容器=" + dirty.Path + " 闭合=" + dirty.Closed + " 原长=" + text.Length + " 新长=" + resolved.Length);
                return true;
            }
            finally
            {
                resolvingText = false;
            }
        }

        /// <summary>节点 → 段路径（<c>$.a.b[0]</c>）。解析不出来就返回空列表（= 走"整篇以模型为准"口径）。</summary>
        private static List<object> SegmentsOf(McdocTreeNode node)
        {
            List<object> segments = new List<object>();
            string path = node?.JsonPath;
            if (string.IsNullOrEmpty(path) || path[0] != '$')
            {
                return segments;
            }
            int index = 1;
            while (index < path.Length)
            {
                if (path[index] == '.')
                {
                    int end = index + 1;
                    while (end < path.Length && path[end] != '.' && path[end] != '[') end++;
                    segments.Add(path.Substring(index + 1, end - index - 1));
                    index = end;
                }
                else if (path[index] == '[')
                {
                    int close = path.IndexOf(']', index);
                    if (close < 0)
                    {
                        return [];
                    }
                    if (!int.TryParse(path.Substring(index + 1, close - index - 1), out int slot))
                    {
                        return [];
                    }
                    segments.Add(slot);
                    index = close + 1;
                }
                else
                {
                    index++;
                }
            }
            return segments;
        }

        /// <summary>
        /// 投影与文档必须同代：任一行的 Json 不是文档里该路径的那个对象，就整表重投影。
        /// 文档（RootJson）是唯一来源 —— 局部拼接漏掉一次，行上就会留着上一代的残骸
        /// （现象：行有值、文档里没有）；这里只在"证明确实不同代"时动手，正常路径零开销。
        /// </summary>
        internal void EnsureProjectionMatchesDocument(McdocTreeNode from = null)
        {
            McdocTreeDocument document = host.Document;
            McdocRowProjector projector = host.Projector;
            McdocJsonValue root = document?.RootJson;
            if (root is null)
            {
                return;
            }
            int projectionSignature = document.Generation * 397 ^ projector.SpliceCount ^ (projector.ResetCount << 8);
            if (projectionSignature == lastProjectionGeneration)
            {
                return;
            }
            lastProjectionGeneration = projectionSignature;
            // 树节点自己的 Json 也要以 RootJson 为准：局部拼接可能让它指向上一代 AST 的同值对象 ——
            // 只重置投影是修不好的（重建出来的行还是指向旧对象），必须先按文档把节点重指
            int repaired = 0;
            List<McdocTreeNode> staleNodes = new List<McdocTreeNode>();
            void Walk(McdocTreeNode node)
            {
                if (node is null)
                {
                    return;
                }
                string field = node.FieldName;
                if (node.Json is not null && field is { Length: > 0 } && node.JsonPath is { Length: > 0 } path
                    && path.EndsWith("." + field, StringComparison.Ordinal))
                {
                    McdocJsonValue expected = McdocTreeDocument.ResolvePath(root, path);
                    if (expected is not null && !ReferenceEquals(expected, node.Json))
                    {
                        McdocWriteTrace.Log("节点 Json 不是文档里该路径的对象（按文档重指）", node, path);
                        node.Json = expected;
                        node.SyncScalarFromJson();
                        repaired++;
                    }
                    else if (expected is null)
                    {
                        // 文档里已经没有这个键：节点从父级摘掉（否则行上留一条"文档里没有"的残骸）
                        McdocWriteTrace.Log("节点值已不在文档里（摘掉）", node, path);
                        staleNodes.Add(node);
                    }
                }
                foreach (McdocTreeNode child in node.Children) Walk(child);
                foreach (McdocTreeNode child in node.Items) Walk(child);
                foreach (McdocTreeNode child in node.SelectedUnionChildren) Walk(child);
            }
            // 孤行按行问（77 行 × 父链 ≤256 步）：以前把整棵树装进 HashSet（1MB 档 9.4 万个节点），
            // 每拍光这一遍就是几十毫秒，而它要回答的问题只有"这些行还挂在树上吗"
            McdocRow orphan = projector.Rows.FirstOrDefault(row => row.Node is not null && !document.IsAttached(row.Node));
            if (orphan is not null)
            {
                // 行指向的节点已经不在文档树里：只有整表重投影能把它清掉
                McdocWriteTrace.Log("投影里有不在树上的行", null, "行数=" + projector.Rows.Count + " 路径=" + (orphan.Node.JsonPath ?? "?"));
                projector.Reset(document.ProjectionRoots);
                return;
            }
            // 知道是哪棵子树脏了就只查它（局部拼接只动那一层）；不知道才整篇走
            if (from is not null && document.IsAttached(from))
            {
                Walk(from);
            }
            else
            {
                foreach (McdocTreeNode node in document.Nodes) Walk(node);
            }
            if (staleNodes.Count > 0)
            {
                foreach (McdocTreeNode node in staleNodes)
                {
                    McdocTreeNode parent = node.Parent;
                    if (parent is null)
                    {
                        continue;
                    }
                    parent.Children.Remove(node);
                    parent.Items.Remove(node);
                    parent.SelectedUnionChildren.Remove(node);
                    parent.ChildrenBuilt = false;
                }
                projector.Reset(document.ProjectionRoots);
                return;
            }
            if (repaired == 0)
            {
                return;
            }
            // 值变了：行的 Head（编辑器/候选/标签）必须按新值重算
            foreach (McdocRow row in projector.Rows) row.RefreshHead();
        }

        public void PushJsonText(string text)
        {
            suppressReload = true;
            host.JsonText = text;
            suppressReload = false;
        }

        internal void SyncTextSnapshotFromEditor()
        {
            string text = jsonEditor.Text;
            host.JsonText = text;
            lastSyncedText = host.JsonText;
        }
        #endregion

        #region 文本加载
        /// <summary>从文本重建树（切换版本 / 载入草稿时用）。</summary>
        public void LoadMcdocTree(string text)
        {
            LoadMcdocTreeCore(text, preserveInput: false);
        }

        internal void LoadMcdocTreeCore(string text, bool preserveInput)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }
            // 兜底校验：任何入口（切换版本/载入草稿/防抖重建）都先过 System.Text.Json，
            // 语法错就只画线、不碰树——宽容解析器会返回部分结果，直接建树会把旧内容覆盖掉。
            McdocWriteTrace.LogText(
                "LoadMcdocTree由" + (new System.Diagnostics.StackTrace(1, false).GetFrame(0)?.GetMethod()?.Name ?? "?")
                + "调用 loading=" + loading + " isDocumentRoot=" + (host.Document?.RootJson is not null), text);
            // 与 DigestEditorText 同一条口径：先归一"看不见的空白"（粘贴来源），再严格解析。
            McdocJsonTextParseResult parse = McdocJsonTextParser.NormalizeAndParse(text, "LoadMcdocTree");
            if (parse.ReplacedInvisible > 0)
            {
                text = parse.Text;
                host.MdocStatus = McdocJsonTextParser.NormalizeStatus(parse.ReplacedInvisible, false);
            }
            if (!parse.Parsed)
            {
                ShowSyntaxError(parse.SyntaxError);
                return;
            }
            syntaxOverlay?.Clear();
            // 有编辑器时用它的 AST 建树：树节点与文本共用同一批 JsonValue，回写才能只重排文本
            if (jsonEditor is not null && !string.IsNullOrWhiteSpace(jsonEditor.Text))
            {
                if (jsonEditor.Text != text)
                {
                    jsonEditor.Reload(text);
                }
                else
                {
                    // 文本相等说明是用户刚在编辑器里敲出来的：State.Root 还停在上一次解析，必须重解析，
                    // 否则防抖重建的树是旧内容（真 bug：编辑器里改完值，树上还显示旧值）
                    jsonEditor.State.Reparse();
                }
            }
            bool wasLoading = loading;
            loading = true;
            try
            {
                using (McdocWriteTrace.Stage("vm.loadTree"))
                {
                    host.Document.Load(host.CurrentRootType(),
                        jsonEditor is not null ? jsonEditor.State.Root : parse.Value);
                }
            }
            finally
            {
                loading = wasLoading;
            }
            // 必填闭合下拉的"默认选中"落盘 + 重建：依赖它的 spread/调度器才会展开（advancement.criteria.*.trigger）。
            // 这一次是"渲染完毕"：行上显示的数字/bool/union 标量默认值也一起落盘（所见即所得）
            int materializedOnLoad = preserveInput ? 0 : host.MaterializeUntilStable(includeDisplayedDefaults: true);
            host.Projector.Reset(host.Document.ProjectionRoots);
            // 投影会把"记住的展开态"里的子树就地建出来（补物化的钩子只在**展开手势**那条路上跑），
            // 于是载入这一拍是"行上已经显示、物化还没跑"：派发器成员解出的必填字段（type_specific.variant）
            // 只在行上。这里再跑一次不动点，才算真的"渲染完毕"→ 文本也才是所见即所得。
            int materializedAfterProjection = preserveInput ? 0 : host.MaterializeUntilStable();
            if (materializedAfterProjection > 0)
            {
                materializedOnLoad += materializedAfterProjection;
                host.Projector.Reset(host.Document.ProjectionRoots);
            }
            // 物化写过键：物化改的是 AST，编辑器里的文本还是旧的 —— 必须以根 JSON 为准推一次，
            // 否则右侧 JSON 视图看不到刚落的默认值（"渲染完毕但 JSON 没有"就是这么来的）。
            if (preserveInput)
            {
                PushJsonText(text);
            }
            else if (materializedOnLoad == 0)
            {
                PushJsonText(jsonEditor?.Text ?? McdocJsonFormatter.Format(host.Document.RootJson));
            }
            else
            {
                SyncJsonText();
            }
            EnsureTextGeneration();
            EnsureProjectionMatchesDocument();
            // 文本此刻就是"树已经消化过的那一代"：不记下来的话，编辑器抬一次同文本的 TextChanged 就会被当成用户输入
            lastSyncedText = host.JsonText;
            // 诊断数与未解析数一起报：只报一个会掩盖另一类残缺
            host.MdocStatus = "mcdoc | " + host.EntryId + " | 字段 " + host.Document.Nodes.Count + " 个顶层"
                + (host.Document.DiagnosticsCount > 0 ? " | ⚠ " + host.Document.DiagnosticsCount + " 条诊断" : "")
                + (host.Document.MissedReferences.Count > 0 ? " | ⚠ 未解析 " + host.Document.MissedReferences.Count : "")
                + host.IndexFailureSuffix();
        }
        #endregion

        #region 焦点延后与定向重建
        /// <summary>
        /// 键盘焦点是否真的在"文本输入"里（只有这种情形才允许推迟重建）。
        /// 按钮 / 展开器 / 收起状态的下拉都不算：点一次 ⊕ 就把整棵树停在上一代是上一版的真实 bug。
        /// </summary>
        internal static bool IsTextEditorFocused()
        {
            DependencyObject focused;
            try
            {
                // Keyboard.FocusedElement 依赖 WPF 的 InputManager：非 STA 线程（探针 / 门禁的后台线程）上
                // 会抛"调用线程必须为 STA"。问不到焦点就当没焦点 —— 这条只是"要不要推迟"，不能把调用方打崩。
                focused = System.Windows.Input.Keyboard.FocusedElement as DependencyObject;
            }
            catch (Exception)
            {
                return false;
            }
            if (focused is null)
            {
                return false;
            }
            for (DependencyObject current = focused; current is not null; current = ParentOf(current))
            {
                if (current is System.Windows.Controls.ComboBox combo)
                {
                    return combo.IsDropDownOpen;   // 下拉展开时正在选，别换行
                }
                if (current is System.Windows.Controls.Primitives.TextBoxBase)
                {
                    return true;
                }
                if (current is McdocTreeRowView)
                {
                    return false;
                }
            }
            return false;

            static DependencyObject ParentOf(DependencyObject current)
            {
                try
                {
                    if (current is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D)
                    {
                        return System.Windows.Media.VisualTreeHelper.GetParent(current);
                    }
                    if (current is FrameworkContentElement element)
                    {
                        return element.Parent;
                    }
                }
                catch (Exception)
                {
                }
                return null;
            }
        }

        /// <summary>
        /// 推迟之后必须有收敛出口：挂一个 60ms 的补跑定时器。
        /// 仍在文本输入里就继续等，一旦不是打字（点了按钮、下拉收起、失焦）就补跑。
        /// </summary>
        private void ArmDeferredFlush()
        {
            if (deferredFlushTimer is not null)
            {
                return;
            }
            deferredFlushTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(60),
            };
            deferredFlushTimer.Tick += (_, _) =>
            {
                if (!rebuildDeferred && !syncDeferred)
                {
                    deferredFlushTimer?.Stop();
                    deferredFlushTimer = null;
                    return;
                }
                if (IsTextEditorFocused())
                {
                    return;    // 还在打字：继续等下一拍
                }
                deferredFlushTimer.Stop();
                deferredFlushTimer = null;
                FlushDeferredRebuild();
            };
            deferredFlushTimer.Start();
        }

        /// <summary>焦点离开行视图时把被推迟的重建 / 文本同步补跑一次（行视图与定时器都走这里）。</summary>
        public void FlushDeferredRebuild()
        {
            if (rebuildDeferred)
            {
                rebuildDeferred = false;
                McdocTreeNode target = pendingRebuildAnchor;
                pendingRebuildAnchor = null;
                RebuildTargetedOrFallback(target);
            }
            if (syncDeferred)
            {
                syncDeferred = false;
                SyncTextToTree();
            }
        }

        /// <summary>
        /// 把重建排到当前输入事件之后（同一拍内多次请求只跑一次）。
        /// 传入 anchor 时只重建那一棵子树；anchor 为空或已失效时回退整树重建。
        /// </summary>
        public void ScheduleRebuild(McdocTreeNode anchor = null)
        {
            if (anchor is not null)
            {
                pendingRebuildAnchor = anchor;
            }
            if (rebuildScheduled)
            {
                return;
            }
            System.Windows.Threading.Dispatcher dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            if (dispatcher is null || dispatcher.HasShutdownStarted)
            {
                return;
            }
            rebuildScheduled = true;
            try
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    // 锚点必须由**这次调度**自己带上：只读共享字段的话，别处清掉它之后这里就只剩 null，
                    // 而 null 的含义是"整篇重载"（实测一次标量编辑因此多花 50ms 全量重解）。
                    McdocTreeNode target = pendingRebuildAnchor ?? anchor;
                    rebuildScheduled = false;
                    // 用户正在行内编辑器里打字：这一刻重建会把承载光标的行换掉（焦点掉到列表上，第二个字符就丢了）。
                    // 记下来，等焦点离开行视图时再补跑。
                    if (IsTextEditorFocused())
                    {
                        rebuildDeferred = true;
                        pendingRebuildAnchor = target;
                        ArmDeferredFlush();
                        return;
                    }
                    pendingRebuildAnchor = null;
                    RebuildTargetedOrFallback(target);
                }), System.Windows.Threading.DispatcherPriority.Background);
            }
            catch (Exception error)
            {
                McdocWriteTrace.Error("定向重建调度", error);
                rebuildScheduled = false;
                pendingRebuildAnchor = null;
            }
        }

        /// <summary>定向重建：只重造 anchor 子树并重拼父行的子行；锚点失效/根级替换时回退整树。</summary>
        private void RebuildTargetedOrFallback(McdocTreeNode anchor)
        {
            using (McdocWriteTrace.Stage("vm.rebuild"))
            {
                if (anchor is null)
                {
                    using (McdocWriteTrace.Stage("vm.rebuildNull"))
                    {
                        ReloadKeepingEditor();
                    }
                    return;
                }
                McdocTreeDocument document = host.Document;
                // 锚点已被上一次重建换掉时才按路径重找：路径索引里同路径的可能是动态键占位行（无键身份），
                // 优先用还挂在树上的锚点本体。
                McdocTreeNode current = document.IsAttached(anchor) ? anchor : document.FindNode(anchor.JsonPath) ?? anchor;
                bool wasLoading = loading;
                loading = true;
                McdocTreeNode rebuilt = null;
                try
                {
                    rebuilt = document.RebuildNode(current);
                    // 锚点这一层换不成（它的父容器已被上一拍的重建换掉：IsAttached 只按父链判，
                    // 旧父链照样通到树根）——先按路径找本代节点，再逐级往上，实在不行才整篇重载。
                    // 少了这段梯子，一次标量编辑会因为"锚点这一层重解不出来"退化成整篇重解（实测 55ms）。
                    if (rebuilt is null && anchor.JsonPath is { Length: > 0 } path)
                    {
                        McdocTreeNode byPath = document.FindNode(path);
                        if (byPath is not null && !ReferenceEquals(byPath, current))
                        {
                            current = byPath;
                            rebuilt = document.RebuildNode(byPath);
                        }
                    }
                    for (int hop = 0; rebuilt is null && hop < 2; hop++)
                    {
                        current = current?.Parent;
                        if (current is null)
                        {
                            break;
                        }
                        rebuilt = document.RebuildNode(current);
                    }
                }
                finally
                {
                    loading = wasLoading;
                }
                if (rebuilt is null)
                {
                    McdocWriteTrace.Log("定向重建失败→整篇重载", current,
                        "anchor=" + (anchor?.JsonPath ?? "<null>") + " valueNode=" + (current?.ValueNode is not null)
                        + " parent=" + (current?.Parent?.JsonPath ?? "<null>") + " root=" + document.FlattenedRoot);
                    using (McdocWriteTrace.Stage("vm.rebuildMiss"))
                    {
                        ReloadKeepingEditor();
                    }
                    return;
                }
                if (!host.Projector.RefreshAround(rebuilt))
                {
                    host.Projector.Reset(document.ProjectionRoots);
                }
                // 派发器刚解出来的成员里可能有"必填 + 闭合候选"的字段：不在这里补物化，
                // 这一行就会停在"行上有值、文档里没有"（type_specific.variant 就是这么丢的）。
                // 写过值说明文档已被重新 Load，旧行全部作废，必须整表重投影。
                if (host.MaterializeUntilStable() > 0)
                {
                    host.Projector.Reset(document.ProjectionRoots);
                }
                SyncJsonText();
                EnsureProjectionMatchesDocument();
            }
        }

        /// <summary>按当前 JSON 重建树，但不重解析编辑器文本（值变化/结构变化的共同出口）。</summary>
        internal void ReloadKeepingEditor()
        {
            using (McdocWriteTrace.Stage("vm.reload"))
            {
                McdocWriteTrace.LogText("整篇重载入口", null, withCaller: true);
                bool wasLoading = loading;
                loading = true;
                try
                {
                    host.Document.Load(host.CurrentRootType(), host.Document.RootJson);
                }
                finally
                {
                    loading = wasLoading;
                }
                host.MaterializeUntilStable();
                host.Projector.Reset(host.Document.ProjectionRoots);
                SyncJsonText();
            }
        }
        #endregion
    }
}
