using System;
using System.Collections.Generic;
using System.IO;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>文件系统面板中的节点种类。</summary>
public enum DisplayEntitiesFileKind
{
    Folder,
    Scene,
    Script,
    ResourceJson,
    ResourceImage,
    Text,
    Unknown,
}

/// <summary>文件系统面板的排序方式。</summary>
public enum DisplayEntitiesFileSort
{
    NameAscending,
    NameDescending,
    Type,
    ModifiedDescending,
}

/// <summary>展示实体解决方案可创建/识别的文件类型与扩展名规则。</summary>
public static class DisplayEntitiesFileExtensions
{
    public const string SceneExtension = ".mcscene";
    public const string ScriptExtension = ".mcfunction";
    public const string JsonResourceExtension = ".json";
    public const string TextExtension = ".txt";
    public const string ImageResourceExtension = ".png";

    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp", ".gif"];

    public static string GetExtension(DisplayEntitiesFileKind kind)
    {
        return kind switch
        {
            DisplayEntitiesFileKind.Scene => SceneExtension,
            DisplayEntitiesFileKind.Script => ScriptExtension,
            DisplayEntitiesFileKind.ResourceJson => JsonResourceExtension,
            DisplayEntitiesFileKind.ResourceImage => ImageResourceExtension,
            DisplayEntitiesFileKind.Text => TextExtension,
            _ => string.Empty,
        };
    }

    public static bool IsImageFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }
        string extension = Path.GetExtension(fileName);
        foreach (string imageExtension in ImageExtensions)
        {
            if (extension.Equals(imageExtension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public static bool IsKnownFile(string fileName)
    {
        return ClassifyFileName(fileName) != DisplayEntitiesFileKind.Unknown;
    }

    public static DisplayEntitiesFileKind ClassifyFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return DisplayEntitiesFileKind.Unknown;
        }
        string extension = Path.GetExtension(fileName);
        if (string.IsNullOrEmpty(extension))
        {
            return DisplayEntitiesFileKind.Unknown;
        }
        if (extension.Equals(SceneExtension, StringComparison.OrdinalIgnoreCase))
        {
            return DisplayEntitiesFileKind.Scene;
        }
        if (extension.Equals(ScriptExtension, StringComparison.OrdinalIgnoreCase))
        {
            return DisplayEntitiesFileKind.Script;
        }
        if (extension.Equals(JsonResourceExtension, StringComparison.OrdinalIgnoreCase))
        {
            return DisplayEntitiesFileKind.ResourceJson;
        }
        if (extension.Equals(TextExtension, StringComparison.OrdinalIgnoreCase))
        {
            return DisplayEntitiesFileKind.Text;
        }
        foreach (string imageExtension in ImageExtensions)
        {
            if (extension.Equals(imageExtension, StringComparison.OrdinalIgnoreCase))
            {
                return DisplayEntitiesFileKind.ResourceImage;
            }
        }
        return DisplayEntitiesFileKind.Unknown;
    }

    /// <summary>规范化文件名：未带对应扩展名时补齐；null 输入返回空串。</summary>
    public static string NormalizeFileName(DisplayEntitiesFileKind kind, string input)
    {
        string name = (input ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            return name;
        }
        string extension = GetExtension(kind);
        if (extension.Length > 0 && !name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            name += extension;
        }
        return name;
    }

    public static string GetIconResourceKey(DisplayEntitiesFileKind kind)
    {
        return kind switch
        {
            DisplayEntitiesFileKind.Folder => DisplayEntitiesTypeTable.FolderIconKey,
            DisplayEntitiesFileKind.Script => DisplayEntitiesTypeTable.ScriptIconKey,
            DisplayEntitiesFileKind.ResourceJson => DisplayEntitiesTypeTable.JsonResourceIconKey,
            DisplayEntitiesFileKind.ResourceImage => DisplayEntitiesTypeTable.ImageResourceIconKey,
            DisplayEntitiesFileKind.Text => DisplayEntitiesTypeTable.TextFileIconKey,
            _ => DisplayEntitiesTypeTable.FileIconKey,
        };
    }
}
