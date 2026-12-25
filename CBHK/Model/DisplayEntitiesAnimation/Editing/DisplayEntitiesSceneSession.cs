using CBHK.Utility.Data;
using System;
using System.Collections.Generic;

namespace CBHK.Model.DisplayEntitiesAnimation.Editing;

/// <summary>
/// 单个场景页签的编辑会话：维护快照撤销栈、事务边界、脏标记与保存协调。
/// 节点树的实际可变状态由视图模型持有；会话通过捕获/回填回调把树映射成不可变快照。
/// 拖动/输入期间用 <see cref="BeginTransaction"/>/<see cref="CommitTransaction"/>/<see cref="CancelTransaction"/>
/// 圈定一步操作，快照只在提交/撤销/重做时创建。
/// </summary>
public sealed class DisplayEntitiesSceneSession
{
    private readonly DisplayEntitiesSceneDocument document;
    private readonly Func<IReadOnlyList<DisplayEntitiesNodeSnapshot>> captureNodes;
    private readonly Action<DisplayEntitiesSceneSnapshot> restore;
    private readonly UndoStack<DisplayEntitiesSceneSnapshot> stack = new(UndoStack<DisplayEntitiesSceneSnapshot>.DefaultCapacity);

    private DisplayEntitiesSceneSettings settings;
    private DisplayEntitiesSceneSnapshot savedSnapshot;
    private int restoreDepth;
    private int transactionDepth;
    private bool lastDirty;

    public DisplayEntitiesSceneSession(
        DisplayEntitiesSceneDocument document,
        Func<IReadOnlyList<DisplayEntitiesNodeSnapshot>> captureNodes,
        Action<DisplayEntitiesSceneSnapshot> restore)
    {
        this.document = document ?? throw new ArgumentNullException(nameof(document));
        this.captureNodes = captureNodes ?? (() => Array.Empty<DisplayEntitiesNodeSnapshot>());
        this.restore = restore;
        settings = document.Settings?.Clone() ?? new DisplayEntitiesSceneSettings();
        DisplayEntitiesSceneSnapshot initial = CreateSnapshot();
        stack.Reset(initial);
        savedSnapshot = initial;
        lastDirty = false;
    }

    public DisplayEntitiesSceneDocument Document => document;

    /// <summary>当前设置副本。</summary>
    public DisplayEntitiesSceneSettings Settings => settings?.Clone() ?? new DisplayEntitiesSceneSettings();

    public DisplayEntitiesSceneSnapshot Current => stack.Current;

    public bool IsDirty => !Equals(Current, savedSnapshot);

    public bool IsRestoring => restoreDepth > 0;

    public bool IsInTransaction => transactionDepth > 0;

    public bool CanUndo => !IsInTransaction && stack.CanUndo;

    public bool CanRedo => !IsInTransaction && stack.CanRedo;

    public int UndoCount => stack.UndoCount;

    public int RedoCount => stack.RedoCount;

    /// <summary>任何可能影响界面（撤销可用性、脏标记、预览/检查器）的状态变化。</summary>
    public event EventHandler Changed;

    public event EventHandler DirtyChanged;

    /// <summary>撤销/重做/取消事务后已回填节点树，界面据此恢复选中与预览。</summary>
    public event EventHandler Restored;

    /// <summary>节点属性变化或会话内离散编辑后通知；事务内只记待提交，不入栈。</summary>
    public void NotifyEdited()
    {
        if (IsRestoring || transactionDepth > 0)
        {
            return;
        }
        DisplayEntitiesSceneSnapshot snapshot = CreateSnapshot();
        if (stack.Apply(snapshot))
        {
            RaiseChanged();
        }
    }

    public IDisposable Restoring()
    {
        restoreDepth++;
        return new RestoringScope(this);
    }

    public void BeginTransaction(string label)
    {
        if (IsRestoring)
        {
            return;
        }
        if (transactionDepth == 0)
        {
            stack.Begin();
        }
        transactionDepth++;
    }

    /// <summary>提交事务：由当前节点树捕获快照并压入一步撤销；无变化不产生撤销步。</summary>
    public bool CommitTransaction()
    {
        if (transactionDepth <= 0)
        {
            return false;
        }
        transactionDepth--;
        if (transactionDepth > 0)
        {
            return false;
        }
        DisplayEntitiesSceneSnapshot final = CreateSnapshot();
        bool applied = stack.Apply(final);
        bool committed = stack.Commit();
        if (applied || committed)
        {
            RaiseChanged();
            return true;
        }
        return false;
    }

