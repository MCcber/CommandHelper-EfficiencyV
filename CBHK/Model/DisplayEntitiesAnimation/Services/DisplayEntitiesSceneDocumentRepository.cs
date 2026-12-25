using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

namespace CBHK.Model.DisplayEntitiesAnimation.Services;

/// <summary>场景文档持久化契约：集中 .mcscene 的读取、创建、原子更新设置与引用改写，不依赖 UI。</summary>
public interface IDisplayEntitiesSceneDocumentRepository
{
    DisplayEntitiesSceneDocument Load(string filePath);

    IReadOnlyList<DisplayEntitiesNodeSnapshot> LoadSnapshots(string filePath);

    DisplayEntitiesSceneSettings ReadSettings(string filePath);

    string CreateNew(string filePath, DisplayEntitiesSceneKind kind, DisplayEntitiesSceneSettings settings, IReadOnlyList<DisplayEntitiesNodeSnapshot> nodes);

    void Save(string filePath, DisplayEntitiesSceneSettings settings, IReadOnlyList<DisplayEntitiesNodeSnapshot> nodes);

    bool UpdateSettings(string filePath, Action<DisplayEntitiesSceneSettings> mutate);

    string EnsureUid(string filePath);

    bool RewriteReferencesAfterMove(string sceneFilePath, string oldFullPath, string newFullPath);

    bool RemoveReferencesUnder(string sceneFilePath, string deletedFullPath);
}

/// <summary>场景仓储实现：包装 DisplayEntitiesSceneDocument 的原子读写与只读节点/设置查询。</summary>
public sealed class DisplayEntitiesSceneDocumentRepository : IDisplayEntitiesSceneDocumentRepository
{
    public DisplayEntitiesSceneDocument Load(string filePath) => DisplayEntitiesSceneDocument.Load(filePath);

    public IReadOnlyList<DisplayEntitiesNodeSnapshot> LoadSnapshots(string filePath)
    {
        DisplayEntitiesSceneDocument document = DisplayEntitiesSceneDocument.Load(filePath);
        return DisplayEntitiesNodeSnapshot.FromAll(document.LoadNodes());
    }

    public DisplayEntitiesSceneSettings ReadSettings(string filePath)
    {
        return DisplayEntitiesSceneDocument.Load(filePath).Settings;
    }

    public string CreateNew(
        string filePath,
        DisplayEntitiesSceneKind kind,
        DisplayEntitiesSceneSettings settings,
        IReadOnlyList<DisplayEntitiesNodeSnapshot> nodes)
    {
        return DisplayEntitiesSceneDocument.CreateNew(filePath, kind, settings, nodes);
    }

    public void Save(string filePath, DisplayEntitiesSceneSettings settings, IReadOnlyList<DisplayEntitiesNodeSnapshot> nodes)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("场景文件不存在", filePath);
        }
        DisplayEntitiesSceneDocument document = DisplayEntitiesSceneDocument.Load(filePath);
        document.Save(settings, nodes);
    }

    public bool UpdateSettings(string filePath, Action<DisplayEntitiesSceneSettings> mutate)
    {
        if (mutate is null)
        {
            return false;
        }
        DisplayEntitiesSceneDocument document = DisplayEntitiesSceneDocument.Load(filePath);
        DisplayEntitiesSceneSettings settings = document.Settings;
        mutate(settings);
        document.Save(settings, DisplayEntitiesNodeSnapshot.FromAll(document.LoadNodes()));
        return true;
    }

    public string EnsureUid(string filePath)
    {
        DisplayEntitiesSceneDocument document = DisplayEntitiesSceneDocument.Load(filePath);
        DisplayEntitiesSceneSettings settings = document.Settings;
        string uid = settings.EnsureUid();
        document.Save(settings, DisplayEntitiesNodeSnapshot.FromAll(document.LoadNodes()));
        return uid;
    }

    public bool RewriteReferencesAfterMove(string sceneFilePath, string oldFullPath, string newFullPath)
    {
        DisplayEntitiesSceneDocument document = DisplayEntitiesSceneDocument.Load(sceneFilePath);
        string sceneDirectory = Path.GetDirectoryName(sceneFilePath) ?? string.Empty;
        DisplayEntitiesSceneSettings settings = document.Settings;
        bool settingsChanged = SceneReferenceRewrite.RewriteSettingsReferences(settings, sceneDirectory, oldFullPath, newFullPath);
        ObservableCollection<DisplayEntitiesSceneNodeData> nodes = document.LoadNodes();
        bool scriptsChanged = SceneReferenceRewrite.RewriteNodeScripts(nodes, sceneDirectory, oldFullPath, newFullPath, remove: false);
        if (!settingsChanged && !scriptsChanged)
        {
            return false;
        }
        document.Save(settings, DisplayEntitiesNodeSnapshot.FromAll(nodes));
        return true;
    }

    public bool RemoveReferencesUnder(string sceneFilePath, string deletedFullPath)
    {
        DisplayEntitiesSceneDocument document = DisplayEntitiesSceneDocument.Load(sceneFilePath);
        string sceneDirectory = Path.GetDirectoryName(sceneFilePath) ?? string.Empty;
        DisplayEntitiesSceneSettings settings = document.Settings;
        bool settingsChanged = SceneReferenceRewrite.RemoveSettingsReferences(settings, sceneDirectory, deletedFullPath);
        ObservableCollection<DisplayEntitiesSceneNodeData> nodes = document.LoadNodes();
        bool scriptsChanged = SceneReferenceRewrite.RewriteNodeScripts(nodes, sceneDirectory, deletedFullPath, string.Empty, remove: true);
        if (!settingsChanged && !scriptsChanged)
        {
            return false;
        }
        document.Save(settings, DisplayEntitiesNodeSnapshot.FromAll(nodes));
        return true;
    }
}

