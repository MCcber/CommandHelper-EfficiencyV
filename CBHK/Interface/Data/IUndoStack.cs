using System;

namespace CBHK.Interface.Data
{
    /// <summary>
    /// 撤销栈：一步 = 一份状态快照，栈自己持有"当前值"。
    /// <para>
    /// 为什么由栈持有当前值：编辑、撤销、重做三条路径都要改"当前值"，
    /// 若界面另存一份，就会出现"界面上是这个、撤销栈里是那个"的状态，出错时极难定位。
    /// </para>
    /// <para>
    /// 事务用于把拖拽这种连续动作合成一步：<see cref="Begin"/> 之后连续 <see cref="Apply"/> 只改当前值，
    /// <see cref="Commit"/> 时才把起点快照压进历史；期间值一直没变则什么都不压。
    /// </para>
    /// </summary>
    /// <typeparam name="T">
    /// 状态类型。只要求"值相等即没改"，不要求可克隆——不可变状态本身就是快照，共享一份是安全的。
    /// </typeparam>
    public interface IUndoStack<T>
    {
        #region Property
        /// <summary>当前值。界面上所有投影都从它读。</summary>
        T Current { get; }

        bool CanUndo { get; }

        bool CanRedo { get; }

        /// <summary>历史深度，用来给界面看，也用来断言"一次拖拽只产生一步"。</summary>
        int UndoCount { get; }

        int RedoCount { get; }

        bool IsInTransaction { get; }
        #endregion

        /// <summary>当前值或历史发生变化。界面据此刷新按钮与画面。</summary>
        event EventHandler Changed;

        #region 方法
        /// <summary>换成一份新状态并清空历史。载入模型或预设时用。</summary>
        void Reset(T state);

        /// <summary>提交一次编辑。值未变返回 <c>false</c>，且不产生历史。</summary>
        bool Apply(T state);

        /// <summary>回退一步。已经在底或正处在事务中时返回 <c>false</c>。</summary>
        bool Undo();

        /// <summary>重做一步。没有可重做的或正处在事务中时返回 <c>false</c>。</summary>
        bool Redo();

        /// <summary>开始一次拖拽。重复调用不重设起点，否则拖到一半撤销会跳回中间值。</summary>
        void Begin();

        /// <summary>结束拖拽：起点与当前值不同才压一步，返回是否压了。</summary>
        bool Commit();

        /// <summary>放弃这次拖拽：回到 <see cref="Begin"/> 时的值，不产生历史，重做分支保持可用。</summary>
        void Cancel();
        #endregion
    }
}
