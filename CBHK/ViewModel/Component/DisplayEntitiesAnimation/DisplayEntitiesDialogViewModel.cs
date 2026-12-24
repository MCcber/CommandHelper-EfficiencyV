using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>
/// 通用提示框、确认框与输入框的统一视图模型：校验失败时保留窗口并显示 ErrorText，
/// 确认或取消时通过 CloseRequested 请求宿主关闭。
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
    private bool showInput;

    [ObservableProperty]
    private bool showCancel;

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
        ConfigureCommon(title, message, "确定", true, validate);
        InputText = initialText ?? string.Empty;
    }

    /// <summary>配置为确认模式。</summary>
    public void ConfigureConfirm(string title, string message, string confirmText)
    {
        ConfigureCommon(title, message, confirmText, true, null);
        InputText = string.Empty;
    }

    /// <summary>配置为消息提示模式。</summary>
    public void ConfigureMessage(string title, string message)
    {
        ConfigureCommon(title, message, "确定", false, null);
        InputText = string.Empty;
    }

    private void ConfigureCommon(string title, string message, string confirmText, bool showCancel, Func<string, string> validate)
    {
        Title = title;
        Message = message;
        ConfirmText = confirmText;
        ShowCancel = showCancel;
        ShowInput = validate is not null;
        ErrorText = string.Empty;
        Result = null;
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
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        CloseRequested?.Invoke(false);
    }
}
