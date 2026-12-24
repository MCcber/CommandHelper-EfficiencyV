using CBHK.Model.DisplayEntitiesAnimation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace CBHK.ViewModel.Component.DisplayEntitiesAnimation;

/// <summary>在独立副本上编辑标签，写入成功后才更新对应的方案卡片。</summary>
public sealed partial class DisplayEntitiesTagEditorViewModel : DisplayEntitiesThemeViewModel, IDisplayEntitiesDialogViewModel
{
    private readonly DisplayEntitiesSolutionCard card;
    private readonly IDisplayEntitiesSolutionWorkspace solutionWorkspace;

    /// <summary>请求宿主关闭窗口；参数为对话框结果（保存成功或取消）。</summary>
    public event Action<bool> CloseRequested;

    public string SolutionName => card.Name;
    public ObservableCollection<string> Tags { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private string input = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    private string selectedTag;

    [ObservableProperty]
    private string error = string.Empty;

    public DisplayEntitiesTagEditorViewModel(DisplayEntitiesSolutionCard card, IDisplayEntitiesSolutionWorkspace solutionWorkspace)
    {
        this.card = card;
        this.solutionWorkspace = solutionWorkspace;
        Tags = [.. card.Tags];
        RefreshThemeBrushes();
    }

    partial void OnInputChanged(string value) => Error = string.Empty;

    private bool CanAdd() => !string.IsNullOrWhiteSpace(Input);

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add() => TryAdd();

    private bool TryAdd()
    {
        if (!CanAdd())
        {
            return false;
        }
        string tag = Input.Trim();
        if (Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
        {
            Error = "该标签已存在";
            return false;
        }
        Tags.Add(tag);
        SelectedTag = tag;
        Input = string.Empty;
        return true;
    }

    private bool CanRemove() => SelectedTag is not null;

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove()
    {
        Tags.Remove(SelectedTag);
        SelectedTag = null;
        Error = string.Empty;
    }

    public bool TrySave()
    {
        if (CanAdd() && !TryAdd())
        {
            return false;
        }
        if (Tags.SequenceEqual(card.Tags))
        {
            return true;
        }
        try
        {
            solutionWorkspace.SaveTags(card.FilePath, Tags);
            card.UpdateTags(Tags, File.GetLastWriteTime(card.FilePath));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or InvalidDataException)
        {
            Error = $"保存失败：{ex.Message}";
            return false;
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (TrySave())
        {
            CloseRequested?.Invoke(true);
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        CloseRequested?.Invoke(false);
    }
}
