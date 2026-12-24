using System;
using System.Collections.Generic;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>声明式元数据更新：由调用方收集后与 JSON 编辑在同一事务内一次性校验并提交。</summary>
    internal sealed class WrittenBookEntryMetadataPatch
    {
        private readonly List<(Guid PageId, int EntryIndex, Guid? StyleId)> styleUpdates = [];
        private readonly List<(Guid PageId, int EntryIndex, int Gap)> spacingUpdates = [];

        public bool IsEmpty => styleUpdates.Count == 0 && spacingUpdates.Count == 0;

        public WrittenBookEntryMetadataPatch SetStyle(Guid pageId, int entryIndex, Guid? styleId)
        {
            styleUpdates.Add((pageId, entryIndex, styleId));
            return this;
        }

        public WrittenBookEntryMetadataPatch SetSpacing(Guid pageId, int entryIndex, int gap)
        {
            spacingUpdates.Add((pageId, entryIndex, gap));
            return this;
        }

        internal bool Validate(out string error)
        {
            error = string.Empty;
            foreach ((Guid PageId, int EntryIndex, Guid? StyleId) item in styleUpdates)
            {
                if (item.EntryIndex < 0)
                {
                    error = "样式关联的 Entry 下标无效";
                    return false;
                }
            }
            foreach ((Guid PageId, int EntryIndex, int Gap) item in spacingUpdates)
            {
                if (item.EntryIndex < 0 || item.Gap < 0)
                {
                    error = "换行间距的 Entry 下标或换行数无效";
                    return false;
                }
            }
            return true;
        }

        internal void Apply(WrittenBookEntryMetadataStore store)
        {
            foreach ((Guid PageId, int EntryIndex, Guid? StyleId) item in styleUpdates)
                store.SetStyle(item.PageId, item.EntryIndex, item.StyleId);
            foreach ((Guid PageId, int EntryIndex, int Gap) item in spacingUpdates)
                store.SetSpacing(item.PageId, item.EntryIndex, item.Gap);
        }
    }
}
