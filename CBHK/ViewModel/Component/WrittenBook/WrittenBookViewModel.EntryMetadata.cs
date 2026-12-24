using CBHK.Model.Generator.WrittenBook;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CBHK.ViewModel.Generator
{
    /// <summary>工程侧 Entry 元数据：换行间距表与样式关联表（不写回成书 JSON）。</summary>
    public partial class WrittenBookViewModel
    {
        private readonly WrittenBookEntryMetadataStore metadata = new();
        private WrittenBookEntryMetadataPatch BuildBindingPatch(IEnumerable<WrittenBookEntryTarget> targets, Guid? styleId)
        {
            WrittenBookEntryMetadataPatch patch = new();
            List<WrittenBookPage> pages = GetBodyPages();
            foreach (WrittenBookEntryTarget target in targets)
            {
                if (target.PageIndex >= 0 && target.PageIndex < pages.Count)
                    patch.SetStyle(pages[target.PageIndex].Id, target.EntryIndex, styleId);
            }
            return patch;
        }

        private void RefreshStyleInstanceCounts()
        {
            foreach (WrittenBookTextStyle style in TextStyles)
                style.InstanceCount = metadata.Instances(style.Id).Count();
        }

        private WrittenBookTextStyle FindBodyTextStyle()
        {
            return TextStyles.FirstOrDefault(style => style is not null && style.IsBody)
                ?? TextStyles.FirstOrDefault(style => style is not null && string.Equals(style.Name, "正文", StringComparison.Ordinal));
        }

        /// <summary>清理不存在页面/越界 Entry/已删除样式的工程侧元数据。</summary>
        private void PruneEntryMetadata()
        {
            if (parsedBook?.Root is null) return;
            List<WrittenBookPage> pages = GetBodyPages();
            WrittenBookVersionProfile schema = WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion);
            Dictionary<Guid, int> sizes = [];
            for (int i = 0; i < pages.Count; i++)
            {
                if (WrittenBookBookJsonCodec.TryGetPageEntries(parsedBook.Root, i, out JArray entries, schema))
                    sizes[pages[i].Id] = entries.Count;
            }
            metadata.Prune(sizes, TextStyles.Select(style => style.Id).ToHashSet());
            RefreshStyleInstanceCounts();
        }

        /// <summary>把页面文档快照与工程侧换行间距合成为预览专用快照。</summary>
        private List<WrittenBookParagraphSnapshot> BuildDisplaySnapshots(WrittenBookPage page, List<WrittenBookParagraphSnapshot> snapshots)
        {
            if (page != null) page.DisplayOffsets = WrittenBookDisplayOffsetMap.Empty;
            if (page is null || snapshots is null || parsedBook?.Root is null) return snapshots;
            IReadOnlyDictionary<int, int> pageSpacings = metadata.GetPageSpacings(page.Id);
            if (pageSpacings.Count == 0) return snapshots;
            int bodyIndex = GetBodyPages().FindIndex(item => item.Id == page.Id);
            if (bodyIndex < 0 || !WrittenBookBookJsonCodec.TryGetPageEntries(parsedBook.Root, bodyIndex, out JArray entries, WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion)))
            {
                return snapshots;
            }
            page.DisplayOffsets = new WrittenBookDisplayOffsetMap(entries, pageSpacings);
            return WrittenBookEntrySpacing.ApplyToSnapshots(snapshots, entries, pageSpacings);
        }

        private void PrepareDisplaySnapshots(WrittenBookPage page)
        {
            if (page?.Document is null) return;
            page.DisplaySnapshots = BuildDisplaySnapshots(page, WrittenBookDocumentCodec.Flatten(page.Document));
        }

        /// <summary>按指定成书根 JSON 与工程侧间距表构造预检用生效快照（不修改页面文档、DisplaySnapshots 与原始 JSON）。</summary>
        private Dictionary<Guid, List<WrittenBookParagraphSnapshot>> BuildPrecheckSnapshots(JObject root)
        {
            Dictionary<Guid, List<WrittenBookParagraphSnapshot>> result = [];
            if (root is null) return result;
            List<WrittenBookPage> pages = GetBodyPages();
            WrittenBookVersionProfile schema = WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion);
            for (int i = 0; i < pages.Count; i++)
            {
                WrittenBookPage page = pages[i];
                if (page?.Document is null) continue;
                IReadOnlyDictionary<int, int> spacings = metadata.GetPageSpacings(page.Id);
                if (spacings.Count == 0) continue;
                if (!WrittenBookBookJsonCodec.TryGetPageEntries(root, i, out JArray entries, schema)) continue;
                result[page.Id] = WrittenBookEntrySpacing.ApplyToSnapshots(WrittenBookDocumentCodec.Flatten(page.Document), entries, spacings);
            }
            return result;
        }

        /// <summary>生成命令前把工程侧换行间距注入成书 JSON 克隆，保留持久化 JsonText 原样。</summary>
        private JObject ApplyEntrySpacingForGeneration(JObject root)
        {
            return WrittenBookEntrySpacing.ApplyToBookJson(root, GetBodyPages(), metadata.GetSpacingsSnapshot());
        }

        /// <summary>打开/恢复工程时统一丢弃工程文件里的样式库（含用户自建样式）与关联，恢复为内置预设。</summary>
        private static void ResetStyleLibraryForLoadedProject(WrittenBookProjectState state)
        {
            if (state is null) return;
            state.TextStyles = [];
            state.StyleBindings = [];
        }
    }
}