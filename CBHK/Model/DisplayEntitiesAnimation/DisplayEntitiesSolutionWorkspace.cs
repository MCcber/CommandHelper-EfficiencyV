using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>
/// 解决方案（.mcsln）工作区：位于 <see cref="IDisplayEntitiesSceneWorkspace.RootDirectory"/>\Solutions，
/// 负责扫描、读取、保存、创建、副本与场景清单同步；磁盘读写失败以异常抛出，由视图模型转为状态提示。
/// </summary>
public sealed class DisplayEntitiesSolutionWorkspace : IDisplayEntitiesSolutionWorkspace
{
    public const string SolutionExtension = ".mcsln";

    private readonly IDisplayEntitiesSceneWorkspace sceneWorkspace;

    public DisplayEntitiesSolutionWorkspace(IDisplayEntitiesSceneWorkspace sceneWorkspace)
    {
        this.sceneWorkspace = sceneWorkspace ?? throw new ArgumentNullException(nameof(sceneWorkspace));
    }

    public string SolutionsDirectory => Path.Combine(sceneWorkspace.RootDirectory, "Solutions");

    public void EnsureSolutionsDirectory()
    {
        Directory.CreateDirectory(SolutionsDirectory);
    }

    public string NormalizeSolutionFileName(string input)
    {
        return DisplayEntitiesFileNaming.NormalizeExtension(input, SolutionExtension);
    }

