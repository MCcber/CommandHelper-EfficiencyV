using System;
using System.Collections.Generic;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>展示实体生成器页面使用的对话框服务：文本输入校验、确认、消息提示、场景/解决方案文件选择与标签编辑。</summary>
public interface IDisplayEntitiesDialogService
{
    string Prompt(string title, string message, string initialText, Func<string, string> validate);

    bool Confirm(string title, string message, string confirmText);

    void ShowMessage(string title, string message);

    IReadOnlyList<string> PickSceneFiles(string title);

    /// <summary>选择外部 .mcsln 解决方案文件；取消返回 null。</summary>
    string PickSolutionFile(string title);

    bool ShowTagEditor(DisplayEntitiesTagEditorViewModel editor);
}
