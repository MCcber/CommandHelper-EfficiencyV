using System;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.FileTree;

/// <summary>文件树逻辑选中节点历史：路径列表、当前位置、连续去重与容量截断，不依赖视图控件。</summary>
public sealed class DisplayEntitiesSelectionHistory
{
    private readonly List<string> entries = [];
    private readonly int capacity;

    public DisplayEntitiesSelectionHistory(int capacity = 50)
    {
        this.capacity = capacity > 0 ? capacity : 50;
    }

    public int Index { get; private set; } = -1;

    public int Count => entries.Count;

    public bool CanGoBack => Index > 0;

    public bool CanGoForward => Index >= 0 && Index < entries.Count - 1;

    public string Current => Index >= 0 && Index < entries.Count ? entries[Index] : null;

    public event EventHandler Changed;

    public bool Push(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }
        if (Index >= 0 && Index < entries.Count && string.Equals(entries[Index], path, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        if (Index < entries.Count - 1)
        {
            entries.RemoveRange(Index + 1, entries.Count - Index - 1);
        }
        entries.Add(path);
        if (entries.Count > capacity)
        {
            entries.RemoveAt(0);
        }
        Index = entries.Count - 1;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool TryBack(out string path)
    {
        path = null;
        if (!CanGoBack)
        {
            return false;
        }
        Index--;
        path = entries[Index];
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool TryForward(out string path)
    {
        path = null;
        if (!CanGoForward)
        {
            return false;
        }
        Index++;
        path = entries[Index];
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void Reset()
    {
        if (entries.Count == 0 && Index == -1)
        {
            return;
        }
        entries.Clear();
        Index = -1;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
