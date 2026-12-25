using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Services;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files.Operations;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Input;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>
/// 解决方案文件协调器：维护活动解决方案、文件树刷新/选中、菜单构建与对话框提示；
/// 具体文件动作由 DisplayEntitiesFileOperationDispatcher 分派到 Files/Operations 下的独立操作类，
/// 本类只保留薄转发命令与 IDisplayEntitiesFileOperationHost 宿主实现。
/// </summary>
public sealed partial class DisplayEntitiesSolutionExplorer : ObservableObject, IDisplayEntitiesFileHost, IDisplayEntitiesFileOperationHost
{
    private readonly Action<string> report;
    private readonly IDisplayEntitiesSceneTabHost tabHost;
    private readonly IDisplayEntitiesSolutionWorkspace solutionWorkspace;
    private readonly IDisplayEntitiesSceneWorkspace sceneWorkspace;
    private readonly IDisplayEntitiesIconProvider icons;
    private readonly IDisplayEntitiesDialogService dialogs;
    private readonly IDisplayEntitiesHomeSettingsStore settingsStore;
    private readonly IDisplayEntitiesSceneTargetHost sceneTarget;
    private readonly IDisplayEntitiesSceneDocumentRepository repository;
    private readonly IDisplayEntitiesSceneDependencyGraph graph;
    private readonly IDisplayEntitiesSceneMetadataService metadataService;
    private readonly DisplayEntitiesSceneInstantiationService instantiationService;
    private readonly DisplayEntitiesFileKindRegistry kindRegistry;
    private readonly IDisplayEntitiesFileSystemMutationService mutationService;
    private readonly DisplayEntitiesFileContextMenuBuilder menuBuilder = new();
    private readonly DisplayEntitiesFileOperationDispatcher operationDispatcher = new();

    public DisplayEntitiesFileTree Tree { get; }
    public DisplayEntitiesSolution ActiveSolution { get; private set; }
    public bool HasActiveSolution => ActiveSolution is not null;

    /// <summary>由编辑页视图模型注入预设组选择命令，供文件「新建」子菜单复用。</summary>
    internal ICommand PresetPickGroupCommand { get; set; }

    internal DisplayEntitiesSolutionExplorer(
        IDisplayEntitiesSceneTabHost tabs,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace,
        IDisplayEntitiesSceneWorkspace sceneWorkspace,
        IDisplayEntitiesIconProvider icons,
        IDisplayEntitiesDialogService dialogs,
        IDisplayEntitiesHomeSettingsStore settingsStore,
        IDisplayEntitiesSceneTargetHost sceneTarget,
        Action<string> report)
    {
        tabHost = tabs;
        this.solutionWorkspace = solutionWorkspace;
        this.sceneWorkspace = sceneWorkspace;
        this.icons = icons;
        this.dialogs = dialogs;
        this.settingsStore = settingsStore;
        this.sceneTarget = sceneTarget;
        this.report = report;
        repository = new DisplayEntitiesSceneDocumentRepository();
        graph = new DisplayEntitiesSceneDependencyGraph(repository);
        metadataService = new DisplayEntitiesSceneMetadataService(repository, graph);
        instantiationService = new DisplayEntitiesSceneInstantiationService(repository, metadataService, graph);
        kindRegistry = new DisplayEntitiesFileKindRegistry();
        mutationService = new DisplayEntitiesFileSystemMutationService(kindRegistry);
        Tree = new(sceneWorkspace, icons, report);
        Tree.AttachSettingsStore(settingsStore);
        Tree.AttachKindRegistry(kindRegistry);
    }

    private DisplayEntitiesFileOperationContext BuildFileContext(
        DisplayEntitiesFileNode contextNodeOverride = null,
        string input = null,
        IEnumerable<string> paths = null)
    {
        return new DisplayEntitiesFileOperationContext
        {
            Dialogs = dialogs,
            SceneWorkspace = sceneWorkspace,
            SolutionWorkspace = solutionWorkspace,
            InstantiationService = instantiationService,
            Repository = repository,
            Metadata = metadataService,
            SettingsStore = settingsStore,
            ActiveSolution = ActiveSolution,
            TabHost = tabHost,
            SceneTarget = sceneTarget,
            OpenExternal = OpenFileExternally,
            Report = report,
            Host = this,
            ContextNode = contextNodeOverride ?? Tree.ContextFileNode,
            ContextDirectory = ComputeContextDirectory(contextNodeOverride),
            KindRegistry = kindRegistry,
            Mutations = mutationService,
            Icons = icons,
            Input = input,
            Paths = paths,
        };
    }

    private string ComputeContextDirectory(DisplayEntitiesFileNode node)
    {
        return node switch
        {
            null => ActiveSolution?.DirectoryPath,
            { IsDirectory: true } folder => folder.FullPath,
            { } file => Path.GetDirectoryName(file.FullPath)
        };
    }

