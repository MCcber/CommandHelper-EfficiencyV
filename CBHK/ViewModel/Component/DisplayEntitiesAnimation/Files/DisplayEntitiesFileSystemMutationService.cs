using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;

/// <summary>文件系统变更服务契约：事务性重命名/复制/移动/删除，并维护清单、页签与场景间引用。</summary>
public interface IDisplayEntitiesFileSystemMutationService
{
    string ValidateRename(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode node, string input);

    DisplayEntitiesServiceResult<string> Rename(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode node, string input);

    DisplayEntitiesServiceResult<string> CopyTo(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode source, string targetPath);

    DisplayEntitiesServiceResult<string> MoveTo(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode node, string targetPath);

    DisplayEntitiesServiceResult<string> Delete(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode node);

    DisplayEntitiesServiceResult<string> EnsureSceneUid(DisplayEntitiesFileOperationContext context, string filePath);

    DisplayEntitiesServiceResult ApplySceneSettings(
        DisplayEntitiesFileOperationContext context,
        string filePath,
        string label,
        Action<DisplayEntitiesSceneSettings> mutate);

    void UpdateFavoritePath(DisplayEntitiesFileOperationContext context, string oldPath, string newPath);
}

/// <summary>文件系统变更服务实现：组合文件事务、场景仓储、解决方案清单与页签宿主窄接口。</summary>
public sealed class DisplayEntitiesFileSystemMutationService : IDisplayEntitiesFileSystemMutationService
{
    private readonly DisplayEntitiesFileKindRegistry registry;

    public DisplayEntitiesFileSystemMutationService(DisplayEntitiesFileKindRegistry registry = null)
    {
        this.registry = registry ?? new DisplayEntitiesFileKindRegistry();
    }

    public string ValidateRename(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode node, string input)
    {
        if (node is null)
        {
            return "没有可重命名的节点";
        }
        if (node.IsRoot)
        {
            return "根目录 root 不允许重命名";
        }
        DisplayEntitiesFileKindHandler handler = registry.ForNode(node);
        string name = handler.NormalizeName(node, input);
        string error = handler.ValidateFileName(name);
        if (error is not null)
        {
            return error;
        }
        string parent = Path.GetDirectoryName(node.FullPath);
        string target = Path.Combine(parent ?? string.Empty, name);
        if (DisplayEntitiesPathUtility.IsSamePath(target, node.FullPath))
        {
            return "名称未发生变化";
        }
        if (File.Exists(target) || Directory.Exists(target))
        {
            return "已存在同名文件或文件夹";
        }
        return null;
    }

    public DisplayEntitiesServiceResult<string> Rename(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode node, string input)
    {
        if (node is null)
        {
            return DisplayEntitiesServiceResult<string>.Fail("重命名失败：没有可重命名的节点");
        }
        if (node.IsRoot)
        {
            return DisplayEntitiesServiceResult<string>.Fail("重命名失败：根目录 root 不允许重命名");
        }
        string error = ValidateRename(context, node, input);
        if (error is not null)
        {
            return DisplayEntitiesServiceResult<string>.Fail($"重命名失败：{error}");
        }
        DisplayEntitiesFileKindHandler handler = registry.ForNode(node);
        string name = handler.NormalizeName(node, input);
        string oldPath = node.FullPath;
        string parent = Path.GetDirectoryName(oldPath) ?? string.Empty;
        string newPath = Path.Combine(parent, name);
        return MoveNodeCore(context, oldPath, newPath, parent, node.IsDirectory, "重命名", handler.IsScene);
    }

