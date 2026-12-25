using CBHK.Model.Constant;
using CBHK.Utility.Data;
using CBHK.Utility.Data.Mcdoc;
using CBHK.Utility.Data.JsonText;
using System;

namespace CBHK.ViewModel.Generator
{
    /// <summary>会话工厂与页面状态之间的窄契约（文档 / 管线 / 投影 / 运行数据状态）。</summary>
    internal interface IMcdocDocumentSessionHost
    {
        Resource Resource { get; }
        McdocTypeIndex ActiveSymbols { get; }
        string EntryId { get; }
        string SelectedGameVersionName { get; }
        McdocTreeDocument Document { get; set; }
        McdocPipeline Pipeline { get; set; }
        McdocRowProjector Projector { get; }
        McdocType CurrentRootType();
        bool IsRuntimeReady();
        bool NeedsRuntimeRefresh { get; set; }
        bool DefaultDocumentDegraded { get; set; }
        string DefaultDocumentText { get; set; }
        string JsonText { get; }
        string MdocStatus { get; set; }
        string IndexFailureSuffix();
        void FillGameVersionOptions();
        void LoadDefault();
    }

    /// <summary>
    /// 会话构建与回调接线：CreateDocument（文档 / 投影 / BlockState / 管线 / 事件绑定）、
    /// 运行数据刷新调度与取消（ADR-0005），以及节点值/结构变更回调。
    /// </summary>
    internal sealed class McdocDocumentSessionFactory
    {
        #region Field
        private readonly IMcdocDocumentSessionHost host;
        private readonly McdocTextSyncCoordinator sync;
        private readonly McdocRuntimeCoordinator runtimeCoordinator = new();
        #endregion

        internal McdocDocumentSessionFactory(IMcdocDocumentSessionHost host, McdocTextSyncCoordinator sync)
        {
            this.host = host;
            this.sync = sync;
        }

        #region Runtime refresh
        internal void CancelRuntimeRefresh()
        {
            runtimeCoordinator.Cancel();
        }

        internal void ScheduleRuntimeRefresh()
        {
            if (host.Resource == null || !host.NeedsRuntimeRefresh)
            {
                return;
            }
            if (host.IsRuntimeReady())
            {
                RuntimeSettled();
                return;
            }
            runtimeCoordinator.Observe(host.Resource.IndexCompletion, RuntimeSettled,
                error => host.MdocStatus = "运行数据刷新失败：" + error.Message);
        }

        private void RuntimeSettled()
        {
            if (!host.NeedsRuntimeRefresh)
            {
                return;
            }
            if (!host.IsRuntimeReady())
            {
                host.NeedsRuntimeRefresh = false;
                host.MdocStatus = "运行数据未就绪，保留当前文档" + host.IndexFailureSuffix() + " | " + host.MdocStatus;
                return;
            }
            RefreshWithReadyRuntime();
            if (host.Resource?.IndexStatus == McdocIndexStatus.Partial)
            {
                host.MdocStatus = "索引部分加载" + host.IndexFailureSuffix() + " | " + host.MdocStatus;
            }
        }

        /// <summary>
        /// 运行数据刚到位：重生成那份降级的默认文档；用户已经写过内容就只按新 schema 重建，
        /// 一个键都不许改动（README §2.7「换版本不改文档」的同一条口径）。
        /// </summary>
        internal void RefreshWithReadyRuntime()
        {
            if (!host.NeedsRuntimeRefresh)
            {
                return;   // 建树时数据就是齐的：正常路径一次都不用重来
            }
            string target = host.JsonText;
            bool regenerate = host.DefaultDocumentDegraded && host.DefaultDocumentText != null
                && string.Equals(target, host.DefaultDocumentText, StringComparison.Ordinal);
            host.NeedsRuntimeRefresh = false;
            host.DefaultDocumentDegraded = false;
            host.FillGameVersionOptions();
            if (regenerate)
            {
                host.LoadDefault();
                return;
            }
            // 重建必须采用新版本的注册表。保留正在输入的内容，不能把空白输入当作默认文档。
            CreateDocument();
            try
            {
                sync.LoadMcdocTreeCore(target, preserveInput: true);
            }
            catch (Exception error)
            {
                McdocWriteTrace.Error("运行数据就绪后重建", error);
                host.MdocStatus = "运行数据就绪后重建失败：" + error.Message;
            }
        }
        #endregion

