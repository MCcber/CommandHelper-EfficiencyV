using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Services;
using CBHK.Utility.Common;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files.Operations;

public sealed class DisplayEntitiesCreateFileOperation : DisplayEntitiesFileOperationBase
{
    private readonly string id;
    private readonly DisplayEntitiesFileKind kind;

    public DisplayEntitiesCreateFileOperation(string id, DisplayEntitiesFileKind kind)
    {
        this.id = id;
        this.kind = kind;
    }

    public override string Id => id;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ActiveSolution(context) is not null;
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        if (ActiveSolution(context) is null)
        {
            return DisplayEntitiesFileOperationResult.Rejected("请先打开解决方案");
        }
        DisplayEntitiesFileKindHandler handler = Registry(context).ForKind(kind);
        DisplayEntitiesFileOperationResult result = handler.CreateNew(context, context.ContextDirectory);
        if (result is null || result.Outcome == DisplayEntitiesFileOperationOutcome.Cancelled)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        if (!result.IsExecuted)
        {
            return DisplayEntitiesFileOperationResult.Rejected(result.Error);
        }
        IDisplayEntitiesFileOperationHost host = Host(context);
        if (handler.IsScene)
        {
            host?.OnSceneFileCreated(result.Path, result.Directory, openTab: true);
        }
        else
        {
            host?.RefreshFileTree();
            host?.ExpandFolder(result.Directory);
            host?.SelectFileNode(result.Path);
        }
        string message = result.Message + (string.IsNullOrEmpty(result.Warning) ? string.Empty : $"；清理失败：{result.Warning}");
        return DisplayEntitiesFileOperationResult.Executed(result.Path, result.Directory, message, result.Warning);
    }
}

public sealed class DisplayEntitiesActivateFileNodeOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.ActivateFileNode;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ContextNode(context) is not null;
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesFileNode node = ContextNode(context);
        if (node is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        DisplayEntitiesFileKindHandler handler = Registry(context).ForNode(node);
        handler.Activate(context, node);
        return DisplayEntitiesFileOperationResult.Executed();
    }
}

public sealed class DisplayEntitiesRenameContextNodeOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.RenameContextNode;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ContextNode(context) is not null;
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesFileNode node = ContextNode(context);
        if (node is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        if (node.IsRoot)
        {
            return DisplayEntitiesFileOperationResult.Rejected("根目录 root 不允许重命名");
        }
        string input = context.Dialogs?.Prompt("重命名", "请输入新的名称：", node.Name,
            value => Mutations(context).ValidateRename(context, node, value));
        if (input is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        return DisplayEntitiesRenameContextNodeToOperation.RenameTo(context, node, input);
    }
}

public sealed class DisplayEntitiesRenameContextNodeToOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.RenameContextNodeTo;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ContextNode(context) is not null;
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        return RenameTo(context, ContextNode(context), context.Input);
    }

    internal static DisplayEntitiesFileOperationResult RenameTo(
        DisplayEntitiesFileOperationContext context,
        DisplayEntitiesFileNode node,
        string input)
    {
        if (node is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        string oldPath = node.FullPath;
        string parent = Path.GetDirectoryName(oldPath) ?? string.Empty;
        DisplayEntitiesServiceResult<string> result = Mutations(context).Rename(context, node, input);
        IDisplayEntitiesFileOperationHost host = Host(context);
        if (!result.Success)
        {
            host?.RefreshFileTree();
            host?.SelectFileNode(oldPath);
            return DisplayEntitiesFileOperationResult.Rejected(result.Error);
        }
        host?.RefreshFileTree();
        host?.ExpandFolder(parent);
        host?.SelectFileNode(result.Value);
        string message = $"已重命名：{Path.GetFileName(result.Value)}" + (string.IsNullOrEmpty(result.Warning) ? string.Empty : $"；清理失败：{result.Warning}");
        return DisplayEntitiesFileOperationResult.Executed(result.Value, parent, message, result.Warning);
    }
}

