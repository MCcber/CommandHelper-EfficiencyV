using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>选项弹窗中的一项：Id 是业务值，Label 是当前语言下的显示文本。</summary>
public sealed partial class DisplayEntitiesChoiceItem : ObservableObject
{
    public string Id { get; init; } = string.Empty;

    public string Label { get; init; } = string.Empty;

    [ObservableProperty]
    private bool isSelected;
}

/// <summary>选项弹窗的选项描述（业务 Id + 显示文本）。</summary>
public sealed class DisplayEntitiesChoiceOption
{
    public DisplayEntitiesChoiceOption(string id, string label)
    {
        Id = id ?? string.Empty;
        Label = label ?? string.Empty;
    }

    public string Id { get; }

    public string Label { get; }
}

/// <summary>
/// 通用提示框、确认框、输入框与三选保存确认的统一视图模型：校验失败时保留窗口并显示 ErrorText，
/// 确认/不保存/取消通过 CloseRequested 请求宿主关闭。
/// </summary>
public sealed partial class DisplayEntitiesDialogViewModel : DisplayEntitiesThemeViewModel, IDisplayEntitiesDialogViewModel
{
    private Func<string, string> validator;

    /// <summary>请求宿主关闭窗口；参数为对话框结果。</summary>
    public event Action<bool> CloseRequested;

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string message = string.Empty;

    [ObservableProperty]
    private string confirmText = "确定";

    [ObservableProperty]
    private string discardText = "不保存";

    [ObservableProperty]
    private bool showInput;

    [ObservableProperty]
    private bool showCancel;

    [ObservableProperty]
    private bool showDiscard;

    [ObservableProperty]
    private bool showSingleChoice;

    [ObservableProperty]
    private bool showMultiChoice;

    public ObservableCollection<DisplayEntitiesChoiceItem> ChoiceItems { get; } = [];

    /// <summary>多选模式确认后的已选业务 Id 列表。</summary>
    public IReadOnlyList<string> SelectedOptionIds { get; private set; } = Array.Empty<string>();

    public bool HasChoices => ShowSingleChoice || ShowMultiChoice;

    [ObservableProperty]
    private bool discardChosen;

    [ObservableProperty]
    private string inputText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string errorText = string.Empty;

    [ObservableProperty]
    private string result;

    /// <summary>错误文本是否非空，供视图显示行内错误。</summary>
    public bool HasError => !string.IsNullOrEmpty(ErrorText);

    /// <summary>配置为文本输入模式。</summary>
    public void ConfigurePrompt(string title, string message, string initialText, Func<string, string> validate)
    {
        ConfigureCommon(title, message, "确定", true, false, validate);
        InputText = initialText ?? string.Empty;
    }

    /// <summary>配置为确认模式。</summary>
    public void ConfigureConfirm(string title, string message, string confirmText)
    {
        ConfigureCommon(title, message, confirmText, true, false, null);
        InputText = string.Empty;
    }

    /// <summary>配置为消息提示模式。</summary>
    public void ConfigureMessage(string title, string message)
    {
        ConfigureCommon(title, message, "确定", false, false, null);
        InputText = string.Empty;
    }

    /// <summary>配置为三选保存确认模式（保存 / 不保存 / 取消）。</summary>
    public void ConfigureSaveChanges(string title, string message, string saveText = "保存", string discardText = "不保存")
    {
        ConfigureCommon(title, message, saveText, true, true, null);
        DiscardText = discardText;
        InputText = string.Empty;
    }

    /// <summary>配置为单选选项模式（按业务 Id 返回选中项）。</summary>
    public void ConfigureSingleChoice(string title, string message, IReadOnlyList<DisplayEntitiesChoiceOption> options, string selectedId = null)
    {
        ConfigureCommon(title, message, "确定", true, false, null);
        InputText = string.Empty;
        ShowSingleChoice = true;
        ShowMultiChoice = false;
        ChoiceItems.Clear();
        foreach (DisplayEntitiesChoiceOption option in options ?? [])
        {
            ChoiceItems.Add(new DisplayEntitiesChoiceItem
            {
                Id = option.Id,
                Label = option.Label,
                IsSelected = string.Equals(option.Id, selectedId, StringComparison.Ordinal),
            });
        }
        if (!ChoiceItems.Any(item => item.IsSelected) && ChoiceItems.Count > 0)
        {
            ChoiceItems[0].IsSelected = true;
        }
    }

    /// <summary>配置为多选选项模式（返回全部已选业务 Id）。</summary>
    public void ConfigureMultiChoice(string title, string message, IReadOnlyList<DisplayEntitiesChoiceOption> options, IEnumerable<string> selectedIds = null)
    {
        ConfigureCommon(title, message, "确定", true, false, null);
        InputText = string.Empty;
        ShowSingleChoice = false;
        ShowMultiChoice = true;
        HashSet<string> selected = new(selectedIds ?? [], StringComparer.OrdinalIgnoreCase);
        ChoiceItems.Clear();
        foreach (DisplayEntitiesChoiceOption option in options ?? [])
        {
            ChoiceItems.Add(new DisplayEntitiesChoiceItem
            {
                Id = option.Id,
                Label = option.Label,
                IsSelected = selected.Contains(option.Id),
            });
        }
    }

    [RelayCommand]
    private void SelectChoice(DisplayEntitiesChoiceItem item)
    {
        if (item is null || ShowMultiChoice)
        {
            return;
        }
        foreach (DisplayEntitiesChoiceItem choice in ChoiceItems)
        {
            choice.IsSelected = ReferenceEquals(choice, item);
        }
    }

    private void ConfigureCommon(string title, string message, string confirmText, bool showCancel, bool showDiscard, Func<string, string> validate)
    {
        Title = title;
        Message = message;
        ConfirmText = confirmText;
        ShowCancel = showCancel;
        ShowDiscard = showDiscard;
        ShowInput = validate is not null;
        ShowSingleChoice = false;
        ShowMultiChoice = false;
        ChoiceItems.Clear();
        SelectedOptionIds = Array.Empty<string>();
        ErrorText = string.Empty;
        Result = null;
        DiscardChosen = false;
        validator = validate;
    }

    partial void OnInputTextChanged(string value)
    {
        if (!string.IsNullOrEmpty(ErrorText))
        {
            ErrorText = string.Empty;
        }
    }

    [RelayCommand]
    private void Confirm()
    {
        if (ShowInput)
        {
            string input = InputText ?? string.Empty;
            string error = validator?.Invoke(input);
            if (!string.IsNullOrEmpty(error))
            {
                ErrorText = error;
                return;
            }
            Result = input.Trim();
        }
        else if (ShowSingleChoice)
        {
            DisplayEntitiesChoiceItem selected = ChoiceItems.FirstOrDefault(item => item.IsSelected);
            if (selected is null)
            {
                ErrorText = "请选择一个选项";
                return;
            }
            Result = selected.Id;
        }
        else if (ShowMultiChoice)
        {
            SelectedOptionIds = ChoiceItems.Where(item => item.IsSelected).Select(item => item.Id).ToList();
        }
        DiscardChosen = false;
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Discard()
    {
        Result = null;
        DiscardChosen = true;
        CloseRequested?.Invoke(false);
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        DiscardChosen = false;
        CloseRequested?.Invoke(false);
    }
}
