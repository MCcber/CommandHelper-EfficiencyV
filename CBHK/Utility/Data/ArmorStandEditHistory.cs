using System;
using CBHK.Interface.Data;
using CBHK.Model.Generator.ArmorStand;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 盔甲架的编辑历史：把"一次编辑"的边界从界面里抽出来，只认状态与属性键。
    /// <para>
    /// 三种粒度靠三个入口区分，不让界面自己猜：
    /// 一次 <see cref="Record(ArmorStandState)"/> 是一步（复选框、下拉、单次点按）；
    /// 同键的 <see cref="Record(ArmorStandState, string)"/> 在合并窗口内算一步（滑块与数字框逐字符改值）；
    /// <see cref="BeginDrag"/> 到 <see cref="EndDrag"/> 之间的一切算一步（视口拖拽）；
    /// <see cref="Batch"/> 把一条命令里的多次写入合成一步（重置姿态、全选、反选）。
    /// </para>
    /// <para>
    /// 回填状态时用 <see cref="Restoring"/> 圈住：那期间的属性变更不是用户在编辑，
    /// 记进历史会让"撤销"变成"再撤销一次自己"。
    /// </para>
    /// <para>
    /// 栈里覆盖的字段：姿态、装备、<c>DisabledSlots</c>、布尔开关、纹饰。
    /// 名称、标签在界面上还是只读文本，没有回填入口，入栈时统一钉在基线上——
    /// "整份快照 + 半份回填"会让撤销把界面上别的字段说成旧值。
    /// </para>
    /// </summary>
    public sealed class ArmorStandEditHistory
    {
        #region Field
        /// <summary>
        /// 同键连续改值的合并窗口，单位毫秒。
        /// 比一次拖拽短、比鼠标连点长：滑块一段一段拨动时不该被拆成几十步，两次独立点按又不该粘成一步。
        /// </summary>
        public const long DefaultCoalesceMilliseconds = 400;

        private readonly IUndoStack<ArmorStandState> stack;
        private readonly Func<long> clock;
        private readonly long coalesceMilliseconds;

        /// <summary>回填层数：大于零时 <see cref="Record(ArmorStandState)"/> 一律不入栈。</summary>
        private int restoreDepth;

        /// <summary>批量层数：只有最外层收尾时才压一步。</summary>
        private int batchDepth;

        private ArmorStandState batchLast;

        private bool dragging;

        /// <summary>合并窗口里攒着的那一步；<c>null</c> 表示没有。</summary>
        private ArmorStandState pending;

        private string pendingKey;

        private long pendingStamp;
        #endregion

        #region 构造函数
        public ArmorStandEditHistory()
            : this(new UndoStack<ArmorStandState>())
        {
        }

        public ArmorStandEditHistory(IUndoStack<ArmorStandState> stack)
            : this(stack, () => Environment.TickCount64)
        {
        }

        /// <param name="clock">取当前毫秒数的时钟。合并窗口要靠它，测试里换成可拨的假钟就能确定性地验边界。</param>
        public ArmorStandEditHistory(IUndoStack<ArmorStandState> stack, Func<long> clock,
            long coalesceMilliseconds = DefaultCoalesceMilliseconds)
        {
            this.stack = stack ?? throw new ArgumentNullException(nameof(stack));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.coalesceMilliseconds = coalesceMilliseconds;
        }
        #endregion

        /// <summary>当前值。界面上所有投影都从它读。</summary>
        public ArmorStandState Current => stack.Current;

        /// <summary>栈自身的变动（压栈、撤销、重做、清空）。界面据此刷新按钮可用性。</summary>
        public event EventHandler Changed
        {
            add => stack.Changed += value;
            remove => stack.Changed -= value;
        }

        #region Property
        /// <summary>正在回填。这期间的属性变更不入栈。</summary>
        public bool IsRestoring => restoreDepth > 0;

        /// <summary>正在拖拽。这期间的写入都算同一笔。</summary>
        public bool IsDragging => dragging;

        /// <summary>合并窗口里攒着一次还没落地的改动。</summary>
        public bool HasPendingChange => pending is not null && !pending.Equals(stack.Current);

        /// <summary>
        /// 能不能撤销。合并窗口里那一步还没落地，但用户眼里它就是"刚才那次编辑"，所以照样算数。
        /// 拖拽中不行：手势还没结束，撤一半会跟手底下抢值。
        /// </summary>
        public bool CanUndo => !dragging && batchDepth == 0 && (HasPendingChange || stack.CanUndo);

        /// <summary>能不能重做。攒着新改动时重做分支即将作废，不给按。</summary>
        public bool CanRedo => !dragging && batchDepth == 0 && !HasPendingChange && stack.CanRedo;

        /// <summary>可撤销的步数，含合并窗口里那一步。</summary>
        public int UndoCount => stack.UndoCount + (HasPendingChange ? 1 : 0);

        public int RedoCount => HasPendingChange ? 0 : stack.RedoCount;
        #endregion

        #region 方法
        /// <summary>换成一份新状态并清空历史。载入模型或预设时用。</summary>
        public void Reset(ArmorStandState state)
        {
            pending = null;
            pendingKey = null;
            pendingStamp = 0;
            batchLast = null;
            dragging = false;
            restoreDepth = 0;
            batchDepth = 0;
            stack.Reset(state);
        }

        /// <summary>
        /// 圈出一段"不是用户在编辑"的范围：构造与初始化、切版本重建、撤销与重做本身的回填。
        /// </summary>
        public IDisposable Restoring()
        {
            Flush();
            restoreDepth++;
            return new Scope(this, true);
        }

        /// <summary>
        /// 圈出一条命令：里面的多次写入合成一步，最外层收尾时压一次。
        /// 嵌套调用只有最外层算数——一条命令里再调一条命令，用户眼里仍是一条命令。
        /// </summary>
        public IDisposable Batch()
        {
            if (restoreDepth == 0 && batchDepth == 0)
            {
                Flush();
                batchLast = stack.Current;
            }

            batchDepth++;
            return new Scope(this, false);
        }

        /// <summary>离散编辑：一次调用一步。值没变返回 <c>false</c>，不产生历史。</summary>
        public bool Record(ArmorStandState state) => RecordCore(state, null);

        /// <summary>
        /// 连续编辑：同一个 <paramref name="key"/> 在合并窗口内的连续改值只算一步。
        /// <paramref name="key"/> 传属性名即可——换一根滑块就是换一个键，自然另起一步。
        /// </summary>
        public bool Record(ArmorStandState state, string key) => RecordCore(state, key);

        /// <summary>
        /// 把合并窗口里攒的那一步落地。换属性、撤销、重做、拖拽开始之前都要先收尾。
        /// 值最终没变就什么都不压——滑块拨出去又拨回来不算编辑。
        /// </summary>
        public void Flush()
        {
            if (pending is null)
            {
                return;
            }

            ArmorStandState state = pending;
            pending = null;
            pendingKey = null;
            stack.Apply(state);
        }

        /// <summary>回退一步。先收尾合并窗口，再撤——用户按下撤销时想撤掉的正是刚才那次编辑。</summary>
        public bool Undo()
        {
            if (dragging || batchDepth > 0)
            {
                return false;
            }

            Flush();
            return stack.Undo();
        }

        public bool Redo()
        {
            if (dragging || batchDepth > 0)
            {
                return false;
            }

            Flush();
            return stack.Redo();
        }

        /// <summary>
        /// 开始一次拖拽。重入不重设起点：拖到一半又按下一次，起点往后漂会让撤销跳到中间值。
        /// </summary>
        public void BeginDrag()
        {
            if (restoreDepth > 0 || dragging)
            {
                return;
            }

            Flush();
            dragging = true;
            stack.Begin();
        }

        /// <summary>结束拖拽：起点与当前值不同才压一步。返回是否真的压了。</summary>
        public bool EndDrag()
        {
            if (!dragging)
            {
                return false;
            }

            dragging = false;
            return stack.Commit();
        }

        /// <summary>取消这次拖拽：回到按下那一刻，不产生历史，重做分支保持可用。</summary>
        public void CancelDrag()
        {
            if (!dragging)
            {
                return;
            }

            dragging = false;
            stack.Cancel();
        }

        /// <summary>
        /// 只留撤销覆盖得到的字段：姿态、装备、<c>DisabledSlots</c>、布尔开关、纹饰。
        /// 名称、标签两个字段钉在基线上，理由见类型注释。
        /// </summary>
        public static ArmorStandState Covered(ArmorStandState state, ArmorStandState baseline)
        {
            return state with
            {
                Name = baseline.Name,
                Tags = baseline.Tags,
            };
        }

        private bool RecordCore(ArmorStandState state, string key)
        {
            if (state is null)
            {
                return false;
            }
            if (restoreDepth > 0)
            {
                return false;
            }

            state = Covered(state, stack.Current);

            if (batchDepth > 0)
            {
                batchLast = state;
                return false;
            }

            if (dragging)
            {
                return stack.Apply(state);
            }

            long now = clock();
            if (pending is not null && key is not null
                && string.Equals(key, pendingKey, StringComparison.Ordinal)
                && now - pendingStamp <= coalesceMilliseconds)
            {
                pending = state;
                pendingStamp = now;
                return true;
            }

            Flush();
            if (key is null)
            {
                return stack.Apply(state);
            }
            if (state.Equals(stack.Current))
            {
                return false;
            }

            pending = state;
            pendingKey = key;
            pendingStamp = now;
            return true;
        }

        private void Close(bool restoring)
        {
            if (restoring)
            {
                if (restoreDepth > 0)
                {
                    restoreDepth--;
                }
                return;
            }

            if (batchDepth == 0)
            {
                return;
            }

            batchDepth--;
            if (batchDepth > 0)
            {
                return;
            }

            ArmorStandState state = batchLast;
            batchLast = null;
            if (state is not null)
            {
                Record(state);
            }
        }
        #endregion

        /// <summary><see cref="Restoring"/> 与 <see cref="Batch"/> 共用的作用域：重复 Dispose 不再起作用。</summary>
        private sealed class Scope : IDisposable
        {
            #region Field
            private ArmorStandEditHistory owner;

            private readonly bool restoring;
            #endregion

            public Scope(ArmorStandEditHistory owner, bool restoring)
            {
                this.owner = owner;
                this.restoring = restoring;
            }

            public void Dispose()
            {
                ArmorStandEditHistory target = owner;
                if (target is null)
                {
                    return;
                }

                owner = null;
                target.Close(restoring);
            }
        }
    }
}
