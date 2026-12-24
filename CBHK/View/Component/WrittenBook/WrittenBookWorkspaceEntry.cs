using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Controls;
using CBHK.CustomControl.VectorButton;
using CBHK.View.Component.WrittenBook;
using CBHK.ViewModel.Generator;

namespace CBHK.View.Generator
{
    /// <summary>一个成书工作区子窗口（标题横条、主/拆编辑窗格与事件订阅）。</summary>
    internal sealed class WrittenBookWorkspaceEntry
    {
        public WrittenBookViewModel ViewModel { get; set; }
        public Grid Root { get; set; }
        public Border TitleBorder { get; set; }
        public Border ActiveAccent { get; set; }
        public TextBlock TitleText { get; set; }
        public TextBox TitleEditor { get; set; }
        public bool IsRenaming { get; set; }
        public VectorFlatTextButton CloseButton { get; set; }
        public Grid ContentGrid { get; set; }
        public ColumnDefinition PrimaryColumn { get; set; }
        public ColumnDefinition SplitColumn { get; set; }
        public WrittenBookEditorView PrimaryEditor { get; set; }
        public WrittenBookEditorView SplitEditor { get; set; }
        public bool HasSplit { get; set; }
        public long LastActivated { get; set; }
        public PropertyChangedEventHandler VmPropertyChangedHandler { get; set; }
        public List<Action> Unsubscribers { get; } = [];
    }
}