    /// <summary>检查新建解决方案名称；合法返回 null，否则返回中文错误说明。</summary>
    public string ValidateSolutionName(string input)
    {
        string fileName = NormalizeSolutionFileName(input);
        string error = sceneWorkspace.ValidateFileName(fileName);
        if (error is not null)
        {
            return error;
        }
        if (string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(fileName)))
        {
            return "名称不能为空";
        }
        string filePath = Path.Combine(SolutionsDirectory, fileName);
        if (File.Exists(filePath) || Directory.Exists(filePath))
        {
            return "已存在同名解决方案";
        }
        return null;
    }

    public DisplayEntitiesSolution CreateSolution(string input)
    {
        string error = ValidateSolutionName(input);
        if (error is not null)
        {
            throw new InvalidOperationException(error);
        }
        DisplayEntitiesFileTransaction transaction = new();
        try
        {
            if (!Directory.Exists(SolutionsDirectory))
            {
                transaction.TrackCreatedDirectory(SolutionsDirectory);
            }
            EnsureSolutionsDirectory();
            string fileName = NormalizeSolutionFileName(input);
            string filePath = Path.Combine(SolutionsDirectory, fileName);
            transaction.TrackCreatedFile(filePath);
            DisplayEntitiesSolution solution = new()
            {
                FilePath = filePath,
                Name = Path.GetFileNameWithoutExtension(fileName)
            };
            SaveSolution(solution);
            transaction.Commit();
            return solution;
        }
        catch (Exception ex)
        {
            string rollbackError = transaction.Rollback();
            if (!string.IsNullOrEmpty(rollbackError))
            {
                throw new IOException($"{ex.Message}；回滚失败：{rollbackError}", ex);
            }
            throw;
        }
    }

    public void SaveSolution(DisplayEntitiesSolution solution)
    {
        if (solution is null || string.IsNullOrEmpty(solution.FilePath))
        {
            throw new InvalidOperationException("解决方案路径为空");
        }
        if (!string.IsNullOrEmpty(solution.DirectoryPath))
        {
            Directory.CreateDirectory(solution.DirectoryPath);
        }
        JsonObject root = new();
        if (File.Exists(solution.FilePath))
        {
            try
            {
                root = DisplayEntitiesJsonFile.ReadObject(solution.FilePath);
            }
            catch (Exception)
            {
                root = new JsonObject();
            }
        }
        root["name"] = solution.Name ?? string.Empty;
        root["scenes"] = DisplayEntitiesJsonFile.ToJsonArray(solution.Scenes);
        if (!string.IsNullOrWhiteSpace(solution.MainScene))
        {
            root["main_scene"] = solution.MainScene;
        }
        else
        {
            root.Remove("main_scene");
        }
        WriteManifest(solution.FilePath, root, solution.Tags);
    }

    /// <summary>仅更新标签，保留打开对话框后写入的场景清单和其他字段。</summary>
    public void SaveTags(string filePath, IEnumerable<string> tags)
    {
        JsonObject root;
        try
        {
            root = DisplayEntitiesJsonFile.ReadObject(filePath);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            throw new InvalidDataException("不是有效的解决方案文件", ex);
        }
        WriteManifest(filePath, root, tags);
    }

    /// <summary>仅更新名称，保留磁盘上其余字段与场景清单。</summary>
    public void SaveName(string filePath, string name)
    {
        JsonObject root;
        try
        {
            root = DisplayEntitiesJsonFile.ReadObject(filePath);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            throw new InvalidDataException("不是有效的解决方案文件", ex);
        }
        root["name"] = name ?? string.Empty;
        DisplayEntitiesJsonFile.WriteObjectAtomic(filePath, root);
    }

    private static void WriteManifest(string filePath, JsonObject root, IEnumerable<string> tags)
    {
        JsonArray array = DisplayEntitiesJsonFile.ToJsonArray(tags);
        if (array.Count == 0)
        {
            root.Remove("tags");
        }
        else
        {
            root["tags"] = array;
        }
        DisplayEntitiesJsonFile.WriteObjectAtomic(filePath, root);
    }

    public DisplayEntitiesSolution LoadSolution(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
        {
            throw new InvalidDataException("文件不存在");
        }
        JsonObject obj;
        try
        {
            obj = DisplayEntitiesJsonFile.ReadObject(filePath);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"解析失败：{ex.Message}", ex);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("不是有效的解决方案文件", ex);
        }
        DisplayEntitiesSolution loaded = new()
        {
            FilePath = filePath,
            Name = DisplayEntitiesJsonFile.ReadString(obj, "name")
        };
        if (string.IsNullOrWhiteSpace(loaded.Name))
        {
            loaded.Name = Path.GetFileNameWithoutExtension(filePath);
        }
        if (obj.TryGetPropertyValue("scenes", out JsonNode scenesNode) && scenesNode is not JsonArray)
        {
            throw new InvalidDataException("scenes 字段不是数组");
        }
        loaded.Scenes.AddRange(DisplayEntitiesJsonFile.ReadSceneArray(obj["scenes"]));
        if (obj.TryGetPropertyValue("main_scene", out JsonNode mainSceneNode) && mainSceneNode is not null)
        {
            if (mainSceneNode is not JsonValue mainSceneValue || !mainSceneValue.TryGetValue(out string mainScene))
            {
                throw new InvalidDataException("main_scene 字段必须是字符串");
            }
            loaded.MainScene = mainScene?.Trim() ?? string.Empty;
        }
        loaded.Tags = DisplayEntitiesJsonFile.ReadStringArray(obj["tags"]);
        return loaded;
    }

    public bool TryLoadSolution(string filePath, out DisplayEntitiesSolution solution, out string error)
    {
        solution = null;
        error = null;
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
        {
            error = "文件不存在";
            return false;
        }
        try
        {
            solution = LoadSolution(filePath);
            return true;
        }
        catch (InvalidDataException ex)
        {
            error = ex.Message;
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = $"解析失败：{ex.Message}";
            return false;
        }
    }

    /// <summary>递归枚举 Solutions 目录下全部 .mcsln 文件（排序）。</summary>
    public List<string> EnumerateSolutionFiles()
    {
        List<string> result = [];
        try
        {
            EnsureSolutionsDirectory();
            result.AddRange(Directory.GetFiles(SolutionsDirectory, "*" + SolutionExtension, SearchOption.AllDirectories));
            result.Sort(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
        }
        return result;
    }

    /// <summary>把场景文件以相对路径追加到解决方案并保存；保存失败时回滚内存中的追加。</summary>
    public bool AppendScene(DisplayEntitiesSolution solution, string sceneFullPath)
    {
        if (solution is null || string.IsNullOrEmpty(sceneFullPath) || string.IsNullOrEmpty(solution.DirectoryPath))
        {
            return false;
        }
        string fullPath = Path.GetFullPath(sceneFullPath);
        foreach (string existing in solution.Scenes)
        {
            if (DisplayEntitiesPathUtility.IsSamePath(solution.ResolveScenePath(existing), fullPath))
            {
                return true;
            }
        }
        string relative = DisplayEntitiesPathUtility.ToRelative(solution.DirectoryPath, fullPath);
        solution.Scenes.Add(relative);
        try
        {
            SaveSolution(solution);
        }
        catch (Exception)
        {
            solution.Scenes.RemoveAt(solution.Scenes.Count - 1);
            throw;
        }
        return true;
    }

    /// <summary>重命名/移动文件或文件夹后，重写指向旧路径（或其子树）的场景相对路径；保存失败时回滚内存修改。</summary>
    public bool RewriteScenePathsAfterMove(DisplayEntitiesSolution solution, string oldFullPath, string newFullPath)
    {
        if (solution is null || string.IsNullOrEmpty(oldFullPath) || string.IsNullOrEmpty(newFullPath))
        {
            return false;
        }
        string oldFull = DisplayEntitiesPathUtility.Normalize(oldFullPath);
        string newFull = DisplayEntitiesPathUtility.Normalize(newFullPath);
        return MutateSolutionWithRollback(solution, () =>
        {
            bool changed = false;
            for (int i = 0; i < solution.Scenes.Count; i++)
            {
                string resolved = solution.ResolveScenePath(solution.Scenes[i]);
                if (string.IsNullOrEmpty(resolved))
                {
                    continue;
                }
                string path = DisplayEntitiesPathUtility.Normalize(resolved);
                if (!DisplayEntitiesPathUtility.TryReplacePrefix(path, oldFull, newFull, out string moved))
                {
                    continue;
                }
                solution.Scenes[i] = DisplayEntitiesPathUtility.ToRelative(solution.DirectoryPath, moved);
                changed = true;
            }
            if (!string.IsNullOrWhiteSpace(solution.MainScene))
            {
                string resolvedMain = solution.ResolveScenePath(solution.MainScene);
                if (!string.IsNullOrEmpty(resolvedMain)
                    && DisplayEntitiesPathUtility.TryReplacePrefix(DisplayEntitiesPathUtility.Normalize(resolvedMain), oldFull, newFull, out string movedMain))
                {
                    solution.MainScene = DisplayEntitiesPathUtility.ToRelative(solution.DirectoryPath, movedMain);
                    changed = true;
                }
            }
            return changed;
        });
    }

    /// <summary>删除文件或文件夹后，从解决方案中移除指向该路径（或其子树）的场景条目；保存失败时回滚内存修改。</summary>
    public bool RemoveScenesUnder(DisplayEntitiesSolution solution, string fullPath)
    {
        if (solution is null || string.IsNullOrEmpty(fullPath))
        {
            return false;
        }
        string target = DisplayEntitiesPathUtility.Normalize(fullPath);
        return MutateSolutionWithRollback(solution, () =>
        {
            bool changed = false;
            for (int i = solution.Scenes.Count - 1; i >= 0; i--)
            {
                string resolved = solution.ResolveScenePath(solution.Scenes[i]);
                if (string.IsNullOrEmpty(resolved))
                {
                    continue;
                }
                if (DisplayEntitiesPathUtility.IsUnderOrSame(DisplayEntitiesPathUtility.Normalize(resolved), target))
                {
                    solution.Scenes.RemoveAt(i);
                    changed = true;
                }
            }
            if (!string.IsNullOrWhiteSpace(solution.MainScene))
            {
                string resolvedMain = solution.ResolveScenePath(solution.MainScene);
                if (!string.IsNullOrEmpty(resolvedMain)
                    && DisplayEntitiesPathUtility.IsUnderOrSame(DisplayEntitiesPathUtility.Normalize(resolvedMain), target))
                {
                    solution.MainScene = string.Empty;
                    changed = true;
                }
            }
            return changed;
        });
    }

    /// <summary>在解决方案副本上执行清单变更并在保存失败时恢复场景列表与主场景。</summary>
    private bool MutateSolutionWithRollback(DisplayEntitiesSolution solution, Func<bool> mutate)
    {
        List<string> original = [.. solution.Scenes];
        string originalMainScene = solution.MainScene;
        bool changed = mutate();
        if (changed)
        {
            try
            {
                SaveSolution(solution);
            }
            catch (Exception)
            {
                solution.Scenes.Clear();
                solution.Scenes.AddRange(original);
                solution.MainScene = originalMainScene;
                throw;
            }
        }
        return changed;
    }

    private string ResolveSafeSolutionBaseName(DisplayEntitiesSolution source, string sourceFilePath)
    {
        string baseName = source?.Name;
        if (string.IsNullOrWhiteSpace(baseName) || sceneWorkspace.ValidateFileName(baseName) is not null)
        {
            baseName = Path.GetFileNameWithoutExtension(sourceFilePath);
        }
        if (string.IsNullOrWhiteSpace(baseName) || sceneWorkspace.ValidateFileName(baseName) is not null)
        {
            baseName = "解决方案";
        }
        return baseName;
    }

    private static void EnsureWithinSolutionsDirectory(string solutionsDirectory, string targetDirectory)
    {
        string root = Path.GetFullPath(solutionsDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string target = Path.GetFullPath(targetDirectory);
        if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("解决方案名称无效");
        }
    }

    /// <summary>导入外部解决方案：在 Solutions 下新建「名称 导入」文件夹，复制可读取的场景并重写相对路径；缺失或无效场景跳过并记录原因；失败时回滚整个新目录。</summary>
    public DisplayEntitiesSolution ImportSolution(string sourceFilePath, out string error, out List<string> skippedScenes)
    {
        error = null;
        skippedScenes = [];
        if (string.IsNullOrEmpty(sourceFilePath))
        {
            error = "导入失败：未选择解决方案文件";
            return null;
        }
        DisplayEntitiesSolution source;
        try
        {
            EnsureSolutionsDirectory();
            string sourceFull = DisplayEntitiesPathUtility.Normalize(sourceFilePath);
            if (DisplayEntitiesPathUtility.IsUnderOrSame(sourceFull, SolutionsDirectory))
            {
                error = "该解决方案已在解决方案目录中，无需导入";
                return null;
            }
            source = LoadSolution(sourceFilePath);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            error = $"导入失败：{ex.Message}";
            return null;
        }
        DisplayEntitiesFileTransaction transaction = new();
        try
        {
            string solutionsDirectory = SolutionsDirectory;
            string baseName = ResolveSafeSolutionBaseName(source, sourceFilePath);
            string folderName = DisplayEntitiesFileNaming.ResolveUniqueSolutionFolder(solutionsDirectory, baseName, SolutionExtension, "导入");
            string newDirectory = Path.Combine(solutionsDirectory, folderName);
            EnsureWithinSolutionsDirectory(solutionsDirectory, newDirectory);
            Directory.CreateDirectory(newDirectory);
            transaction.TrackCreatedDirectory(newDirectory);
            DisplayEntitiesSolution copy = CopyScenesIntoNewSolution(
                source,
                newDirectory,
                Path.Combine(newDirectory, folderName + SolutionExtension),
                folderName,
                SolutionCopyMode.Import,
                skippedScenes);
            SaveSolution(copy);
            transaction.Commit();
            return copy;
        }
        catch (Exception ex)
        {
            string rollbackError = transaction.Rollback();
            error = string.IsNullOrEmpty(rollbackError)
                ? $"导入失败：{ex.Message}"
                : $"导入失败：{ex.Message}；回滚失败：{rollbackError}";
            return null;
        }
    }

    /// <summary>创建解决方案副本：在 Solutions 下新建文件夹，深拷贝 .mcsln 与其引用的场景并重写相对路径；失败时回滚整个新目录。</summary>
    public DisplayEntitiesSolution DuplicateSolution(DisplayEntitiesSolution source, out string error)
    {
        error = null;
        if (source is null || string.IsNullOrEmpty(source.FilePath))
        {
            error = "未选择解决方案";
            return null;
        }
        DisplayEntitiesFileTransaction transaction = new();
        try
        {
            EnsureSolutionsDirectory();
            string solutionsDirectory = SolutionsDirectory;
            string baseName = ResolveSafeSolutionBaseName(source, source.FilePath);
            string folderName = DisplayEntitiesFileNaming.ResolveUniqueSolutionFolder(solutionsDirectory, baseName, SolutionExtension);
            string newDirectory = Path.Combine(solutionsDirectory, folderName);
            EnsureWithinSolutionsDirectory(solutionsDirectory, newDirectory);
            Directory.CreateDirectory(newDirectory);
            transaction.TrackCreatedDirectory(newDirectory);
            string newFilePath = Path.Combine(newDirectory, folderName + SolutionExtension);
            DisplayEntitiesSolution copy = CopyScenesIntoNewSolution(
                source,
                newDirectory,
                newFilePath,
                folderName,
                SolutionCopyMode.Duplicate,
                null);
            SaveSolution(copy);
            transaction.Commit();
            return copy;
        }
        catch (Exception ex)
        {
            string rollbackError = transaction.Rollback();
            error = string.IsNullOrEmpty(rollbackError)
                ? $"创建副本失败：{ex.Message}"
                : $"创建副本失败：{ex.Message}；回滚失败：{rollbackError}";
            return null;
        }
    }

    private enum SolutionCopyMode
    {
        Import,
        Duplicate,
    }

    /// <summary>导入/副本共用的场景复制：按模式保留源场景校验、跳过文案、目标路径映射与主场景关联差异。</summary>
    private DisplayEntitiesSolution CopyScenesIntoNewSolution(
        DisplayEntitiesSolution source,
        string newDirectory,
        string newFilePath,
        string solutionName,
        SolutionCopyMode mode,
        List<string> skippedScenes)
    {
        bool importMode = mode == SolutionCopyMode.Import;
        DisplayEntitiesSolution copy = new()
        {
            FilePath = newFilePath,
            Name = solutionName
        };
        copy.Tags.AddRange(source.Tags);
        HashSet<string> usedTargets = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> importedBySource = new(StringComparer.OrdinalIgnoreCase);
        string directoryRoot = Path.GetFullPath(newDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (string relative in source.Scenes)
        {
            string sourceScene = source.ResolveScenePath(relative);
            if (importMode)
            {
                if (string.IsNullOrEmpty(sourceScene))
                {
                    skippedScenes?.Add($"{relative}（路径无效或为空）");
                    continue;
                }
                if (!File.Exists(sourceScene))
                {
                    skippedScenes?.Add($"{relative}（文件不存在）");
                    continue;
                }
            }
            else if (string.IsNullOrEmpty(sourceScene) || !File.Exists(sourceScene))
            {
                continue;
            }
            string sourceSceneFull = DisplayEntitiesPathUtility.Normalize(sourceScene);
            if (importMode && importedBySource.TryGetValue(sourceSceneFull, out string existingRelative))
            {
                if (!copy.Scenes.Contains(existingRelative, StringComparer.OrdinalIgnoreCase))
                {
                    copy.Scenes.Add(existingRelative);
                }
                continue;
            }
            if (importMode)
            {
                try
                {
                    DisplayEntitiesSceneDocument document = DisplayEntitiesSceneDocument.Load(sourceSceneFull);
                    document.LoadNodes();
                }
                catch (InvalidDataException ex)
                {
                    skippedScenes?.Add($"{relative}（{ex.Message}）");
                    continue;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    skippedScenes?.Add($"{relative}（无法读取场景：{ex.Message}）");
                    continue;
                }
            }
            string targetFull;
            if (importMode)
            {
                if (!DisplayEntitiesPathUtility.TryReplacePrefix(sourceSceneFull, source.DirectoryPath, newDirectory, out targetFull))
                {
                    targetFull = Path.Combine(newDirectory, Path.GetFileName(sourceSceneFull));
                }
            }
            else
            {
                string normalizedRelative = relative.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                targetFull = Path.GetFullPath(Path.Combine(newDirectory, normalizedRelative));
                if (!targetFull.StartsWith(directoryRoot, StringComparison.OrdinalIgnoreCase))
                {
                    targetFull = Path.Combine(newDirectory, Path.GetFileName(sourceScene));
                }
            }
            string targetDirectory = Path.GetDirectoryName(targetFull);
            if (importMode)
            {
                if (string.IsNullOrEmpty(targetDirectory))
                {
                    targetDirectory = newDirectory;
                }
                Directory.CreateDirectory(targetDirectory);
            }
            else if (!string.IsNullOrEmpty(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }
            string candidate = DisplayEntitiesFileNaming.ResolveUniquePath(targetDirectory ?? newDirectory, Path.GetFileName(targetFull), usedTargets);
            usedTargets.Add(candidate);
            File.Copy(sourceSceneFull, candidate);
            string finalRelative = DisplayEntitiesPathUtility.ToRelative(newDirectory, candidate);
            if (importMode)
            {
                importedBySource[sourceSceneFull] = finalRelative;
            }
            if (!copy.Scenes.Contains(finalRelative, StringComparer.OrdinalIgnoreCase))
            {
                copy.Scenes.Add(finalRelative);
            }
        }
        if (importMode)
        {
            if (!string.IsNullOrWhiteSpace(source.MainScene))
            {
                string mainFull = source.ResolveScenePath(source.MainScene);
                if (!string.IsNullOrEmpty(mainFull)
                    && importedBySource.TryGetValue(DisplayEntitiesPathUtility.Normalize(mainFull), out string importedMain))
                {
                    copy.MainScene = importedMain;
                }
            }
        }
        else if (!string.IsNullOrWhiteSpace(source.MainScene))
        {
            string mainRelative = source.MainScene.Replace('\\', '/');
            if (copy.Scenes.Contains(mainRelative, StringComparer.OrdinalIgnoreCase))
            {
                copy.MainScene = mainRelative;
            }
        }
        return copy;
    }

    /// <summary>移除解决方案：仅删除 .mcsln 文件，保留引用的场景。</summary>
    public void DeleteSolutionFile(DisplayEntitiesSolution solution)
    {
        if (solution is not null && !string.IsNullOrEmpty(solution.FilePath) && File.Exists(solution.FilePath))
        {
            File.Delete(solution.FilePath);
        }
    }
}
