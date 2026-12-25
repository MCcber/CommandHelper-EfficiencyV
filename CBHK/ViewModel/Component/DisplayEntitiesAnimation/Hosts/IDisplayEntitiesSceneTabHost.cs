using CBHK.Model.DisplayEntitiesAnimation;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>场景页签集合的窄接口：其他服务无需持有 DisplayEntitiesSceneTabs 具体类型。</summary>
public interface IDisplayEntitiesSceneTabHost
{
    DisplayEntitiesSceneTab SelectedTab { get; }

    IReadOnlyList<DisplayEntitiesSceneTab> OpenTabs { get; }

    DisplayEntitiesSceneTab FindOpenTab(string filePath);

    void OpenScene(string filePath);

    void Clear();

    void SyncTabsAfterRename(string oldPath, string newPath, bool isDirectory);

    void CloseUnder(string path);
}
