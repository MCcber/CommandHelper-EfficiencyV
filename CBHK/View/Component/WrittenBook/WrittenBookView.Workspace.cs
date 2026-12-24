using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CBHK.CustomControl.VectorButton;
using CBHK.View.Component.WrittenBook;
using CBHK.ViewModel.Generator;

namespace CBHK.View.Generator
{
    public partial class WrittenBookView
    {
        private void AttachWorkspaceEvents(WrittenBookWorkspaceEntry entry)
        {
            WrittenBookViewModel vm = entry.ViewModel;
            entry.VmPropertyChangedHandler = (_, e) => OnEntryViewModelPropertyChanged(entry, e);
            vm.PropertyChanged += entry.VmPropertyChangedHandler;
            entry.Unsubscribers.Add(() => vm.PropertyChanged -= entry.VmPropertyChangedHandler);

            Action newWindow = () => RunForActiveVm(vm, () => CreateNewWorkspaceWindow());
            Action arrange = () => RunForActiveVm(vm, () => ArrangeAllWorkspaceWindows());
            Action split = () => RunForActiveVm(vm, () => ToggleSplitForActiveEntry());
            Action sideBySide = () => RunForActiveVm(vm, () => ShowSideBySideWorkspace());
            Action switchWindow = () => RunForActiveVm(vm, () => HandleSwitchWindowRequest());
            vm.NewWorkspaceWindowRequested += newWindow;
            vm.ArrangeWorkspaceWindowsRequested += arrange;
            vm.ToggleWorkspaceSplitRequested += split;
            vm.SideBySideWorkspaceRequested += sideBySide;
            vm.SwitchWorkspaceWindowRequested += switchWindow;
            entry.Unsubscribers.Add(() => vm.NewWorkspaceWindowRequested -= newWindow);
            entry.Unsubscribers.Add(() => vm.ArrangeWorkspaceWindowsRequested -= arrange);
            entry.Unsubscribers.Add(() => vm.ToggleWorkspaceSplitRequested -= split);
            entry.Unsubscribers.Add(() => vm.SideBySideWorkspaceRequested -= sideBySide);
            entry.Unsubscribers.Add(() => vm.SwitchWorkspaceWindowRequested -= switchWindow);

            Action zoomFit = () => FitPageWidthForEntry(entry);
            vm.ZoomFitRequested += zoomFit;
            entry.Unsubscribers.Add(() => vm.ZoomFitRequested -= zoomFit);
        }

        private void RunForActiveVm(WrittenBookViewModel sender, Action action)
        {
            if (ReferenceEquals(sender, DataContext))
            {
                action();
            }
        }

        private void FitPageWidthForEntry(WrittenBookWorkspaceEntry entry)
        {
            double viewportWidth = entry.PrimaryEditor?.PreviewViewportWidth ?? 0;
            if (double.IsNaN(viewportWidth) || viewportWidth <= 0)
            {
                entry.ViewModel.SetZoom(100);
                return;
            }
            // 单页宽 540，加预览留白 40 与滚动条余量 24；只调整缩放，不改变页面内容。
            double contentWidth = CBHK.Model.Generator.WrittenBook.WrittenBookPageMetrics.PageWidth + 40 + 24;
            double percent = Math.Clamp(viewportWidth / contentWidth * 100.0, 50, 200);
            entry.ViewModel.SetZoom(percent);
        }

        private void OnEntryViewModelPropertyChanged(WrittenBookWorkspaceEntry entry, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(WrittenBookViewModel.IsImmersiveReader))
            {
                if (ReferenceEquals(entry, activeEntry))
                {
                    ApplyImmersiveWindowState(entry.ViewModel.IsImmersiveReader);
                }
                RefreshEntryVisualState();
                UpdateSplitPresentation(entry);
            }
            else if (e.PropertyName == nameof(WrittenBookViewModel.IsSplitView))
            {
                UpdateSplitPresentation(entry);
            }
            else if (e.PropertyName == nameof(WrittenBookViewModel.CurrentProjectDisplay))
            {
                RefreshSwitchWindowListIfVisible();
            }
        }


        private void ActivateEntry(WrittenBookWorkspaceEntry entry, bool updateLayout)
        {
            if (entry is null || !workspaceEntries.Contains(entry))
            {
                return;
            }
            if (activeEntry is not null && !ReferenceEquals(activeEntry, entry) && activeEntry.ViewModel.IsImmersiveReader)
            {
                activeEntry.ViewModel.IsImmersiveReader = false;
            }
            activeEntry = entry;
            entry.LastActivated = ++activationCounter;
            foreach (WrittenBookWorkspaceEntry item in workspaceEntries)
            {
                item.ViewModel.IsWorkspaceActive = ReferenceEquals(item, entry);
            }
            DataContext = entry.ViewModel;
            if (!entry.HasSplit) entry.PrimaryEditor?.ActivateTree();
            RefreshEntryVisualState();
            if (updateLayout && layoutMode is WorkspaceLayoutMode.Single or WorkspaceLayoutMode.SideBySide)
            {
                ApplyLayout();
            }
        }

