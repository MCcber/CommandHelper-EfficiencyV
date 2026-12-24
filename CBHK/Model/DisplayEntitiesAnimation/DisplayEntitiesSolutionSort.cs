namespace CBHK.Model.DisplayEntitiesAnimation;

/// <summary>首页解决方案列表的排序方式。</summary>
public enum DisplayEntitiesSolutionSort
{
    ModifiedDescending,
    NameAscending,
    SceneCountDescending
}

public static class DisplayEntitiesSolutionSortExtensions
{
    public static string GetLabel(this DisplayEntitiesSolutionSort sort)
    {
        return sort switch
        {
            DisplayEntitiesSolutionSort.NameAscending => "名称 ↑",
            DisplayEntitiesSolutionSort.SceneCountDescending => "场景数 ↓",
            _ => "最近编辑 ↓"
        };
    }
}
