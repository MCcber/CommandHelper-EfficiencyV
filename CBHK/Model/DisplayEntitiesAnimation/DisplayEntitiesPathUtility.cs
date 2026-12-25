using System;
using System.IO;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>忽略大小写并规范化分隔符的路径比较、包含判断与前缀替换。</summary>
internal static class DisplayEntitiesPathUtility
{
    public static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }
        try
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception)
        {
            return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }

    public static bool IsSamePath(string left, string right)
    {
        return string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsUnderOrSame(string path, string root)
    {
        string candidate = Normalize(path);
        string prefix = Normalize(root);
        if (string.IsNullOrEmpty(candidate) || string.IsNullOrEmpty(prefix))
        {
            return false;
        }
        if (string.Equals(candidate, prefix, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return candidate.StartsWith(prefix + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>路径等于 oldPrefix 或位于其目录子树下时，把前缀替换为 newPrefix 并返回 true；边界按目录分隔符判断。</summary>
    public static bool TryReplacePrefix(string path, string oldPrefix, string newPrefix, out string mapped)
    {
        mapped = string.Empty;
        string candidate = Normalize(path);
        string prefix = Normalize(oldPrefix);
        string replacement = Normalize(newPrefix);
        if (string.IsNullOrEmpty(candidate) || string.IsNullOrEmpty(prefix) || string.IsNullOrEmpty(replacement))
        {
            return false;
        }
        if (string.Equals(candidate, prefix, StringComparison.OrdinalIgnoreCase))
        {
            mapped = replacement;
            return true;
        }
        if (!candidate.StartsWith(prefix + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        string suffix = candidate[prefix.Length..].TrimStart(Path.DirectorySeparatorChar);
        mapped = Path.Combine(replacement, suffix);
        return true;
    }

    /// <summary>把文档里的相对路径（/ 或 \）解析为基准目录下的完整路径；失败返回空串。</summary>
    public static string Resolve(string baseDirectory, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return string.Empty;
        }
        try
        {
            string basePath = string.IsNullOrWhiteSpace(baseDirectory) ? string.Empty : baseDirectory;
            string normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            return Path.GetFullPath(Path.Combine(basePath, normalized)).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>把完整路径算成基准目录下的相对路径，并以 / 作为文档分隔符（磁盘路径仍用平台分隔符）。</summary>
    public static string ToRelative(string baseDirectory, string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return string.Empty;
        }
        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            return fullPath.Replace('\\', '/');
        }
        try
        {
            return Path.GetRelativePath(baseDirectory, fullPath).Replace('\\', '/');
        }
        catch (Exception)
        {
            return fullPath.Replace('\\', '/');
        }
    }
}
