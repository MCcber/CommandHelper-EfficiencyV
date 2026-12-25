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

    /// <summary>校验新建文件/文件夹名称：空名、非法字符、已存在同名项返回中文错误，合法返回 null。可自定义空名称文案与文件名校验器。</summary>
    public static string ValidateNewEntryName(
        string directory,
        string name,
        Func<string, string> validateFileName = null,
        string emptyMessage = "名称不能为空")
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(name)))
        {
            return string.IsNullOrEmpty(emptyMessage) ? "名称不能为空" : emptyMessage;
        }
        Func<string, string> validator = validateFileName ?? ValidateFileName;
        string error = validator(name);
        if (error is not null)
        {
            return error;
        }
        if (!string.IsNullOrEmpty(directory))
        {
            try
            {
                string target = Path.Combine(directory, name);
                if (File.Exists(target) || Directory.Exists(target))
                {
                    return "已存在同名文件或文件夹";
                }
            }
            catch (Exception)
            {
                return "名称无效";
            }
        }
        return null;
    }

    /// <summary>校验按文件种类规范化后的新条目名称（供文件处理器复用）。</summary>
    public static string ValidateNewEntryName(string directory, string input, DisplayEntitiesFileKind kind)
    {
        string name = DisplayEntitiesFileExtensions.NormalizeFileName(kind, input);
        return ValidateNewEntryName(directory, name);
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