        #region Session
        /// <summary>建一个会话（符号索引 + 版本 + 回写回调）。换版本时只换这一层，不重建文档内容。</summary>
        internal void CreateDocument()
        {
            McdocTreeDocument document = new McdocTreeDocument(host.ActiveSymbols)
            {
                GameVersion = host.SelectedGameVersionName,
                DocumentUri = "file:///generator/" + host.EntryId + ".json",
                RegistryOptions = new MdocRegistryOptions(host.Resource),
            };
            host.Document = document;
            // 行命令（遗留键/幽灵行删除）要按活文档路径找落点；父级换代时由这里整篇重载
            host.Projector.Document = document;
            host.Projector.RequestReload = sync.ReloadKeepingEditor;
            // BlockState 资产 → mcdoc:block_states 调度器成员：schema 自带 [[block]] 索引，这里只提供成员表。
            // 换版本会重新走 CreateDocument，所以注册一次即可按版本刷新。
            McdocBlockStates.Register(host.ActiveSymbols, host.SelectedGameVersionName);
            // 数据没就绪就建的文档：必选判别键只能落成空串，等数据到位要按同一份来源重来一次
            runtimeCoordinator.Cancel();
            host.NeedsRuntimeRefresh = !host.IsRuntimeReady();
            if (host.NeedsRuntimeRefresh && sync.Editor?.IsLoaded == true)
            {
                ScheduleRuntimeRefresh();
            }
            // 日志第一行就暴露"跑的是哪一版"：VS 调试用的是启动那一刻装进内存的 DLL，重新生成不会换掉它，
            // 没有这行标记，就分不清"代码没生效"和"跑的是旧进程"。
            McdocWriteTrace.Trace("mcdoc-build", "marker=" + McdocWriteTrace.BuildMarker
                + " entry=" + host.EntryId + " version=" + host.SelectedGameVersionName);
            // 同步时序只有一份实现（McdocPipeline），探针跑的也是它：探针自己抄一份的话，绿了也说明不了界面绿
            host.Pipeline = new McdocPipeline
            {
                Document = document,
                Projector = host.Projector,
                RootType = host.CurrentRootType,
                GetLoading = () => sync.IsLoading,
                SetLoading = value => sync.IsLoading = value,
                TextDirty = sync.SyncJsonText,
                Fallback = sync.ReloadKeepingEditor,
                ScheduleRebuild = anchor => sync.ScheduleRebuild(anchor)
            };
            BindDocumentEvents(document);
        }

        internal void BindDocumentEvents(McdocTreeDocument document)
        {
            // 值编辑只有一个出口：行 → JSON（EnsurePath/node.Json/WriteIntoParent）→ 重排文本
            document.NodeValueChanged = HandleNodeValueChanged;
            document.NodeStructureChanged = HandleNodeStructureChanged;
        }
        #endregion

