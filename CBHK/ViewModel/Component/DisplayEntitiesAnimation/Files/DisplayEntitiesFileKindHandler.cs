using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Services;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files.Operations;
using System;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;

public enum DisplayEntitiesFileOperationOutcome
{
    Executed,
    Cancelled,
    Rejected,
}

/// <summary>文件种类处理器操作结果：携带状态文案、目标路径与回滚/清理警告。</summary>
public sealed class DisplayEntitiesFileOperationResult
{
    public DisplayEntitiesFileOperationOutcome Outcome { get; init; }

    public string Path { get; init; } = string.Empty;

    public string Directory { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;

    public string Warning { get; init; } = string.Empty;

    public string Error { get; init; } = string.Empty;

    public bool IsExecuted => Outcome == DisplayEntitiesFileOperationOutcome.Executed;

    public static DisplayEntitiesFileOperationResult Executed(string path = null, string directory = null, string message = null, string warning = null)
    {
        return new DisplayEntitiesFileOperationResult
        {
            Outcome = DisplayEntitiesFileOperationOutcome.Executed,
            Path = path ?? string.Empty,
            Directory = directory ?? string.Empty,
            Message = message ?? string.Empty,
            Warning = warning ?? string.Empty,
        };
    }

    public static DisplayEntitiesFileOperationResult Cancelled() => new() { Outcome = DisplayEntitiesFileOperationOutcome.Cancelled };

    public static DisplayEntitiesFileOperationResult Rejected(string error)
    {
        return new DisplayEntitiesFileOperationResult
        {
            Outcome = DisplayEntitiesFileOperationOutcome.Rejected,
            Error = error ?? string.Empty,
            Message = error ?? string.Empty,
        };
    }
}

/// <summary>文件节点能力描述：由具体 FileKindHandler 多态给出，菜单构建器只消费能力而不做类型 switch。</summary>
public sealed record DisplayEntitiesFileNodeCapabilities
{
    public bool IsScene { get; init; }
    public bool IsFolder { get; init; }
    public bool IsPlainFile { get; init; }
    public bool CanOpenScene { get; init; }
    public bool CanRunScene { get; init; }
    public bool CanCreateInheritedScene { get; init; }
    public bool CanSetMainScene { get; init; }
    public bool CanInstantiate { get; init; }
    public bool CanEditDependencies { get; init; }
    public bool CanViewOwners { get; init; }
    public bool CanNewSubmenu { get; init; }
    public bool CanCopyPath { get; init; }
    public bool CanCopyAbsolutePath { get; init; }
    public bool CanCopyUid { get; init; }
    public bool CanRename { get; init; }
    public bool CanCopyAs { get; init; }
    public bool CanMoveOrCopy { get; init; }
    public bool CanDelete { get; init; }
    public bool CanFavorite { get; init; }
    public bool CanOpenTerminal { get; init; }
    public bool CanOpenExternal { get; init; }
    public bool CanShowExplorer { get; init; }
}

/// <summary>文件操作上下文：集中服务、活动解决方案、页签/场景宿主、当前树节点与宿主协调接口。</summary>
public sealed class DisplayEntitiesFileOperationContext
{
    public IDisplayEntitiesDialogService Dialogs { get; init; }
    public IDisplayEntitiesSceneWorkspace SceneWorkspace { get; init; }
    public IDisplayEntitiesSolutionWorkspace SolutionWorkspace { get; init; }
    public DisplayEntitiesSceneInstantiationService InstantiationService { get; init; }
    public IDisplayEntitiesSceneDocumentRepository Repository { get; init; }
    public IDisplayEntitiesSceneMetadataService Metadata { get; init; }
    public IDisplayEntitiesHomeSettingsStore SettingsStore { get; init; }
    public DisplayEntitiesSolution ActiveSolution { get; init; }
    public IDisplayEntitiesSceneTabHost TabHost { get; init; }
    public IDisplayEntitiesSceneTargetHost SceneTarget { get; init; }
    public Action<string> OpenExternal { get; init; }
    public Action<string> Report { get; init; }
    public IDisplayEntitiesFileOperationHost Host { get; init; }
    public DisplayEntitiesFileNode ContextNode { get; init; }
    public string ContextDirectory { get; init; }
    public DisplayEntitiesFileKindRegistry KindRegistry { get; init; }
    public IDisplayEntitiesFileSystemMutationService Mutations { get; init; }
    public IDisplayEntitiesIconProvider Icons { get; init; }
    public string Input { get; init; }
    public IEnumerable<string> Paths { get; init; }

    public void Notify(string message)
    {
        if (!string.IsNullOrEmpty(message))
        {
            Report?.Invoke(message);
        }
    }
}
