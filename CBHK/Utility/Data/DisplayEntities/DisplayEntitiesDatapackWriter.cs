using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CBHK.Model.DisplayEntitiesAnimation;

namespace CBHK.Utility.Data.DisplayEntities;

public sealed class DisplayEntitiesDatapackResult
{
    public bool Success { get; init; }
    public string Error { get; init; } = string.Empty;
    public string Namespace { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, string> Files { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// 展示实体数据包写出：生成 pack.mcmeta 与按版本档案决定的 function/functions 目录内容；
/// 命名空间由提示名净化，冲突时追加确定性后缀；导出先写临时目录，失败清理不留半成品。
/// </summary>
public static class DisplayEntitiesDatapackWriter
{
    private const string FunctionBaseName = "display_entities";

    public static DisplayEntitiesDatapackResult Build(
        DisplayEntitiesSceneSnapshot snapshot,
        string targetVersion,
        string namespaceHint,
        DisplayEntitiesCommandMode mode,
        double currentTick = 0,
        IReadOnlyCollection<string> existingNamespaces = null)
    {
        if (snapshot is null)
        {
            return Fail("场景快照为空");
        }
        DisplayEntitiesOutputProfile profile = DisplayEntitiesOutputProfile.TryCreate(targetVersion, out string profileError);
        if (profile is null)
        {
            return Fail(profileError);
        }
        DisplayEntitiesCommandResult commands = DisplayEntitiesCommandWriter.Generate(snapshot, profile.Version, mode, currentTick, namespaceHint);
        if (!commands.Success)
        {
            return Fail(commands.Error);
        }
        string namespaceName = ResolveNamespace(namespaceHint, existingNamespaces);
        Dictionary<string, string> files = new(StringComparer.Ordinal)
        {
            ["pack.mcmeta"] = BuildPackMeta(profile),
        };
        string functionDirectory = $"data/{namespaceName}/{profile.FunctionDirectoryName}";
        string functionPath = $"{functionDirectory}/{FunctionBaseName}.mcfunction";
        string content = commands.Text;
        if (snapshot.Settings?.Loop == true && mode == DisplayEntitiesCommandMode.FullAnimation)
        {
            int duration = Math.Max(1, snapshot.Settings.Duration);
            content += $"\nschedule function {namespaceName}:{FunctionBaseName} {duration.ToString(CultureInfo.InvariantCulture)}t";
        }
        files[functionPath] = content + "\n";
        return new DisplayEntitiesDatapackResult
        {
            Success = true,
            Namespace = namespaceName,
            Files = files,
        };
    }

    /// <summary>净化命名空间（小写字母/数字/下划线/连字符/点，非法字符替换为下划线）；空值回退 display。</summary>
    public static string SanitizeNamespace(string hint)
    {
        if (string.IsNullOrWhiteSpace(hint))
        {
            return "display";
        }
        StringBuilder builder = new(hint.Length);
        foreach (char c in hint.Trim())
        {
            char lower = char.ToLowerInvariant(c);
            if ((lower >= 'a' && lower <= 'z') || (lower >= '0' && lower <= '9') || lower == '_' || lower == '-' || lower == '.')
            {
                builder.Append(lower);
            }
            else
            {
                builder.Append('_');
            }
        }
        string result = builder.ToString().Trim('_', '.');
        return string.IsNullOrEmpty(result) ? "display" : result;
    }

    /// <summary>解决命名空间冲突：已有同名时依次追加 _2、_3…。</summary>
    public static string ResolveNamespace(string hint, IReadOnlyCollection<string> existingNamespaces)
    {
        string baseName = SanitizeNamespace(hint);
        HashSet<string> existing = new(StringComparer.OrdinalIgnoreCase);
        if (existingNamespaces is not null)
        {
            foreach (string name in existingNamespaces)
            {
                if (!string.IsNullOrWhiteSpace(name))
                {
                    existing.Add(name);
                }
            }
        }
        if (!existing.Contains(baseName))
        {
            return baseName;
        }
        int suffix = 2;
        while (existing.Contains($"{baseName}_{suffix}"))
        {
            suffix++;
        }
        return $"{baseName}_{suffix}";
    }

    /// <summary>导出数据包到目标目录：先写临时目录，再逐个复制；失败清理已写入文件与临时目录。</summary>
    public static void Export(DisplayEntitiesDatapackResult result, string targetDirectory)
    {
        if (result?.Success != true)
        {
            throw new InvalidOperationException(result?.Error ?? "数据包生成失败，无法导出");
        }
        if (string.IsNullOrWhiteSpace(targetDirectory))
        {
            throw new ArgumentException("目标目录为空", nameof(targetDirectory));
        }
        string staging = Path.Combine(Path.GetTempPath(), $"cbhk-datapack-{Guid.NewGuid():N}");
        List<string> createdFiles = [];
        try
        {
            Directory.CreateDirectory(staging);
            List<KeyValuePair<string, string>> entries = NormalizeEntries(result.Files);
            foreach (KeyValuePair<string, string> entry in entries)
            {
                string stagedPath = Path.Combine(staging, entry.Key);
                string stagedDirectory = Path.GetDirectoryName(stagedPath);
                if (!string.IsNullOrEmpty(stagedDirectory))
                {
                    Directory.CreateDirectory(stagedDirectory);
                }
                File.WriteAllText(stagedPath, entry.Value, new UTF8Encoding(false));
            }
            string targetRoot = Path.GetFullPath(targetDirectory);
            Directory.CreateDirectory(targetRoot);
            foreach (KeyValuePair<string, string> entry in entries)
            {
                string destination = Path.Combine(targetRoot, entry.Key);
                string destinationDirectory = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(destinationDirectory))
                {
                    Directory.CreateDirectory(destinationDirectory);
                }
                File.Copy(Path.Combine(staging, entry.Key), destination, true);
                createdFiles.Add(destination);
            }
        }
        catch
        {
            foreach (string file in createdFiles)
            {
                try
                {
                    if (File.Exists(file))
                    {
                        File.Delete(file);
                    }
                }
                catch (Exception)
                {
                }
            }
            throw;
        }
        finally
        {
            try
            {
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, true);
                }
            }
            catch (Exception)
            {
            }
        }
    }