    public DisplayEntitiesServiceResult<string> CopyTo(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode source, string targetPath)
    {
        if (context?.ActiveSolution is null || source is null)
        {
            return DisplayEntitiesServiceResult<string>.Fail("请先打开解决方案");
        }
        DisplayEntitiesFileTransaction transaction = new();
        try
        {
            List<string> copiedScenes = [];
            if (source.IsDirectory)
            {
                Directory.CreateDirectory(targetPath);
                transaction.TrackCreatedDirectory(targetPath);
                foreach (string sourceFile in Directory.EnumerateFiles(source.FullPath, "*", SearchOption.AllDirectories))
                {
                    string relative = Path.GetRelativePath(source.FullPath, sourceFile);
                    string targetFile = Path.Combine(targetPath, relative);
                    string targetDirectory = Path.GetDirectoryName(targetFile);
                    if (!string.IsNullOrEmpty(targetDirectory))
                    {
                        Directory.CreateDirectory(targetDirectory);
                    }
                    File.Copy(sourceFile, targetFile);
                    transaction.TrackCreatedFile(targetFile);
                    if (IsSceneFilePath(targetFile))
                    {
                        copiedScenes.Add(targetFile);
                    }
                }
            }
            else
            {
                File.Copy(source.FullPath, targetPath);
                transaction.TrackCreatedFile(targetPath);
                if (registry.ForNode(source).IsScene || IsSceneFilePath(targetPath))
                {
                    copiedScenes.Add(targetPath);
                }
            }
            foreach (string sceneFile in copiedScenes)
            {
                DisplayEntitiesFileKindHandler sceneHandler = registry.ForKind(DisplayEntitiesFileExtensions.ClassifyFileName(sceneFile));
                sceneHandler.OnFileCopied(context, sceneFile, false);
                if (!context.SolutionWorkspace.AppendScene(context.ActiveSolution, sceneFile))
                {
                    string rollbackError = transaction.Rollback();
                    return DisplayEntitiesServiceResult<string>.Fail(
                        "复制为失败：无法写入解决方案清单" + (string.IsNullOrEmpty(rollbackError) ? string.Empty : $"；回滚失败：{rollbackError}"));
                }
            }
            string warning = transaction.Commit();
            return DisplayEntitiesServiceResult<string>.Ok(targetPath, warning);
        }
        catch (Exception ex)
        {
            string rollbackError = transaction.Rollback();
            return DisplayEntitiesServiceResult<string>.Fail(
                $"复制为失败：{ex.Message}" + (string.IsNullOrEmpty(rollbackError) ? string.Empty : $"；回滚失败：{rollbackError}"));
        }
    }

    public DisplayEntitiesServiceResult<string> MoveTo(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode node, string targetPath)
    {
        if (context?.ActiveSolution is null || node is null)
        {
            return DisplayEntitiesServiceResult<string>.Fail("请选择节点并打开解决方案");
        }
        string sourcePath = node.FullPath;
        string targetDirectory = Path.GetDirectoryName(targetPath) ?? string.Empty;
        if (File.Exists(targetPath) || Directory.Exists(targetPath))
        {
            return DisplayEntitiesServiceResult<string>.Fail("移动失败：目标位置已存在同名文件或文件夹");
        }
        if (node.IsDirectory
            && (DisplayEntitiesPathUtility.IsSamePath(targetPath, sourcePath) || DisplayEntitiesPathUtility.IsUnderOrSame(targetPath, sourcePath)))
        {
            return DisplayEntitiesServiceResult<string>.Fail("移动失败：不能把文件夹移动到其自身或子目录中");
        }
        return MoveNodeCore(context, sourcePath, targetPath, targetDirectory, node.IsDirectory, "移动", registry.ForNode(node).IsScene);
    }

