using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>左下文件系统树的节点（文件夹或场景/脚本/资源/文本文件）。</summary>
public partial class DisplayEntitiesFileNode : ObservableObject
{
    public DisplayEntitiesFileNode(
        string name,
        string fullPath,
        bool isDirectory,
        DisplayEntitiesSceneKind sceneKind,
        IDisplayEntitiesIconProvider icons,
        DisplayEntitiesFileKind fileKind = DisplayEntitiesFileKind.Unknown,
        DateTime modifiedTime = default,
        string iconResourceKeyOverride = null)
    {
        Name = name;
        FullPath = fullPath;
        IsDirectory = isDirectory;
        SceneKind = sceneKind;
        FileKind = isDirectory
            ? DisplayEntitiesFileKind.Folder
            : fileKind != DisplayEntitiesFileKind.Unknown
                ? fileKind
                : DisplayEntitiesFileExtensions.ClassifyFileName(name);
        ModifiedTime = modifiedTime;
        string iconKey = iconResourceKeyOverride
            ?? (FileKind == DisplayEntitiesFileKind.Scene && sceneKind != DisplayEntitiesSceneKind.Unknown
                ? DisplayEntitiesTypeTable.GetScene(sceneKind).IconResourceKey
                : DisplayEntitiesFileExtensions.GetIconResourceKey(FileKind));
        Icon = icons.Resolve(iconKey);
    }

    public string Name { get; }

    public string FullPath { get; }

    public bool IsDirectory { get; }

    /// <summary>固定的文件系统根目录（显示为 root，不允许删除/重命名）。</summary>
    public bool IsRoot { get; set; }

    public DisplayEntitiesSceneKind SceneKind { get; }

    /// <summary>节点文件种类：文件夹、场景、脚本、JSON/图像资源、文本或未知。</summary>
    public DisplayEntitiesFileKind FileKind { get; }

    /// <summary>文件最后修改时间（文件夹为创建/默认值）。</summary>
    public DateTime ModifiedTime { get; }

    public Geometry Icon { get; }

    public ObservableCollection<DisplayEntitiesFileNode> Children { get; } = [];

    [ObservableProperty]
    private bool isExpanded;

    [ObservableProperty]
    private bool isSelected;

    /// <summary>是否已加入场景收藏（仅场景文件有意义）。</summary>
    [ObservableProperty]
    private bool isFavorite;

    /// <summary>是否为当前解决方案的主场景（仅场景文件有意义）。</summary>
    [ObservableProperty]
    private bool isMainScene;

    public bool IsScene => !IsDirectory && FileKind == DisplayEntitiesFileKind.Scene;

    public bool IsFolder => IsDirectory;

    public bool IsRegularFile => !IsDirectory;
}
