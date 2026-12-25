using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Utility.Common;
using System.Collections.Generic;
using System.Windows.Input;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;

/// <summary>文件右键菜单条目描述：由构建器按处理器能力生成，由视图层 presenter 渲染为 VectorTextMenuItem。</summary>
public sealed class DisplayEntitiesFileMenuItem
{
    public bool IsSeparator { get; init; }

    public string Header { get; init; } = string.Empty;

    public string IconResourceKey { get; init; } = string.Empty;

    public ICommand Command { get; init; }

    public object CommandParameter { get; init; }

    public bool IsEnabled { get; init; } = true;

    public IReadOnlyList<DisplayEntitiesFileMenuItem> Children { get; init; } = [];

    public static DisplayEntitiesFileMenuItem Separator() => new() { IsSeparator = true };
}

/// <summary>文件菜单命令集合：由 Explorer 以薄转发命令注入，菜单 Builder 不直接依赖 Explorer。</summary>
public sealed class DisplayEntitiesFileMenuCommands
{
    public ICommand OpenScene { get; init; }
    public ICommand RunScene { get; init; }
    public ICommand CreateInheritedScene { get; init; }
    public ICommand SetAsMainScene { get; init; }
    public ICommand Instantiate { get; init; }
    public ICommand EditDependencies { get; init; }
    public ICommand ViewOwners { get; init; }
    public ICommand CreateScene { get; init; }
    public ICommand CreateFolder { get; init; }
    public ICommand CreateScript { get; init; }
    public ICommand CreateResource { get; init; }
    public ICommand CreateTextFile { get; init; }
    public ICommand AddExistingScenes { get; init; }
    public ICommand PickBlockGroup { get; init; }
    public ICommand PickItemGroup { get; init; }
    public ICommand CopyPath { get; init; }
    public ICommand CopyAbsolutePath { get; init; }
    public ICommand CopyUid { get; init; }
    public ICommand Rename { get; init; }
    public ICommand CopyAs { get; init; }
    public ICommand MoveOrCopy { get; init; }
    public ICommand Delete { get; init; }
    public ICommand ToggleFavorite { get; init; }
    public ICommand OpenTerminal { get; init; }
    public ICommand OpenExternal { get; init; }
    public ICommand ShowInExplorer { get; init; }
}

