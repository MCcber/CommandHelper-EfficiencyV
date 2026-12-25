using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Services;
using CBHK.Utility.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;

/// <summary>文件种类处理器基类：普通文件的创建、命名、双击激活与能力描述；子类覆写差异。</summary>
public abstract class DisplayEntitiesFileKindHandler
{
    public abstract DisplayEntitiesFileKind Kind { get; }

    public virtual string IconResourceKey => DisplayEntitiesFileExtensions.GetIconResourceKey(Kind);

    public virtual string DefaultName => "name";

    public virtual string DisplayName => Kind.ToString();

    public virtual DisplayEntitiesFileNodeCapabilities GetCapabilities(DisplayEntitiesFileNode node, bool hasSolution)
    {
        bool root = node?.IsRoot == true;
        return new DisplayEntitiesFileNodeCapabilities
        {
            IsPlainFile = true,
            CanCopyPath = node is not null && !root,
            CanCopyAbsolutePath = node is not null,
            CanRename = node is not null && !root,
            CanCopyAs = node is not null && !root,
            CanMoveOrCopy = node is not null && !root,
            CanDelete = node is not null && !root,
            CanOpenTerminal = node is not null,
            CanOpenExternal = node is not null,
            CanShowExplorer = node is not null,
        };
    }

    public virtual string NormalizeName(DisplayEntitiesFileNode node, string input)
    {
        return DisplayEntitiesFileExtensions.NormalizeFileName(Kind, input);
    }

    public virtual string ValidateFileName(string name)
    {
        return DisplayEntitiesFileNaming.ValidateFileName(name);
    }

