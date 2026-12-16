using System;
using CBHK.Interface.Data;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Utility.Data;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 06：撤销备忘录。钉住"值未变不入栈"、"一次拖拽只产生一步"、重做分支的失效时机与容量截断。
        /// 目录见 .scratch/armor-stand-rework/issues/06-undo-memento.md。
        /// </summary>
        public static int ArmorStandUndo()
        {
            Checks checks = new();

            ArmorStandState a = ArmorStandState.Empty;
            ArmorStandState b = a with { Pose = PoseState.Default.With(ArmorStandPart.Head, new EulerAngles(10, 0, 0)) };
            ArmorStandState c = b with { Pose = b.Pose.With(ArmorStandPart.Body, new EulerAngles(0, 15, 0)) };
            ArmorStandState d = c with { Flags = EntityFlags.None.With(ArmorStandFlag.Small, true) };

            #region 起步

            IUndoStack<ArmorStandState> stack = new UndoStack<ArmorStandState>();
            int changed = 0;
            stack.Changed += (_, _) => changed++;

            checks.That(!stack.CanUndo && !stack.CanRedo && stack.UndoCount == 0, "新建的栈没有历史");
            stack.Reset(a);
            checks.That(stack.Current == a && !stack.CanUndo, "Reset 换值并清空历史");
            checks.That(changed == 1, "每次真的变动都发一次 Changed", "changed=" + changed);

            #endregion

            #region 一次编辑 = 一步

            checks.That(stack.Apply(b), "改一次值算一步");
            checks.That(stack.Current == b && stack.CanUndo && stack.UndoCount == 1, "当前值换掉、历史加一步");
            checks.That(!stack.Apply(b), "值没变就不算一步");
            checks.That(stack.UndoCount == 1, "值没变时历史不增长", "count=" + stack.UndoCount);

            stack.Apply(c);
            checks.That(stack.UndoCount == 2, "再改一次两步", "count=" + stack.UndoCount);
            // Reset 一次 + 两次真改动 = 3 次；那次没改值的 Apply 不许发。
            checks.That(changed == 3, "无操作的 Apply 不发 Changed", "changed=" + changed);

            #endregion

            #region 撤销到任意一步

            checks.That(stack.Undo() && stack.Current == b, "撤销回到上一步");
            checks.That(stack.Undo() && stack.Current == a, "一直撤销到底");
            checks.That(!stack.Undo(), "到底了就撤不动");
            checks.That(stack.CanRedo && stack.RedoCount == 2, "撤销过的都在重做分支里", "redo=" + stack.RedoCount);

            checks.That(stack.Redo() && stack.Current == b, "重做一步");
            checks.That(stack.Redo() && stack.Current == c, "重做到最新");
            checks.That(!stack.Redo(), "到顶了就重做不动");

            #endregion

            #region 分支：撤销之后再改，重做作废

            stack.Undo();
            stack.Undo();
            checks.That(stack.Current == a && stack.CanRedo, "先退回起点，保留重做分支");
            stack.Apply(d);
            checks.That(!stack.CanRedo && stack.RedoCount == 0, "在旧位置上改一次，重做分支就作废了");

            #endregion

            #region 拖拽事务

            IUndoStack<ArmorStandState> drag = new UndoStack<ArmorStandState>();
            drag.Reset(a);
            drag.Begin();
            checks.That(drag.IsInTransaction && !drag.CanUndo && !drag.CanRedo, "事务中撤销与重做都不可用");

            ArmorStandState step = a;
            for (int angle = 1; angle <= 20; angle++)
            {
                step = a with { Pose = PoseState.Default.With(ArmorStandPart.Head, new EulerAngles(angle, 0, 0)) };
                drag.Apply(step);
            }
            checks.That(drag.UndoCount == 0 && drag.Current == step, "拖拽过程中的二十个中间值都不入栈");
            checks.That(drag.Commit(), "抬起时把这一整段合成一步");
            checks.That(drag.UndoCount == 1, "一次拖拽只产生一条撤销记录", "count=" + drag.UndoCount);
            checks.That(drag.Undo() && drag.Current == a, "撤销一步回到拖拽开始前，不是回到上一个中间值");

            IUndoStack<ArmorStandState> idle = new UndoStack<ArmorStandState>();
            idle.Reset(a);
            idle.Begin();
            checks.That(!idle.Commit() && idle.UndoCount == 0, "拖了但值没变，抬起时什么也不压");

            IUndoStack<ArmorStandState> cancelled = new UndoStack<ArmorStandState>();
            cancelled.Reset(a);
            cancelled.Apply(b);
            cancelled.Undo();
            bool redoBefore = cancelled.CanRedo;
            cancelled.Begin();
            cancelled.Apply(c);
            cancelled.Cancel();
            // 撤销之后当前值是 a，所以这次拖拽的起点是 a，取消要回到 a 而不是 b。
            checks.That(cancelled.Current == a, "取消拖拽回到拖拽开始的那一刻");
            checks.That(cancelled.UndoCount == 0 && cancelled.CanRedo == redoBefore && cancelled.RedoCount == 1,
                "取消不产生历史，也没弄丢重做分支", "redo=" + cancelled.RedoCount);

            IUndoStack<ArmorStandState> nested = new UndoStack<ArmorStandState>();
            nested.Reset(a);
            nested.Begin();
            nested.Apply(b);
            nested.Begin();
            nested.Commit();
            checks.That(nested.Undo() && nested.Current == a,
                "拖到一半又被 Begin 一次，起点不许往后漂", nested.Current.ToString());

            #endregion

            #region 容量

            IUndoStack<ArmorStandState> limited = new UndoStack<ArmorStandState>(capacity: 3);
            limited.Reset(a);
            limited.Apply(b);
            limited.Apply(c);
            limited.Apply(d);
            limited.Apply(a with { Tags = ["x"] });
            checks.That(limited.UndoCount == 3, "历史超过容量就丢最旧的一步", "count=" + limited.UndoCount);
            limited.Undo();
            limited.Undo();
            limited.Undo();
            checks.That(!limited.CanUndo && limited.Current == b, "丢的是最旧那步，退到底落在 b", limited.Current.ToString());

            #endregion

            return checks.Finish("armor-stand-undo");
        }
    }
}
