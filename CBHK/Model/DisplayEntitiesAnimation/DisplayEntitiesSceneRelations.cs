using System;
using System.Collections.Generic;
using System.IO;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>一条场景引用所有者：引用方场景的相对路径与关系（继承/依赖）。</summary>
public sealed class DisplayEntitiesSceneOwner
{
    public string SceneRelativePath { get; init; } = string.Empty;

    public string Relation { get; init; } = string.Empty;
}

/// <summary>场景引用图服务契约：判断引用可达性、查找所有者、解析相对路径。</summary>
public interface IDisplayEntitiesSceneDependencyGraph
{
    bool ReferencesScene(string fromSceneFullPath, string targetSceneFullPath, IReadOnlyCollection<string> extraDependenciesFrom, string fromSceneDirectory);

    IReadOnlyList<DisplayEntitiesSceneOwner> FindOwners(string solutionDirectory, IEnumerable<string> sceneRelativePaths, string targetSceneFullPath);

    string ResolveRelative(string baseDirectory, string relativePath);
}

/// <summary>场景间引用关系（父场景/依赖项）查询服务：用于实例化防环与查看所有者。</summary>
public sealed class DisplayEntitiesSceneDependencyGraph : IDisplayEntitiesSceneDependencyGraph
{
    private readonly Services.IDisplayEntitiesSceneDocumentRepository repository;

    public DisplayEntitiesSceneDependencyGraph(Services.IDisplayEntitiesSceneDocumentRepository repository = null)
    {
        this.repository = repository ?? new Services.DisplayEntitiesSceneDocumentRepository();
    }

    public bool ReferencesScene(string fromSceneFullPath, string targetSceneFullPath, IReadOnlyCollection<string> extraDependenciesFrom, string fromSceneDirectory)
    {
        string target = DisplayEntitiesPathUtility.Normalize(targetSceneFullPath);
        string start = DisplayEntitiesPathUtility.Normalize(fromSceneFullPath);
        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase);
        Queue<string> queue = new();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            string current = queue.Dequeue();
            if (!visited.Add(current))
            {
                continue;
            }
            if (DisplayEntitiesPathUtility.IsSamePath(current, start) && extraDependenciesFrom is not null)
            {
                foreach (string dependency in extraDependenciesFrom)
                {
                    string resolved = ResolveRelative(fromSceneDirectory ?? Path.GetDirectoryName(current), dependency);
                    if (string.IsNullOrEmpty(resolved))
                    {
                        continue;
                    }
                    if (DisplayEntitiesPathUtility.IsSamePath(resolved, target))
                    {
                        return true;
                    }
                    queue.Enqueue(resolved);
                }
            }
            DisplayEntitiesSceneSettings settings = TryReadSettings(current);
            List<string> references = [];
            if (settings is not null)
            {
                if (!string.IsNullOrWhiteSpace(settings.ParentScene))
                {
                    references.Add(settings.ParentScene);
                }
                references.AddRange(settings.Dependencies);
            }
            string directory = Path.GetDirectoryName(current);
            foreach (string reference in references)
            {
                string resolved = ResolveRelative(directory, reference);
                if (string.IsNullOrEmpty(resolved))
                {
                    continue;
                }
                if (DisplayEntitiesPathUtility.IsSamePath(resolved, target))
                {
                    return true;
                }
                queue.Enqueue(resolved);
            }
        }
        return false;
    }

    public IReadOnlyList<DisplayEntitiesSceneOwner> FindOwners(string solutionDirectory, IEnumerable<string> sceneRelativePaths, string targetSceneFullPath)
    {
        List<DisplayEntitiesSceneOwner> owners = [];
        string target = DisplayEntitiesPathUtility.Normalize(targetSceneFullPath);
        foreach (string relative in sceneRelativePaths ?? [])
        {
            if (string.IsNullOrWhiteSpace(relative))
            {
                continue;
            }
            string full = DisplayEntitiesPathUtility.Resolve(solutionDirectory, relative);
            if (string.IsNullOrEmpty(full) || DisplayEntitiesPathUtility.IsSamePath(full, target))
            {
                continue;
            }
            DisplayEntitiesSceneSettings settings = TryReadSettings(full);
            if (settings is null)
            {
                continue;
            }
            string directory = Path.GetDirectoryName(full);
            if (!string.IsNullOrWhiteSpace(settings.ParentScene))
            {
                string parentFull = ResolveRelative(directory, settings.ParentScene);
                if (!string.IsNullOrEmpty(parentFull) && DisplayEntitiesPathUtility.IsSamePath(parentFull, target))
                {
                    owners.Add(new DisplayEntitiesSceneOwner { SceneRelativePath = relative, Relation = "继承" });
                    continue;
                }
            }
            bool hasDependency = false;
            foreach (string dependencyPath in settings.Dependencies)
            {
                string depFull = ResolveRelative(directory, dependencyPath);
                if (!string.IsNullOrEmpty(depFull) && DisplayEntitiesPathUtility.IsSamePath(depFull, target))
                {
                    hasDependency = true;
                    break;
                }
            }
            if (hasDependency)
            {
                owners.Add(new DisplayEntitiesSceneOwner { SceneRelativePath = relative, Relation = "依赖" });
            }
        }
        return owners;
    }

    public string ResolveRelative(string baseDirectory, string relativePath)
    {
        return ResolveRelativePath(baseDirectory, relativePath);
    }

    private DisplayEntitiesSceneSettings TryReadSettings(string filePath)
    {
        try
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return null;
            }
            return repository.ReadSettings(filePath);
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static string ResolveRelativePath(string baseDirectory, string relativePath)
    {
        return DisplayEntitiesPathUtility.Resolve(baseDirectory, relativePath);
    }
}

/// <summary>兼容静态入口：内部委托给 DisplayEntitiesSceneDependencyGraph 实例。</summary>
public static class DisplayEntitiesSceneRelations
{
    private static readonly DisplayEntitiesSceneDependencyGraph DefaultGraph = new();

    public static bool ReferencesScene(string fromSceneFullPath, string targetSceneFullPath, IReadOnlyCollection<string> extraDependenciesFrom, string fromSceneDirectory)
    {
        return DefaultGraph.ReferencesScene(fromSceneFullPath, targetSceneFullPath, extraDependenciesFrom, fromSceneDirectory);
    }

    public static List<(string SceneRelativePath, string Relation)> FindOwners(string solutionDirectory, IEnumerable<string> sceneRelativePaths, string targetSceneFullPath)
    {
        List<(string, string)> result = [];
        foreach (DisplayEntitiesSceneOwner owner in DefaultGraph.FindOwners(solutionDirectory, sceneRelativePaths, targetSceneFullPath))
        {
            result.Add((owner.SceneRelativePath, owner.Relation));
        }
        return result;
    }

    public static string ResolveRelative(string baseDirectory, string relativePath)
    {
        return DisplayEntitiesSceneDependencyGraph.ResolveRelativePath(baseDirectory, relativePath);
    }
}
