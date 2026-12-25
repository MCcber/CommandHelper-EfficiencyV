using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;
using System;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files.Operations;

/// <summary>文件操作宿主窄接口：供操作读取/替换活动解决方案、刷新文件树与选中、报告状态，不持有 Explorer 本身。</summary>
public interface IDisplayEntitiesFileOperationHost
{
    DisplayEntitiesSolution ActiveSolution { get; }

    void SetActiveSolution(DisplayEntitiesSolution solution);

    void RefreshFileTree();

    void ExpandFolder(string directory);

    void SelectFileNode(string fullPath);

    void ClearFileSelection();

    void RefreshFavorites();

    void OnSceneFileCreated(string filePath, string directory, bool openTab);

    void Report(string message);
}

/// <summary>文件命令标识常量，供 Explorer 薄转发与菜单命令注入引用。</summary>
public static class DisplayEntitiesFileOperationIds
{
    public const string OpenContextScene = "open-context-scene";
    public const string RunContextScene = "run-context-scene";
    public const string CreateInheritedScene = "create-inherited-scene";
    public const string SetAsMainScene = "set-as-main-scene";
    public const string InstantiateContextScene = "instantiate-context-scene";
    public const string AddExistingScenes = "add-existing-scenes";
    public const string AddExistingScenesDialog = "add-existing-scenes-dialog";
    public const string CreateFolder = "create-folder";
    public const string CreateScene = "create-scene";
    public const string CreateScript = "create-script";
    public const string CreateResource = "create-resource";
    public const string CreateTextFile = "create-text-file";
    public const string ActivateFileNode = "activate-file-node";
    public const string RenameContextNode = "rename-context-node";
    public const string RenameContextNodeTo = "rename-context-node-to";
    public const string CopyContextAs = "copy-context-as";
    public const string MoveOrCopyToContext = "move-or-copy-to-context";
    public const string DeleteContextNode = "delete-context-node";
    public const string OpenContextInTerminal = "open-context-in-terminal";
    public const string OpenContextInExternalApp = "open-context-in-external-app";
    public const string OpenContextInFileExplorer = "open-context-in-file-explorer";
    public const string EditDependencies = "edit-dependencies";
    public const string ViewOwners = "view-owners";
    public const string CopyContextRelativePath = "copy-context-relative-path";
    public const string CopyContextAbsolutePath = "copy-context-absolute-path";
    public const string CopyContextUid = "copy-context-uid";
    public const string ToggleContextFavorite = "toggle-context-favorite";
}

/// <summary>文件操作策略对象：菜单/文件面板动作可以是独立、可替换的命令类。</summary>
public interface IDisplayEntitiesFileOperation
{
    string Id { get; }

    bool CanExecute(DisplayEntitiesFileOperationContext context);

    DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context);
}

/// <summary>文件操作共用基类：集中对上下文服务的空安全读取。</summary>
public abstract class DisplayEntitiesFileOperationBase : IDisplayEntitiesFileOperation
{
    public abstract string Id { get; }

    public virtual bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return context is not null;
    }

    public abstract DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context);

    protected static DisplayEntitiesSolution ActiveSolution(DisplayEntitiesFileOperationContext context)
    {
        return context?.Host?.ActiveSolution ?? context?.ActiveSolution;
    }

    protected static DisplayEntitiesFileNode ContextNode(DisplayEntitiesFileOperationContext context)
    {
        return context?.ContextNode;
    }

    protected static DisplayEntitiesFileKindRegistry Registry(DisplayEntitiesFileOperationContext context)
    {
        return context?.KindRegistry ?? new DisplayEntitiesFileKindRegistry();
    }

    protected static IDisplayEntitiesFileSystemMutationService Mutations(DisplayEntitiesFileOperationContext context)
    {
        return context?.Mutations;
    }

    protected static IDisplayEntitiesFileOperationHost Host(DisplayEntitiesFileOperationContext context)
    {
        return context?.Host;
    }
}

