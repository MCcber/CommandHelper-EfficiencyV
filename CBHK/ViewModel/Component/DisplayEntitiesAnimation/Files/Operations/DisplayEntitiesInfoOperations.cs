using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.DisplayEntitiesAnimation.Services;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;
using System;
using System.Collections.Generic;
using System.Windows;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files.Operations;

public sealed class DisplayEntitiesCopyContextRelativePathOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.CopyContextRelativePath;

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesSolution solution = ActiveSolution(context);
        DisplayEntitiesFileNode node = ContextNode(context);
        string path = node?.FullPath ?? solution?.DirectoryPath;
        if (string.IsNullOrEmpty(path) || solution is null)
        {
            return DisplayEntitiesFileOperationResult.Rejected("复制路径失败：没有可复制的路径");
        }
        string relative = DisplayEntitiesPathUtility.ToRelative(solution.DirectoryPath, path);
        try
        {
            Clipboard.SetText(relative);
            return DisplayEntitiesFileOperationResult.Executed(message: $"已复制路径：{relative}");
        }
        catch (Exception)
        {
            return DisplayEntitiesFileOperationResult.Rejected("复制路径失败：剪贴板不可用");
        }
    }
}

public sealed class DisplayEntitiesCopyContextAbsolutePathOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.CopyContextAbsolutePath;

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesFileNode node = ContextNode(context);
        string path = node?.FullPath ?? ActiveSolution(context)?.DirectoryPath;
        if (string.IsNullOrEmpty(path))
        {
            return DisplayEntitiesFileOperationResult.Rejected("复制绝对路径失败：没有可复制的路径");
        }
        try
        {
            Clipboard.SetText(path);
            return DisplayEntitiesFileOperationResult.Executed(message: $"已复制绝对路径：{path}");
        }
        catch (Exception)
        {
            return DisplayEntitiesFileOperationResult.Rejected("复制绝对路径失败：剪贴板不可用");
        }
    }
}

public sealed class DisplayEntitiesCopyContextUidOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.CopyContextUid;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ContextNode(context) is { IsScene: true };
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesFileNode node = ContextNode(context);
        if (node is not { IsScene: true })
        {
            return DisplayEntitiesFileOperationResult.Rejected("请选择一个场景文件");
        }
        DisplayEntitiesServiceResult<string> result = Mutations(context).EnsureSceneUid(context, node.FullPath);
        if (!result.Success)
        {
            return DisplayEntitiesFileOperationResult.Rejected(result.Error);
        }
        try
        {
            Clipboard.SetText(result.Value);
            return DisplayEntitiesFileOperationResult.Executed(message: $"已复制 UID：{result.Value}");
        }
        catch (Exception)
        {
            return DisplayEntitiesFileOperationResult.Rejected("复制 UID 失败：剪贴板不可用");
        }
    }
}

public sealed class DisplayEntitiesToggleContextFavoriteOperation : DisplayEntitiesFileOperationBase
{
    public override string Id => DisplayEntitiesFileOperationIds.ToggleContextFavorite;

    public override bool CanExecute(DisplayEntitiesFileOperationContext context)
    {
        return ContextNode(context) is { IsScene: true };
    }

    public override DisplayEntitiesFileOperationResult Execute(DisplayEntitiesFileOperationContext context)
    {
        DisplayEntitiesFileNode node = ContextNode(context);
        if (node is not { IsScene: true })
        {
            return DisplayEntitiesFileOperationResult.Rejected("请选择一个场景文件");
        }
        HashSet<string> favorites = context.SettingsStore?.LoadSceneFavorites() ?? new(StringComparer.OrdinalIgnoreCase);
        bool target = !favorites.Contains(node.FullPath);
        if (target)
        {
            favorites.Add(node.FullPath);
        }
        else
        {
            favorites.Remove(node.FullPath);
        }
        try
        {
            context.SettingsStore.SaveSceneFavorites(favorites);
        }
        catch (Exception ex)
        {
            return DisplayEntitiesFileOperationResult.Rejected($"收藏保存失败：{ex.Message}");
        }
        Host(context)?.RefreshFavorites();
        return DisplayEntitiesFileOperationResult.Executed(message: target ? $"已添加到收藏：{node.Name}" : $"已取消收藏：{node.Name}");
    }
}