    private static List<KeyValuePair<string, string>> NormalizeEntries(IReadOnlyDictionary<string, string> files)
    {
        List<KeyValuePair<string, string>> entries = [];
        if (files is null)
        {
            return entries;
        }
        foreach (KeyValuePair<string, string> pair in files.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(pair.Key))
            {
                throw new InvalidOperationException("数据包文件路径为空");
            }
            string relative = pair.Key.Replace('\\', '/');
            if (relative.StartsWith("/", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            {
                throw new InvalidOperationException($"非法的数据包相对路径：{pair.Key}");
            }
            foreach (string segment in relative.Split('/'))
            {
                if (segment == ".." || string.IsNullOrEmpty(segment))
                {
                    throw new InvalidOperationException($"非法的数据包相对路径：{pair.Key}");
                }
            }
            entries.Add(new KeyValuePair<string, string>(relative.Replace('/', Path.DirectorySeparatorChar), pair.Value ?? string.Empty));
        }
        return entries;
    }

    private static string BuildPackMeta(DisplayEntitiesOutputProfile profile)
    {
        return $$"""
            {
              "pack": {
                "pack_format": {{profile.PackFormat.ToString(CultureInfo.InvariantCulture)}},
                "description": "CommandHelper 展示实体数据包"
              }
            }
            """ + "\n";
    }

    private static DisplayEntitiesDatapackResult Fail(string error)
    {
        return new DisplayEntitiesDatapackResult { Success = false, Error = error ?? "数据包生成失败" };
    }
}
