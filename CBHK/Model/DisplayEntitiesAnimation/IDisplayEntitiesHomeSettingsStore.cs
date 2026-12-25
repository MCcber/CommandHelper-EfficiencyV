using System.Collections.Generic;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>首页与文件树本地元数据（解决方案收藏与场景收藏）的读写契约。</summary>
public interface IDisplayEntitiesHomeSettingsStore
{
    HashSet<string> LoadFavorites();

    /// <summary>保存收藏路径；写入失败时抛出异常，由调用方回退内存状态并提示用户。</summary>
    void SaveFavorites(IEnumerable<string> favorites);

    HashSet<string> LoadSceneFavorites();

    void SaveSceneFavorites(IEnumerable<string> favorites);
}
