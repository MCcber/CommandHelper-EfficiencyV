using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.IO;

namespace CBHK.ViewModel.Component.Datapack.HomePage
{
    public sealed record RecentProject(string FilePath, string Folder, DateTime Modified, bool IsPinned)
    {
        public string Name => Path.GetFileName(FilePath);
        public string PinHint => IsPinned ? "取消固定" : "固定项目";
    }

    public sealed partial class RecentGroup(string title, IReadOnlyList<RecentProject> items) : ObservableObject
    {
        public string Title { get; } = title;
        public IReadOnlyList<RecentProject> Items { get; } = items;

        [ObservableProperty]
        private bool isExpanded = true;

        [RelayCommand]
        private void Toggle()
        {
            IsExpanded = !IsExpanded;
        }
    }
}