    public virtual DisplayEntitiesFileOperationResult CreateNew(DisplayEntitiesFileOperationContext context, string directory)
    {
        if (context?.Dialogs is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        if (string.IsNullOrEmpty(directory))
        {
            return DisplayEntitiesFileOperationResult.Rejected("请先打开解决方案");
        }
        string input = context.Dialogs.Prompt($"新建{DisplayName}", $"请输入{DisplayName}名称：", DefaultName,
            value => ValidateNewName(directory, value, Kind));
        if (input is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        string name = NormalizeName(null, input);
        string target = Path.Combine(directory, name);
        try
        {
            Directory.CreateDirectory(directory);
            WriteDefaultContent(target);
        }
        catch (Exception ex)
        {
            return DisplayEntitiesFileOperationResult.Rejected($"新建{DisplayName}失败：{ex.Message}");
        }
        return DisplayEntitiesFileOperationResult.Executed(target, directory, $"已新建{DisplayName}：{name}");
    }

    protected virtual void WriteDefaultContent(string path)
    {
        File.WriteAllText(path, string.Empty);
    }

    protected static string ValidateNewName(string directory, string input, DisplayEntitiesFileKind kind)
    {
        return DisplayEntitiesFileNaming.ValidateNewEntryName(directory, input, kind);
    }

    public virtual bool Activate(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode node)
    {
        if (node is null || node.IsDirectory)
        {
            return false;
        }
        context?.OpenExternal?.Invoke(node.FullPath);
        return true;
    }

    /// <summary>复制后的文件种类钩子（场景处理器覆写为生成新 UID）。</summary>
    public virtual void OnFileCopied(DisplayEntitiesFileOperationContext context, string targetPath, bool isDirectory)
    {
    }

    /// <summary>是否为需要登记到解决方案清单的场景文件（按处理器类型判断，不按扩展名 switch）。</summary>
    public virtual bool IsScene => false;

    public virtual bool IsFolder => false;
}

public sealed class DisplayEntitiesFolderFileKindHandler : DisplayEntitiesFileKindHandler
{
    public override DisplayEntitiesFileKind Kind => DisplayEntitiesFileKind.Folder;

    public override string DisplayName => "文件夹";

    public override bool IsFolder => true;

    public override DisplayEntitiesFileNodeCapabilities GetCapabilities(DisplayEntitiesFileNode node, bool hasSolution)
    {
        return base.GetCapabilities(node, hasSolution) with
        {
            IsPlainFile = false,
            IsFolder = true,
            CanNewSubmenu = hasSolution,
        };
    }

    public override string NormalizeName(DisplayEntitiesFileNode node, string input)
    {
        return (input ?? string.Empty).Trim();
    }

    public override DisplayEntitiesFileOperationResult CreateNew(DisplayEntitiesFileOperationContext context, string directory)
    {
        if (context?.Dialogs is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        if (string.IsNullOrEmpty(directory))
        {
            return DisplayEntitiesFileOperationResult.Rejected("请先打开解决方案");
        }
        string input = context.Dialogs.Prompt("新建文件夹", "请输入文件夹名称：", "新建文件夹", value =>
        {
            string name = (value ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                return "文件夹名称不能为空";
            }
            if (name == "." || name == "..")
            {
                return "文件夹名称无效";
            }
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return "文件夹名称包含非法字符";
            }
            try
            {
                string target = Path.Combine(directory, name);
                if (File.Exists(target) || Directory.Exists(target))
                {
                    return "已存在同名文件或文件夹";
                }
            }
            catch (Exception)
            {
                return "文件夹名称无效";
            }
            return null;
        });
        if (input is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        string folderName = input.Trim();
        string targetFolder = Path.Combine(directory, folderName);
        try
        {
            Directory.CreateDirectory(targetFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return DisplayEntitiesFileOperationResult.Rejected($"新建文件夹失败：{ex.Message}");
        }
        return DisplayEntitiesFileOperationResult.Executed(targetFolder, directory, $"已新建文件夹：{folderName}");
    }

    public override bool Activate(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode node)
    {
        if (node is null)
        {
            return false;
        }
        node.IsExpanded = !node.IsExpanded;
        return true;
    }
}

public sealed class DisplayEntitiesSceneFileKindHandler : DisplayEntitiesFileKindHandler
{
    public override DisplayEntitiesFileKind Kind => DisplayEntitiesFileKind.Scene;

    public override string IconResourceKey => DisplayEntitiesTypeTable.FileIconKey;

    public override string DisplayName => "场景";

    public override bool IsScene => true;

    public override string NormalizeName(DisplayEntitiesFileNode node, string input)
    {
        return DisplayEntitiesFileExtensions.NormalizeFileName(DisplayEntitiesFileKind.Scene, input);
    }

    public override DisplayEntitiesFileNodeCapabilities GetCapabilities(DisplayEntitiesFileNode node, bool hasSolution)
    {
        return base.GetCapabilities(node, hasSolution) with
        {
            IsPlainFile = false,
            IsScene = true,
            CanOpenScene = hasSolution,
            CanRunScene = hasSolution,
            CanCreateInheritedScene = hasSolution,
            CanSetMainScene = hasSolution,
            CanInstantiate = hasSolution,
            CanEditDependencies = hasSolution,
            CanViewOwners = hasSolution,
            CanNewSubmenu = hasSolution,
            CanCopyUid = hasSolution,
            CanFavorite = hasSolution,
        };
    }

    public override DisplayEntitiesFileOperationResult CreateNew(DisplayEntitiesFileOperationContext context, string directory)
    {
        if (context?.Dialogs is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        if (context.ActiveSolution is null || context.SolutionWorkspace is null)
        {
            return DisplayEntitiesFileOperationResult.Rejected("请先打开解决方案");
        }
        List<DisplayEntitiesChoiceOption> kindOptions =
        [
            new(DisplayEntitiesSceneKind.Text.ToString(), LocalizedMessageFacade.Format("Ui.DisplayEntities.SceneKind.Text", "文本展示实体场景")),
            new(DisplayEntitiesSceneKind.Block.ToString(), LocalizedMessageFacade.Format("Ui.DisplayEntities.SceneKind.Block", "方块展示实体场景")),
            new(DisplayEntitiesSceneKind.Item.ToString(), LocalizedMessageFacade.Format("Ui.DisplayEntities.SceneKind.Item", "物品展示实体场景")),
        ];
        string kindResult = context.Dialogs.PickSingleChoice("新建场景", "选择场景类型：", kindOptions, DisplayEntitiesSceneKind.Block.ToString());
        if (kindResult is null || !Enum.TryParse(kindResult, true, out DisplayEntitiesSceneKind kind) || kind == DisplayEntitiesSceneKind.Unknown)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        if (string.IsNullOrEmpty(directory))
        {
            return DisplayEntitiesFileOperationResult.Rejected("请先打开解决方案");
        }
        string input = context.Dialogs.Prompt("新建场景", "请输入场景名称：", "name",
            value => ValidateNewName(directory, value, DisplayEntitiesFileKind.Scene));
        if (input is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        DisplayEntitiesServiceResult<string> result = context.InstantiationService.CreateEmptyScene(
            kind, directory, input, context.ActiveSolution, context.SolutionWorkspace);
        if (!result.Success)
        {
            return DisplayEntitiesFileOperationResult.Rejected(result.Error);
        }
        return DisplayEntitiesFileOperationResult.Executed(result.Value, directory, $"已新建场景：{Path.GetFileName(result.Value)}", result.Warning);
    }

    public override bool Activate(DisplayEntitiesFileOperationContext context, DisplayEntitiesFileNode node)
    {
        if (node is null)
        {
            return false;
        }
        context?.TabHost?.OpenScene(node.FullPath);
        return true;
    }

    public override void OnFileCopied(DisplayEntitiesFileOperationContext context, string targetPath, bool isDirectory)
    {
        if (isDirectory || context?.Repository is null || string.IsNullOrEmpty(targetPath))
        {
            return;
        }
        try
        {
            if (DisplayEntitiesFileExtensions.ClassifyFileName(targetPath) == DisplayEntitiesFileKind.Scene)
            {
                context.Repository.UpdateSettings(targetPath, settings => settings.Uid = DisplayEntitiesIdentity.NewUid());
            }
        }
        catch (Exception)
        {
        }
    }
}

public class DisplayEntitiesJsonResourceFileKindHandler : DisplayEntitiesFileKindHandler
{
    public override DisplayEntitiesFileKind Kind => DisplayEntitiesFileKind.ResourceJson;

    public override string DisplayName => "JSON 资源";

    protected override void WriteDefaultContent(string path)
    {
        DisplayEntitiesJsonFile.WriteObjectAtomic(path, new System.Text.Json.Nodes.JsonObject());
    }

    public override DisplayEntitiesFileOperationResult CreateNew(DisplayEntitiesFileOperationContext context, string directory)
    {
        if (context?.Dialogs is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        List<DisplayEntitiesChoiceOption> options =
        [
            new("json", LocalizedMessageFacade.Format("Ui.DisplayEntities.Files.ResourceJson", "JSON 资源（.json）")),
            new("image", LocalizedMessageFacade.Format("Ui.DisplayEntities.Files.ResourceImage", "图像资源（.png）")),
        ];
        string choice = context.Dialogs.PickSingleChoice("新建资源", "选择资源类型：", options, "json");
        if (choice is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        if (choice == "image")
        {
            return new DisplayEntitiesImageResourceFileKindHandler().CreateNew(context, directory);
        }
        return base.CreateNew(context, directory);
    }
}

public sealed class DisplayEntitiesImageResourceFileKindHandler : DisplayEntitiesFileKindHandler
{
    public override DisplayEntitiesFileKind Kind => DisplayEntitiesFileKind.ResourceImage;

    public override string DisplayName => "图像资源";

    public override string NormalizeName(DisplayEntitiesFileNode node, string input)
    {
        string name = (input ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            return name;
        }
        if (DisplayEntitiesFileExtensions.IsImageFileName(name))
        {
            return name;
        }
        string originalExtension = node is null ? string.Empty : Path.GetExtension(node.Name);
        return name + (string.IsNullOrEmpty(originalExtension) ? DisplayEntitiesFileExtensions.ImageResourceExtension : originalExtension);
    }

    protected override void WriteDefaultContent(string path)
    {
        WriteTransparentPng(path, 16, 16);
    }

    private static void WriteTransparentPng(string path, int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        BitmapSource source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using FileStream stream = new(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        encoder.Save(stream);
    }
}

public sealed class DisplayEntitiesScriptFileKindHandler : DisplayEntitiesFileKindHandler
{
    public override DisplayEntitiesFileKind Kind => DisplayEntitiesFileKind.Script;

    public override string DisplayName => "脚本";
}

public sealed class DisplayEntitiesTextFileKindHandler : DisplayEntitiesFileKindHandler
{
    public override DisplayEntitiesFileKind Kind => DisplayEntitiesFileKind.Text;

    public override string DisplayName => "文本文件";
}

/// <summary>文件种类处理器注册表：按种类解析处理器、提供图标键与创建/菜单能力。</summary>
public sealed class DisplayEntitiesFileKindRegistry
{
    private readonly Dictionary<DisplayEntitiesFileKind, DisplayEntitiesFileKindHandler> handlers = new();
    private readonly DisplayEntitiesFileKindHandler fallback;

    public DisplayEntitiesFileKindRegistry(IEnumerable<DisplayEntitiesFileKindHandler> handlers = null)
    {
        IEnumerable<DisplayEntitiesFileKindHandler> source = handlers ?? CreateDefaultHandlers();
        foreach (DisplayEntitiesFileKindHandler handler in source)
        {
            if (handler is not null)
            {
                this.handlers[handler.Kind] = handler;
            }
        }
        fallback = this.handlers.TryGetValue(DisplayEntitiesFileKind.Text, out DisplayEntitiesFileKindHandler textHandler)
            ? textHandler
            : new DisplayEntitiesTextFileKindHandler();
    }

    public static IEnumerable<DisplayEntitiesFileKindHandler> CreateDefaultHandlers()
    {
        return
        [
            new DisplayEntitiesFolderFileKindHandler(),
            new DisplayEntitiesSceneFileKindHandler(),
            new DisplayEntitiesScriptFileKindHandler(),
            new DisplayEntitiesJsonResourceFileKindHandler(),
            new DisplayEntitiesImageResourceFileKindHandler(),
            new DisplayEntitiesTextFileKindHandler(),
        ];
    }

    public DisplayEntitiesFileKindHandler ForKind(DisplayEntitiesFileKind kind)
    {
        return handlers.TryGetValue(kind, out DisplayEntitiesFileKindHandler handler) ? handler : fallback;
    }

    public DisplayEntitiesFileKindHandler ForNode(DisplayEntitiesFileNode node)
    {
        if (node is null)
        {
            return fallback;
        }
        return node.IsDirectory ? ForKind(DisplayEntitiesFileKind.Folder) : ForKind(node.FileKind);
    }

    public string GetIconResourceKey(DisplayEntitiesFileKind kind)
    {
        return ForKind(kind).IconResourceKey;
    }
}
