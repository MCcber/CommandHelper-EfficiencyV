using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;

namespace CBHK.View.Component.DisplayEntitiesAnimation;

/// <summary>展示实体生成器的窗口对话框实现：公用提示框、保存三选、标签编辑窗口、场景/解决方案/模型文件选择与原版预设成员选择。</summary>
public sealed class DisplayEntitiesDialogService : IDisplayEntitiesDialogService
{
    public string Prompt(string title, string message, string initialText, Func<string, string> validate)
    {
        DisplayEntitiesDialogViewModel viewModel = new();
        viewModel.ConfigurePrompt(title, message, initialText, validate);
        DisplayEntityDialog dialog = new(viewModel) { Owner = FindOwner() };
        return dialog.ShowDialog() == true ? viewModel.Result : null;
    }

    public bool Confirm(string title, string message, string confirmText)
    {
        DisplayEntitiesDialogViewModel viewModel = new();
        viewModel.ConfigureConfirm(title, message, confirmText);
        DisplayEntityDialog dialog = new(viewModel) { Owner = FindOwner() };
        return dialog.ShowDialog() == true;
    }

    public void ShowMessage(string title, string message)
    {
        DisplayEntitiesDialogViewModel viewModel = new();
        viewModel.ConfigureMessage(title, message);
        DisplayEntityDialog dialog = new(viewModel) { Owner = FindOwner() };
        dialog.ShowDialog();
    }

    public DisplayEntitiesSaveChangesChoice ConfirmSaveChanges(string title, string message)
    {
        DisplayEntitiesDialogViewModel viewModel = new();
        viewModel.ConfigureSaveChanges(title, message);
        DisplayEntityDialog dialog = new(viewModel) { Owner = FindOwner() };
        bool? result = dialog.ShowDialog();
        if (result == true)
        {
            return DisplayEntitiesSaveChangesChoice.Save;
        }
        return viewModel.DiscardChosen ? DisplayEntitiesSaveChangesChoice.Discard : DisplayEntitiesSaveChangesChoice.Cancel;
    }

    public string PickSolutionFile(string title)
    {
        OpenFileDialog dialog = new()
        {
            Title = string.IsNullOrEmpty(title) ? "导入解决方案" : title,
            Filter = "展示实体解决方案 (*.mcsln)|*.mcsln",
            Multiselect = false
        };
        Window owner = FindOwner();
        bool? result = owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        return result == true ? dialog.FileName : null;
    }

    public IReadOnlyList<string> PickSceneFiles(string title)
    {
        OpenFileDialog dialog = new()
        {
            Title = string.IsNullOrEmpty(title) ? "添加现有场景" : title,
            Filter = "展示实体场景 (*.mcscene)|*.mcscene",
            Multiselect = true
        };
        Window owner = FindOwner();
        bool? result = owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        return result == true ? dialog.FileNames : null;
    }

    public string PickModelSourceFile(string title, string initialDirectory)
    {
        OpenFileDialog dialog = new()
        {
            Title = string.IsNullOrEmpty(title) ? "选择模型源" : title,
            Filter = "模型源 (*.geo.json;*.json)|*.geo.json;*.json|所有文件 (*.*)|*.*",
            Multiselect = false
        };
        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }
        Window owner = FindOwner();
        bool? result = owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        return result == true ? dialog.FileName : null;
    }

    public DisplayEntitiesPresetMember PickPresetMember(DisplayEntitiesPresetCatalog catalog, string groupId, string title)
    {
        DisplayEntitiesPresetPickerViewModel viewModel = new(catalog, groupId, title);
        DisplayEntitiesPresetPickerView view = new(viewModel) { Owner = FindOwner() };
        bool? result = view.ShowDialog();
        return result == true ? viewModel.SelectedMember : null;
    }

    public bool ShowTagEditor(DisplayEntitiesTagEditorViewModel editor)
    {
        DisplayEntitiesTagEditorView view = new(editor) { Owner = FindOwner() };
        return view.ShowDialog() == true;
    }

    public string PickSingleChoice(string title, string message, IReadOnlyList<DisplayEntitiesChoiceOption> options, string selectedId = null)
    {
        DisplayEntitiesDialogViewModel viewModel = new();
        viewModel.ConfigureSingleChoice(title, message, options, selectedId);
        DisplayEntityDialog dialog = new(viewModel) { Owner = FindOwner() };
        return dialog.ShowDialog() == true ? viewModel.Result : null;
    }

    public IReadOnlyList<string> PickMultiChoice(string title, string message, IReadOnlyList<DisplayEntitiesChoiceOption> options, IReadOnlyCollection<string> selectedIds = null)
    {
        DisplayEntitiesDialogViewModel viewModel = new();
        viewModel.ConfigureMultiChoice(title, message, options, selectedIds);
        DisplayEntityDialog dialog = new(viewModel) { Owner = FindOwner() };
        return dialog.ShowDialog() == true ? viewModel.SelectedOptionIds : null;
    }

    public IReadOnlyList<string> PickScriptFiles(string title, string initialDirectory)
    {
        OpenFileDialog dialog = new()
        {
            Title = string.IsNullOrEmpty(title) ? "附加脚本" : title,
            Filter = "函数脚本 (*.mcfunction)|*.mcfunction|所有文件 (*.*)|*.*",
            Multiselect = true
        };
        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }
        Window owner = FindOwner();
        bool? result = owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        return result == true ? dialog.FileNames : null;
    }

    public void ShowDocumentation(string title, string body)
    {
        ShowMessage(string.IsNullOrEmpty(title) ? "文档" : title, body);
    }

    private static Window FindOwner() => Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? Application.Current?.MainWindow;
}