    /// <summary>取消事务：回填起点快照并保持撤销历史与重做分支。</summary>
    public void CancelTransaction()
    {
        if (transactionDepth <= 0)
        {
            return;
        }
        transactionDepth--;
        if (transactionDepth > 0)
        {
            return;
        }
        DisplayEntitiesSceneSnapshot start = stack.Current;
        RestoreSnapshot(start);
        stack.Cancel();
        RaiseChanged();
        Restored?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>便捷的离散步：未处于事务时自动圈一个事务并在结束后提交。</summary>
    public void RecordDiscreteEdit(string label, Action mutate)
    {
        if (mutate is null)
        {
            return;
        }
        if (transactionDepth > 0)
        {
            mutate();
            return;
        }
        BeginTransaction(label);
        try
        {
            mutate();
        }
        catch
        {
            CancelTransaction();
            throw;
        }
        CommitTransaction();
    }

    public bool Undo()
    {
        if (transactionDepth > 0 || IsRestoring || !stack.Undo())
        {
            return false;
        }
        RestoreSnapshot(stack.Current);
        RaiseChanged();
        Restored?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Redo()
    {
        if (transactionDepth > 0 || IsRestoring || !stack.Redo())
        {
            return false;
        }
        RestoreSnapshot(stack.Current);
        RaiseChanged();
        Restored?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>把快照设置与节点树回填到界面：设置副本、Restoring 保护层内调用 restore，调用方再触发 Changed/Restored。</summary>
    private void RestoreSnapshot(DisplayEntitiesSceneSnapshot snapshot)
    {
        settings = snapshot.Settings.Clone();
        using (Restoring())
        {
            restore?.Invoke(snapshot);
        }
    }

    /// <summary>修改场景根元数据（uid/父场景/依赖项）并作为一步离散编辑提交。</summary>
    public void RecordSettingsEdit(string label, Action<DisplayEntitiesSceneSettings> mutate)
    {
        if (mutate is null)
        {
            return;
        }
        RecordDiscreteEdit(label, () => mutate(settings));
    }

    /// <summary>保存当前快照到文档；失败时抛出异常且不清脏（磁盘不改）。</summary>
    public void Save()
    {
        if (transactionDepth > 0)
        {
            throw new InvalidOperationException("正在编辑中，暂时不能保存场景");
        }
        if (IsRestoring)
        {
            throw new InvalidOperationException("正在恢复场景，暂时不能保存场景");
        }
        DisplayEntitiesSceneSnapshot snapshot = CreateSnapshot();
        if (!Equals(snapshot, Current))
        {
            if (stack.Apply(snapshot))
            {
                RaiseChanged();
            }
        }
        DisplayEntitiesSceneSnapshot current = stack.Current;
        document.Save(current.Settings, current.Nodes);
        settings = current.Settings.Clone();
        savedSnapshot = current;
        RaiseDirtyIfChanged();
    }

    /// <summary>保存成功后由外部或保存流程调用，把当前状态标为已保存。</summary>
    public void MarkSaved()
    {
        savedSnapshot = stack.Current;
        RaiseDirtyIfChanged();
    }

    private DisplayEntitiesSceneSnapshot CreateSnapshot()
    {
        IReadOnlyList<DisplayEntitiesNodeSnapshot> nodes = captureNodes() ?? Array.Empty<DisplayEntitiesNodeSnapshot>();
        return new DisplayEntitiesSceneSnapshot(settings, nodes);
    }

    private void RaiseChanged()
    {
        Changed?.Invoke(this, EventArgs.Empty);
        RaiseDirtyIfChanged();
    }

    private void RaiseDirtyIfChanged()
    {
        bool dirty = IsDirty;
        if (dirty == lastDirty)
        {
            return;
        }
        lastDirty = dirty;
        DirtyChanged?.Invoke(this, EventArgs.Empty);
    }

    private void CloseRestoring()
    {
        if (restoreDepth > 0)
        {
            restoreDepth--;
        }
    }

    private sealed class RestoringScope : IDisposable
    {
        private DisplayEntitiesSceneSession owner;

        public RestoringScope(DisplayEntitiesSceneSession owner)
        {
            this.owner = owner;
        }

        public void Dispose()
        {
            DisplayEntitiesSceneSession target = owner;
            if (target is null)
            {
                return;
            }
            owner = null;
            target.CloseRestoring();
        }
    }
}
