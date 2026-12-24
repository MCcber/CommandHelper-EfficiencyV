using CBHK.Model.Generator.WrittenBook;
using System;

namespace CBHK.ViewModel.Generator
{
    internal readonly record struct WrittenBookSelectionCheckpoint(Guid PageId, int Start, int End, int CaretOffset, bool Backward);

    internal sealed record WrittenBookEditCheckpoint(WrittenBookProjectState State,
        WrittenBookProjectState Stable, WrittenBookProjectState[] Undo, WrittenBookProjectState[] Redo,
        bool Dirty, string[] Selection, Guid? CommentId, Guid? RevisionId,
        WrittenBookSelectionCheckpoint BodySelection = default);

    /// <summary>最外层拥有检查点，嵌套编辑共享一次提交与回滚。</summary>
    internal sealed class WrittenBookEditTransaction
    {
        public bool Active { get; private set; }

        public bool Execute(WrittenBookHistory history, WrittenBookEditCheckpoint before, Func<bool> change,
            Action commit, Action<WrittenBookEditCheckpoint> restore, bool recordUndo = true)
        {
            if (Active) return change();
            Active = true;
            bool success = false;
            try
            {
                if (!change()) return false;
                commit();
                if (recordUndo) history.PushUndo(before.State);
                success = true;
                return true;
            }
            finally
            {
                try
                {
                    if (!success)
                    {
                        history.RestoreUndo(before.Undo);
                        history.RestoreRedo(before.Redo);
                        restore(before);
                    }
                }
                finally { Active = false; }
            }
        }
    }
}
