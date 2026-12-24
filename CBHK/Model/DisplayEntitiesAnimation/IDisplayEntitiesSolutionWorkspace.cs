using System.Collections.Generic;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>解决方案（.mcsln）工作区契约：扫描、读写、创建、副本与场景清单同步。</summary>
public interface IDisplayEntitiesSolutionWorkspace
{
    string SolutionsDirectory { get; }

    void EnsureSolutionsDirectory();

    string NormalizeSolutionFileName(string input);

    string ValidateSolutionName(string input);

    DisplayEntitiesSolution CreateSolution(string input);

    /// <summary>读取解决方案；文件不存在、非对象或 JSON 解析失败时抛出 InvalidDataException。</summary>
    DisplayEntitiesSolution LoadSolution(string filePath);

    bool TryLoadSolution(string filePath, out DisplayEntitiesSolution solution, out string error);

    void SaveSolution(DisplayEntitiesSolution solution);

    void SaveTags(string filePath, IEnumerable<string> tags);

    /// <summary>仅更新 name 字段，保留磁盘上其余字段与场景清单。</summary>
    void SaveName(string filePath, string name);

    List<string> EnumerateSolutionFiles();

    bool AppendScene(DisplayEntitiesSolution solution, string sceneFullPath);

    bool RewriteScenePathsAfterMove(DisplayEntitiesSolution solution, string oldFullPath, string newFullPath);

    bool RemoveScenesUnder(DisplayEntitiesSolution solution, string fullPath);

    DisplayEntitiesSolution DuplicateSolution(DisplayEntitiesSolution source, out string error);

    /// <summary>导入外部解决方案：在 Solutions 下新建唯一命名文件夹，复制可读取的场景并重写相对路径；缺失或无效场景跳过并记录原因。</summary>
    DisplayEntitiesSolution ImportSolution(string sourceFilePath, out string error, out List<string> skippedScenes);

    void DeleteSolutionFile(DisplayEntitiesSolution solution);
}