/// <summary>场景根元数据与节点脚本相对路径的引用改写算法（供仓储与元数据服务共用）。</summary>
public static class SceneReferenceRewrite
{
    public static bool RewriteSettingsReferences(DisplayEntitiesSceneSettings settings, string sceneDirectory, string oldFullPath, string newFullPath)
    {
        bool changed = false;
        if (!string.IsNullOrWhiteSpace(settings.ParentScene))
        {
            string resolved = DisplayEntitiesSceneRelations.ResolveRelative(sceneDirectory, settings.ParentScene);
            if (!string.IsNullOrEmpty(resolved)
                && DisplayEntitiesPathUtility.TryReplacePrefix(resolved, oldFullPath, newFullPath, out string mapped))
            {
                settings.ParentScene = ToRelative(sceneDirectory, mapped);
                changed = true;
            }
        }
        for (int index = 0; index < settings.Dependencies.Count; index++)
        {
            string resolved = DisplayEntitiesSceneRelations.ResolveRelative(sceneDirectory, settings.Dependencies[index]);
            if (!string.IsNullOrEmpty(resolved)
                && DisplayEntitiesPathUtility.TryReplacePrefix(resolved, oldFullPath, newFullPath, out string mapped))
            {
                settings.Dependencies[index] = ToRelative(sceneDirectory, mapped);
                changed = true;
            }
        }
        return changed;
    }

    public static bool RemoveSettingsReferences(DisplayEntitiesSceneSettings settings, string sceneDirectory, string deletedFullPath)
    {
        bool changed = false;
        if (ReferenceMatches(settings.ParentScene, sceneDirectory, deletedFullPath))
        {
            settings.ParentScene = string.Empty;
            changed = true;
        }
        int before = settings.Dependencies.Count;
        settings.Dependencies.RemoveAll(dependency => ReferenceMatches(dependency, sceneDirectory, deletedFullPath));
        if (before != settings.Dependencies.Count)
        {
            changed = true;
        }
        return changed;
    }

    public static bool ReferenceMatches(string relative, string sceneDirectory, string fullPath)
    {
        if (string.IsNullOrWhiteSpace(relative))
        {
            return false;
        }
        string resolved = DisplayEntitiesSceneRelations.ResolveRelative(sceneDirectory, relative);
        return !string.IsNullOrEmpty(resolved)
            && (DisplayEntitiesPathUtility.IsSamePath(resolved, fullPath) || DisplayEntitiesPathUtility.IsUnderOrSame(resolved, fullPath));
    }

    public static bool RewriteNodeScripts(IEnumerable<DisplayEntitiesSceneNodeData> nodes, string sceneDirectory, string oldFullPath, string newFullPath, bool remove)
    {
        bool changed = false;
        foreach (DisplayEntitiesSceneNodeData node in nodes ?? [])
        {
            if (RewriteScriptList(node.Scripts, sceneDirectory, oldFullPath, newFullPath, remove))
            {
                changed = true;
            }
            if (RewriteNodeScripts(node.Children, sceneDirectory, oldFullPath, newFullPath, remove))
            {
                changed = true;
            }
        }
        return changed;
    }

    public static bool RewriteScriptList(List<string> scripts, string sceneDirectory, string oldFullPath, string newFullPath, bool remove)
    {
        bool changed = false;
        for (int index = scripts.Count - 1; index >= 0; index--)
        {
            string resolved = DisplayEntitiesSceneRelations.ResolveRelative(sceneDirectory, scripts[index]);
            if (string.IsNullOrEmpty(resolved))
            {
                continue;
            }
            if (remove && (DisplayEntitiesPathUtility.IsSamePath(resolved, oldFullPath) || DisplayEntitiesPathUtility.IsUnderOrSame(resolved, oldFullPath)))
            {
                scripts.RemoveAt(index);
                changed = true;
                continue;
            }
            if (!remove && DisplayEntitiesPathUtility.TryReplacePrefix(resolved, oldFullPath, newFullPath, out string mapped))
            {
                scripts[index] = ToRelative(sceneDirectory, mapped);
                changed = true;
            }
        }
        return changed;
    }

    private static string ToRelative(string sceneDirectory, string fullPath)
    {
        return DisplayEntitiesPathUtility.ToRelative(sceneDirectory, fullPath);
    }
}
