using System;
using System.Collections.Generic;

using CBHK.Model.Generator.WrittenBook;

namespace CBHK.ViewModel.Generator
{
    /// <summary>成书工程的撤销/重做历史栈，负责上限截断、清空重做与快照保存/恢复。</summary>
    internal sealed class WrittenBookHistory
    {
        public const int UndoLimit = 100;
        private readonly List<WrittenBookProjectState> undoStack = [];
        private readonly List<WrittenBookProjectState> redoStack = [];

        public int UndoCount => undoStack.Count;
        public int RedoCount => redoStack.Count;

        public void PushUndo(WrittenBookProjectState state)
        {
            undoStack.Add(state);
            Trim(undoStack);
            redoStack.Clear();
        }

        public void PushRawUndo(WrittenBookProjectState state)
        {
            undoStack.Add(state);
            Trim(undoStack);
        }

        public void ClearRedo() => redoStack.Clear();
        public void Clear() { undoStack.Clear(); redoStack.Clear(); }

        public WrittenBookProjectState[] SnapshotUndo() => undoStack.ToArray();
        public WrittenBookProjectState[] SnapshotRedo() => redoStack.ToArray();

        public void RestoreUndo(WrittenBookProjectState[] states)
        {
            undoStack.Clear();
            if (states is not null) undoStack.AddRange(states);
            Trim(undoStack);
        }

        public void RestoreRedo(WrittenBookProjectState[] states)
        {
            redoStack.Clear();
            if (states is not null) redoStack.AddRange(states);
            Trim(redoStack);
        }

        public bool TryPopUndo(WrittenBookProjectState current, out WrittenBookProjectState previous)
        {
            previous = null;
            if (undoStack.Count == 0) return false;
            previous = undoStack[^1];
            undoStack.RemoveAt(undoStack.Count - 1);
            redoStack.Add(current);
            Trim(redoStack);
            return true;
        }

        public bool TryPopRedo(WrittenBookProjectState current, out WrittenBookProjectState next)
        {
            next = null;
            if (redoStack.Count == 0) return false;
            next = redoStack[^1];
            redoStack.RemoveAt(redoStack.Count - 1);
            undoStack.Add(current);
            Trim(undoStack);
            return true;
        }

        public bool TryRemoveLastUndo(out WrittenBookProjectState state)
        {
            state = null;
            if (undoStack.Count == 0) return false;
            state = undoStack[^1];
            undoStack.RemoveAt(undoStack.Count - 1);
            return true;
        }

        public void Load(IEnumerable<WrittenBookProjectState> undo, IEnumerable<WrittenBookProjectState> redo)
        {
            undoStack.Clear();
            redoStack.Clear();
            if (undo is not null) undoStack.AddRange(undo);
            if (redo is not null) redoStack.AddRange(redo);
            Trim(undoStack);
            Trim(redoStack);
        }

        private static void Trim(List<WrittenBookProjectState> stack)
        {
            while (stack.Count > UndoLimit)
            {
                stack.RemoveAt(0);
            }
        }
    }
}