    /// <summary>重命名/移动共用核心：文件事务移动 → 清单路径重写（失败回滚）→ 同步页签 → 引用/收藏更新。</summary>
    private DisplayEntitiesServiceResult<string> MoveNodeCore(
        DisplayEntitiesFileOperationContext context,
        string sourcePath,
        string targetPath,
        string targetDirectory,
        bool isDirectory,
        string label,
        bool isScene)
    {
        DisplayEntitiesFileTransaction transaction = new();
        try
        {
            if (!string.IsNullOrEmpty(targetDirectory) && !Directory.Exists(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }
            if (isDirectory)
            {
                Directory.Move(sourcePath, targetPath);
            }
            else
            {
                File.Move(sourcePath, targetPath);
            }
            transaction.TrackMovedPath(sourcePath, targetPath);
        }
        catch (Exception ex)
        {
            return DisplayEntitiesServiceResult<string>.Fail($"{label}失败：{ex.Message}");
        }
        if (context?.ActiveSolution is not null)
        {
            try
            {
                context.SolutionWorkspace.RewriteScenePathsAfterMove(context.ActiveSolution, sourcePath, targetPath);
            }
            catch (Exception ex)
            {
                string rollbackError = transaction.Rollback();
                string detail = string.IsNullOrEmpty(rollbackError) ? ex.Message : $"{ex.Message}；回滚失败：{rollbackError}";
                return DisplayEntitiesServiceResult<string>.Fail($"{label}失败：保存解决方案失败：{detail}");
            }
        }
        string warning = transaction.Commit();
        context?.TabHost?.SyncTabsAfterRename(sourcePath, targetPath, isDirectory);
        RewriteSceneReferences(context, sourcePath, targetPath, remove: false);
        if (isScene)
        {
            UpdateFavoritePath(context, sourcePath, targetPath);
        }
        return DisplayEntitiesServiceResult<string>.Ok(targetPath, warning);
    }

    public DisplayEntitiesServiceResult<string> Delete(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode node)
    {
        if (node is null)
        {
            return DisplayEntitiesServiceResult<string>.Fail("没有可删除的节点");
        }
        if (node.IsRoot)
        {
            return DisplayEntitiesServiceResult<string>.Fail("根目录 root 不允许删除");
        }
        if (context?.ActiveSolution is null)
        {
            return DisplayEntitiesServiceResult<string>.Fail("请先打开解决方案");
        }
        string path = node.FullPath;
        DisplayEntitiesFileTransaction transaction = new();
        try
        {
            transaction.StageDelete(path);
        }
        catch (Exception ex)
        {
            return DisplayEntitiesServiceResult<string>.Fail($"删除失败：{ex.Message}");
        }
        try
        {
            context.SolutionWorkspace.RemoveScenesUnder(context.ActiveSolution, path);
        }
        catch (Exception ex)
        {
            string rollbackError = transaction.Rollback();
            string detail = string.IsNullOrEmpty(rollbackError) ? ex.Message : $"{ex.Message}；回滚失败：{rollbackError}";
            return DisplayEntitiesServiceResult<string>.Fail($"删除失败：保存解决方案失败：{detail}");
        }
        string warning = transaction.Commit();
        context.TabHost?.CloseUnder(path);
        RewriteSceneReferences(context, path, string.Empty, remove: true);
        if (registry.ForNode(node).IsScene)
        {
            UpdateFavoritePath(context, path, string.Empty);
        }
        return DisplayEntitiesServiceResult<string>.Ok(path, warning);
    }

    public DisplayEntitiesServiceResult<string> EnsureSceneUid(DisplayEntitiesFileOperationContext context, string filePath)
    {
        string full = Path.GetFullPath(filePath);
        try
        {
            DisplayEntitiesSceneTab openTab = context?.TabHost?.FindOpenTab(full);
            if (openTab is not null)
            {
                string existing = openTab.Session.Settings.Uid;
                if (!string.IsNullOrWhiteSpace(existing))
                {
                    return DisplayEntitiesServiceResult<string>.Ok(existing);
                }
                if (!openTab.EditSettingsAndSave("生成场景 UID", settings => settings.EnsureUid()))
                {
                    return DisplayEntitiesServiceResult<string>.Fail("生成场景 UID 失败：无法保存场景");
                }
                return DisplayEntitiesServiceResult<string>.Ok(openTab.Session.Settings.Uid);
            }
            DisplayEntitiesSceneSettings settings = context.Repository.ReadSettings(full);
            bool needsUid = string.IsNullOrWhiteSpace(settings.Uid);
            string uid = settings.EnsureUid();
            if (needsUid)
            {
                context.Repository.UpdateSettings(full, value => value.Uid = uid);
            }
            return DisplayEntitiesServiceResult<string>.Ok(uid);
        }
        catch (Exception ex)
        {
            return DisplayEntitiesServiceResult<string>.Fail($"生成场景 UID 失败：{ex.Message}");
        }
    }

    public DisplayEntitiesServiceResult ApplySceneSettings(
        DisplayEntitiesFileOperationContext context,
        string filePath,
        string label,
        Action<DisplayEntitiesSceneSettings> mutate)
    {
        string full = Path.GetFullPath(filePath);
        try
        {
            DisplayEntitiesSceneTab openTab = context?.TabHost?.FindOpenTab(full);
            if (openTab is not null)
            {
                if (!openTab.EditSettingsAndSave(label, mutate))
                {
                    return DisplayEntitiesServiceResult.Fail($"{label}失败：无法保存场景");
                }
                return DisplayEntitiesServiceResult.Ok();
            }
            context.Repository.UpdateSettings(full, mutate);
            return DisplayEntitiesServiceResult.Ok();
        }
        catch (Exception ex)
        {
            return DisplayEntitiesServiceResult.Fail($"{label}失败：{ex.Message}");
        }
    }

    public void UpdateFavoritePath(DisplayEntitiesFileOperationContext context, string oldPath, string newPath)
    {
        if (context?.SettingsStore is null || string.IsNullOrWhiteSpace(oldPath))
        {
            return;
        }
        HashSet<string> favorites = context.SettingsStore.LoadSceneFavorites();
        if (!favorites.Remove(oldPath))
        {
            return;
        }
        if (!string.IsNullOrEmpty(newPath))
        {
            favorites.Add(newPath);
        }
        try
        {
            context.SettingsStore.SaveSceneFavorites(favorites);
        }
        catch (Exception)
        {
        }
    }

    private bool IsSceneFilePath(string path)
    {
        return registry.ForKind(DisplayEntitiesFileExtensions.ClassifyFileName(path)).IsScene;
    }

    /// <summary>移动/删除后重写同解决方案内其它场景的父场景、依赖项与节点脚本引用（失败尽力保持原文件）。</summary>
    private void RewriteSceneReferences(
        DisplayEntitiesFileOperationContext context,
        string oldFullPath,
        string newFullPath,
        bool remove)
    {
        if (context?.ActiveSolution is null)
        {
            return;
        }
        string settingsLabel = remove ? "清理场景引用" : "更新场景引用";
        string scriptsLabel = remove ? "清理脚本引用" : "更新脚本引用";
        foreach (string relative in context.ActiveSolution.Scenes.ToList())
        {
            string sceneFull = context.ActiveSolution.ResolveScenePath(relative);
            if (string.IsNullOrEmpty(sceneFull) || !File.Exists(sceneFull))
            {
                continue;
            }
            bool skipped = remove
                ? DisplayEntitiesPathUtility.IsSamePath(sceneFull, oldFullPath)
                : DisplayEntitiesPathUtility.IsUnderOrSame(sceneFull, newFullPath);
            if (skipped)
            {
                continue;
            }
            try
            {
                string sceneDirectory = Path.GetDirectoryName(sceneFull) ?? string.Empty;
                DisplayEntitiesSceneTab openTab = context.TabHost?.FindOpenTab(sceneFull);
                if (openTab is not null)
                {
                    DisplayEntitiesSceneSettings current = openTab.Session.Settings;
                    bool needsSettings = SceneReferenceRewrite.ReferenceMatches(current.ParentScene, sceneDirectory, oldFullPath)
                        || current.Dependencies.Any(dependency => SceneReferenceRewrite.ReferenceMatches(dependency, sceneDirectory, oldFullPath));
                    bool needsScripts = AnyScriptReference(openTab.SceneNodes, sceneDirectory, oldFullPath);
                    bool saved = false;
                    if (needsSettings)
                    {
                        openTab.EditSettingsAndSave(settingsLabel, settings =>
                        {
                            if (remove)
                            {
                                SceneReferenceRewrite.RemoveSettingsReferences(settings, sceneDirectory, oldFullPath);
                            }
                            else
                            {
                                SceneReferenceRewrite.RewriteSettingsReferences(settings, sceneDirectory, oldFullPath, newFullPath);
                            }
                        });
                        saved = true;
                    }
                    if (needsScripts)
                    {
                        openTab.Session.RecordDiscreteEdit(scriptsLabel, () =>
                            RewriteNodeScripts(openTab.SceneNodes, sceneDirectory, oldFullPath, remove ? string.Empty : newFullPath, remove));
                        if (!saved)
                        {
                            openTab.Save();
                        }
                    }
                    continue;
                }
                if (remove)
                {
                    context.Repository.RemoveReferencesUnder(sceneFull, oldFullPath);
                }
                else
                {
                    context.Repository.RewriteReferencesAfterMove(sceneFull, oldFullPath, newFullPath);
                }
            }
            catch (Exception)
            {
            }
        }
    }

    private static bool AnyScriptReference(IEnumerable<DisplayEntitiesAnimationNode> nodes, string sceneDirectory, string fullPath)
    {
        foreach (DisplayEntitiesAnimationNode node in nodes ?? [])
        {
            if (node.Scripts.Any(script => SceneReferenceRewrite.ReferenceMatches(script, sceneDirectory, fullPath))
                || AnyScriptReference(node.Children, sceneDirectory, fullPath))
            {
                return true;
            }
        }
        return false;
    }

    private static void RewriteNodeScripts(IEnumerable<DisplayEntitiesAnimationNode> nodes, string sceneDirectory, string oldFullPath, string newFullPath, bool remove)
    {
        foreach (DisplayEntitiesAnimationNode node in nodes ?? [])
        {
            SceneReferenceRewrite.RewriteScriptList(node.Scripts, sceneDirectory, oldFullPath, newFullPath, remove);
            RewriteNodeScripts(node.Children, sceneDirectory, oldFullPath, newFullPath, remove);
        }
    }
}
