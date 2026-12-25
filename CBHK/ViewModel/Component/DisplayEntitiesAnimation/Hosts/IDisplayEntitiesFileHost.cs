using CBHK.Model.DisplayEntitiesAnimation;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>文件系统宿主的窄接口：节点命令与实例化服务只通过它获取活动解决方案并刷新/打开场景文件。</summary>
public interface IDisplayEntitiesFileHost
{
    DisplayEntitiesSolution ActiveSolution { get; }

    void OnSceneFileCreated(string filePath, string directory, bool openTab);

    void RefreshFileTree();

    void ExpandFolder(string directory);

    void SelectFileNode(string fullPath);
}
