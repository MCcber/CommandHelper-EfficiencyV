using CBHK.Model.DisplayEntitiesAnimation;
using System;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Commands;

/// <summary>编辑器内节点子树快照剪贴板：供剪切/复制/粘贴/创建副本共享，不直接接触系统剪贴板。</summary>
public interface IDisplayEntitiesNodeClipboard
{
    bool CanPaste { get; }

    IReadOnlyList<DisplayEntitiesNodeSnapshot> Snapshots { get; }

    event EventHandler Changed;

    void Set(IEnumerable<DisplayEntitiesNodeSnapshot> snapshots);

    void Clear();
}

public sealed class DisplayEntitiesNodeClipboard : IDisplayEntitiesNodeClipboard
{
    private readonly List<DisplayEntitiesNodeSnapshot> snapshots = [];

    public bool CanPaste => snapshots.Count > 0;

    public IReadOnlyList<DisplayEntitiesNodeSnapshot> Snapshots => snapshots;

    public event EventHandler Changed;

    public void Set(IEnumerable<DisplayEntitiesNodeSnapshot> snapshots)
    {
        this.snapshots.Clear();
        if (snapshots is not null)
        {
            foreach (DisplayEntitiesNodeSnapshot snapshot in snapshots)
            {
                if (snapshot is not null)
                {
                    this.snapshots.Add(snapshot);
                }
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        if (snapshots.Count == 0)
        {
            return;
        }
        snapshots.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