public sealed class DisplayEntitiesCopyContextAsOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.CopyContextAs;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ContextNode(context) is not null;
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesFileNode node = ContextNode(context);
        if (node is null)
        {
            return DisplayEntitiesFileOperationResult.Rejected("请选择要复制的节点");
        }
        if (node.IsRoot)
        {
            return DisplayEntitiesFileOperationResult.Rejected("根目录 root 不能复制为其它节点");
        }
        DisplayEntitiesFileKindHandler handler = Registry(context).ForNode(node);
        string parent = Path.GetDirectoryName(node.FullPath);
        if (string.IsNullOrEmpty(parent))
        {
            return DisplayEntitiesFileOperationResult.Rejected("复制为失败：没有目标目录");
        }
        string input = context.Dialogs?.Prompt("复制为", "请输入新名称：", node.Name, value =>
        {
            string name = handler.NormalizeName(node, value);
            return DisplayEntitiesFileNaming.ValidateNewEntryName(parent, name, handler.ValidateFileName);
        });
        if (input is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        string name = handler.NormalizeName(node, input);
        string targetPath = Path.Combine(parent, name);
        return DisplayEntitiesFileOperationSupport.ApplyCopyResult(
            context,
            Mutations(context).CopyTo(context, node, targetPath),
            targetPath);
    }
}

public sealed class DisplayEntitiesMoveOrCopyToContextOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.MoveOrCopyToContext;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ActiveSolution(context) is not null && ContextNode(context) is not null;
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesSolution solution = ActiveSolution(context);
        DisplayEntitiesFileNode node = ContextNode(context);
        if (solution is null || node is null)
        {
            return DisplayEntitiesFileOperationResult.Rejected("请选择一个节点并打开解决方案");
        }
        if (node.IsRoot)
        {
            return DisplayEntitiesFileOperationResult.Rejected("根目录 root 不能移动或复制");
        }
        List<DisplayEntitiesChoiceOption> modeOptions =
        [
            new("copy", LocalizedMessageFacade.Format("Ui.DisplayEntities.Files.OperationCopy", "复制")),
            new("move", LocalizedMessageFacade.Format("Ui.DisplayEntities.Files.OperationMove", "移动")),
        ];
        string mode = context.Dialogs?.PickSingleChoice("移动/复制到", "选择操作方式：", modeOptions, "copy");
        if (mode is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        List<DisplayEntitiesChoiceOption> destinations = [new(".", "root")];
        string rootDirectory = solution.DirectoryPath;
        try
        {
            foreach (string directory in Directory.EnumerateDirectories(rootDirectory, "*", SearchOption.AllDirectories))
            {
                if (node.IsDirectory && (DisplayEntitiesPathUtility.IsSamePath(directory, node.FullPath)
                    || DisplayEntitiesPathUtility.IsUnderOrSame(directory, node.FullPath)))
                {
                    continue;
                }
                string relative = DisplayEntitiesPathUtility.ToRelative(rootDirectory, directory);
                destinations.Add(new(relative, relative));
            }
        }
        catch (Exception)
        {
        }
        string destination = context.Dialogs?.PickSingleChoice("移动/复制到", "选择目标文件夹：", destinations, ".");
        if (destination is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        string destinationDirectory = destination == "."
            ? rootDirectory
            : Path.Combine(rootDirectory, destination.Replace('/', Path.DirectorySeparatorChar));
        string targetPath = Path.Combine(destinationDirectory, node.Name);
        if (DisplayEntitiesPathUtility.IsSamePath(targetPath, node.FullPath))
        {
            return DisplayEntitiesFileOperationResult.Rejected("目标位置与当前位置相同");
        }
        if (mode == "move")
        {
            DisplayEntitiesServiceResult<string> result = Mutations(context).MoveTo(context, node, targetPath);
            if (!result.Success)
            {
                return DisplayEntitiesFileOperationResult.Rejected(result.Error);
            }
            IDisplayEntitiesFileOperationHost host = Host(context);
            host?.RefreshFileTree();
            host?.ExpandFolder(destinationDirectory);
            host?.SelectFileNode(targetPath);
            string message = $"已移动：{Path.GetFileName(targetPath)}" + (string.IsNullOrEmpty(result.Warning) ? string.Empty : $"；清理失败：{result.Warning}");
            return DisplayEntitiesFileOperationResult.Executed(targetPath, destinationDirectory, message, result.Warning);
        }
        if (File.Exists(targetPath) || Directory.Exists(targetPath))
        {
            if (node.IsDirectory)
            {
                return DisplayEntitiesFileOperationResult.Rejected("复制失败：目标文件夹已存在同名文件夹");
            }
            targetPath = DisplayEntitiesFileNaming.ResolveUniquePath(destinationDirectory, Path.GetFileName(node.FullPath));
        }
        return DisplayEntitiesFileOperationSupport.ApplyCopyResult(
            context,
            Mutations(context).CopyTo(context, node, targetPath),
            targetPath);
    }
}

