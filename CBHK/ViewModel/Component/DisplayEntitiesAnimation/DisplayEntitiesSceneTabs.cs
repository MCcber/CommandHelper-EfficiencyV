using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>按路径复用动画场景页签，并在文件移动、移除或关闭前更新打开的文档（含脏保存询问）。</summary>
public sealed partial class DisplayEntitiesSceneTabs : ObservableObject, IDisplayEntitiesSceneTabHost
{
    private readonly IDisplayEntitiesSceneWorkspace sceneWorkspace;
    private readonly IDisplayEntitiesIconProvider icons;
    private readonly IDisplayEntitiesDialogService dialogs;
    private readonly Action<string> report;
    private readonly Action<DisplayEntitiesSceneTab> activate;

    public ObservableCollection<DisplayEntitiesSceneTab> OpenSceneTabs { get; } = [];

    [ObservableProperty]
    private DisplayEntitiesSceneTab selectedSceneTab;

    public DisplayEntitiesSceneTab SelectedTab => SelectedSceneTab;

    public IReadOnlyList<DisplayEntitiesSceneTab> OpenTabs => OpenSceneTabs;

    public DisplayEntitiesSceneTab FindOpenTab(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return null;
        }
        string full = Path.GetFullPath(filePath);
        foreach (DisplayEntitiesSceneTab existing in OpenSceneTabs)
        {
            if (DisplayEntitiesPathUtility.IsSamePath(existing.FilePath, full))
            {
                return existing;
            }
        }
        return null;
    }

    void IDisplayEntitiesSceneTabHost.OpenScene(string filePath) => OpenSceneFile(filePath);

    void IDisplayEntitiesSceneTabHost.Clear() => Clear();

    void IDisplayEntitiesSceneTabHost.SyncTabsAfterRename(string oldPath, string newPath, bool isDirectory) =>
        SyncTabsAfterRename(oldPath, newPath, isDirectory);

    void IDisplayEntitiesSceneTabHost.CloseUnder(string path) => CloseUnder(path);

    internal DisplayEntitiesSceneTabs(
        IDisplayEntitiesSceneWorkspace sceneWorkspace,
        IDisplayEntitiesIconProvider icons,
        IDisplayEntitiesDialogService dialogs,
        Action<string> report,
        Action<DisplayEntitiesSceneTab> activate)
    {
        this.sceneWorkspace = sceneWorkspace;
        this.icons = icons;
        this.dialogs = dialogs;
        this.report = report;
        this.activate = activate;
    }

    partial void OnSelectedSceneTabChanged(DisplayEntitiesSceneTab value) => activate(value);

    internal void Clear()
    {
        OpenSceneTabs.Clear();
        SelectedSceneTab = null;
    }

    /// <summary>打开 .mcscene 动画场景：重复双击只激活已有页签；解析失败或类型未知时不打开页签并提示错误。</summary>
    public void OpenSceneFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            report("无法打开场景：文件不存在");
            return;
        }
        string fullPath = Path.GetFullPath(filePath);
        foreach (DisplayEntitiesSceneTab existing in OpenSceneTabs)
        {
            if (DisplayEntitiesPathUtility.IsSamePath(existing.FilePath, fullPath))
            {
                SelectedSceneTab = existing;
                report($"已激活场景：{existing.Name}");
                return;
            }
        }
        DisplayEntitiesSceneKind kind = sceneWorkspace.ReadSceneKind(fullPath);
        if (kind == DisplayEntitiesSceneKind.Unknown)
        {
            report("无法打开场景：内容不是有效的 .mcscene 场景文件或类型未知");
            return;
        }
        string name = Path.GetFileNameWithoutExtension(fullPath);
        Geometry icon = icons.Resolve(DisplayEntitiesTypeTable.GetScene(kind).IconResourceKey);
        DisplayEntitiesSceneTab tab;
        try
        {
            DisplayEntitiesSceneDocument document = DisplayEntitiesSceneDocument.Load(fullPath);
            tab = new(fullPath, name, icon, kind, document, report);
        }
        catch (InvalidDataException ex)
        {
            report($"无法打开场景：{ex.Message}");
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report($"无法打开场景：{ex.Message}");
            return;
        }
        tab.CloseCommand = new RelayCommand(() => CloseSceneTab(tab));
        OpenSceneTabs.Add(tab);
        SelectedSceneTab = tab;
        report($"已打开场景：{name}");
    }

    /// <summary>关闭有未保存修改的场景：询问「保存 / 不保存 / 取消」，保存失败或取消不关闭。</summary>
    private bool ConfirmCloseTab(DisplayEntitiesSceneTab tab)
    {
        if (tab is null || !tab.IsDirty)
        {
            return true;
        }
        DisplayEntitiesSaveChangesChoice choice = dialogs.ConfirmSaveChanges("关闭场景", $"场景“{tab.Name}”有未保存的修改，是否保存？");
        if (choice == DisplayEntitiesSaveChangesChoice.Cancel)
        {
            return false;
        }
        if (choice == DisplayEntitiesSaveChangesChoice.Save)
        {
            return tab.Save();
        }
        return true;
    }

    private void CloseSceneTab(DisplayEntitiesSceneTab tab)
    {
        if (tab is null)
        {
            return;
        }
        int index = OpenSceneTabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }
        if (!ConfirmCloseTab(tab))
        {
            report($"已取消关闭场景：{tab.Name}");
            return;
        }
        bool wasSelected = ReferenceEquals(SelectedSceneTab, tab);
        OpenSceneTabs.RemoveAt(index);
        if (wasSelected)
        {
            if (OpenSceneTabs.Count > 0)
            {
                SelectedSceneTab = OpenSceneTabs[Math.Min(index, OpenSceneTabs.Count - 1)];
            }
            else
            {
                SelectedSceneTab = null;
            }
        }
        report($"已关闭场景：{tab.Name}");
    }

    internal void SyncTabsAfterRename(string oldPath, string newPath, bool isDirectory)
    {
        foreach (DisplayEntitiesSceneTab tab in OpenSceneTabs)
        {
            string updatedPath;
            if (isDirectory)
            {
                updatedPath = DisplayEntitiesPathUtility.TryReplacePrefix(tab.FilePath, oldPath, newPath, out string mappedPath) ? mappedPath : null;
            }
            else
            {
                updatedPath = DisplayEntitiesPathUtility.IsSamePath(tab.FilePath, oldPath) ? newPath : null;
            }
            if (updatedPath is null)
            {
                continue;
            }
            tab.UpdateFilePath(updatedPath);
        }
    }

    internal void CloseUnder(string path)
    {
        bool activeRemoved = false;
        for (int index = OpenSceneTabs.Count - 1; index >= 0; index--)
        {
            DisplayEntitiesSceneTab tab = OpenSceneTabs[index];
            if (!DisplayEntitiesPathUtility.IsUnderOrSame(tab.FilePath, path))
            {
                continue;
            }
            if (!ConfirmCloseTab(tab))
            {
                continue;
            }
            if (ReferenceEquals(SelectedSceneTab, tab))
            {
                activeRemoved = true;
            }
            OpenSceneTabs.RemoveAt(index);
        }
        if (activeRemoved)
        {
            SelectedSceneTab = OpenSceneTabs.Count > 0 ? OpenSceneTabs[^1] : null;
        }
    }
}
