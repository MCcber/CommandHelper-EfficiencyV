using System;
using System.Collections.Generic;
using CBHK.Interface.Data;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// <see cref="IUndoStack{T}"/> 的备忘录实现。
    /// <para>
    /// 快照就是状态本身：盔甲架状态的每个字段都不可变，存一份引用与深拷贝等价，
    /// 所以这里不做克隆——克隆反而会让人以为状态可以被就地改动。
    /// </para>
    /// <para>
    /// 历史按容量截断，超出时丢最旧的一步：撤销栈不该成为内存泄漏的理由。
    /// </para>
    /// </summary>
    public sealed class UndoStack<T> : IUndoStack<T>
    {
        #region Field
        /// <summary>默认历史深度。一步只存一份引用，100 步对本程序的实体状态是很宽松的上限。</summary>
        public const int DefaultCapacity = 100;

        private readonly List<T> history = [];
        private readonly List<T> future = [];
        private readonly EqualityComparer<T> comparer = EqualityComparer<T>.Default;
        private readonly int capacity;

        private T current;
        private T transactionStart;
        private bool inTransaction;
        #endregion

        /// <param name="capacity">历史深度上限；传 0 或负数表示不设上限。</param>
        public UndoStack(int capacity = DefaultCapacity)
        {
            this.capacity = capacity;
        }

        public event EventHandler Changed;

        #region Property
        public T Current => current;

        public bool CanUndo => !inTransaction && history.Count > 0;

        public bool CanRedo => !inTransaction && future.Count > 0;

        public int UndoCount => history.Count;

        public int RedoCount => future.Count;

        public bool IsInTransaction => inTransaction;
        #endregion

        #region 方法
        public void Reset(T state)
        {
            history.Clear();
            future.Clear();
            inTransaction = false;
            transactionStart = default;
            current = state;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public bool Apply(T state)
        {
            if (comparer.Equals(state, current))
            {
                return false;
            }

            if (!inTransaction)
            {
                // 事务期间不压栈，也不动重做分支：这时用户可能把这次拖拽整个取消掉。
                Push(history, current);
                future.Clear();
            }

            current = state;
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }

        public bool Undo()
        {
            if (inTransaction || history.Count == 0)
            {
                return false;
            }

            future.Add(current);
            current = Take(history);
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }

        public bool Redo()
        {
            if (inTransaction || future.Count == 0)
            {
                return false;
            }

            Push(history, current);
            current = Take(future);
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }

        public void Begin()
        {
            if (inTransaction)
            {
                return;
            }

            inTransaction = true;
            transactionStart = current;
        }

        public bool Commit()
        {
            if (!inTransaction)
            {
                return false;
            }

            inTransaction = false;
            T start = transactionStart;
            transactionStart = default;

            if (comparer.Equals(start, current))
            {
                return false;
            }

            Push(history, start);
            future.Clear();
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }

        public void Cancel()
        {
            if (!inTransaction)
            {
                return;
            }

            inTransaction = false;
            T start = transactionStart;
            transactionStart = default;

            if (comparer.Equals(start, current))
            {
                return;
            }

            current = start;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void Push(List<T> list, T state)
        {
            if (capacity > 0 && list.Count >= capacity)
            {
                list.RemoveAt(0);
            }
            list.Add(state);
        }

        private static T Take(List<T> list)
        {
            T value = list[^1];
            list.RemoveAt(list.Count - 1);
            return value;
        }
        #endregion
    }
}
