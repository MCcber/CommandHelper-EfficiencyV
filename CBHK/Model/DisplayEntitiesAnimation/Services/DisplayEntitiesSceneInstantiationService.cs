using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CBHK.Model.DisplayEntitiesAnimation.Services;

/// <summary>把源场景实例化到当前场景所需的快照与依赖记录。</summary>
public sealed class DisplayEntitiesInstantiationPlan
{
    public string SourceScenePath { get; init; } = string.Empty;

    public IReadOnlyList<DisplayEntitiesNodeSnapshot> Snapshots { get; init; } = Array.Empty<DisplayEntitiesNodeSnapshot>();

    public string DependencyRelative { get; init; } = string.Empty;
}

/// <summary>场景实例化/继承/分支保存的统一服务契约。</summary>
public interface IDisplayEntitiesSceneInstantiationService
{
    DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan> CreateInstantiationPlan(string sourceScenePath, string activeScenePath, string activeSceneDirectory);

    DisplayEntitiesServiceResult<string> CreateEmptyScene(
        DisplayEntitiesSceneKind kind,
        string targetDirectory,
        string nameInput,
        DisplayEntitiesSolution solution,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace);

    DisplayEntitiesServiceResult<string> CreateInheritedScene(
        string baseScenePath,
        string targetDirectory,
        string nameInput,
        DisplayEntitiesSolution solution,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace);

    DisplayEntitiesServiceResult<string> CreateBranchScene(
        DisplayEntitiesSceneKind kind,
        string targetDirectory,
        string nameInput,
        DisplayEntitiesSceneSettings sourceSettings,
        IReadOnlyList<DisplayEntitiesNodeSnapshot> nodeSnapshots,
        DisplayEntitiesSolution solution,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace);
}

/// <summary>统一实现实例化计划、继承场景与分支场景的快照生成/文件注册，消除调用方重复实现。</summary>
public sealed class DisplayEntitiesSceneInstantiationService : IDisplayEntitiesSceneInstantiationService
{
    private readonly IDisplayEntitiesSceneDocumentRepository repository;
    private readonly IDisplayEntitiesSceneMetadataService metadata;
    private readonly IDisplayEntitiesSceneDependencyGraph graph;

    public DisplayEntitiesSceneInstantiationService(
        IDisplayEntitiesSceneDocumentRepository repository = null,
        IDisplayEntitiesSceneMetadataService metadata = null,
        IDisplayEntitiesSceneDependencyGraph graph = null)
    {
        this.repository = repository ?? new DisplayEntitiesSceneDocumentRepository();
        this.metadata = metadata ?? new DisplayEntitiesSceneMetadataService(this.repository, graph);
        this.graph = graph ?? new DisplayEntitiesSceneDependencyGraph(this.repository);
    }

    public DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan> CreateInstantiationPlan(
        string sourceScenePath,
        string activeScenePath,
        string activeSceneDirectory)
    {
        if (string.IsNullOrWhiteSpace(sourceScenePath) || string.IsNullOrWhiteSpace(activeScenePath))
        {
            return DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan>.Fail("实例化失败：缺少场景路径");
        }
        string sourceFull = Path.GetFullPath(sourceScenePath);
        string activeFull = Path.GetFullPath(activeScenePath);
        if (DisplayEntitiesPathUtility.IsSamePath(sourceFull, activeFull))
        {
            return DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan>.Fail("实例化失败：不能把场景实例化到自身");
        }
        if (!File.Exists(sourceFull))
        {
            return DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan>.Fail("实例化失败：场景文件不存在");
        }
        if (graph.ReferencesScene(sourceFull, activeFull, null, Path.GetDirectoryName(sourceFull)))
        {
            return DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan>.Fail("实例化失败：会形成场景依赖环");
        }
        IReadOnlyList<DisplayEntitiesNodeSnapshot> snapshots;
        try
        {
            DisplayEntitiesSceneDocument document = repository.Load(sourceFull);
            snapshots = DisplayEntitiesNodeSnapshot.FromDataList(document.LoadNodes(), regenerateIds: true);
        }
        catch (Exception ex)
        {
            return DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan>.Fail($"实例化失败：{ex.Message}");
        }
        if (snapshots.Count == 0)
        {
            return DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan>.Fail("实例化失败：目标场景没有节点");
        }
        string directory = string.IsNullOrWhiteSpace(activeSceneDirectory)
            ? Path.GetDirectoryName(activeFull) ?? string.Empty
            : activeSceneDirectory;
        string dependencyRelative = DisplayEntitiesPathUtility.ToRelative(directory, sourceFull);
        return DisplayEntitiesServiceResult<DisplayEntitiesInstantiationPlan>.Ok(new DisplayEntitiesInstantiationPlan
        {
            SourceScenePath = sourceFull,
            Snapshots = snapshots,
            DependencyRelative = dependencyRelative,
        });
    }

    public DisplayEntitiesServiceResult<string> CreateEmptyScene(
        DisplayEntitiesSceneKind kind,
        string targetDirectory,
        string nameInput,
        DisplayEntitiesSolution solution,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace)
    {
        return CreateSceneCore(kind, targetDirectory, nameInput, new DisplayEntitiesSceneSettings(), [], solution, solutionWorkspace, "新建场景", reserveUnique: false);
    }

