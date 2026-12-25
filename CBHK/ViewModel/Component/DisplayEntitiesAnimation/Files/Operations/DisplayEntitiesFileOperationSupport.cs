using CBHK.Model.DisplayEntitiesAnimation.Services;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files;
using System;
using System.Diagnostics;
using System.IO;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation.Files.Operations;

/// <summary>文件操作共用的小工具：外部程序打开与复制结果后的树刷新/选中/文案组装。</summary>
internal static class DisplayEntitiesFileOperationSupport
{
    /// <summary>用系统关联程序打开文件或文件夹；返回状态文案（成功或失败原因）。</summary>
    public static string OpenExternalFile(string path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || (!File.Exists(path) && !Directory.Exists(path)))
            {
                return "打开失败：文件或文件夹不存在";
            }
            ProcessStartInfo info = new(path) { UseShellExecute = true };
            Process.Start(info);
            return $"已在外部程序中打开：{Path.GetFileName(path)}";
        }
        catch (Exception ex)
        {
            return $"无法在外部程序中打开：{ex.Message}";
        }
    }

    /// <summary>复制成功后刷新树、展开并选中目标，组装含清理警告的统一状态文案。</summary>
    public static DisplayEntitiesFileOperationResult ApplyCopyResult(
        DisplayEntitiesFileOperationContext context,
        DisplayEntitiesServiceResult<string> result,
        string targetPath)
    {
        if (!result.Success)
        {
            return DisplayEntitiesFileOperationResult.Rejected(result.Error);
        }
        IDisplayEntitiesFileOperationHost host = context?.Host;
        string parent = Path.GetDirectoryName(targetPath) ?? string.Empty;
        host?.RefreshFileTree();
        host?.ExpandFolder(parent);
        host?.SelectFileNode(targetPath);
        string message = $"已复制为：{Path.GetFileName(targetPath)}" + (string.IsNullOrEmpty(result.Warning) ? string.Empty : $"；清理失败：{result.Warning}");
        return DisplayEntitiesFileOperationResult.Executed(targetPath, parent, message, result.Warning);
    }
}
