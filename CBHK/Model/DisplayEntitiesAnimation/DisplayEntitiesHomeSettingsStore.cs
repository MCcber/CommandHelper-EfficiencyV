using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>首页与文件树元数据（解决方案收藏、场景收藏）的本地存储：%LOCALAPPDATA%\CBHK\DisplayEntitiesAnimation\home.json。</summary>
public sealed class DisplayEntitiesHomeSettingsStore : IDisplayEntitiesHomeSettingsStore
{
    private const string SolutionFavoritesKey = "favorites";
    private const string SceneFavoritesKey = "scene_favorites";

    public string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CBHK", "DisplayEntitiesAnimation");

    public string FilePath => Path.Combine(DirectoryPath, "home.json");

    public HashSet<string> LoadFavorites() => LoadPathSet(SolutionFavoritesKey);

    public void SaveFavorites(IEnumerable<string> favorites) => SavePathSet(SolutionFavoritesKey, favorites);

    public HashSet<string> LoadSceneFavorites() => LoadPathSet(SceneFavoritesKey);

    public void SaveSceneFavorites(IEnumerable<string> favorites) => SavePathSet(SceneFavoritesKey, favorites);

    private HashSet<string> LoadPathSet(string key)
    {
        HashSet<string> favorites = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(FilePath))
            {
                return favorites;
            }
            JsonNode root = JsonNode.Parse(File.ReadAllText(FilePath));
            if (root is JsonObject obj && obj[key] is JsonArray array)
            {
                foreach (JsonNode item in array)
                {
                    if (item is JsonValue value && value.TryGetValue(out string path) && !string.IsNullOrWhiteSpace(path))
                    {
                        favorites.Add(path);
                    }
                }
            }
        }
        catch (Exception)
        {
        }
        return favorites;
    }

    private void SavePathSet(string key, IEnumerable<string> favorites)
    {
        JsonObject root = new();
        try
        {
            if (File.Exists(FilePath))
            {
                root = DisplayEntitiesJsonFile.ReadObject(FilePath);
            }
        }
        catch (Exception)
        {
            root = new JsonObject();
        }
        root[key] = DisplayEntitiesJsonFile.ToJsonArray(favorites);
        DisplayEntitiesJsonFile.WriteObjectAtomic(FilePath, root);
    }
}
