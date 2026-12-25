using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.FileTree;

/// <summary>文件树快照构建器：扫描目录与方案清单、通过文件种类处理器识别文件并生成不可变视图树。</summary>
public sealed class DisplayEntitiesFileTreeBuilder
{
    private readonly IDisplayEntitiesSceneWorkspace sceneWorkspace;
    private readonly IDisplayEntitiesIconProvider icons;
    private readonly DisplayEntitiesFileKindRegistry kindRegistry;

    public DisplayEntitiesFileTreeBuilder(
        IDisplayEntitiesSceneWorkspace sceneWorkspace,
        IDisplayEntitiesIconProvider icons,
        DisplayEntitiesFileKindRegistry kindRegistry)
    {
        this.sceneWorkspace = sceneWorkspace;
        this.icons = icons;
        this.kindRegistry = kindRegistry ?? new DisplayEntitiesFileKindRegistry();
    }

    public ObservableCollection<DisplayEntitiesFileNode> Build(DisplayEntitiesSolution solution, HashSet<string> favorites)
    {
        ObservableCollection<DisplayEntitiesFileNode> nodes = [];
        if (solution is null || string.IsNullOrEmpty(solution.DirectoryPath))
        {
            return nodes;
        }
        string rootPath;
        try
        {
            rootPath = Path.GetFullPath(solution.DirectoryPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception)
        {
            return nodes;
        }
        DisplayEntitiesFileNode root = CreateFolderNode("root", rootPath);
        root.IsRoot = true;
        root.IsExpanded = true;
        nodes.Add(root);
        Dictionary<string, DisplayEntitiesFileNode> folders = new(StringComparer.OrdinalIgnoreCase)
        {
            [rootPath] = root,
        };
        ScanDirectoryFiles(rootPath, folders, root);
        ScanManifestScenes(solution, rootPath, folders, root);
        ApplySceneFlags(root, favorites ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase), ResolveMainScenePath(solution));
        return nodes;
    }

