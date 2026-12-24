using CBHK.ViewModel.Component.DisplayEntitiesAnimation;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace CBHK.View.Component.DisplayEntitiesAnimation;

/// <summary>展示实体生成器的窗口对话框实现：公用提示框、标签编辑窗口与场景文件选择。</summary>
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

    public bool ShowTagEditor(DisplayEntitiesTagEditorViewModel editor)
    {
        DisplayEntitiesTagEditorView view = new(editor) { Owner = FindOwner() };
        return view.ShowDialog() == true;
    }

    private static Window FindOwner() => Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive) ?? Application.Current?.MainWindow;
}
