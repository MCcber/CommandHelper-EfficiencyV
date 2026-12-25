using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CBHK.Model.DisplayEntitiesAnimation.Services;

/// <summary>场景元数据服务契约：UID、依赖/父场景校验、所有者查询与运行检查。</summary>
public interface IDisplayEntitiesSceneMetadataService
{
    DisplayEntitiesSceneSettings ReadSettings(string filePath);

    string EnsureUid(string filePath);

    bool WouldCreateDependencyCycle(string currentScenePath, string candidateScenePath);

    bool ValidateDependencies(string currentScenePath, IReadOnlyList<string> dependencyRelativePaths, out string error);

    IReadOnlyList<DisplayEntitiesSceneOwner> FindOwners(string solutionDirectory, IEnumerable<string> sceneRelativePaths, string targetSceneFullPath);

    IReadOnlyList<string> ValidateSceneForRun(string filePath);

    bool UpdateDependencies(string filePath, IReadOnlyList<string> dependencies);

    bool UpdateSettings(string filePath, Action<DisplayEntitiesSceneSettings> mutate);
}

/// <summary>场景元数据服务实现：组合场景仓储与依赖图，集中业务规则。</summary>
public sealed class DisplayEntitiesSceneMetadataService : IDisplayEntitiesSceneMetadataService
{
    private readonly IDisplayEntitiesSceneDocumentRepository repository;
    private readonly IDisplayEntitiesSceneDependencyGraph graph;

    public DisplayEntitiesSceneMetadataService(
        IDisplayEntitiesSceneDocumentRepository repository = null,
        IDisplayEntitiesSceneDependencyGraph graph = null)
    {
        this.repository = repository ?? new DisplayEntitiesSceneDocumentRepository();
        this.graph = graph ?? new DisplayEntitiesSceneDependencyGraph(this.repository);
    }

    public DisplayEntitiesSceneSettings ReadSettings(string filePath) => repository.ReadSettings(filePath);

    public string EnsureUid(string filePath) => repository.EnsureUid(filePath);

    public bool WouldCreateDependencyCycle(string currentScenePath, string candidateScenePath)
    {
        if (string.IsNullOrWhiteSpace(currentScenePath) || string.IsNullOrWhiteSpace(candidateScenePath)
            || !File.Exists(currentScenePath) || !File.Exists(candidateScenePath))
        {
            return false;
        }
        if (DisplayEntitiesPathUtility.IsSamePath(candidateScenePath, currentScenePath))
        {
            return true;
        }
        return graph.ReferencesScene(candidateScenePath, currentScenePath, null, Path.GetDirectoryName(candidateScenePath));
    }

    public bool ValidateDependencies(string currentScenePath, IReadOnlyList<string> dependencyRelativePaths, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(currentScenePath))
        {
            error = "当前场景路径为空";
            return false;
        }
        string directory = Path.GetDirectoryName(currentScenePath) ?? string.Empty;
        foreach (string dependency in dependencyRelativePaths ?? [])
        {
            if (string.IsNullOrWhiteSpace(dependency))
            {
                continue;
            }
            string resolved = DisplayEntitiesSceneRelations.ResolveRelative(directory, dependency);
            if (string.IsNullOrEmpty(resolved) || !File.Exists(resolved))
            {
                error = $"依赖场景不存在：{dependency}";
                return false;
            }
            if (DisplayEntitiesPathUtility.IsSamePath(resolved, currentScenePath))
            {
                error = "场景不能依赖自身";
                return false;
            }
            if (graph.ReferencesScene(resolved, currentScenePath, null, Path.GetDirectoryName(resolved)))
            {
                error = $"依赖关系形成环：{dependency}";
                return false;
            }
        }
        return true;
    }

    public IReadOnlyList<DisplayEntitiesSceneOwner> FindOwners(string solutionDirectory, IEnumerable<string> sceneRelativePaths, string targetSceneFullPath)
    {
        return graph.FindOwners(solutionDirectory, sceneRelativePaths, targetSceneFullPath);
    }

    public IReadOnlyList<string> ValidateSceneForRun(string filePath)
    {
        List<string> issues = [];
        DisplayEntitiesSceneDocument document;
        try
        {
            document = repository.Load(filePath);
            document.LoadNodes();
        }
        catch (Exception ex)
        {
            issues.Add($"无法读取场景：{ex.Message}");
            return issues;
        }
        DisplayEntitiesSceneSettings settings = document.Settings;
        string directory = Path.GetDirectoryName(filePath) ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(settings.ParentScene))
        {
            string parent = DisplayEntitiesSceneRelations.ResolveRelative(directory, settings.ParentScene);
            if (string.IsNullOrEmpty(parent) || !File.Exists(parent))
            {
                issues.Add($"父场景不存在：{settings.ParentScene}");
            }
            else if (graph.ReferencesScene(parent, filePath, null, Path.GetDirectoryName(parent)))
            {
                issues.Add("继承关系形成环");
            }
        }
        foreach (string dependency in settings.Dependencies)
        {
            string depFull = DisplayEntitiesSceneRelations.ResolveRelative(directory, dependency);
            if (string.IsNullOrEmpty(depFull) || !File.Exists(depFull))
            {
                issues.Add($"依赖场景不存在：{dependency}");
                continue;
            }
            if (DisplayEntitiesPathUtility.IsSamePath(depFull, filePath))
            {
                issues.Add($"依赖项指向自身：{dependency}");
                continue;
            }
            if (graph.ReferencesScene(depFull, filePath, null, Path.GetDirectoryName(depFull)))
            {
                issues.Add($"依赖关系形成环：{dependency}");
            }
        }
        return issues;
    }

    public bool UpdateDependencies(string filePath, IReadOnlyList<string> dependencies)
    {
        HashSet<string> selected = new(dependencies ?? [], StringComparer.OrdinalIgnoreCase);
        return repository.UpdateSettings(filePath, settings =>
        {
            settings.Dependencies.Clear();
            settings.Dependencies.AddRange(selected.Where(item => !string.IsNullOrWhiteSpace(item)));
        });
    }

    public bool UpdateSettings(string filePath, Action<DisplayEntitiesSceneSettings> mutate)
    {
        return repository.UpdateSettings(filePath, mutate);
    }
}