/// <summary>文件操作注册与执行调度器：按 id 查找操作、统一捕获异常并转成结果。</summary>
public sealed class DisplayEntitiesFileOperationDispatcher
{
    private readonly Dictionary<string, IDisplayEntitiesFileOperation> operations = new(StringComparer.Ordinal);

    public DisplayEntitiesFileOperationDispatcher(IEnumerable<IDisplayEntitiesFileOperation> operations = null)
    {
        foreach (IDisplayEntitiesFileOperation operation in operations ?? CreateDefaultOperations())
        {
            if (operation is not null)
            {
                this.operations[operation.Id] = operation;
            }
        }
    }

    public static IEnumerable<IDisplayEntitiesFileOperation> CreateDefaultOperations()
    {
        return
        [
            new DisplayEntitiesOpenContextSceneOperation(),
            new DisplayEntitiesRunContextSceneOperation(),
            new DisplayEntitiesCreateInheritedSceneOperation(),
            new DisplayEntitiesSetAsMainSceneOperation(),
            new DisplayEntitiesInstantiateContextSceneOperation(),
            new DisplayEntitiesAddExistingScenesOperation(),
            new DisplayEntitiesAddExistingScenesDialogOperation(),
            new DisplayEntitiesCreateFileOperation(DisplayEntitiesFileOperationIds.CreateFolder, DisplayEntitiesFileKind.Folder),
            new DisplayEntitiesCreateFileOperation(DisplayEntitiesFileOperationIds.CreateScene, DisplayEntitiesFileKind.Scene),
            new DisplayEntitiesCreateFileOperation(DisplayEntitiesFileOperationIds.CreateScript, DisplayEntitiesFileKind.Script),
            new DisplayEntitiesCreateFileOperation(DisplayEntitiesFileOperationIds.CreateResource, DisplayEntitiesFileKind.ResourceJson),
            new DisplayEntitiesCreateFileOperation(DisplayEntitiesFileOperationIds.CreateTextFile, DisplayEntitiesFileKind.Text),
            new DisplayEntitiesActivateFileNodeOperation(),
            new DisplayEntitiesRenameContextNodeOperation(),
            new DisplayEntitiesRenameContextNodeToOperation(),
            new DisplayEntitiesCopyContextAsOperation(),
            new DisplayEntitiesMoveOrCopyToContextOperation(),
            new DisplayEntitiesDeleteContextNodeOperation(),
            new DisplayEntitiesOpenContextInTerminalOperation(),
            new DisplayEntitiesOpenContextInExternalAppOperation(),
            new DisplayEntitiesOpenContextInFileExplorerOperation(),
            new DisplayEntitiesEditDependenciesOperation(),
            new DisplayEntitiesViewOwnersOperation(),
            new DisplayEntitiesCopyContextRelativePathOperation(),
            new DisplayEntitiesCopyContextAbsolutePathOperation(),
            new DisplayEntitiesCopyContextUidOperation(),
            new DisplayEntitiesToggleContextFavoriteOperation(),
        ];
    }

    public IReadOnlyCollection<IDisplayEntitiesFileOperation> Operations => operations.Values;

    public IDisplayEntitiesFileOperation Find(string id)
    {
        return !string.IsNullOrEmpty(id) && operations.TryGetValue(id, out IDisplayEntitiesFileOperation operation) ? operation : null;
    }

    public bool CanExecute(string id, DisplayEntitiesFileOperationContext context)
    {
        IDisplayEntitiesFileOperation operation = Find(id);
        return operation is not null && context is not null && operation.CanExecute(context);
    }

    public DisplayEntitiesFileOperationResult Execute(string id, DisplayEntitiesFileOperationContext context)
    {
        IDisplayEntitiesFileOperation operation = Find(id);
        if (operation is null || context is null)
        {
            return DisplayEntitiesFileOperationResult.Rejected("文件操作不存在");
        }
        try
        {
            return operation.Execute(context) ?? DisplayEntitiesFileOperationResult.Cancelled();
        }
        catch (Exception ex)
        {
            return DisplayEntitiesFileOperationResult.Rejected($"操作失败：{ex.Message}");
        }
    }
}