    public DisplayEntitiesServiceResult<string> CreateInheritedScene(
        string baseScenePath,
        string targetDirectory,
        string nameInput,
        DisplayEntitiesSolution solution,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace)
    {
        if (string.IsNullOrWhiteSpace(baseScenePath) || !File.Exists(baseScenePath))
        {
            return DisplayEntitiesServiceResult<string>.Fail("新建继承场景失败：基础场景文件不存在");
        }
        DisplayEntitiesSceneDocument baseDocument;
        IReadOnlyList<DisplayEntitiesNodeSnapshot> snapshots;
        try
        {
            baseDocument = repository.Load(baseScenePath);
            snapshots = DisplayEntitiesNodeSnapshot.FromDataList(baseDocument.LoadNodes(), regenerateIds: true);
        }
        catch (Exception ex)
        {
            return DisplayEntitiesServiceResult<string>.Fail($"新建继承场景失败：{ex.Message}");
        }
        DisplayEntitiesSceneSettings baseSettings = baseDocument.Settings;
        string baseFull = Path.GetFullPath(baseScenePath);
        string targetFull = string.IsNullOrWhiteSpace(targetDirectory) ? string.Empty : Path.GetFullPath(targetDirectory);
        string parentRelative;
        try
        {
            parentRelative = string.IsNullOrEmpty(targetFull)
                ? Path.GetFileName(baseFull)
                : DisplayEntitiesPathUtility.ToRelative(targetFull, baseFull);
        }
        catch (Exception)
        {
            parentRelative = Path.GetFileName(baseFull);
        }
        DisplayEntitiesSceneSettings settings = new()
        {
            Duration = baseSettings.Duration,
            Loop = baseSettings.Loop,
            TargetVersion = baseSettings.TargetVersion,
            ParentScene = parentRelative,
        };
        settings.EnsureUid();
        return CreateSceneCore(baseDocument.Kind, targetDirectory, nameInput, settings, snapshots, solution, solutionWorkspace, "新建继承场景", reserveUnique: false);
    }

    public DisplayEntitiesServiceResult<string> CreateBranchScene(
        DisplayEntitiesSceneKind kind,
        string targetDirectory,
        string nameInput,
        DisplayEntitiesSceneSettings sourceSettings,
        IReadOnlyList<DisplayEntitiesNodeSnapshot> nodeSnapshots,
        DisplayEntitiesSolution solution,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace)
    {
        DisplayEntitiesSceneSettings branchSettings = new()
        {
            Duration = sourceSettings?.Duration ?? DisplayEntitiesSceneSettings.DefaultDuration,
            Loop = sourceSettings?.Loop ?? false,
            TargetVersion = sourceSettings?.TargetVersion ?? DisplayEntitiesSceneSettings.DefaultTargetVersion,
        };
        branchSettings.EnsureUid();
        return CreateSceneCore(kind, targetDirectory, nameInput, branchSettings, nodeSnapshots, solution, solutionWorkspace, "保存分支场景", reserveUnique: true);
    }

    private DisplayEntitiesServiceResult<string> CreateSceneCore(
        DisplayEntitiesSceneKind kind,
        string targetDirectory,
        string nameInput,
        DisplayEntitiesSceneSettings settings,
        IReadOnlyList<DisplayEntitiesNodeSnapshot> snapshots,
        DisplayEntitiesSolution solution,
        IDisplayEntitiesSolutionWorkspace solutionWorkspace,
        string label,
        bool reserveUnique)
    {
        if (solution is null || solutionWorkspace is null)
        {
            return DisplayEntitiesServiceResult<string>.Fail($"{label}失败：请先打开解决方案");
        }
        if (kind == DisplayEntitiesSceneKind.Unknown)
        {
            return DisplayEntitiesServiceResult<string>.Fail($"{label}失败：场景类型未知");
        }
        string fileName = DisplayEntitiesFileExtensions.NormalizeFileName(DisplayEntitiesFileKind.Scene, nameInput);
        if (string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(fileName)))
        {
            return DisplayEntitiesServiceResult<string>.Fail($"{label}失败：场景名称不能为空");
        }
        string nameError = DisplayEntitiesFileNaming.ValidateFileName(fileName);
        if (nameError is not null)
        {
            return DisplayEntitiesServiceResult<string>.Fail($"{label}失败：{nameError}");
        }
        string directory = string.IsNullOrWhiteSpace(targetDirectory) ? solution.DirectoryPath : targetDirectory;
        string targetPath = Path.Combine(directory, fileName);
        if (reserveUnique)
        {
            targetPath = DisplayEntitiesFileNaming.ResolveUniquePath(directory, fileName);
        }
        else if (File.Exists(targetPath) || Directory.Exists(targetPath))
        {
            return DisplayEntitiesServiceResult<string>.Fail($"{label}失败：已存在同名文件或文件夹");
        }
        DisplayEntitiesFileTransaction transaction = new();
        try
        {
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
            repository.CreateNew(targetPath, kind, settings, snapshots ?? []);
            transaction.TrackCreatedFile(targetPath);
            bool appended = solutionWorkspace.AppendScene(solution, targetPath);
            if (!appended)
            {
                string rollbackError = transaction.Rollback();
                return DisplayEntitiesServiceResult<string>.Fail(
                    $"{label}失败：无法写入解决方案清单" + (string.IsNullOrEmpty(rollbackError) ? string.Empty : $"；回滚失败：{rollbackError}"));
            }
            string warning = transaction.Commit();
            return DisplayEntitiesServiceResult<string>.Ok(targetPath, warning);
        }
        catch (Exception ex)
        {
            string rollbackError = transaction.Rollback();
            return DisplayEntitiesServiceResult<string>.Fail(
                $"{label}失败：{ex.Message}" + (string.IsNullOrEmpty(rollbackError) ? string.Empty : $"；回滚失败：{rollbackError}"));
        }
    }
}
