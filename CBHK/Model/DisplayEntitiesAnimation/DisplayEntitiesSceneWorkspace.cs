using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>展示实体动画场景目录（程序目录\Templates\DisplayEntities）的磁盘访问。</summary>
public sealed class DisplayEntitiesSceneWorkspace : IDisplayEntitiesSceneWorkspace
{
    public const string SceneExtension = ".mcscene";

    /// <summary>新建场景文件的默认基础名：name.mcscene（重名时 name 2.mcscene、name 3.mcscene…）。</summary>
    public const string DefaultSceneBaseName = "name";

    public string RootDirectory => Path.Combine(AppContext.BaseDirectory, "Templates", "DisplayEntities");

    /// <summary>读取 .mcscene 的 type 字段；解析失败或类型未知返回 Unknown。</summary>
    public DisplayEntitiesSceneKind ReadSceneKind(string filePath)
    {
        try
        {
            using FileStream stream = File.OpenRead(filePath);
            using JsonDocument document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("type", out JsonElement typeElement)
                && typeElement.ValueKind == JsonValueKind.String)
            {
                return DisplayEntitiesSceneKindExtensions.FromTypeId(typeElement.GetString());
            }
        }
        catch (Exception)
        {
        }
        return DisplayEntitiesSceneKind.Unknown;
    }

    /// <summary>
    /// 在目标文件夹写入含空 nodes 数组的最小场景文件：统一使用 .mcscene 后缀，
    /// 默认命名为 name.mcscene，标题冲突时依次取 name 2.mcscene、name 3.mcscene…，返回新文件完整路径。
    /// </summary>
    public string CreateSceneFile(string directory, DisplayEntitiesSceneKind kind)
    {
        if (kind == DisplayEntitiesSceneKind.Unknown)
        {
            throw new ArgumentException("场景类型未知", nameof(kind));
        }
        Directory.CreateDirectory(directory);
        string filePath = DisplayEntitiesFileNaming.ResolveUniquePath(directory, DefaultSceneBaseName + SceneExtension);
        JsonObject root = new()
        {
            ["type"] = kind.GetTypeId(),
            ["uid"] = DisplayEntitiesIdentity.NewUid(),
            ["nodes"] = new JsonArray()
        };
        DisplayEntitiesJsonFile.WriteObjectAtomic(filePath, root);
        return filePath;
    }

    public string NormalizeSceneFileName(string input)
    {
        return DisplayEntitiesFileNaming.NormalizeExtension(input, SceneExtension);
    }

    public string ValidateFileName(string name)
    {
        return DisplayEntitiesFileNaming.ValidateFileName(name);
    }
}