    private void ScanDirectoryFiles(string rootPath, Dictionary<string, DisplayEntitiesFileNode> folders, DisplayEntitiesFileNode root)
    {
        if (!Directory.Exists(rootPath))
        {
            return;
        }
        try
        {
            foreach (string directory in Directory.EnumerateDirectories(rootPath, "*", SearchOption.AllDirectories))
            {
                EnsureFolder(rootPath, directory, folders, root);
            }
            foreach (string file in Directory.EnumerateFiles(rootPath, "*", SearchOption.AllDirectories))
            {
                string fileName = Path.GetFileName(file);
                if (string.IsNullOrEmpty(fileName) || fileName.StartsWith(".cbhk-delete-", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                DisplayEntitiesFileKind kind = DisplayEntitiesFileExtensions.ClassifyFileName(fileName);
                if (kind is DisplayEntitiesFileKind.Unknown or DisplayEntitiesFileKind.Scene or DisplayEntitiesFileKind.Folder)
                {
                    continue;
                }
                string fullPath = Path.GetFullPath(file);
                DisplayEntitiesFileNode parent = EnsureFolderForFile(rootPath, fullPath, folders, root);
                if (parent.Children.Any(child => !child.IsDirectory && DisplayEntitiesPathUtility.IsSamePath(child.FullPath, fullPath)))
                {
                    continue;
                }
                parent.Children.Add(CreateFileNode(fileName, fullPath, DisplayEntitiesSceneKind.Unknown, kind));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
        }
    }

    private void ScanManifestScenes(DisplayEntitiesSolution solution, string rootPath, Dictionary<string, DisplayEntitiesFileNode> folders, DisplayEntitiesFileNode root)
    {
        foreach (string relative in solution.Scenes)
        {
            if (string.IsNullOrWhiteSpace(relative))
            {
                continue;
            }
            string fullPath = solution.ResolveScenePath(relative);
            if (string.IsNullOrEmpty(fullPath))
            {
                continue;
            }
            try
            {
                string normalizedFull = Path.GetFullPath(fullPath);
                string rootPrefix = rootPath + Path.DirectorySeparatorChar;
                string relativeFromRoot = normalizedFull.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)
                    ? normalizedFull.Substring(rootPrefix.Length)
                    : Path.GetFileName(normalizedFull);
                string[] parts = relativeFromRoot.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0)
                {
                    continue;
                }
                DisplayEntitiesFileNode parent = root;
                for (int index = 0; index < parts.Length - 1; index++)
                {
                    string folderPath = Path.Combine(rootPath, Path.Combine(parts.Take(index + 1).ToArray()));
                    parent = EnsureFolder(rootPath, folderPath, folders, root);
                }
                DisplayEntitiesSceneKind kind = File.Exists(normalizedFull)
                    ? sceneWorkspace.ReadSceneKind(normalizedFull)
                    : DisplayEntitiesSceneKind.Unknown;
                DisplayEntitiesFileNode fileNode = CreateFileNode(parts[^1], normalizedFull, kind, DisplayEntitiesFileKind.Scene);
                if (!parent.Children.Any(child => !child.IsDirectory && DisplayEntitiesPathUtility.IsSamePath(child.FullPath, normalizedFull)))
                {
                    parent.Children.Add(fileNode);
                }
            }
            catch (Exception)
            {
            }
        }
    }

    private DisplayEntitiesFileNode CreateFileNode(string fileName, string fullPath, DisplayEntitiesSceneKind sceneKind, DisplayEntitiesFileKind kind)
    {
        DateTime modified = default;
        try
        {
            if (File.Exists(fullPath))
            {
                modified = File.GetLastWriteTime(fullPath);
            }
        }
        catch (Exception)
        {
        }
        string iconKey = kind == DisplayEntitiesFileKind.Scene && sceneKind != DisplayEntitiesSceneKind.Unknown
            ? DisplayEntitiesTypeTable.GetScene(sceneKind).IconResourceKey
            : kindRegistry.GetIconResourceKey(kind);
        return new DisplayEntitiesFileNode(fileName, fullPath, false, sceneKind, icons, kind, modified, iconKey);
    }

    private DisplayEntitiesFileNode EnsureFolderForFile(string rootPath, string filePath, Dictionary<string, DisplayEntitiesFileNode> folders, DisplayEntitiesFileNode root)
    {
        string directory = Path.GetDirectoryName(filePath);
        return string.IsNullOrEmpty(directory) ? root : EnsureFolder(rootPath, directory, folders, root);
    }

    private DisplayEntitiesFileNode EnsureFolder(
        string rootPath,
        string directoryPath,
        Dictionary<string, DisplayEntitiesFileNode> folders,
        DisplayEntitiesFileNode root)
    {
        string full;
        try
        {
            full = Path.GetFullPath(directoryPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception)
        {
            return root;
        }
        if (folders.TryGetValue(full, out DisplayEntitiesFileNode existing))
        {
            return existing;
        }
        string rootPrefix = rootPath + Path.DirectorySeparatorChar;
        if (!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return root;
        }
        string parentPath = Path.GetDirectoryName(full);
        DisplayEntitiesFileNode parent = string.IsNullOrEmpty(parentPath)
            ? root
            : EnsureFolder(rootPath, parentPath, folders, root);
        string name = Path.GetFileName(full);
        if (string.IsNullOrEmpty(name))
        {
            return parent;
        }
        DisplayEntitiesFileNode node = CreateFolderNode(name, full);
        parent.Children.Add(node);
        folders[full] = node;
        return node;
    }

    private DisplayEntitiesFileNode CreateFolderNode(string name, string fullPath)
    {
        DateTime modified = default;
        try
        {
            if (Directory.Exists(fullPath))
            {
                modified = Directory.GetLastWriteTime(fullPath);
            }
        }
        catch (Exception)
        {
        }
        return new DisplayEntitiesFileNode(
            name,
            fullPath,
            true,
            DisplayEntitiesSceneKind.Unknown,
            icons,
            DisplayEntitiesFileKind.Folder,
            modified,
            kindRegistry.GetIconResourceKey(DisplayEntitiesFileKind.Folder));
    }

    private static string ResolveMainScenePath(DisplayEntitiesSolution solution)
    {
        if (solution is null || string.IsNullOrWhiteSpace(solution.MainScene))
        {
            return string.Empty;
        }
        try
        {
            string resolved = solution.ResolveScenePath(solution.MainScene);
            return string.IsNullOrEmpty(resolved) ? string.Empty : Path.GetFullPath(resolved);
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static void ApplySceneFlags(DisplayEntitiesFileNode node, HashSet<string> favorites, string mainSceneFull)
    {
        if (!node.IsDirectory)
        {
            node.IsFavorite = favorites.Contains(node.FullPath);
            node.IsMainScene = !string.IsNullOrEmpty(mainSceneFull) && DisplayEntitiesPathUtility.IsSamePath(node.FullPath, mainSceneFull);
        }
        foreach (DisplayEntitiesFileNode child in node.Children)
        {
            ApplySceneFlags(child, favorites, mainSceneFull);
        }
    }
}
