using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        private readonly WrittenBookFormatBrush formatBrush = new();

        [RelayCommand]
        private void FormatBrush()
        {
            if (isRestoringProject) return;
            FlushPendingSourceEdit();
            if (formatBrush.HasSample) ApplyBrush();
            else CaptureBrush();
        }

        private void CaptureBrush()
        {
            List<WrittenBookEntryTarget> selected = GetSelectedEntryTargets();
            if (selected.Count == 0)
            {
                Log("请先在成书树中选中一个 Entry（pages[i][j]）再使用格式刷");
                return;
            }
            WrittenBookEntryTarget primary = selected[0];
            if (bookTree is not null && bookTree.SelectedItem is McdocRow primaryRow
                && (bookTree.SelectedRows.Count == 0 || bookTree.SelectedRows.Contains(primaryRow))
                && TryResolveEntryPath(primaryRow, out string primaryPath, out int primaryPage, out int primaryEntry))
            {
                primary = new(primaryPage, primaryEntry, primaryPath);
            }
            JObject root;
            try
            {
                root = JObject.Parse(JsonText);
            }
            catch (Exception exception)
            {
                Log("当前成书 JSON 无效，无法使用格式刷：" + exception.Message);
                return;
            }
            if (!WrittenBookBookJsonCodec.TryGetPageEntries(root, primary.PageIndex, out JArray entries, WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion))
                || primary.EntryIndex < 0 || primary.EntryIndex >= entries.Count)
            {
                Log("无法读取所选 Entry 的格式");
                return;
            }
            WrittenBookPage page = GetBodyPages().ElementAtOrDefault(primary.PageIndex);
            Guid? styleId = page == null ? null : metadata.StyleAt(page.Id, primary.EntryIndex);
            if (!formatBrush.Capture(entries[primary.EntryIndex], styleId))
            {
                Log("无法读取所选 Entry 的格式");
                return;
            }
            Log("已复制格式，选择目标 Entry 后再次点击“格式刷”应用");
        }

        private void ApplyBrush()
        {
            List<WrittenBookEntryTarget> targets = ResolveEntryTargetPaths(GetSelectedEntryTargets());
            if (targets.Count == 0)
            {
                Log("请先在成书树中选中要应用格式的 Entry（pages[i][j]）");
                return;
            }
            List<string> expandPaths = BuildEntryExpandPaths(targets);
            Guid? validStyleId = formatBrush.StyleId is Guid capturedId && TextStyles.Any(style => style.Id == capturedId) ? capturedId : null;
            bool applied = TryApplyTreeJsonEdit(
                "当前成书 JSON 无效，无法应用格式刷：",
                "应用格式刷失败：",
                "格式刷",
                targets[0].Path,
                root => (formatBrush.Apply(root, targets), false),
                expandPaths,
                reselectEntry: false,
                metadataPatch: () => validStyleId.HasValue ? BuildBindingPatch(targets, validStyleId.Value) : null);
            if (!applied)
            {
                return;
            }
            formatBrush.Clear();
            SelectEntryRows(targets, true);
            Log("已把格式刷应用到 " + targets.Count + " 个 Entry");
        }
    }
}
