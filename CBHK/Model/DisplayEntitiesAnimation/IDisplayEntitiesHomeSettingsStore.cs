using System.Collections.Generic;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>首页本地元数据（当前仅收藏）的读写契约。</summary>
public interface IDisplayEntitiesHomeSettingsStore
{
    HashSet<string> LoadFavorites();

    /// <summary>保存收藏路径；写入失败时抛出异常，由调用方回退内存状态并提示用户。</summary>
    void SaveFavorites(IEnumerable<string> favorites);
}