public sealed class DisplayEntitiesDeleteContextNodeOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.DeleteContextNode;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ContextNode(context) is not null;
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesFileNode node = ContextNode(context);
        if (node is null)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        if (node.IsRoot)
        {
            return DisplayEntitiesFileOperationResult.Rejected("根目录 root 不允许删除");
        }
        string message = node.IsDirectory
            ? $"确定要删除文件夹“{node.Name}”及其全部子项吗？此操作不可撤销。"
            : node.IsScene
                ? $"确定要删除动画场景“{node.Name}”吗？此操作不可撤销。"
                : $"确定要删除文件“{node.Name}”吗？此操作不可撤销。";
        if (context.Dialogs?.Confirm("删除", message, "删除") != true)
        {
            return DisplayEntitiesFileOperationResult.Cancelled();
        }
        DisplayEntitiesServiceResult<string> result = Mutations(context).Delete(context, node);
        if (!result.Success)
        {
            return DisplayEntitiesFileOperationResult.Rejected(result.Error);
        }
        IDisplayEntitiesFileOperationHost host = Host(context);
        host?.ClearFileSelection();
        host?.RefreshFileTree();
        string reportMessage = $"已删除：{node.Name}" + (string.IsNullOrEmpty(result.Warning) ? string.Empty : $"；清理暂存失败：{result.Warning}");
        return DisplayEntitiesFileOperationResult.Executed(node.FullPath, message: reportMessage, warning: result.Warning);
    }
}

public sealed class DisplayEntitiesOpenContextInTerminalOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.OpenContextInTerminal;

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        string directory = context.ContextDirectory;
        if (string.IsNullOrEmpty(directory))
        {
            return DisplayEntitiesFileOperationResult.Rejected("请先打开解决方案");
        }
        try
        {
            Directory.CreateDirectory(directory);
        }
        catch (Exception)
        {
        }
        try
        {
            ProcessStartInfo info = new("wt.exe") { UseShellExecute = true };
            info.Arguments = "-d \"" + directory + "\"";
            Process.Start(info);
            return DisplayEntitiesFileOperationResult.Executed(message: $"已在终端中打开：{directory}");
        }
        catch (Exception)
        {
        }
        try
        {
            string escaped = directory.Replace("'", "''");
            ProcessStartInfo info = new("pwsh.exe")
            {
                UseShellExecute = true,
                WorkingDirectory = directory,
                Arguments = "-NoExit -Command Set-Location -LiteralPath '" + escaped + "'",
            };
            Process.Start(info);
            return DisplayEntitiesFileOperationResult.Executed(message: $"已在终端中打开：{directory}");
        }
        catch (Exception ex)
        {
            return DisplayEntitiesFileOperationResult.Rejected($"无法打开终端：{ex.Message}");
        }
    }
}

public sealed class DisplayEntitiesOpenContextInExternalAppOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.OpenContextInExternalApp;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ContextNode(context) is not null;
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesFileNode node = ContextNode(context);
        if (node is null)
        {
            return DisplayEntitiesFileOperationResult.Rejected("没有可打开的文件或文件夹");
        }
        return DisplayEntitiesFileOperationResult.Executed(message: DisplayEntitiesFileOperationSupport.OpenExternalFile(node.FullPath));
    }
}

public sealed class DisplayEntitiesOpenContextInFileExplorerOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.OpenContextInFileExplorer;

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesFileNode node = ContextNode(context);
        try
        {
            if (node is { IsDirectory: false })
            {
                Process.Start("explorer.exe", "/select,\"" + node.FullPath + "\"");
                return DisplayEntitiesFileOperationResult.Executed(message: $"已在文件资源管理器中显示：{node.Name}");
            }
            string directory = node?.FullPath ?? ActiveSolution(context)?.DirectoryPath;
            if (string.IsNullOrEmpty(directory))
            {
                return DisplayEntitiesFileOperationResult.Rejected("请先打开解决方案");
            }
            Process.Start("explorer.exe", "\"" + directory + "\"");
            return DisplayEntitiesFileOperationResult.Executed(message: $"已在文件资源管理器中打开：{directory}");
        }
        catch (Exception ex)
        {
            return DisplayEntitiesFileOperationResult.Rejected($"无法打开文件资源管理器：{ex.Message}");
        }
    }
}