        #region Document callbacks
        internal void HandleNodeValueChanged(McdocTreeNode node)
        {
            // 建树期给节点赋默认值（枚举默认项、bool 初值、union 分支镜像）也会触发这个回调：
            // 既不能当用户编辑写进 JSON，也不能回写文本（回写会让编辑器再解析一份 AST，树与文本从此分离）
            if (sync.IsLoading)
            {
                return;
            }
            // union 行的 JSON 由"切分支"维护（FollowSelectedBranchShape），分支镜像只是显示，不能再算一遍。
            // 但**标量分支是镜像到本行编辑器的**（ScalarEditorKind != null）：用户敲的就是这一行，必须回写。
            bool unionStructuralBranch = node.Type?.Kind == McdocTypeKind.Union && node.ScalarEditorKind is null;
            // 快路径：**已存在键的标量编辑**只改那一段文本、只刷这一行（不整篇重排、不整表重投影）。
            // 定位必须在写 AST 之前抓（写完之后旧对象就不在树上了）。
            // 右侧文本必须处于"合法且已消化"的那一代：用户正在打字（未消化）或文本暂时非法时，
            // 锚点区间跟文本已经对不上，这时候做手术式替换会把用户写的括号/内容啃掉。
            // 这种情形一律退回老路径（它会因为 digest 失败而只改树、不动文本）。
            bool textReady = sync.IsTextReady;
            JsonTextEditor editor = sync.Editor;
            if (textReady && !unionStructuralBranch && editor is not null && node.Json is not null
                && editor.State.TryCaptureMember(node.Json, out JsonTextState.JsonMemberSlot slot))
            {
                bool wasSuppressed = sync.SuppressReload;
                sync.SuppressReload = true;
                try
                {
                    McdocCollectionEditor.Default.ApplyNodeValue(node);
                }
                finally
                {
                    sync.SuppressReload = wasSuppressed;
                }
                // 这一段文本是**程序写的**：不压住回写通道，编辑器抬的 TextChanged 会被当成用户输入 →
                // 防抖 → 文本→树同步 → 锚点重建 → 承载光标的行被换掉 → "每敲一个字符就丢焦点"。
                bool echoSuppressed = sync.SuppressReload;
                sync.SuppressReload = true;
                bool rewritten;
                try
                {
                    rewritten = node.Json is not null && editor.State.TryRewriteMember(slot, node.Json);
                    if (rewritten)
                    {
                        sync.SyncTextSnapshotFromEditor();
                    }
                }
                finally
                {
                    sync.SuppressReload = echoSuppressed;
                }
                if (rewritten)
                {
                    // 只改这一段文本（成功时 span 通常只有几十个字符）。
                    // 标量行的 Head 跟值无关，不必整行重读绑定；union 行镜像的编辑器/分支候选会变，要刷。
                    // 用户还在行内编辑框里连续键入：先只刷诊断/文本，依赖重建延后到失焦补跑 ——
                    // 同步重建会把承载光标的行换掉（"每敲一个字符就丢焦点"）。
                    if (McdocTextSyncCoordinator.IsTextEditorFocused())
                    {
                        host.Pipeline.RefreshValueOnly(node);
                        if (host.Pipeline.ValueDrivesDependents(node))
                        {
                            sync.ScheduleRebuild(node.RebuildAnchor);
                        }
                    }
                    else
                    {
                        // 统一入口：刷诊断 + 重建"靠这个键解出来"的兄弟子树（dispatcher 索引）
                        host.Pipeline.OnValueChanged(node);
                        // 只有"这个键真的有依赖方"才排重建：否则一次数字/布尔改动会白重建一层（行拼接 → 滚动视图跳）
                        if (node.IsRuntimeDependent && (host.Pipeline?.ValueDrivesDependents(node) ?? true))
                        {
                            sync.ScheduleRebuild(node.RebuildAnchor);
                        }
                    }
                    McdocWriteTrace.Log("值编辑走手术式回写", node,
                        "span=" + slot.Start + "+" + slot.Length);
                    return;
                }
                // 值变空（可选节点被清空）会把编辑器种类换掉：行自己不知道模型已换代，
                // Content 又是同一个节点实例 —— 不在这里补一拍，False/True 那套编辑器会留在行上。
                host.Projector.Find(node)?.RefreshEditorShape();
                // 手术式落地失败（值变成容器/多行/锚点丢失）：AST 已经写过，走整篇回写即可，不再二次 ApplyNodeValue
                McdocWriteTrace.Log("值编辑退回整篇", node, "路径=" + (node.JsonPath ?? "?"));
                sync.SyncJsonText();
                if (McdocTextSyncCoordinator.IsTextEditorFocused())
                {
                    host.Pipeline.RefreshValueOnly(node);
                }
                if (node.Type?.Kind != McdocTypeKind.Union && node.IsRuntimeDependent
                    && (host.Pipeline?.ValueDrivesDependents(node) ?? true))
                {
                    sync.ScheduleRebuild(node.RebuildAnchor);
                }
                return;
            }
            if (!unionStructuralBranch && editor is not null && node.Json is not null)
            {
                McdocWriteTrace.Log("值编辑未走快路径", node,
                    "捕获定位失败 路径=" + (node.JsonPath ?? "?") + " 值=" + node.Json.Kind);
            }
            if (!unionStructuralBranch)
            {
                McdocCollectionEditor.Default.ApplyNodeValue(node);
            }
            // 与快路径同一拍：可选节点被清空 / union 回（未设置）时编辑器种类换代，必须换行实例。
            host.Projector.Find(node)?.RefreshEditorShape();
            // 右侧有语法错误 / 还没消化：先用"最小完整容器"把它收敛成合法的一份（值已经落进模型了），
            // 成功后文本与树同代，这次编辑也就同时进了右侧 —— 不再停在"只改树、文本冻结"。
            if (!textReady && sync.TryResolveDirtyText(node.Parent ?? node))
            {
                return;
            }
            // 这个值参与过动态索引（例如 advancement 的 trigger 决定 ...minecraft:trigger[[trigger]] 展开什么）：
            // 只重排文本会让 spread 停在旧分支，必须按新 JSON 重建
            sync.SyncJsonText();
            // 切 union 结构分支：分支子树是按 getChange 的默认形状建的，必选判别键还没落盘、
            // 同层 spread 也还没重新求值 —— 只同步文本会让行停在「只有 type 一行」（截图现场）。
            // 延后一拍重建这一支：重建会重写判别键并补物化到不动点。
            if (unionStructuralBranch)
            {
                host.Pipeline.OnUnionBranchSwitched(node);
                return;
            }
            // 值变化的**唯一**出口：重算诊断 + 重建"靠这个键解出来的兄弟/父级"（清旧成员、解新成员）。
            // 以前只有手术式快路径接了 pipeline.OnValueChanged，慢路径（没有编辑器 / 快路径失手）
            // 只排一个 IsRuntimeDependent 重建 —— 于是"切完 Enum，同层旧成员的键还在、新成员也不解析"。
            host.Pipeline.OnValueChanged(node);
        }

        internal void HandleNodeStructureChanged(McdocTreeNode node)
        {
            // 右侧有语法错误 / 还没消化：结构编辑的 JSON 已经由编辑器写完，
            // 先按"最小完整容器"把文本收敛成合法的一份（= 左侧这次改动同步到右侧），再谈重建。
            if (sync.HasPendingText && !sync.IsDigestingText && sync.TryResolveDirtyText(node))
            {
                return;
            }
            // 结构变更只有一份实现（McdocPipeline）：运行期依赖 / 再入 / 刷新次序都在里面
            host.Pipeline.OnStructureChanged(node);
        }
        #endregion
    }
}
