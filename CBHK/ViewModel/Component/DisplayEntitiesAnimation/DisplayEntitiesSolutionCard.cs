using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>首页解决方案卡片，包含自定义标签、修改时间与收藏状态。</summary>
public partial class DisplayEntitiesSolutionCard(
    DisplayEntitiesSolution solution,
    DateTime modified,
    Geometry icon,
    bool isFavorite) : ObservableObject
{
    public DisplayEntitiesSolution Solution { get; } = solution;

    public string FilePath { get; } = solution.FilePath;

    public string DirectoryPath { get; } = solution.DirectoryPath;

    public string Name { get; } = solution.Name;

    public DateTime Modified { get; private set; } = modified;

    public string ModifiedText => Modified.ToString("yyyy-MM-dd HH:mm");

    public int SceneCount { get; } = solution.Scenes.Count;

    public IReadOnlyList<string> Tags => Solution.Tags;

    internal void UpdateTags(IEnumerable<string> tags, DateTime modified)
    {
        Solution.Tags = [.. tags];
        Modified = modified;
        OnPropertyChanged(nameof(Tags));
        OnPropertyChanged(nameof(Modified));
        OnPropertyChanged(nameof(ModifiedText));
    }

    [ObservableProperty]
    private bool _isFavorite = isFavorite;

    [ObservableProperty]
    private Geometry _icon = icon;

    internal bool Matches(string filter) =>
        Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || DirectoryPath.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || Tags.Any(tag => tag.Contains(filter, StringComparison.OrdinalIgnoreCase));
}
