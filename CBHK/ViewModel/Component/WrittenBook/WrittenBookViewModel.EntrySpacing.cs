using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CBHK.View.Component.WrittenBook;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CBHK.ViewModel.Generator
{
    /// <summary>
    /// Entry 之间的自定义换行数：保存在工程侧的间距表（.wbproj），不改写成书 JSON，也不进入左侧树。
    /// 预览按换行/段间距渲染，生成命令时把换行写入输出。
    /// </summary>
    public partial class WrittenBookViewModel
    {
        /// <summary>设置所选 Entry 与其后下一个 Entry 之间的换行数（0–10）。</summary>
        [RelayCommand]
        private void EditEntryTrailingNewline()
        {
            if (isRestoringProject)
            {
                return;
            }
            McdocRow initialRow = bookTree?.SelectedItem as McdocRow;
            if (!TryResolveEntryPath(initialRow, out string entryPath, out int pageIndex, out int entryIndex))
            {
                Log("请先在成书树中选中一个 Entry（pages[i][j]）");
                return;
            }
            FlushPendingSourceEdit();
            List<WrittenBookPage> bodyPages = GetBodyPages();
            if (pageIndex < 0 || pageIndex >= bodyPages.Count
                || parsedBook?.Root is null
                || !WrittenBookBookJsonCodec.TryGetPageEntries(parsedBook.Root, pageIndex, out JArray entries, WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion))
                || entryIndex < 0 || entryIndex >= entries.Count)
            {
                Log("该页面不是组件数组，不支持设置 Entry 换行");
                return;
            }
            if (entryIndex >= entries.Count - 1)
            {
                Log("该 Entry 是页面最后一个，无法设置与下一 Entry 的换行");
                return;
            }
            Guid pageId = bodyPages[pageIndex].Id;
            int current = metadata.SpacingAt(pageId, entryIndex);
            string input = dialogService.ShowNumber(
                "Entry 后换行",
                "换行数（0–" + WrittenBookLimits.MaxEntryGap.ToString() + "；0=紧接下一 Entry，1=换行，2=空一行）",
                current.ToString(),
                0,
                WrittenBookLimits.MaxEntryGap);
            if (input is null)
            {
                return;
            }
            if (!int.TryParse(input.Trim(), out int count) || count < 0 || count > WrittenBookLimits.MaxEntryGap)
            {
                Log("换行数须在 0–" + WrittenBookLimits.MaxEntryGap.ToString() + " 之间");
                return;
            }
            if (count == current)
            {
                return;
            }
            if (!RunEdit("设置 Entry 后换行", () =>
            {
                WrittenBookEntryMetadataPatch patch = new WrittenBookEntryMetadataPatch().SetSpacing(pageId, entryIndex, count);
                if (!metadata.TryApplyPatch(patch, out string patchError))
                {
                    throw new InvalidOperationException(patchError);
                }
                return true;
            })) return;
            RefreshVisiblePages();
            if (assistInitialized) RebuildPresentation();
            Log("已设置 Entry 后换行数：" + count.ToString());
        }
    }
}
