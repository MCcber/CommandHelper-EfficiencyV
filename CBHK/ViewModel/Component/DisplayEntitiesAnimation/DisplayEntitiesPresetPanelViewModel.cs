using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.Constant;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>
/// 原版方块/物品预设组控制器：从文件树上下文二级菜单触发，先确保有活动场景，
/// 再弹出模态选择窗让用户挑选全部原版成员之一并实例化对应的 BlockDisplayer / ItemDisplayer。
/// </summary>
public sealed partial class DisplayEntitiesPresetPanelViewModel : ObservableObject
{
    private readonly Resource resource;
    private readonly IDisplayEntitiesDialogService dialogs;
    private readonly Func<DisplayEntitiesSceneTab> getActiveTab;
    private readonly Func<DisplayEntitiesFileNode> getContextFileNode;
    private readonly Action<string> openSceneFile;
    private readonly Action<DisplayEntitiesPresetMember> onSelect;
    private readonly Action<string> report;
    private readonly Dictionary<string, DisplayEntitiesPresetCatalog> catalogs = new(StringComparer.OrdinalIgnoreCase);

    public DisplayEntitiesPresetPanelViewModel(
        Resource resource,
        IDisplayEntitiesDialogService dialogs,
        Func<DisplayEntitiesSceneTab> getActiveTab,
        Func<DisplayEntitiesFileNode> getContextFileNode,
        Action<string> openSceneFile,
        Action<DisplayEntitiesPresetMember> onSelect,
        Action<string> report)
    {
        this.resource = resource;
        this.dialogs = dialogs;
        this.getActiveTab = getActiveTab;
        this.getContextFileNode = getContextFileNode;
        this.openSceneFile = openSceneFile;
        this.onSelect = onSelect;
        this.report = report;
    }

    /// <summary>预加载指定版本的预设目录（活动场景切换时调用）。</summary>
    public void SetVersion(string targetVersion)
    {
        GetCatalog(targetVersion);
    }

    [RelayCommand]
    private void PickGroup(string groupId)
    {
        DisplayEntitiesFileNode context = getContextFileNode?.Invoke();
        if (context is { IsDirectory: false }
            && context.Name.EndsWith(".mcscene", StringComparison.OrdinalIgnoreCase))
        {
            DisplayEntitiesSceneTab active = getActiveTab?.Invoke();
            if (active is null || !DisplayEntitiesPathUtility.IsSamePath(active.FilePath, context.FullPath))
            {
                openSceneFile?.Invoke(context.FullPath);
            }
        }

        DisplayEntitiesSceneTab tab = getActiveTab?.Invoke();
        if (tab is null)
        {
            report?.Invoke("请先打开或新建一个场景");
            return;
        }

        DisplayEntitiesPresetCatalog catalog = GetCatalog(tab.Session.Settings.TargetVersion);
        DisplayEntitiesPresetGroup group = catalog?.Find(groupId);
        if (group is null || group.Members.Count == 0)
        {
            report?.Invoke("没有可用的原版预设成员");
            return;
        }

        DisplayEntitiesPresetMember member = dialogs.PickPresetMember(catalog, groupId, group.DisplayName + "（原版全部成员）");
        if (member is null)
        {
            return;
        }
        onSelect?.Invoke(member);
        string entity = member.Kind == DisplayEntitiesAnimationNodeKind.ItemDisplayer
            ? "minecraft:item_display"
            : "minecraft:block_display";
        report?.Invoke($"已实例化 {entity}：{member.Id}");
    }

    private DisplayEntitiesPresetCatalog GetCatalog(string targetVersion)
    {
        string version = string.IsNullOrWhiteSpace(targetVersion)
            ? DisplayEntitiesSceneSettings.DefaultTargetVersion
            : targetVersion.Trim();
        if (catalogs.TryGetValue(version, out DisplayEntitiesPresetCatalog cached))
        {
            return cached;
        }
        DisplayEntitiesPresetCatalog loaded = DisplayEntitiesPresetGroupCatalog.Load(resource, version);
        catalogs[version] = loaded;
        return loaded;
    }
}
