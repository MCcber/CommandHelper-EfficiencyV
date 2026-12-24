using System;
using System.Collections.Generic;
using System.IO;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>文件名校验、扩展名补齐与唯一命名（占用检查同时覆盖文件与目录）的共用规则。</summary>
internal static class DisplayEntitiesFileNaming
{
    /// <summary>检查文件名（不含路径）是否合法；合法返回 null，否则返回中文错误说明。</summary>
    public static string ValidateFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "名称不能为空";
        }
        if (name == "." || name == "..")
        {
            return "名称不能为 . 或 ..";
        }
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return "名称包含非法字符";
        }
        return null;
    }

    /// <summary>文件名规范化：未写指定扩展名时自动补上；返回修剪后的完整文件名。</summary>
    public static string NormalizeExtension(string input, string extension)
    {
        string name = (input ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            return name;
        }
        if (!name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            name += extension;
        }
        return name;
    }

    /// <summary>在目录下为文件名取首个空闲路径：原名被占用时依次尝试「名称 2」「名称 3」…；可选 reserved 路径集合也视为占用。</summary>
    public static string ResolveUniquePath(string directory, string fileName, IEnumerable<string> reserved = null)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return Path.Combine(directory, fileName ?? string.Empty);
        }
        string candidate = Path.Combine(directory, fileName);
        if (IsFree(candidate, reserved))
        {
            return candidate;
        }
        string baseName = Path.GetFileNameWithoutExtension(fileName);
        string extension = Path.GetExtension(fileName);
        int index = 2;
        do
        {
            candidate = Path.Combine(directory, $"{baseName} {index}{extension}");
            index++;
        }
        while (!IsFree(candidate, reserved));
        return candidate;
    }

    /// <summary>在目录下取首个空闲的「baseName 序号extension」路径，默认从 1 开始。</summary>
    public static string ResolveUniqueNumberedPath(string directory, string baseName, string extension, int startIndex = 1)
    {
        int index = startIndex < 1 ? 1 : startIndex;
        string candidate;
        do
        {
            candidate = Path.Combine(directory, $"{baseName} {index}{extension}");
            index++;
        }
        while (File.Exists(candidate) || Directory.Exists(candidate));
        return candidate;
    }

    /// <summary>为解决方案副本或导入取首个空闲文件夹名：「baseName suffix」「baseName suffix 2」…；同时检查同名目录与 .mcsln 文件。</summary>
    public static string ResolveUniqueSolutionFolder(string solutionsDirectory, string baseName, string solutionExtension, string suffix = "副本")
    {
        string safeSuffix = string.IsNullOrWhiteSpace(suffix) ? "副本" : suffix.Trim();
        string baseFolderName = (baseName ?? "解决方案") + " " + safeSuffix;
        string folderName = baseFolderName;
        int counter = 2;
        while (Directory.Exists(Path.Combine(solutionsDirectory, folderName))
            || File.Exists(Path.Combine(solutionsDirectory, folderName + solutionExtension)))
        {
            folderName = $"{baseFolderName} {counter}";
            counter++;
        }
        return folderName;
    }

    private static bool IsFree(string path, IEnumerable<string> reserved)
    {
        if (File.Exists(path) || Directory.Exists(path))
        {
            return false;
        }
        if (reserved != null)
        {
            foreach (string item in reserved)
            {
                if (DisplayEntitiesPathUtility.IsSamePath(item, path))
                {
                    return false;
                }
            }
        }
        return true;
    }
}
