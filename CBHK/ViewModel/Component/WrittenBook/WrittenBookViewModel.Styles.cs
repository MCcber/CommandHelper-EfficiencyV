using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CBHK.View.Component.WrittenBook;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace CBHK.ViewModel.Generator
{
    /// <summary>
    /// 样式分栏：可复用的 Entry 文本样式（标题/正文变体）。
    /// 选中 Entry 后点样式成员应用样式；生成目录时按标题样式识别 Entry 文本为目录条目。
    /// </summary>
    public partial class WrittenBookViewModel
    {
        public ObservableCollection<WrittenBookTextStyle> TextStyles { get; } = new(WrittenBookTextStylePresets.CreateDefaults());

        /// <summary>
        /// 从选中节点向上找到最近的 Entry 节点（JsonPath 形如 $.pages[i][j] 或 $.pages[i].raw[j]）；
        /// List 外的单 Entry 页（结构化 schema 下页面为单个文本组件）以 $.pages[i] / $.pages[i].raw 为 Entry，EntryIndex 为 0。
        /// </summary>
        private bool TryResolveEntryPath(McdocRow row, out string entryPath, out int pageIndex, out int entryIndex)
        {
            entryPath = string.Empty;
            pageIndex = -1;
            entryIndex = -1;
            for (McdocTreeNode current = row?.Node; current is not null; current = current.Parent)
            {
                string path = current.JsonPath;
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }
                if (WrittenBookNodePath.TryParseEntry(path, out pageIndex, out entryIndex))
                {
                    entryPath = path;
                    return true;
                }
                if (WrittenBookNodePath.TryParsePageNode(path, out int nodePage)
                    && TryGetSingleEntryPagePath(nodePage, out string singlePath))
                {
                    pageIndex = nodePage;
                    entryIndex = 0;
                    entryPath = singlePath;
                    return true;
                }
            }
            pageIndex = -1;
            entryIndex = -1;
            return false;
        }

        /// <summary>
        /// List 外的单 Entry 页：结构化 schema 下页面（或 Filterable 包装的 .raw 值）是单个文本组件而非组件数组，
        /// 该页唯一的 Entry 位于 EntryIndex 0，路径为 $.pages[i] 或 $.pages[i].raw。旧版 schema 的 JSON 字符串页面不在此列。
        /// </summary>
        private bool TryGetSingleEntryPagePath(int pageIndex, out string entryPath)
        {
            entryPath = null;
            if (!WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion).UsesStructuredTextPages) return false;
            if (parsedBook?.Root is not JObject root
                || root.GetValue("pages", StringComparison.OrdinalIgnoreCase) is not JArray pages
                || pageIndex < 0 || pageIndex >= pages.Count) return false;
            string path = WrittenBookNodePath.PagePath(pageIndex);
            JToken token = pages[pageIndex];
            if (token is JObject pageObject && pageObject.Property("raw", StringComparison.OrdinalIgnoreCase) is JProperty rawProperty)
            {
                token = rawProperty.Value;
                path += ".raw";
            }
            if (token is JArray || !WrittenBookEntryMirror.IsSingleEntryToken(token)) return false;
            entryPath = path;
            return true;
        }

        private bool IsEntryRow(McdocRow row, int pageIndex, int entryIndex)
        {
            string path = row?.Node?.JsonPath;
            if (string.IsNullOrEmpty(path)) return false;
            if (WrittenBookNodePath.TryParseEntry(path, out int rowPage, out int rowEntry))
            {
                return rowPage == pageIndex && rowEntry == entryIndex;
            }
            return entryIndex == 0
                && TryGetSingleEntryPagePath(pageIndex, out string singlePath)
                && string.Equals(path, singlePath, StringComparison.Ordinal);
        }

        private string FindEntryRowPath(int pageIndex, int entryIndex)
        {
            foreach (McdocRow row in Rows)
            {
                if (IsEntryRow(row, pageIndex, entryIndex)) return row.Node.JsonPath;
            }
            return null;
        }

        private static void ExpandEntryTreePaths(int pageIndex, int entryIndex)
        {
            string pagePath = WrittenBookNodePath.PagePath(pageIndex);
            McdocExpandState.Set("$.pages", true);
            McdocExpandState.Set(pagePath, true);
            McdocExpandState.Set(pagePath + ".raw", true);
            McdocExpandState.Set(WrittenBookNodePath.EntryPath(pageIndex, entryIndex), true);
            McdocExpandState.Set(WrittenBookNodePath.EntryPath(pageIndex, entryIndex, true), true);
        }

        private static void MarkTreePathExpanded(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            McdocExpandState.Set(path, true);
            if (WrittenBookNodePath.TryParseEntry(path, out int pageIndex, out int entryIndex))
            {
                ExpandEntryTreePaths(pageIndex, entryIndex);
            }
        }

        private static List<string> BuildEntryExpandPaths(IEnumerable<WrittenBookEntryTarget> targets)
        {
            List<string> paths = [];
            foreach (WrittenBookEntryTarget target in targets)
            {
                if (!string.IsNullOrEmpty(target.Path)) paths.Add(target.Path);
                paths.Add(WrittenBookNodePath.EntryPath(target.PageIndex, target.EntryIndex));
                paths.Add(WrittenBookNodePath.EntryPath(target.PageIndex, target.EntryIndex, true));
            }
            return paths;
        }

        private List<WrittenBookEntryTarget> GetSelectedEntryTargets(HashSet<int> selectedPages = null)
        {
            List<McdocRow> rows = [];
            if (bookTree is not null)
            {
                rows.AddRange(bookTree.SelectedRows);
                if (rows.Count == 0 && bookTree.SelectedItem is McdocRow selected)
                {
                    rows.Add(selected);
                }
            }
            List<WrittenBookEntryTarget> targets = [];
            HashSet<(int, int)> seen = [];
            foreach (McdocRow row in rows)
            {
                if (row.Kind is McdocRowKind.AddTail or McdocRowKind.More or McdocRowKind.Placeholder) continue;
                if (TryResolveEntryPath(row, out string path, out int pageIndex, out int entryIndex) && seen.Add((pageIndex, entryIndex)))
                {
                    targets.Add(new(pageIndex, entryIndex, path));
                }
                else if (selectedPages is not null && WrittenBookNodePath.TryParsePage(row.Node?.JsonPath, out pageIndex, out entryIndex) && entryIndex < 0)
                {
                    selectedPages.Add(pageIndex);
                }
            }
            // 父行和子行同时选中时，仅应用到明确选择的子项。
            selectedPages?.ExceptWith(targets.Select(target => target.PageIndex));
            return targets;
        }

        private List<WrittenBookEntryTarget> ResolveEntryTargetPaths(IEnumerable<WrittenBookEntryTarget> targets)
        {
            List<WrittenBookEntryTarget> result = [];
            foreach (WrittenBookEntryTarget target in targets)
            {
                string path = FindEntryRowPath(target.PageIndex, target.EntryIndex);
                result.Add(new(target.PageIndex, target.EntryIndex, path ?? target.Path));
            }
            return result;
        }

        private List<WrittenBookEntryTarget> GetBoundEntryTargets(WrittenBookTextStyle style)
        {
            List<WrittenBookEntryTarget> targets = [];
            if (style is null || parsedBook?.Root is null) return targets;
            List<WrittenBookPage> bodyPages = GetBodyPages();
            foreach ((Guid PageId, int EntryIndex) key in metadata.Instances(style.Id))
            {
                int pageIndex = bodyPages.FindIndex(page => page is not null && page.Id == key.PageId);
                if (pageIndex < 0) continue;
                string path = FindEntryRowPath(pageIndex, key.EntryIndex);
                targets.Add(new(pageIndex, key.EntryIndex, path ?? WrittenBookNodePath.EntryPath(pageIndex, key.EntryIndex)));
            }
            return targets.OrderBy(target => target.PageIndex).ThenBy(target => target.EntryIndex).ToList();
        }

        private int SelectEntryRows(IEnumerable<WrittenBookEntryTarget> targets, bool focus)
        {
            if (bookTree is null || targets is null) return 0;
            List<McdocRow> rows = [];
            HashSet<McdocRow> added = [];
            foreach (WrittenBookEntryTarget target in targets)
            {
                string path = FindEntryRowPath(target.PageIndex, target.EntryIndex);
                McdocRow row = path is null ? null : Rows.FirstOrDefault(candidate => candidate?.Node is not null && string.Equals(candidate.Node.JsonPath, path, StringComparison.Ordinal));
                if (row is not null && added.Add(row)) rows.Add(row);
            }
            if (rows.Count == 0) return 0;
            bookTree.RestoreSelection(rows, focus);
            return bookTree.SelectedRows.Count;
        }

        /// <summary>
        /// 成书树 JSON 改写统一管线，变更只作用于副本，通过校验后交给编辑事务。
        /// 规范 JSON 校验失败时回滚树与本次撤销点，绝不留下“树已变、模型未采用”的半成品。
        /// </summary>
        private bool TryApplyTreeJsonEdit(
            string invalidJsonLogPrefix,
            string failureLogPrefix,
            string undoLabel,
            string entryPath,
            Func<JObject, (string Error, bool Cancelled)> mutate,
            IReadOnlyList<string> expandPaths = null,
            bool reselectEntry = true, Func<WrittenBookEntryMetadataPatch> metadataPatch = null, Action applyState = null)
        {
            JObject root;
            try
            {
                root = JObject.Parse(JsonText);
            }
            catch (Exception exception)
            {
                Log(invalidJsonLogPrefix + exception.Message);
                return false;
            }
            (string Error, bool Cancelled) outcome;
            try { outcome = mutate(root); }
            catch (Exception exception) { Log(failureLogPrefix + exception.Message); return false; }
            if (outcome.Cancelled)
            {
                return false;
            }
            if (outcome.Error is not null)
            {
                Log(outcome.Error);
                return false;
            }
            return TryCommitTree(root, undoLabel, failureLogPrefix, entryPath, expandPaths, reselectEntry, metadataPatch, applyState: applyState);
        }

        [RelayCommand]
        private void ApplyTextStyle(WrittenBookTextStyle style)
        {
            if (style is null || isRestoringProject) return;
            ApplySelectionStyle(style, style.Id, "应用样式", "：" + style.Name);
        }

        private static string ApplyEntryStyles(JObject root, IEnumerable<WrittenBookEntryTarget> targets, WrittenBookTextStyle style)
        {
            foreach (WrittenBookEntryTarget target in targets)
            {
                if (!WrittenBookEntryStyleCodec.TrySetEntryStyle(root, target.PageIndex, target.EntryIndex, style, out string error))
                    return error;
            }
            return null;
        }

        private void ApplySelectionStyle(WrittenBookTextStyle style, Guid? binding, string action, string suffix)
        {
            HashSet<int> pages = [];
            List<WrittenBookEntryTarget> selected = GetSelectedEntryTargets(pages);
            if (selected.Count == 0 && pages.Count == 0)
            {
                Log("请先在成书树中选中一个 Entry（pages[i][j]）");
                return;
            }
            FlushPendingSourceEdit();
            List<WrittenBookEntryTarget> targets = ResolveEntryTargetPaths(selected);
            List<string> expandPaths = [];
            if (TryApplyTreeJsonEdit(
                "当前成书 JSON 无效，无法" + action + "：",
                action + "失败：",
                action + suffix,
                null,
                root =>
                {
                    string failure = ApplyEntryStyles(root, targets, style);
                    if (failure != null) return (failure, false);
                    WrittenBookVersionProfile schema = WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion);
                    foreach (int page in pages)
                    {
                        if (!WrittenBookEntryStyleCodec.TryApplyPageStyle(root, page, schema, style, targets, out string error))
                            return (error, false);
                    }
                    expandPaths.AddRange(BuildEntryExpandPaths(targets));
                    return (null, false);
                },
                expandPaths,
                reselectEntry: false, metadataPatch: () => BuildBindingPatch(targets, binding)))
            {
                SelectEntryRows(targets, true);
                Log("已" + action + suffix);
            }
        }

        [RelayCommand]
        private void NewTextStyle()
        {
            if (isRestoringProject)
            {
                return;
            }
            WrittenBookTextStyle result = dialogService.ShowStyle(null);
            if (result is null)
            {
                return;
            }
            result.IsBody = false;
            if (!RunEdit("新建样式", () =>
            {
                TextStyles.Add(result);
                return true;
            })) return;
            Log("已新建样式：" + result.Name);
        }

        [RelayCommand]
        private void EditTextStyle(WrittenBookTextStyle style)
        {
            if (style is null || isRestoringProject)
            {
                return;
            }
            WrittenBookTextStyle edited = dialogService.ShowStyle(style.Clone());
            if (edited is null || SameTextStyle(style, edited))
            {
                return;
            }
            string currentPath = (bookTree?.SelectedItem as McdocRow)?.Node?.JsonPath;
            FlushPendingSourceEdit();
            List<WrittenBookEntryTarget> bound = GetBoundEntryTargets(style);
            if (bound.Count > 0)
            {
                string primaryPath = !string.IsNullOrEmpty(currentPath) ? currentPath : bound[0].Path;
                if (!TryApplyTreeJsonEdit(
                    "当前成书 JSON 无效，无法编辑样式：",
                    "编辑样式失败：",
                    "编辑样式",
                    primaryPath,
                    root => (ApplyEntryStyles(root, bound, edited), false),
                    BuildEntryExpandPaths(bound),
                    reselectEntry: true, applyState: () => style.CopyFrom(edited)))
                {
                    return;
                }
            }
            else
            {
                if (!RunEdit("编辑样式", () => { style.CopyFrom(edited); return true; })) return;
            }
            Log("已编辑样式：" + style.Name);
        }

        [RelayCommand]
        private void UpdateTextStyleToSelection(WrittenBookTextStyle style)
        {
            if (style is null || isRestoringProject) return;
            List<WrittenBookEntryTarget> selected = GetSelectedEntryTargets();
            if (selected.Count == 0)
            {
                Log("请先在成书树中选中一个 Entry（pages[i][j]）");
                return;
            }
            FlushPendingSourceEdit();
            WrittenBookEntryTarget chosen = ResolveEntryTargetPaths([selected[0]])[0];
            JObject root;
            try
            {
                root = JObject.Parse(JsonText);
            }
            catch (Exception exception)
            {
                Log("当前成书 JSON 无效，无法更新样式：" + exception.Message);
                return;
            }
            if (!WrittenBookBookJsonCodec.TryGetPageEntries(root, chosen.PageIndex, out JArray entries, WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion))
                || chosen.EntryIndex < 0 || chosen.EntryIndex >= entries.Count)
            {
                Log("所选 Entry 已不存在，无法更新样式");
                return;
            }
            WrittenBookEntryAttributes attributes = WrittenBookEntryStyleCodec.ReadEntryStyle(entries[chosen.EntryIndex]);
            WrittenBookTextStyle updated = style.Clone();
            updated.Bold = attributes.Bold;
            updated.Italic = attributes.Italic;
            updated.Underlined = attributes.Underlined;
            updated.Strikethrough = attributes.Strikethrough;
            updated.Obfuscated = attributes.Obfuscated;
            updated.Color = attributes.Color;
            List<WrittenBookEntryTarget> targets = [chosen];
            HashSet<(int, int)> seen = [(chosen.PageIndex, chosen.EntryIndex)];
            foreach (WrittenBookEntryTarget target in GetBoundEntryTargets(style))
            {
                if (seen.Add((target.PageIndex, target.EntryIndex))) targets.Add(target);
            }
            if (!TryApplyTreeJsonEdit(
                "当前成书 JSON 无效，无法更新样式：",
                "更新样式失败：",
                "更新样式：" + style.Name,
                chosen.Path,
                rootObject => (ApplyEntryStyles(rootObject, targets, updated), false),
                BuildEntryExpandPaths(targets),
                reselectEntry: true,
                metadataPatch: () => BuildBindingPatch([chosen], style.Id),
                applyState: () => style.CopyFrom(updated))) return;
            Log("已更新样式：" + style.Name + "（匹配所选内容）");
        }

        [RelayCommand]
        private void RenameTextStyle(WrittenBookTextStyle style)
        {
            if (style is null || isRestoringProject) return;
            string input = dialogService.ShowInput("重命名样式", "样式名称", style.Name);
            if (input is null) return;
            string trimmed = input.Trim();
            if (trimmed.Length == 0 || string.Equals(trimmed, style.Name, StringComparison.Ordinal)) return;
            if (!RunEdit("重命名样式", () =>
            {
                style.Name = trimmed;
                return true;
            })) return;
            Log("已重命名样式：" + style.Name);
        }

        [RelayCommand]
        private void DeleteTextStyle(WrittenBookTextStyle style)
        {
            if (style is null || isRestoringProject) return;
            if (style.IsBody)
            {
                Log("正文样式不可删除");
                return;
            }
            if (!RunEdit("删除样式", () =>
            {
                if (!TextStyles.Remove(style)) return false;
                metadata.RemoveStyle(style.Id);
                return true;
            })) return;
            Log("已从样式库删除样式：" + style.Name);
        }

        [RelayCommand]
        private void ClearFormatting()
        {
            if (isRestoringProject) return;
            ApplySelectionStyle(new() { Name = "正文" }, FindBodyTextStyle()?.Id, "清除格式", string.Empty);
        }

        [RelayCommand]
        private void ApplyStyleFromPicker()
        {
            if (isRestoringProject) return;
            WrittenBookTextStyle selected = dialogService.ShowStylePicker(TextStyles, null);
            if (selected is not null)
            {
                ApplyTextStyle(selected);
            }
        }

        [RelayCommand]
        private void SelectTextStyleInstances(WrittenBookTextStyle style)
        {
            if (style is null || isRestoringProject) return;
            FlushPendingSourceEdit();
            if (parsedBook?.Root is null)
            {
                Log("样式“" + style.Name + "”没有任何实例");
                return;
            }
            List<WrittenBookPage> bodyPages = GetBodyPages();
            List<WrittenBookEntryTarget> targets = GetBoundEntryTargets(style);
            if (targets.Count == 0)
            {
                Log("样式“" + style.Name + "”没有任何实例");
                return;
            }
            foreach (WrittenBookEntryTarget target in targets)
            {
                ExpandEntryTreePaths(target.PageIndex, target.EntryIndex);
            }
            bool previousSyncing = isSyncingSource;
            isSyncingSource = true;
            try
            {
                LoadMcdocTree(JsonText);
            }
            finally
            {
                isSyncingSource = previousSyncing;
            }
            ShowAllIfPaged("$.pages");
            foreach (int pageIndex in targets.Select(target => target.PageIndex).Distinct())
            {
                string pagePath = WrittenBookNodePath.PagePath(pageIndex);
                ShowAllIfPaged(pagePath);
                ShowAllIfPaged(pagePath + ".raw");
            }
            int selected = SelectEntryRows(targets, true);
            int firstBodyIndex = targets[0].PageIndex;
            if (firstBodyIndex >= 0 && firstBodyIndex < bodyPages.Count)
            {
                int pageIndexInBook = WrittenBookPages.FindIndex(page => page is not null && page.Id == bodyPages[firstBodyIndex].Id);
                if (pageIndexInBook >= 0) ActivatePage(pageIndexInBook, false);
            }
            Log("已选择样式“" + style.Name + "”的 " + selected + " 个实例");
        }

        private void ShowAllIfPaged(string path)
        {
            Rows.FirstOrDefault(row => row.Kind == McdocRowKind.More && row.Node?.JsonPath == path)
                ?.ShowAllCommandRow?.Execute(null);
        }

        private static bool SameTextStyle(WrittenBookTextStyle left, WrittenBookTextStyle right)
        {
            return left.IsTitle == right.IsTitle
                && left.Bold == right.Bold
                && left.Italic == right.Italic
                && left.Underlined == right.Underlined
                && left.Strikethrough == right.Strikethrough
                && left.Obfuscated == right.Obfuscated
                && left.Color == right.Color
                && string.Equals(left.Name, right.Name, StringComparison.Ordinal);
        }

        private static WrittenBookTocEntry CloneTocEntry(WrittenBookTocEntry entry)
        {
            return new WrittenBookTocEntry
            {
                Id = entry.Id,
                Title = entry.Title,
                TargetPageId = entry.TargetPageId,
                TargetPageNumber = entry.TargetPageNumber,
                HasValidTarget = entry.HasValidTarget,
                IsAutoGenerated = entry.IsAutoGenerated
            };
        }

        /// <summary>
        /// 按当前样式与成书 JSON 重建目录条目：保留手动条目（在前），再按文档顺序把匹配标题样式的 Entry 文本识别为自动条目。
        /// 只返回新列表，不改 TocEntries（由调用方在事务内用 ReplaceTocEntries 写回）。
        /// </summary>
        private List<WrittenBookTocEntry> BuildSyncedTocEntries()
        {
            FlushPendingSourceEdit();
            JObject root;
            try
            {
                root = JObject.Parse(JsonText);
            }
            catch (Exception exception)
            {
                Log("成书 JSON 解析失败，跳过标题识别：" + exception.Message);
                List<WrittenBookTocEntry> unchanged = [];
                foreach (WrittenBookTocEntry existing in TocEntries)
                {
                    if (existing is not null) unchanged.Add(CloneTocEntry(existing));
                }
                return unchanged;
            }
            List<WrittenBookTocEntry> merged = [];
            foreach (WrittenBookTocEntry existing in TocEntries)
            {
                if (existing is null || existing.IsAutoGenerated) continue;
                merged.Add(CloneTocEntry(existing));
            }
            JArray pages = root.GetValue("pages", StringComparison.OrdinalIgnoreCase) as JArray;
            List<WrittenBookPage> bodyPages = GetBodyPages();
            for (int pageIndex = 0; pages is not null && pageIndex < pages.Count && pageIndex < bodyPages.Count; pageIndex++)
            {
                WrittenBookPage page = bodyPages[pageIndex];
                if (page is null || page.IsManagedToc || page.IsManualToc) continue;
                if (!WrittenBookBookJsonCodec.TryGetPageEntries(root, pageIndex, out JArray entries, WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion))) continue;
                foreach (JToken entry in entries)
                {
                    if (entry is null) continue;
                    string title = (WrittenBookBookJsonCodec.GetEntryPlainText(entry) ?? string.Empty).Trim();
                    if (title.Length == 0) continue;
                    WrittenBookEntryAttributes attributes = WrittenBookEntryStyleCodec.ReadEntryStyle(entry);
                    bool matchesTitleStyle = false;
                    foreach (WrittenBookTextStyle style in TextStyles)
                    {
                        if (style is not null && style.IsTitle && WrittenBookEntryStyleCodec.Matches(style, attributes))
                        {
                            matchesTitleStyle = true;
                            break;
                        }
                    }
                    if (!matchesTitleStyle) continue;
                    merged.Add(new WrittenBookTocEntry
                    {
                        Title = title,
                        TargetPageId = page.Id,
                        IsAutoGenerated = true
                    });
                }
            }
            return merged;
        }

        private void ReplaceTocEntries(IEnumerable<WrittenBookTocEntry> entries)
        {
            bool previousRefreshing = isRefreshingToc;
            isRefreshingToc = true;
            try
            {
                foreach (WrittenBookTocEntry entry in TocEntries)
                {
                    entry.PropertyChanged -= TocEntry_PropertyChanged;
                }
                TocEntries.Clear();
                foreach (WrittenBookTocEntry entry in entries ?? [])
                {
                    entry.PropertyChanged += TocEntry_PropertyChanged;
                    TocEntries.Add(entry);
                }
                SelectedTocEntry = TocEntries.FirstOrDefault();
            }
            finally
            {
                isRefreshingToc = previousRefreshing;
            }
        }
    }
}
