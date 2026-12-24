using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using System.Windows.Media;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>左下文件系统树的节点（文件夹或 .mcscene 动画场景文件）。</summary>
public partial class DisplayEntitiesFileNode(
    string name,
    string fullPath,
    bool isDirectory,
    DisplayEntitiesSceneKind sceneKind,
    IDisplayEntitiesIconProvider icons) : ObservableObject
{
    public string Name { get; } = name;

    public string FullPath { get; } = fullPath;

    public bool IsDirectory { get; } = isDirectory;

    public DisplayEntitiesSceneKind SceneKind { get; } = sceneKind;

    public Geometry Icon { get; } = isDirectory
        ? icons.Resolve(DisplayEntitiesTypeTable.FolderIconKey)
        : icons.Resolve(DisplayEntitiesTypeTable.GetScene(sceneKind).IconResourceKey);

    public ObservableCollection<DisplayEntitiesFileNode> Children { get; } = [];

    [ObservableProperty]
    private bool isExpanded;

    [ObservableProperty]
    private bool isSelected;
}