    private void ExecuteFileOperation(
        string operationId,
        string input = null,
        IEnumerable<string> paths = null,
        DisplayEntitiesFileNode contextNodeOverride = null)
    {
        DisplayEntitiesFileOperationContext context = BuildFileContext(contextNodeOverride, input, paths);
        DisplayEntitiesFileOperationResult result = operationDispatcher.Execute(operationId, context);
        if (!string.IsNullOrEmpty(result.Message))
        {
            report?.Invoke(result.Message);
        }
    }

    private void OpenFileExternally(string path)
    {
        report?.Invoke(DisplayEntitiesFileOperationSupport.OpenExternalFile(path));
    }

    internal void OpenSolutionFile(string filePath)
    {
        if (!solutionWorkspace.TryLoadSolution(filePath, out DisplayEntitiesSolution solution, out string error))
        {
            ResetSolution();
            report?.Invoke($"无法打开解决方案：{error}");
            return;
        }
        ClearTabs();
        Tree.ContextFileNode = null;
        Tree.SelectedFileNode = null;
        Tree.ResetHistory();
        ActiveSolution = solution;
        NotifySolutionChanged();
        Tree.Refresh(solution);
        report?.Invoke($"已打开解决方案：{solution.Name}");
        OpenMainSceneIfPresent();
    }

    private void ClearTabs()
    {
        tabHost.Clear();
    }

    private void OpenMainSceneIfPresent()
    {
        if (ActiveSolution is null || string.IsNullOrWhiteSpace(ActiveSolution.MainScene))
        {
            return;
        }
        string mainPath = ActiveSolution.ResolveScenePath(ActiveSolution.MainScene);
        if (string.IsNullOrEmpty(mainPath) || !File.Exists(mainPath))
        {
            report?.Invoke($"主场景不存在：{ActiveSolution.MainScene}");
            return;
        }
        tabHost.OpenScene(mainPath);
    }

    private void ResetSolution()
    {
        ClearTabs();
        Tree.ContextFileNode = null;
        Tree.SelectedFileNode = null;
        Tree.ResetHistory();
        ActiveSolution = null;
        NotifySolutionChanged();
        Tree.Refresh(null);
    }

    private void NotifySolutionChanged()
    {
        OnPropertyChanged(nameof(ActiveSolution));
        OnPropertyChanged(nameof(HasActiveSolution));
    }

    #region IDisplayEntitiesFileHost 与操作宿主

    void IDisplayEntitiesFileHost.OnSceneFileCreated(string filePath, string directory, bool openTab)
    {
        OnSceneFileCreated(filePath, directory, openTab);
    }

    public void OnSceneFileCreated(string filePath, string directory, bool openTab)
    {
        if (ActiveSolution is not null)
        {
            Tree.Refresh(ActiveSolution);
        }
        if (openTab)
        {
            tabHost.OpenScene(filePath);
        }
        else
        {
            if (!string.IsNullOrEmpty(directory))
            {
                Tree.ExpandFolderInFileTree(directory);
            }
            SelectNodeByPath(filePath);
        }
    }

    public void RefreshFileTree()
    {
        if (ActiveSolution is not null)
        {
            Tree.Refresh(ActiveSolution);
        }
    }

    public void ExpandFolder(string directory)
    {
        if (!string.IsNullOrEmpty(directory))
        {
            Tree.ExpandFolderInFileTree(directory);
        }
    }

    public void SelectFileNode(string fullPath)
    {
        SelectNodeByPath(fullPath);
    }

    void IDisplayEntitiesFileOperationHost.SetActiveSolution(DisplayEntitiesSolution solution)
    {
        ActiveSolution = solution;
        NotifySolutionChanged();
    }

    void IDisplayEntitiesFileOperationHost.ClearFileSelection()
    {
        Tree.ContextFileNode = null;
        Tree.SelectedFileNode = null;
    }

    void IDisplayEntitiesFileOperationHost.RefreshFavorites()
    {
        Tree.RefreshFavorites();
    }

    void IDisplayEntitiesFileOperationHost.Report(string message)
    {
        report?.Invoke(message);
    }

    #endregion

    #region 菜单构建

    private DisplayEntitiesFileMenuCommands BuildMenuCommands()
    {
        return new DisplayEntitiesFileMenuCommands
        {
            OpenScene = OpenContextSceneCommand,
            RunScene = RunContextSceneCommand,
            CreateInheritedScene = CreateInheritedSceneCommand,
            SetAsMainScene = SetAsMainSceneCommand,
            Instantiate = InstantiateContextSceneCommand,
            EditDependencies = EditDependenciesCommand,
            ViewOwners = ViewOwnersCommand,
            CreateScene = CreateSceneDialogCommand,
            CreateFolder = CreateFolderCommand,
            CreateScript = CreateScriptCommand,
            CreateResource = CreateResourceCommand,
            CreateTextFile = CreateTextFileCommand,
            AddExistingScenes = AddExistingScenesCommand,
            PickBlockGroup = PresetPickGroupCommand,
            PickItemGroup = PresetPickGroupCommand,
            CopyPath = CopyContextRelativePathCommand,
            CopyAbsolutePath = CopyContextAbsolutePathCommand,
            CopyUid = CopyContextUidCommand,
            Rename = RenameContextNodeCommand,
            CopyAs = CopyContextAsCommand,
            MoveOrCopy = MoveOrCopyToContextCommand,
            Delete = DeleteContextNodeCommand,
            ToggleFavorite = ToggleContextFavoriteCommand,
            OpenTerminal = OpenContextInTerminalFolderCommand,
            OpenExternal = OpenContextInExternalAppCommand,
            ShowInExplorer = OpenContextInFileExplorerCommand,
        };
    }

