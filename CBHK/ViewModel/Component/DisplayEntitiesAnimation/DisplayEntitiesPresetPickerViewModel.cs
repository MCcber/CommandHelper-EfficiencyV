using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Utility.Data.DisplayEntities;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.ObjectModel;
using System.Windows.Media;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>预设选择弹窗里的单个原版成员（图标惰性解析，缺失时使用确定性瓦片）。</summary>
public sealed class DisplayEntitiesPresetMemberItem
{
    private ImageSource icon;

    public DisplayEntitiesPresetMemberItem(DisplayEntitiesPresetMember member)
    {
        Member = member;
    }

    public DisplayEntitiesPresetMember Member { get; }

    public string Id => Member?.Id ?? string.Empty;

    public string Name => Member?.DisplayName ?? string.Empty;

    public ImageSource Icon => icon ??= DisplayEntitiesPresetAssets.GetIcon(Member?.Id);
}

/// <summary>原版方块/物品预设组的选择弹窗：搜索、虚拟化列表、点击成员即选中并关闭。</summary>
public sealed partial class DisplayEntitiesPresetPickerViewModel : DisplayEntitiesThemeViewModel, IDisplayEntitiesDialogViewModel
{
    private readonly DisplayEntitiesPresetGroup group;

    public event Action<bool> CloseRequested;

    public ObservableCollection<DisplayEntitiesPresetMemberItem> Members { get; } = [];

    public string Title { get; }

    public string GroupTitle { get; }

    public DisplayEntitiesPresetMember SelectedMember { get; private set; }

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private string statusText = string.Empty;

    public DisplayEntitiesPresetPickerViewModel(DisplayEntitiesPresetCatalog catalog, string groupId, string title)
    {
        group = catalog?.Find(groupId);
        GroupTitle = group?.DisplayName ?? "预设展示实体组";
        Title = string.IsNullOrWhiteSpace(title) ? "选择" + GroupTitle : title;
        RefreshThemeBrushes();
        ApplyFilter();
    }

    partial void OnSearchTextChanged(string value)
    {
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        Members.Clear();
        if (group is null)
        {
            StatusText = "没有可用的预设成员";
            return;
        }
        string keyword = (SearchText ?? string.Empty).Trim();
        foreach (DisplayEntitiesPresetMember member in group.Members)
        {
            if (keyword.Length == 0
                || member.Id.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || member.DisplayName.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                Members.Add(new DisplayEntitiesPresetMemberItem(member));
            }
        }
        StatusText = $"{group.DisplayName}：{Members.Count}/{group.Members.Count}";
    }

    [RelayCommand]
    private void SelectMember(DisplayEntitiesPresetMemberItem item)
    {
        if (item?.Member is null)
        {
            return;
        }
        SelectedMember = item.Member;
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel()
    {
        SelectedMember = null;
        CloseRequested?.Invoke(false);
    }
}