        private void RefreshEntryVisualState()
        {
            foreach (WrittenBookWorkspaceEntry entry in workspaceEntries)
            {
                bool active = ReferenceEquals(entry, activeEntry);
                entry.ViewModel.IsWorkspaceActive = active;
                entry.ActiveAccent.Background = active ? ActiveAccentBrush : Brushes.Transparent;
                entry.TitleBorder.Background = active ? ActiveTitleBackground : IdleTitleBackground;
                entry.TitleBorder.BorderBrush = active ? ActiveTitleBorder : IdleTitleBorder;
                entry.TitleBorder.Visibility = entry.ViewModel.IsImmersiveReader ? Visibility.Collapsed : Visibility.Visible;
                if (entry.CloseButton is not null)
                {
                    entry.CloseButton.Visibility = workspaceEntries.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                }
                UpdateSplitPresentation(entry);
            }
        }

        /// <summary>
        /// 关闭一个子窗口：脏工程先确认；清理两个可能存在的编辑窗格与事件订阅；
        /// 移除后按最近使用顺序切换活动窗口，并重算平铺/并排/单窗口布局。至少保留一个子窗口。
        /// </summary>
        private void CloseWorkspaceEntry(WrittenBookWorkspaceEntry entry)
        {
            if (entry is null || !workspaceEntries.Contains(entry) || workspaceEntries.Count <= 1)
            {
                return;
            }
            WrittenBookViewModel vm = entry.ViewModel;
            if (vm is null)
            {
                return;
            }
            string promptName = (vm.CurrentProjectDisplay ?? string.Empty).TrimStart('●', ' ');
            if (!vm.PromptSavePendingChanges("关闭子窗口",
                "子窗口“" + promptName + "”的左侧树视图数据已更改，是否保存工程文件？"))
            {
                ActivateEntry(entry, updateLayout: true);
                return;
            }
            string closedDisplay = promptName;
            bool wasActive = ReferenceEquals(entry, activeEntry);
            if (wasActive && vm.IsImmersiveReader)
            {
                ApplyImmersiveWindowState(false);
                vm.IsImmersiveReader = false;
            }

            if (entry.SplitEditor is not null)
            {
                try { entry.SplitEditor.DetachFromViewModel(); } catch { }
                entry.ContentGrid.Children.Remove(entry.SplitEditor);
                entry.SplitEditor = null;
            }
            entry.HasSplit = false;
            if (entry.PrimaryEditor is not null)
            {
                try { entry.PrimaryEditor.DetachFromViewModel(); } catch { }
                entry.ContentGrid.Children.Remove(entry.PrimaryEditor);
            }
            foreach (Action unsubscribe in entry.Unsubscribers)
            {
                unsubscribe();
            }
            entry.Unsubscribers.Clear();
            entry.VmPropertyChangedHandler = null;
            SubWindowHost.Children.Remove(entry.Root);
            workspaceEntries.Remove(entry);
            vm.DetachProject();
            vm.IsSplitView = false;
            vm.IsWorkspaceActive = false;

            if (SwitchWindowPopup.Visibility == Visibility.Visible)
            {
                HideSwitchWindowPopup();
            }
            if (wasActive)
            {
                activeEntry = null;
            }
            if ((layoutMode == WorkspaceLayoutMode.SideBySide && workspaceEntries.Count < 2)
                || (layoutMode == WorkspaceLayoutMode.Tiled && workspaceEntries.Count <= 1))
            {
                layoutMode = WorkspaceLayoutMode.Single;
            }
            if (wasActive)
            {
                WrittenBookWorkspaceEntry replacement = workspaceEntries.OrderByDescending(item => item.LastActivated).FirstOrDefault();
                if (replacement is not null)
                {
                    ActivateEntry(replacement, updateLayout: false);
                }
            }
            ApplyLayout();
            activeEntry?.ViewModel.LogMessage("已关闭子窗口：" + closedDisplay);
        }

        private static void UpdateSplitPresentation(WrittenBookWorkspaceEntry entry)
        {
            bool showSplit = entry.HasSplit && entry.SplitEditor is not null && !entry.ViewModel.IsImmersiveReader;
            if (entry.SplitEditor is not null)
            {
                entry.SplitEditor.Visibility = showSplit ? Visibility.Visible : Visibility.Collapsed;
            }
            entry.SplitColumn.Width = showSplit ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            entry.PrimaryColumn.Width = new GridLength(1, GridUnitType.Star);
        }

