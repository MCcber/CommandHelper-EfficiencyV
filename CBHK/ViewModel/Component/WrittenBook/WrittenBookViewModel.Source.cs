using CBHK.Model.Constant;
using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CBHK.View.Component.WrittenBook;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace CBHK.ViewModel.Generator
{
    /// <summary>
    /// 成书数据 JSON 桥：左侧 mcdoc 树编辑 written_book / written_book_content 结构，
    /// 右侧预览实时按 JSON 渲染；模型页变更再回写为 JSON。
    /// </summary>
    public partial class WrittenBookViewModel
    {
        private readonly WrittenBookPageIdentityMap pageIdentities = new();
        public event Action<WrittenBookFocusTarget> FocusRequested;

        internal McdocTreeRowView ActiveBookTree => bookTree;

        private void RequestFocus(WrittenBookFocusTarget target)
        {
            FocusRequested?.Invoke(target);
        }
        #region JSON 桥字段
        private McdocTreeRowView bookTree;
        private RichTextBox modelEditor;
        private DispatcherTimer bookJsonEditTimer;
        private bool isAdoptingSource { get => editGuard.IsActive(WrittenBookEditChannel.AdoptingSource); set => editGuard.Set(WrittenBookEditChannel.AdoptingSource, value); }
        private bool isSyncingSource { get => editGuard.IsActive(WrittenBookEditChannel.SyncingSource); set => editGuard.Set(WrittenBookEditChannel.SyncingSource, value); }
        private bool isOpeningBookSchema { get => editGuard.IsActive(WrittenBookEditChannel.OpeningBookSchema); set => editGuard.Set(WrittenBookEditChannel.OpeningBookSchema, value); }
        private bool bookJsonEditPending;
        private bool sourceModelDirty = true;
        private string lastAdoptedJsonText;
        private string openedSchemaVersion;
        private string openedSchemaRegistry;
        private string openedSchemaIndex;
        private string activeSchemaVersion = WrittenBookVersionProfile.EditorVersionText;
        private WrittenBookBookJsonParseResult parsedBook = new();

        public RichTextBox ModelEditor => modelEditor;

        /// <summary>当前左侧 mcdoc 树使用的 schema 版本；与目标生成版本相互独立，只在显式迁移/恢复工程时变化。</summary>
        public string CurrentSchemaVersion => activeSchemaVersion;

        #endregion

        #region 生命周期与挂接
        private void AttachBookEngine()
        {
            modelEditor = new RichTextBox
            {
                IsUndoEnabled = false,
                IsReadOnly = false,
                AcceptsReturn = true,
                AcceptsTab = true,
                Visibility = Visibility.Collapsed,
                Document = WrittenBookDocumentCodec.CreateEmptyDocument()
            };
            activeEditor = modelEditor;
            modelEditor.TextChanged += PageEditor_TextChanged;
            modelEditor.SelectionChanged += PageEditor_SelectionChanged;
            modelEditor.PreviewKeyDown += PageEditor_PreviewKeyDown;
            modelEditor.PreviewTextInput += PageEditor_PreviewTextInput;
            modelEditor.KeyUp += PageEditor_KeyUp;
            modelEditor.MouseLeave += PageEditor_MouseLeave;
            bookJsonEditTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            bookJsonEditTimer.Tick += BookJsonEditTimer_Tick;
            PropertyChanged += WrittenBookViewModel_PropertyChanged;

            // 编辑器 schema 与目标生成版本相互独立：启动用现代 schema，显式迁移后按活动 schema 编码。
            string version = activeSchemaVersion;
            string title = parsedBook?.TitlePlain ?? string.Empty;
            string author = parsedBook?.AuthorPlain ?? string.Empty;
            JObject seed = WrittenBookBookJsonCodec.CreateSeedRoot(title, author);
            JObject encoded = WrittenBookBookJsonCodec.EncodeBook(seed, WrittenBookPages, version, title, author);
            string json = encoded.ToString(Formatting.Indented);
            parsedBook = new WrittenBookBookJsonParseResult
            {
                IsValid = true,
                Root = encoded,
                TitlePlain = title,
                AuthorPlain = author
            };
            EnsureBookSchemaForVersion(version, json);
            sourceModelDirty = false;
        }

        /// <summary>由窗口 Loaded 调用：接入左侧 mcdoc 树；树的数据源来自基类 Rows。</summary>
        public void AttachBookTree(McdocTreeRowView tree)
        {
            // 第二个窗格的 Loaded 只接入视图，不能抢走另一棵树上已选中的 Entry。
            if (bookTree?.IsLoaded != true || tree is null)
                bookTree = tree;
        }

        private void DetachSourceEditor()
        {
            if (bookJsonEditTimer is not null)
            {
                bookJsonEditTimer.Stop();
                bookJsonEditTimer.Tick -= BookJsonEditTimer_Tick;
                bookJsonEditTimer = null;
            }
            PropertyChanged -= WrittenBookViewModel_PropertyChanged;
            if (modelEditor is not null)
            {
                modelEditor.TextChanged -= PageEditor_TextChanged;
                modelEditor.SelectionChanged -= PageEditor_SelectionChanged;
                modelEditor.PreviewKeyDown -= PageEditor_PreviewKeyDown;
                modelEditor.PreviewTextInput -= PageEditor_PreviewTextInput;
                modelEditor.KeyUp -= PageEditor_KeyUp;
                modelEditor.MouseLeave -= PageEditor_MouseLeave;
            }
            bookTree = null;
        }

        private void EnsureModelEditorForActivePage(WrittenBookPage page)
        {
            if (modelEditor is null || page?.Document is null)
            {
                return;
            }
            if (!ReferenceEquals(modelEditor.Document, page.Document))
            {
                modelEditor.Document = page.Document;
                try
                {
                    modelEditor.CaretPosition = WrittenBookDocumentCodec.FindPointer(page.Document, 0);
                }
                catch
                {
                }
            }
        }

        private void RefreshPreviewFromActivePage()
        {
            if (!surfacesAttached || isRestoringProject || isAdoptingSource || isSyncingSource)
            {
                return;
            }
            WrittenBookPage page = GetActivePage();
            if (page is null)
            {
                return;
            }
            bool previousReflow = isReflowing;
            isReflowing = true;
            try
            {
                EnsureModelEditorForActivePage(page);
                AttachActivePageToSurfaces(page);
            }
            finally
            {
                isReflowing = previousReflow;
            }
            UpdatePageMetrics();
            OnPresentationPageChanged();
        }
        #endregion

        #region 成书 JSON 解析与写回
        private void WrittenBookViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(JsonText))
            {
                if (isOpeningBookSchema || isAdoptingSource || isSyncingSource || isRestoringProject)
                {
                    return;
                }
                if (!string.IsNullOrEmpty(lastAdoptedJsonText) && string.Equals(JsonText, lastAdoptedJsonText, StringComparison.Ordinal))
                {
                    return;
                }
                bookJsonEditPending = true;
                NotifyTextChangeForUndo();
                if (bookJsonEditTimer is not null)
                {
                    bookJsonEditTimer.Stop();
                    bookJsonEditTimer.Start();
                }
                return;
            }
        }

        private void BookJsonEditTimer_Tick(object sender, EventArgs e)
        {
            bookJsonEditTimer?.Stop();
            FlushPendingBookJson();
        }

        /// <summary>
        /// 打开指定 schema 版本对应的 mcdoc 成书结构。启动、恢复工程、自动 schema 迁移时调用；
        /// 切换目标生成版本后的自动迁移由版本选择入口发起。返回是否成功完成打开；失败时保留原 openedSchema 标记供上层回退。
        /// </summary>
        private bool EnsureBookSchemaForVersion(string schemaVersion, string explicitJson = null, bool force = false, bool alreadyNormalized = false)
        {
            string version = WrittenBookVersionProfile.ParseSchemaVersion(schemaVersion).VersionText;
            WrittenBookVersionProfile profile = WrittenBookVersionProfile.Parse(version);
            string registry = profile.SchemaRegistry;
            string index = profile.SchemaEntry;
            if (!force
                && string.Equals(activeSchemaVersion, version, StringComparison.Ordinal)
                && string.Equals(openedSchemaVersion, version, StringComparison.Ordinal)
                && string.Equals(openedSchemaRegistry, registry, StringComparison.Ordinal)
                && string.Equals(openedSchemaIndex, index, StringComparison.Ordinal))
            {
                return true;
            }
            string title = parsedBook?.TitlePlain ?? string.Empty;
            string author = parsedBook?.AuthorPlain ?? string.Empty;
            string json = explicitJson;
            if (json is null)
            {
                JObject root = parsedBook?.Root is { Count: > 0 } rootObject
                    ? rootObject
                    : WrittenBookBookJsonCodec.CreateSeedRoot(title, author);
                JObject encoded = WrittenBookBookJsonCodec.EncodeBook(root, WrittenBookPages, version, title, author,
                    parsedBook?.PageTokens, parsedBook?.PageSignatures);
                json = encoded.ToString(Formatting.Indented);
            }
            else if (!alreadyNormalized)
            {
                json = WrittenBookBookJsonCodec.NormalizeBookJsonForSchema(json, profile);
            }
            bool previousOpening = isOpeningBookSchema;
            bool previousSyncing = isSyncingSource;
            isOpeningBookSchema = true;
            isSyncingSource = true;
            bool success = false;
            try
            {
                if (resource is not null)
                {
                    OpenMcdocTreeFromDispatcher(version, registry, McdocIndex.Static(index), resource.McdocTypes, json);
                    openedSchemaVersion = version;
                    openedSchemaRegistry = registry;
                    openedSchemaIndex = index;
                    activeSchemaVersion = version;
                    string canonical = JsonText;
                    RefreshParsedMetadata(canonical, version);
                    lastAdoptedJsonText = JsonText;
                    sourceModelDirty = false;
                    success = true;
                }
                else
                {
                    JsonText = json;
                    lastAdoptedJsonText = JsonText;
                    activeSchemaVersion = version;
                    success = true;
                }
            }
            catch (Exception ex)
            {
                Log("打开 mcdoc 成书结构失败：" + ex.Message);
                try
                {
                    JsonText = json;
                    lastAdoptedJsonText = JsonText;
                }
                catch
                {
                }
            }
            finally
            {
                isOpeningBookSchema = previousOpening;
                isSyncingSource = previousSyncing;
            }
            // 页面可能在 mcdoc 索引完成前就被打开：基类建文档时会记下待刷新，
            // 成书页不挂 JSON 文本编辑器，直接订阅本次索引完成通知，
            // 否则索引就绪后树会一直停在空符号表的降级形态。
            ScheduleRuntimeRefresh();
            return success;
        }

        private void RefreshParsedMetadata(string json, string version)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return;
            }
            WrittenBookBookJsonParseResult meta = WrittenBookBookJsonCodec.Parse(json, version, GetBodyPages());
            if (!meta.IsValid && transaction.Active)
                throw new InvalidOperationException(meta.Warnings.FirstOrDefault() ?? "成书 JSON 格式无效");
            if (meta.IsValid)
            {
                parsedBook = meta;
                pageIdentities.Remember(CurrentTreeRoot);
            }
        }

        private void FlushPendingBookJson()
        {
            bookJsonEditTimer?.Stop();
            bookJsonEditPending = false;
            if (isRestoringProject || isAdoptingSource || isSyncingSource || isOpeningBookSchema || modelEditor is null)
            {
                return;
            }
            string text = JsonText;
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }
            if (string.Equals(text, lastAdoptedJsonText, StringComparison.Ordinal))
            {
                return;
            }
            string schemaVersion = activeSchemaVersion;
            // 手工编辑正文页 JSON 不携带模型页序，由页面身份所有者按引用与唯一内容重新匹配。
            WrittenBookBookJsonParseResult result = WrittenBookBookJsonCodec.Parse(text, schemaVersion);
            if (!result.IsValid)
            {
                Log("成书 JSON 解析失败：" + (result.Warnings.Count > 0 ? result.Warnings[0] : "格式无效"));
                return;
            }
            AdoptParsedBook(result);
        }

        private void AdoptParsedBook(WrittenBookBookJsonParseResult result)
        {
            if (result is null || !result.IsValid)
            {
                return;
            }
            List<WrittenBookPage> existing = GetBodyPages();
            Guid? activeId = GetActivePage()?.Id;
            List<TocTargetSnapshot> targets = CaptureTocTargets();
            // 树结构与手写 JSON 一律经页面身份所有者重新匹配；页面结构编辑已由所有者迁移时只刷新基线。
            WrittenBookPageRemapResult remap = pageIdentities.Remap(parsedBook, result, CurrentTreeRoot, metadata);
            bool ambiguous = remap.Ambiguous;
            result = remap.Book;
            result.PagesPrepared = false;
            pageIdentities.Remember(CurrentTreeRoot);
            isAdoptingSource = true;
            try
            {
                List<WrittenBookPage> newBody = [];
                for (int i = 0; i < result.Pages.Count; i++)
                {
                    WrittenBookPage parsedPage = result.Pages[i];
                    WrittenBookPage reused = null;
                    if (i < existing.Count && existing[i].Id == parsedPage.Id)
                    {
                        string existingSignature = WrittenBookBookJsonCodec.ComputeModelSignature(existing[i]);
                        if (result.PageSignatures.TryGetValue(parsedPage.Id, out string parsedSignature)
                            && string.Equals(existingSignature, parsedSignature, StringComparison.Ordinal))
                        {
                            reused = existing[i];
                        }
                    }
                    newBody.Add(reused ?? parsedPage);
                }
                parsedBook = result;
                WrittenBookPages.Clear();
                WrittenBookPages.AddRange(newBody);
                PruneEntryMetadata();
                RemapTocTargets(targets);
                if (hasGeneratedToc && TocEntries.Count > 0)
                {
                    SyncTocPagesCore(activeId);
                }
                if (activeId.HasValue)
                {
                    int index = WrittenBookPages.FindIndex(page => page.Id == activeId.Value);
                    if (index >= 0)
                    {
                        CurrentPageIndex = index;
                    }
                }
                CurrentPageIndex = Math.Clamp(CurrentPageIndex, 0, Math.Max(0, WrittenBookPages.Count - 1));
                lastAdoptedJsonText = JsonText;
                if (result.Warnings.Count > 0)
                {
                    Log("成书 JSON 提示：" + result.Warnings[0]);
                }
                sourceModelDirty = false;
                RefreshVisiblePages();
                if (ambiguous) Log("部分条目无法确认归属，已解除相关样式和间距。可撤销恢复。");
            }
            finally
            {
                isAdoptingSource = false;
            }
            sourceModelDirty = false;
        }

        private List<WrittenBookPage> GetBodyPages()
        {
            return WrittenBookPages.Where(page => page?.Document is not null && !page.IsManagedToc).ToList();
        }

        /// <summary>把待解析的树编辑立即落到模型；Run/保存工程前调用。</summary>
        private void FlushPendingSourceEdit()
        {
            bookJsonEditTimer?.Stop();
            bool pending = bookJsonEditPending;
            bookJsonEditPending = false;
            if (isRestoringProject || isAdoptingSource || isSyncingSource || isOpeningBookSchema || modelEditor is null)
            {
                return;
            }
            if (pending || (!string.IsNullOrEmpty(JsonText) && !string.Equals(JsonText, lastAdoptedJsonText, StringComparison.Ordinal)))
            {
                FlushPendingBookJson();
            }
            if (sourceModelDirty)
            {
                SyncSourceFromPages();
            }
        }

        /// <summary>模型页或书信息变化后回写成书 JSON（保留未知字段和未改页 token）。</summary>
        private void SyncSourceFromPages(bool force = false)
        {
            if (!surfacesAttached || modelEditor is null || isAdoptingSource || isRestoringProject || isSyncingSource)
            {
                return;
            }
            string title = parsedBook?.TitlePlain ?? string.Empty;
            string author = parsedBook?.AuthorPlain ?? string.Empty;
            if (!force && !sourceModelDirty)
            {
                return;
            }
            string version = activeSchemaVersion;
            JObject sourceRoot = parsedBook?.Root is { Count: > 0 } root
                ? root
                : WrittenBookBookJsonCodec.CreateSeedRoot(title, author);
            JObject encoded = WrittenBookBookJsonCodec.EncodeBook(sourceRoot, WrittenBookPages, version, title, author,
                parsedBook?.PageTokens, parsedBook?.PageSignatures);
            bool same = false;
            try
            {
                if (!string.IsNullOrWhiteSpace(JsonText))
                {
                    JToken existingRoot = JToken.Parse(JsonText);
                    same = JToken.DeepEquals(existingRoot, encoded);
                }
            }
            catch (JsonException)
            {
                same = false;
            }
            if (same)
            {
                RefreshParsedMetadata(JsonText, version);
                sourceModelDirty = false;
                return;
            }
            string json = encoded.ToString(Formatting.Indented);
            if (transaction.Active)
            {
                List<WrittenBookPage> pages = GetBodyPages();
                WrittenBookBookJsonParseResult candidate = WrittenBookBookJsonCodec.Parse(json, version, pages);
                if (!candidate.IsValid)
                    throw new InvalidOperationException(candidate.Warnings.FirstOrDefault() ?? "成书 JSON 格式无效");
                WrittenBookPageRemapResult remap = pageIdentities.Remap(parsedBook, LoadValidatedTree(encoded, json, pages), CurrentTreeRoot, metadata);
                parsedBook = remap.Book;
                parsedBook.PagesPrepared = false;
                pageIdentities.Remember(CurrentTreeRoot);
                lastAdoptedJsonText = JsonText;
                sourceModelDirty = false;
                return;
            }
            isSyncingSource = true;
            try
            {
                LoadMcdocTree(json);
                string canonical = JsonText;
                if (string.IsNullOrWhiteSpace(canonical))
                {
                    canonical = json;
                }
                RefreshParsedMetadata(canonical, version);
                lastAdoptedJsonText = JsonText;
                sourceModelDirty = false;
            }
            catch (Exception ex)
            {
                if (transaction.Active) throw;
                Log("同步成书 JSON 失败：" + ex.Message);
            }
            finally
            {
                isSyncingSource = false;
            }
        }

        /// <summary>工程恢复：把保存的成书 JSON 写回 mcdoc 树并重建桥元数据。</summary>
        private void RestoreBookBridge(WrittenBookProjectState state)
        {
            if (state is null || !surfacesAttached || modelEditor is null)
            {
                return;
            }
            string version = WrittenBookVersionProfile.ParseSchemaVersion(state.SchemaVersion).VersionText;
            string title = state.Title ?? string.Empty;
            string author = state.Author ?? string.Empty;
            string json = state.BookJson;
            if (string.IsNullOrWhiteSpace(json))
            {
                JObject seed = WrittenBookBookJsonCodec.CreateSeedRoot(title, author);
                json = WrittenBookBookJsonCodec.EncodeBook(seed, WrittenBookPages, version, title, author).ToString(Formatting.Indented);
            }
            EnsureBookSchemaForVersion(version, json, force: true);
            if (!string.IsNullOrWhiteSpace(JsonText))
            {
                RefreshParsedMetadata(JsonText, version);
                lastAdoptedJsonText = JsonText;
            }
            sourceModelDirty = false;
        }
        #endregion

        #region 目录目标重映射
        private sealed record TocTargetSnapshot(WrittenBookTocEntry Entry, Guid? TargetId, int BodyIndex);

        private List<TocTargetSnapshot> CaptureTocTargets()
        {
            List<TocTargetSnapshot> targets = [];
            List<WrittenBookPage> bodyPages = WrittenBookPages.Where(page => !page.IsManagedToc).ToList();
            foreach (WrittenBookTocEntry entry in TocEntries)
            {
                int index = entry.TargetPageId.HasValue ? bodyPages.FindIndex(page => page.Id == entry.TargetPageId.Value) : -1;
                targets.Add(new TocTargetSnapshot(entry, entry.TargetPageId, index));
            }
            return targets;
        }

        private void RemapTocTargets(List<TocTargetSnapshot> targets)
        {
            if (targets is null || targets.Count == 0)
            {
                return;
            }
            HashSet<Guid> existing = WrittenBookPages.Select(page => page.Id).ToHashSet();
            List<WrittenBookPage> newBody = WrittenBookPages.Where(page => !page.IsManagedToc).ToList();
            foreach (TocTargetSnapshot target in targets)
            {
                if (!target.TargetId.HasValue)
                {
                    continue;
                }
                if (existing.Contains(target.TargetId.Value))
                {
                    continue;
                }
                if (target.BodyIndex >= 0 && target.BodyIndex < newBody.Count)
                {
                    target.Entry.TargetPageId = newBody[target.BodyIndex].Id;
                }
                else
                {
                    target.Entry.TargetPageId = null;
                }
            }
        }
        #endregion
    }
}
