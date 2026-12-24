namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>动画场景目录与文件名的访问契约：根目录、类型读取与新建场景文件。</summary>
public interface IDisplayEntitiesSceneWorkspace
{
    string RootDirectory { get; }

    DisplayEntitiesSceneKind ReadSceneKind(string filePath);

    string CreateSceneFile(string directory, DisplayEntitiesSceneKind kind);

    string NormalizeSceneFileName(string input);

    string ValidateFileName(string name);
}