    /// <summary>供视图在右键菜单打开时构建动态菜单条目：按处理器能力多态生成。</summary>
    public IReadOnlyList<DisplayEntitiesFileMenuItem> BuildNodeContextMenu(DisplayEntitiesFileNode node)
    {
        DisplayEntitiesFileKindHandler handler = kindRegistry.ForNode(node);
        return menuBuilder.BuildForNode(node, handler, BuildMenuCommands(), ActiveSolution is not null);
    }

    #endregion

    #region 文件创建与激活

    [RelayCommand]
    private void CreateFolder()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.CreateFolder);
    }

    [RelayCommand]
    private void CreateSceneDialog()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.CreateScene);
    }

    [RelayCommand]
    private void CreateScript()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.CreateScript);
    }

    [RelayCommand]
    private void CreateResource()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.CreateResource);
    }

    [RelayCommand]
    private void CreateTextFile()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.CreateTextFile);
    }

    /// <summary>文件树双击：目录展开折叠、场景打开页签、其它文件外部打开（由处理器多态决定）。</summary>
    [RelayCommand]
    private void ActivateFileNode(DisplayEntitiesFileNode node)
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.ActivateFileNode, contextNodeOverride: node);
    }

    /// <summary>文件树左键/右键选中：同步逻辑选中节点、上下文节点与历史。</summary>
    [RelayCommand]
    private void SetContextFileNode(DisplayEntitiesFileNode node)
    {
        if (node is null)
        {
            Tree.ContextFileNode = null;
            return;
        }
        Tree.SelectFileNode(node, recordHistory: true);
    }

    private void SelectNodeByPath(string fullPath)
    {
        DisplayEntitiesFileNode node = Tree.FindFileNode(fullPath);
        if (node is not null)
        {
            Tree.SelectFileNode(node, recordHistory: false);
        }
    }

    [RelayCommand]
    private void AddExistingScenes()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.AddExistingScenesDialog);
    }

    /// <summary>把外部 .mcscene 场景复制进当前解决方案目录并追加到 scenes 列表（重名时自动编号）。</summary>
    public void AddExistingSceneFiles(IEnumerable<string> filePaths)
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.AddExistingScenes, paths: filePaths);
    }

    #endregion

    #region 场景右键业务

    [RelayCommand]
    private void OpenContextScene()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.OpenContextScene);
    }

    [RelayCommand]
    private void RunContextScene()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.RunContextScene);
    }

    [RelayCommand]
    private void CreateInheritedScene()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.CreateInheritedScene);
    }

    [RelayCommand]
    private void SetAsMainScene()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.SetAsMainScene);
    }

    [RelayCommand]
    private void InstantiateContextScene()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.InstantiateContextScene);
    }

    [RelayCommand]
    private void EditDependencies()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.EditDependencies);
    }

    [RelayCommand]
    private void ViewOwners()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.ViewOwners);
    }

    #endregion

    #region 路径、UID、收藏与外部打开

    [RelayCommand]
    public void CopyContextRelativePath()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.CopyContextRelativePath);
    }

    [RelayCommand]
    public void CopyContextAbsolutePath()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.CopyContextAbsolutePath);
    }

    [RelayCommand]
    public void CopyContextUid()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.CopyContextUid);
    }

    [RelayCommand]
    private void ToggleContextFavorite()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.ToggleContextFavorite);
    }

    [RelayCommand]
    private void OpenContextInExternalApp()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.OpenContextInExternalApp);
    }

    [RelayCommand]
    private void OpenContextInTerminalFolder()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.OpenContextInTerminal);
    }

    [RelayCommand]
    public void OpenContextInTerminal()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.OpenContextInTerminal);
    }

    #endregion

    #region 重命名、复制、移动、删除

    /// <summary>重命名输入的校验：合法返回 null，否则返回错误文字。</summary>
    public string ValidateRenameContextNode(string input)
    {
        return mutationService.ValidateRename(BuildFileContext(), Tree.ContextFileNode, input);
    }

    [RelayCommand]
    private void RenameContextNode()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.RenameContextNode);
    }

    public void RenameContextNodeTo(string input)
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.RenameContextNodeTo, input: input);
    }

    [RelayCommand]
    private void CopyContextAs()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.CopyContextAs);
    }

    [RelayCommand]
    private void MoveOrCopyToContext()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.MoveOrCopyToContext);
    }

    [RelayCommand]
    public void DeleteContextNode()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.DeleteContextNode);
    }

    #endregion

    #region 文件资源管理器

    [RelayCommand]
    public void OpenContextInFileExplorer()
    {
        ExecuteFileOperation(DisplayEntitiesFileOperationIds.OpenContextInFileExplorer);
    }

    #endregion
}
