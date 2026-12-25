using CBHK.Model.DisplayEntitiesAnimation;
using System;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>关闭有未保存修改的场景时的三选结果。</summary>
public enum DisplayEntitiesSaveChangesChoice
{
    Save,
    Discard,
    Cancel,
}

/// <summary>展示实体生成器页面使用的对话框服务：文本输入校验、确认、消息提示、场景/解决方案文件选择、保存询问、预设成员选择与标签编辑。</summary>
public interface IDisplayEntitiesDialogService
{
    string Prompt(string title, string message, string initialText, Func<string, string> validate);

    bool Confirm(string title, string message, string confirmText);

    void ShowMessage(string title, string message);

    IReadOnlyList<string> PickSceneFiles(string title);

    /// <summary>选择外部 .mcsln 解决方案文件；取消返回 null。</summary>
    string PickSolutionFile(string title);

    /// <summary>关闭/离开有未保存修改的场景时询问「保存 / 不保存 / 取消」。</summary>
    DisplayEntitiesSaveChangesChoice ConfirmSaveChanges(string title, string message);

    /// <summary>选择模型源文件（.geo.json / .json）；取消返回 null。</summary>
    string PickModelSourceFile(string title, string initialDirectory);

    /// <summary>弹出模态窗从原版方块/物品预设组选择单个成员；取消返回 null。</summary>
    DisplayEntitiesPresetMember PickPresetMember(DisplayEntitiesPresetCatalog catalog, string groupId, string title);

    bool ShowTagEditor(DisplayEntitiesTagEditorViewModel editor);

    /// <summary>单选业务选项弹窗；取消返回 null。</summary>
    string PickSingleChoice(string title, string message, IReadOnlyList<DisplayEntitiesChoiceOption> options, string selectedId = null);

    /// <summary>多选业务选项弹窗（用于依赖项编辑等）；取消返回 null。</summary>
    IReadOnlyList<string> PickMultiChoice(string title, string message, IReadOnlyList<DisplayEntitiesChoiceOption> options, IReadOnlyCollection<string> selectedIds = null);

    /// <summary>选择附加脚本文件（.mcfunction，可多选）；取消返回 null。</summary>
    IReadOnlyList<string> PickScriptFiles(string title, string initialDirectory);

    /// <summary>展示本地只读文档窗。</summary>
    void ShowDocumentation(string title, string body);
}
