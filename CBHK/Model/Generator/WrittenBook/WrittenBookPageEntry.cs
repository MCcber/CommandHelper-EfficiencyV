using CommunityToolkit.Mvvm.ComponentModel;
using System;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>页面面板里的页面摘要行，用于展示与拖拽重排。</summary>
    public partial class WrittenBookPageEntry : ObservableObject
    {
        public int Index { get; init; }

        public Guid PageId { get; init; }

        public WrittenBookPageKind Kind { get; init; }

        [ObservableProperty]
        private string title = string.Empty;

        [ObservableProperty]
        private string preview = string.Empty;

        [ObservableProperty]
        private bool isActive;

        public string DisplayTitle => Title + (Kind == WrittenBookPageKind.Toc ? " · 目录页" : " · 正文页");
    }
}
