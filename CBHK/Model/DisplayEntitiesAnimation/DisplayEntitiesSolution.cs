using System;
using System.Collections.Generic;
using System.IO;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>一个 .mcsln 解决方案文件：名称与按相对路径引用的 .mcscene 动画场景列表。</summary>
public sealed class DisplayEntitiesSolution
{
    /// <summary>解决方案文件完整路径。</summary>
    public string FilePath { get; set; }

    /// <summary>解决方案所在目录（场景相对路径的基准目录）。</summary>
    public string DirectoryPath => string.IsNullOrEmpty(FilePath) ? string.Empty : Path.GetDirectoryName(FilePath);

    /// <summary>解决方案显示名称（.mcsln 根对象的 name 字段）。</summary>
    public string Name { get; set; }

    /// <summary>相对解决方案目录的场景文件路径列表。</summary>
    public List<string> Scenes { get; } = [];

    /// <summary>自定义标签（.mcsln 根对象可选的 tags 数组）。</summary>
    public List<string> Tags { get; internal set; } = [];

    /// <summary>把相对路径解析为基于解决方案目录的完整路径。</summary>
    public string ResolveScenePath(string relativePath)
    {
        if (string.IsNullOrEmpty(relativePath))
        {
            return string.Empty;
        }
        try
        {
            return Path.GetFullPath(Path.Combine(DirectoryPath, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }
}
