using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>首页元数据（当前仅收藏）的本地存储：%LOCALAPPDATA%\CBHK\DisplayEntitiesAnimation\home.json。</summary>
public sealed class DisplayEntitiesHomeSettingsStore : IDisplayEntitiesHomeSettingsStore
{
    public string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CBHK", "DisplayEntitiesAnimation");

    public string FilePath => Path.Combine(DirectoryPath, "home.json");

    public HashSet<string> LoadFavorites()
    {
        HashSet<string> favorites = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(FilePath))
            {
                return favorites;
            }
            JsonNode root = JsonNode.Parse(File.ReadAllText(FilePath));
            if (root is JsonObject obj && obj["favorites"] is JsonArray array)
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

    public void SaveFavorites(IEnumerable<string> favorites)
    {
        JsonObject root = new()
        {
            ["favorites"] = DisplayEntitiesJsonFile.ToJsonArray(favorites)
        };
        DisplayEntitiesJsonFile.WriteObjectAtomic(FilePath, root);
    }
}