/// <summary>按文件种类处理器提供的 capabilities 生成右键菜单描述，替代 FileTree 上的显隐布尔标志。</summary>
public sealed class DisplayEntitiesFileContextMenuBuilder
{
    public IReadOnlyList<DisplayEntitiesFileMenuItem> BuildForNode(
        DisplayEntitiesFileNode node,
        DisplayEntitiesFileKindHandler handler,
        DisplayEntitiesFileMenuCommands commands,
        bool hasSolution)
    {
        DisplayEntitiesFileNodeCapabilities caps = handler?.GetCapabilities(node, hasSolution) ?? new DisplayEntitiesFileNodeCapabilities();
        List<DisplayEntitiesFileMenuItem> items = [];
        if (caps.IsScene)
        {
            items.Add(Item("Ui.DisplayEntities.Files.OpenScene", "打开场景", "MenuIconDocumentGeometry", commands?.OpenScene, caps.CanOpenScene));
            items.Add(Item("Ui.DisplayEntities.Files.RunScene", "运行场景", "MenuIconRunGeometry", commands?.RunScene, caps.CanRunScene));
            items.Add(Item("Ui.DisplayEntities.Files.NewInheritedScene", "新建继承场景", "MenuIconInheritGeometry", commands?.CreateInheritedScene, caps.CanCreateInheritedScene));
            items.Add(Item("Ui.DisplayEntities.Files.SetAsMainScene", "设置为主场景", "MenuIconRootGeometry", commands?.SetAsMainScene, caps.CanSetMainScene));
            items.Add(Item("Ui.DisplayEntities.Files.Instantiate", "实例化", "MenuIconInstantiateGeometry", commands?.Instantiate, caps.CanInstantiate));
            items.Add(Item("Ui.DisplayEntities.Files.EditDependencies", "编辑依赖项...", "MenuIconLinkGeometry", commands?.EditDependencies, caps.CanEditDependencies));
            items.Add(Item("Ui.DisplayEntities.Files.ViewOwners", "查看所有者...", "MenuIconOwnersGeometry", commands?.ViewOwners, caps.CanViewOwners));
            items.Add(DisplayEntitiesFileMenuItem.Separator());
        }
        if (caps.CanNewSubmenu)
        {
            List<DisplayEntitiesFileMenuItem> children =
            [
                Item("Ui.DisplayEntities.Files.NewScene", "新建场景...", "MenuIconAddGeometry", commands?.CreateScene, hasSolution),
                Item("Ui.DisplayEntities.Files.NewFolder", "新建文件夹...", "MenuIconFolderGeometry", commands?.CreateFolder, hasSolution),
                Item("Ui.DisplayEntities.Files.NewScript", "新建脚本...", "MenuIconScriptGeometry", commands?.CreateScript, hasSolution),
                Item("Ui.DisplayEntities.Files.NewResource", "新建资源...", "DisplayEntityJsonResourceIcon", commands?.CreateResource, hasSolution),
                Item("Ui.DisplayEntities.Files.NewTextFile", "新建文本文件...", "DisplayEntityTextFileIcon", commands?.CreateTextFile, hasSolution),
                Item(string.Empty, "添加现有场景", "MenuIconAddGeometry", commands?.AddExistingScenes, hasSolution),
            ];
            if (commands?.PickBlockGroup is not null)
            {
                children.Add(Item(string.Empty, "方块展示实体组…", string.Empty, commands.PickBlockGroup, hasSolution, "block-group"));
            }
            if (commands?.PickItemGroup is not null)
            {
                children.Add(Item(string.Empty, "物品展示实体组…", string.Empty, commands.PickItemGroup, hasSolution, "item-group"));
            }
            items.Add(new DisplayEntitiesFileMenuItem
            {
                Header = LocalizedMessageFacade.Format("Ui.DisplayEntities.Files.NewSubmenu", "新建"),
                IconResourceKey = "MenuIconAddGeometry",
                IsEnabled = true,
                Children = children,
            });
        }
        if (caps.CanCopyPath)
        {
            items.Add(Item("Ui.DisplayEntities.Files.CopyPath", "复制路径", "MenuIconNodePathGeometry", commands?.CopyPath, caps.CanCopyPath));
        }
        if (caps.CanCopyAbsolutePath)
        {
            items.Add(Item("Ui.DisplayEntities.Files.CopyAbsolutePath", "复制绝对路径", "MenuIconNodePathGeometry", commands?.CopyAbsolutePath, caps.CanCopyAbsolutePath));
        }
        if (caps.CanCopyUid)
        {
            items.Add(Item("Ui.DisplayEntities.Files.CopyUid", "复制UID", "MenuIconUidGeometry", commands?.CopyUid, caps.CanCopyUid));
        }
        if (caps.CanRename)
        {
            items.Add(Item("Ui.DisplayEntities.Files.Rename", "重命名...", "MenuIconRenameGeometry", commands?.Rename, caps.CanRename));
        }
        if (caps.CanCopyAs)
        {
            items.Add(Item("Ui.DisplayEntities.Files.CopyAs", "复制为...", "MenuIconDuplicateGeometry", commands?.CopyAs, caps.CanCopyAs));
        }
        if (caps.CanMoveOrCopy)
        {
            items.Add(Item("Ui.DisplayEntities.Files.MoveOrCopyTo", "移动/复制到...", "MenuIconInstantiateGeometry", commands?.MoveOrCopy, caps.CanMoveOrCopy));
        }
        if (caps.CanDelete)
        {
            items.Add(Item("Ui.DisplayEntities.Files.Delete", "删除", "MenuIconDeleteGeometry", commands?.Delete, caps.CanDelete));
        }
        if (caps.CanFavorite)
        {
            items.Add(Item("Ui.DisplayEntities.Files.AddFavorite", "添加到收藏", "DisplayEntityFavoriteIcon", commands?.ToggleFavorite, caps.CanFavorite));
        }
        if (caps.CanOpenTerminal)
        {
            items.Add(Item("Ui.DisplayEntities.Files.OpenTerminalFolder", "在终端中打开文件夹", "MenuIconExternalGeometry", commands?.OpenTerminal, caps.CanOpenTerminal));
        }
        if (caps.CanOpenExternal)
        {
            items.Add(Item("Ui.DisplayEntities.Files.OpenInExternalApp", "在外部程序中打开", "MenuIconExternalGeometry", commands?.OpenExternal, caps.CanOpenExternal));
        }
        if (caps.CanShowExplorer)
        {
            items.Add(Item("Ui.DisplayEntities.Files.ShowInExplorer", "Show in File Explorer", "MenuIconExplorerGeometry", commands?.ShowInExplorer, caps.CanShowExplorer));
        }
        return items;
    }

    private static DisplayEntitiesFileMenuItem Item(
        string headerKey,
        string fallback,
        string iconKey,
        ICommand command,
        bool isEnabled,
        object parameter = null)
    {
        string header = string.IsNullOrEmpty(headerKey)
            ? fallback
            : LocalizedMessageFacade.Format(headerKey, fallback);
        return new DisplayEntitiesFileMenuItem
        {
            Header = header,
            IconResourceKey = iconKey ?? string.Empty,
            Command = command,
            CommandParameter = parameter,
            IsEnabled = isEnabled,
        };
    }
}
