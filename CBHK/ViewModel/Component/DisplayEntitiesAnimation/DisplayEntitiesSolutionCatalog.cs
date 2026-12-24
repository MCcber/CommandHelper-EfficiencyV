using CBHK.Model.DisplayEntitiesAnimation;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>维护全部解决方案卡片及收藏路径，筛选时保留完整目录供重名检查。</summary>
public sealed class DisplayEntitiesSolutionCatalog
{
    private readonly IDisplayEntitiesSolutionWorkspace solutions;
    private readonly IDisplayEntitiesIconProvider icons;
    private readonly IDisplayEntitiesHomeSettingsStore settings;
    private readonly List<DisplayEntitiesSolutionCard> allCards = [];
    private HashSet<string> favorites = new(StringComparer.OrdinalIgnoreCase);

    public DisplayEntitiesSolutionCatalog(
        IDisplayEntitiesSolutionWorkspace solutions,
        IDisplayEntitiesIconProvider icons,
        IDisplayEntitiesHomeSettingsStore settings)
    {
        this.solutions = solutions;
        this.icons = icons;
        this.settings = settings;
    }

    public int Count => allCards.Count;

    public int Scan()
    {
        favorites = settings.LoadFavorites();
        Geometry icon = icons.Resolve(DisplayEntitiesTypeTable.SolutionIconKey);
        allCards.Clear();
        int skipped = 0;
        foreach (string filePath in solutions.EnumerateSolutionFiles())
        {
            if (!solutions.TryLoadSolution(filePath, out DisplayEntitiesSolution solution, out _))
            {
                skipped++;
                continue;
            }
            DateTime modified = File.GetLastWriteTime(filePath);
            allCards.Add(new(solution, modified, icon, favorites.Contains(filePath)));
        }
        return skipped;
    }

    public IEnumerable<DisplayEntitiesSolutionCard> Query(string searchText, DisplayEntitiesSolutionSort sort)
    {
        string filter = searchText?.Trim();
        IEnumerable<DisplayEntitiesSolutionCard> query = allCards;
        if (!string.IsNullOrEmpty(filter))
        {
            query = query.Where(card => card.Matches(filter));
        }
        return sort switch
        {
            DisplayEntitiesSolutionSort.NameAscending => query.OrderBy(card => card.Name, StringComparer.OrdinalIgnoreCase).ThenByDescending(card => card.Modified),
            DisplayEntitiesSolutionSort.SceneCountDescending => query.OrderByDescending(card => card.SceneCount).ThenBy(card => card.Name, StringComparer.OrdinalIgnoreCase),
            _ => query.OrderByDescending(card => card.Modified).ThenBy(card => card.Name, StringComparer.OrdinalIgnoreCase)
        };
    }

    /// <summary>切换收藏并写入 home.json；保存失败时回退内存状态并返回错误说明，成功返回 null。</summary>
    public string ToggleFavorite(DisplayEntitiesSolutionCard card)
    {
        bool target = !card.IsFavorite;
        if (target)
        {
            favorites.Add(card.FilePath);
        }
        else
        {
            favorites.Remove(card.FilePath);
        }
        try
        {
            settings.SaveFavorites(favorites);
        }
        catch (Exception ex)
        {
            if (target)
            {
                favorites.Remove(card.FilePath);
            }
            else
            {
                favorites.Add(card.FilePath);
            }
            return ex.Message;
        }
        card.IsFavorite = target;
        return null;
    }

    /// <summary>校验重命名输入；名称未变化、同名或非法字符时返回错误说明，合法返回 null。</summary>
    public string ValidateRename(DisplayEntitiesSolutionCard card, string input)
    {
        string fileName = solutions.NormalizeSolutionFileName(input);
        string error = DisplayEntitiesFileNaming.ValidateFileName(fileName);
        if (error is not null)
        {
            return error;
        }
        string baseName = Path.GetFileNameWithoutExtension(fileName);
        if (string.IsNullOrWhiteSpace(baseName))
        {
            return "名称不能为空";
        }
        string currentName = card.Solution.Name ?? Path.GetFileNameWithoutExtension(card.FilePath);
        if (string.Equals(baseName, currentName, StringComparison.OrdinalIgnoreCase))
        {
            return "名称未发生变化";
        }
        string targetPath = Path.Combine(card.Solution.DirectoryPath, fileName);
        if (DisplayEntitiesPathUtility.IsSamePath(targetPath, card.FilePath))
        {
            return "名称未发生变化";
        }
        if (File.Exists(targetPath) || Directory.Exists(targetPath))
        {
            return "已存在同名文件或文件夹";
        }
        if (allCards.Any(item => !ReferenceEquals(item, card) && string.Equals(item.Name, baseName, StringComparison.OrdinalIgnoreCase)))
        {
            return "已存在同名解决方案";
        }
        return null;
    }

    /// <summary>重命名解决方案文件并仅更新 JSON 的 name 字段；返回 null 表示成功，否则为错误说明；收藏同步失败通过 favoriteWarning 返回。</summary>
    public string TryRename(DisplayEntitiesSolutionCard card, string input, out string favoriteWarning)
    {
        favoriteWarning = null;
        string error = ValidateRename(card, input);
        if (error is not null)
        {
            return error;
        }
        string fileName = solutions.NormalizeSolutionFileName(input);
        string oldPath = card.FilePath;
        string newPath = Path.Combine(card.DirectoryPath, fileName);
        string oldName = card.Solution.Name;
        DisplayEntitiesFileTransaction transaction = new();
        try
        {
            File.Move(oldPath, newPath);
            transaction.TrackMovedPath(oldPath, newPath);
            card.Solution.FilePath = newPath;
            card.Solution.Name = Path.GetFileNameWithoutExtension(fileName);
            solutions.SaveName(newPath, card.Solution.Name);
            transaction.Commit();
        }
        catch (Exception ex)
        {
            card.Solution.FilePath = oldPath;
            card.Solution.Name = oldName;
            string rollbackError = transaction.Rollback();
            return string.IsNullOrEmpty(rollbackError) ? ex.Message : $"{ex.Message}；回滚失败：{rollbackError}";
        }
        if (favorites.Remove(oldPath))
        {
            favorites.Add(newPath);
            try
            {
                settings.SaveFavorites(favorites);
            }
            catch (Exception ex)
            {
                favorites.Remove(newPath);
                favorites.Add(oldPath);
                favoriteWarning = $"收藏设置保存失败：{ex.Message}";
            }
        }
        return null;
    }

    /// <summary>移除解决方案文件并清理收藏路径；返回 null 表示成功，否则为错误说明；收藏同步失败通过 favoriteWarning 返回。</summary>
    public string Remove(DisplayEntitiesSolutionCard card, out string favoriteWarning)
    {
        favoriteWarning = null;
        try
        {
            solutions.DeleteSolutionFile(card.Solution);
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
        if (favorites.Remove(card.FilePath))
        {
            try
            {
                settings.SaveFavorites(favorites);
            }
            catch (Exception ex)
            {
                favorites.Add(card.FilePath);
                favoriteWarning = $"收藏设置保存失败：{ex.Message}";
            }
        }
        return null;
    }
}
