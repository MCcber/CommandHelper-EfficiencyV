using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        private readonly WrittenBookEditTransaction transaction = new();
        private readonly IWrittenBookTreeLoader treeLoader;

        private bool RunEdit(string label, Func<bool> change, bool recordUndo = true, bool useStableState = false)
        {
            if (transaction.Active) return change();
            bool previous = suppressUndo;
            try
            {
                FlushEditBurst();
                WrittenBookEditCheckpoint before = new WrittenBookEditCheckpoint(useStableState && stableProjectState != null ? stableProjectState : CaptureProjectState(), stableProjectState,
                    history.SnapshotUndo(), history.SnapshotRedo(), isProjectDirty,
                    bookTree?.SelectedRows.Select(row => row.Node?.JsonPath).Where(path => path != null).ToArray() ?? [],
                    SelectedComment?.Id, SelectedRevision?.Id, CaptureSelectionCheckpoint());
                suppressUndo = true;
                return transaction.Execute(history, before, change, () =>
                {
                    RefreshStableState();
                    MarkProjectDirty();
                }, RestoreCheckpoint, recordUndo);
            }
            catch (Exception ex)
            {
                Log(label + "失败：" + ex.Message);
                return false;
            }
            finally
            {
                suppressUndo = previous;
                UpdateUndoStates();
            }
        }

        private void RestoreCheckpoint(WrittenBookEditCheckpoint checkpoint)
        {
            RestoreProjectState(checkpoint.State);
            stableProjectState = checkpoint.Stable;
            MarkProjectDirty(checkpoint.Dirty);
            SelectedComment = Comments.FirstOrDefault(item => item.Id == checkpoint.CommentId);
            SelectedRevision = Revisions.FirstOrDefault(item => item.Id == checkpoint.RevisionId);
            RestoreTreeSelection(checkpoint.Selection);
            RestoreSelectionCheckpoint(checkpoint.BodySelection);
        }

        private void RestoreTreeSelection(IEnumerable<string> paths)
        {
            if (bookTree == null) return;
            List<McdocRow> selected = paths.Select(path => Rows.FirstOrDefault(row => row.Node?.JsonPath == path))
                .Where(row => row != null).ToList();
            bookTree.RestoreSelection(selected, focus: true);
        }

        private WrittenBookBookJsonParseResult LoadValidatedTree(JObject root, string json, IReadOnlyList<WrittenBookPage> pageOrder)
        {
            bool previous = isSyncingSource;
            isSyncingSource = true;
            try
            {
                treeLoader.Load(json, LoadMcdocTree, PushJsonText);
            }
            finally { isSyncingSource = previous; }

            WrittenBookBookJsonParseResult parsed = WrittenBookBookJsonCodec.Parse(JsonText, activeSchemaVersion, pageOrder);
            if (!parsed.IsValid)
                throw new InvalidOperationException(parsed.Warnings.FirstOrDefault() ?? "规范化后的成书 JSON 无效");
            if (!JToken.DeepEquals(root, parsedBook.Root) && JToken.DeepEquals(parsed.Root, parsedBook.Root))
                throw new InvalidOperationException("树未采用修改后的 JSON");
            return parsed;
        }

        internal bool TryCommitTree(JObject root, string label, string failure, string path,
            IReadOnlyList<string> expand = null, bool select = true, Func<WrittenBookEntryMetadataPatch> metadataPatch = null,
            IReadOnlyList<WrittenBookPage> pageOrder = null, Action applyState = null)
        {
            string json = root.ToString(Formatting.None);
            pageOrder ??= GetBodyPages();
            WrittenBookBookJsonParseResult validation = WrittenBookBookJsonCodec.Parse(json, activeSchemaVersion, pageOrder);
            if (!validation.IsValid)
            {
                Log(failure + (validation.Warnings.FirstOrDefault() ?? "成书 JSON 格式无效"));
                return false;
            }
            return RunEdit(label, () =>
            {
                MarkTreePathExpanded(path);
                foreach (string item in expand ?? []) MarkTreePathExpanded(item);
                AdoptParsedBook(LoadValidatedTree(root, json, pageOrder));
                WrittenBookEntryMetadataPatch patch = metadataPatch?.Invoke();
                if (patch is not null && !patch.IsEmpty)
                {
                    if (!metadata.TryApplyPatch(patch, out string patchError))
                    {
                        throw new InvalidOperationException(patchError);
                    }
                }
                applyState?.Invoke();
                ValidateReviewAnchors();
                if (select && !string.IsNullOrEmpty(path)) RestoreTreeSelection([path]);
                return true;
            });
        }
    }
}