        private void ApplyLayout()
        {
            SubWindowHost.Children.Clear();
            SubWindowHost.RowDefinitions.Clear();
            SubWindowHost.ColumnDefinitions.Clear();
            foreach (WrittenBookWorkspaceEntry entry in workspaceEntries)
            {
                entry.Root.Margin = new Thickness(0);
            }

            RefreshEntryVisualState();
            if (activeEntry is null)
            {
                return;
            }

            if (layoutMode == WorkspaceLayoutMode.Tiled && workspaceEntries.Count > 0)
            {
                int count = workspaceEntries.Count;
                int columns = Math.Min(2, count);
                int rows = (int)Math.Ceiling(count / (double)columns);
                for (int c = 0; c < columns; c++)
                {
                    SubWindowHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                }
                for (int r = 0; r < rows; r++)
                {
                    SubWindowHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                }
                for (int i = 0; i < count; i++)
                {
                    WrittenBookWorkspaceEntry entry = workspaceEntries[i];
                    entry.Root.Margin = new Thickness(2);
                    Grid.SetRow(entry.Root, i / columns);
                    Grid.SetColumn(entry.Root, i % columns);
                    SubWindowHost.Children.Add(entry.Root);
                }
                return;
            }

            if (layoutMode == WorkspaceLayoutMode.SideBySide && workspaceEntries.Count >= 2)
            {
                SubWindowHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                SubWindowHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                SubWindowHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                WrittenBookWorkspaceEntry other = workspaceEntries
                    .Where(item => !ReferenceEquals(item, activeEntry))
                    .OrderByDescending(item => item.LastActivated)
                    .First();
                activeEntry.Root.Margin = new Thickness(0, 0, 2, 0);
                other.Root.Margin = new Thickness(2, 0, 0, 0);
                Grid.SetRow(activeEntry.Root, 0);
                Grid.SetColumn(activeEntry.Root, 0);
                Grid.SetRow(other.Root, 0);
                Grid.SetColumn(other.Root, 1);
                SubWindowHost.Children.Add(activeEntry.Root);
                SubWindowHost.Children.Add(other.Root);
                return;
            }

            // 单窗口（以及并排查看在不足两个窗口时的退化形态）：只显示活动子窗口。
            SubWindowHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            SubWindowHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(activeEntry.Root, 0);
            Grid.SetColumn(activeEntry.Root, 0);
            SubWindowHost.Children.Add(activeEntry.Root);
        }

        private void CreateNewWorkspaceWindow()
        {
            if (activeEntry is null)
            {
                return;
            }
            WrittenBookViewModel sibling = activeEntry.ViewModel.CreateWorkspaceSibling();
            WrittenBookWorkspaceEntry entry = CreateWorkspaceEntry(sibling);
            workspaceEntries.Add(entry);
            ActivateEntry(entry, updateLayout: false);
            ApplyLayout();
            sibling.LogMessage($"已新建窗口：{sibling.CurrentProjectDisplay}");
        }

        private void ArrangeAllWorkspaceWindows()
        {
            if (workspaceEntries.Count == 0)
            {
                return;
            }
            layoutMode = WorkspaceLayoutMode.Tiled;
            ApplyLayout();
            activeEntry?.ViewModel.LogMessage($"已全部重排 {workspaceEntries.Count} 个子窗口（每行最多两列等分）");
        }

        private void ShowSideBySideWorkspace()
        {
            if (workspaceEntries.Count < 2)
            {
                activeEntry?.ViewModel.LogMessage("至少需要两个子窗口才能并排查看");
                return;
            }
            layoutMode = WorkspaceLayoutMode.SideBySide;
            ApplyLayout();
            activeEntry?.ViewModel.LogMessage("已并排查看最近使用的两个子窗口");
        }

        private void ToggleSplitForActiveEntry()
        {
            WrittenBookWorkspaceEntry entry = activeEntry;
            if (entry is null)
            {
                return;
            }
            if (entry.HasSplit)
            {
                if (entry.SplitEditor is not null)
                {
                    entry.SplitEditor.DetachFromViewModel();
                    entry.ContentGrid.Children.Remove(entry.SplitEditor);
                    entry.SplitEditor = null;
                }
                entry.HasSplit = false;
                entry.ViewModel.IsSplitView = false;
                entry.PrimaryEditor?.ActivateTree();
                entry.ViewModel.LogMessage("已合并拆分窗格");
                UpdateSplitPresentation(entry);
                return;
            }

            var splitEditor = new WrittenBookEditorView { DataContext = entry.ViewModel, Margin = new Thickness(1, 0, 0, 0) };
            Grid.SetColumn(splitEditor, 1);
            entry.ContentGrid.Children.Add(splitEditor);
            entry.SplitEditor = splitEditor;
            entry.HasSplit = true;
            entry.ViewModel.IsSplitView = true;
            entry.ViewModel.LogMessage("已拆分当前窗口：左右窗格共享工程数据、当前页与撤销栈");
            UpdateSplitPresentation(entry);
        }
    }
}
