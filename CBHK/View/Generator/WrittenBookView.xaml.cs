using CBHK.CustomControl.VectorButton;
using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Visual.MessageTip;
using CBHK.View.Component.WrittenBook;
using CBHK.ViewModel.Generator;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CBHK.View.Generator
{
    /// <summary>
    /// WrittenBookView.xaml 的交互逻辑：共享功能区绑定活动子窗口的 WrittenBookViewModel，
    /// 并管理应用内多窗口工作区（单窗口 / 全部重排 / 并排 / 拆分 / 切换）、专注与沉浸式窗口外观。
    /// 所有布局与显示状态仅存在于当前会话，不写入书稿 JSON、.wbproj 或应用设置。
    /// </summary>
    public partial class WrittenBookView
    {
        private enum WorkspaceLayoutMode { Single, Tiled, SideBySide }


        private static readonly Brush ActiveTitleBackground = CreateFrozenBrush(0xE7, 0xBC, 0x8A);
        private static readonly Brush IdleTitleBackground = CreateFrozenBrush(0xE9, 0xD9, 0xC3);
        private static readonly Brush ActiveTitleBorder = CreateFrozenBrush(0x8B, 0x5A, 0x2B);
        private static readonly Brush IdleTitleBorder = CreateFrozenBrush(0xC9, 0xB4, 0x8A);
        private static readonly Brush ActiveAccentBrush = CreateFrozenBrush(0x8B, 0x45, 0x13);

        private readonly List<WrittenBookWorkspaceEntry> workspaceEntries = [];
        private WrittenBookWorkspaceEntry activeEntry;
        private WorkspaceLayoutMode layoutMode = WorkspaceLayoutMode.Single;
        private long activationCounter;
        private bool shellInitialized;

        public WrittenBookView()
        {
            InitializeComponent();
            InitializeToolTipDelays();
        }


        /// <summary>活动子窗口的主编辑窗格（探针与窗口外壳共享的只读入口）。</summary>
        public WrittenBookEditorView ActiveEditor => activeEntry?.PrimaryEditor;

        private static bool IsInsideElement(DependencyObject source, DependencyObject ancestor) => CBHK.Utility.VisualTreeSearch.IsDescendantOf(source, ancestor);

        private static Brush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private void WrittenBookView_Loaded(object sender, RoutedEventArgs e)
        {
            // 启动时按工作区钳制窗口尺寸，避免高 DPI/小屏下功能区或状态栏被挤出屏幕。
            Rect workArea = SystemParameters.WorkArea;
            if (workArea.Width > 0 && Width > workArea.Width - 16)
            {
                Width = Math.Max(MinWidth, workArea.Width - 16);
            }
            if (workArea.Height > 0 && Height > workArea.Height - 16)
            {
                Height = Math.Max(MinHeight, workArea.Height - 16);
            }
            if (DataContext is WrittenBookViewModel viewModel)
            {
                InitializeWorkspaceShell(viewModel);
            }
        }

        private void InitializeWorkspaceShell(WrittenBookViewModel initialViewModel)
        {
            if (shellInitialized)
            {
                return;
            }
            shellInitialized = true;
            WrittenBookWorkspaceEntry entry = CreateWorkspaceEntry(initialViewModel);
            workspaceEntries.Add(entry);
            ActivateEntry(entry, updateLayout: false);
            ApplyLayout();
        }

        private WrittenBookWorkspaceEntry CreateWorkspaceEntry(WrittenBookViewModel vm)
        {
            if (vm.MessagePopup is null)
            {
                vm.MessagePopup = new MessagePopup(this);
            }

            var root = new Grid { DataContext = vm, Background = Brushes.Transparent };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var titleBorder = new Border
            {
                Height = 26,
                Background = IdleTitleBackground,
                BorderBrush = IdleTitleBorder,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Cursor = Cursors.Hand
            };
            var titleGrid = new Grid();
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var accent = new Border { Width = 4, Background = Brushes.Transparent };
            var titleText = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 4, 0),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x22))
            };
            titleText.SetBinding(TextBlock.TextProperty, new Binding(nameof(WrittenBookViewModel.CurrentProjectDisplay)) { Source = vm });
            var titleEditor = new TextBox
            {
                Height = 20,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 4, 0),
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x22)),
                Visibility = Visibility.Collapsed
            };
            var hint = new TextBlock
            {
                Text = "子窗口 · 共享功能区作用于活动窗口",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromRgb(0x66, 0x55, 0x44))
            };
            var closeButton = new VectorFlatTextButton
            {
                Width = 26,
                Height = 22,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Focusable = false,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                Text = "×",
                ToolTip = "关闭子窗口",
                Visibility = Visibility.Collapsed
            };
            if (TryFindResource("VectorFlatTextButtonStyle") is Style closeStyle)
            {
                closeButton.Style = closeStyle;
            }
            Grid.SetColumn(accent, 0);
            Grid.SetColumn(titleText, 1);
            Grid.SetColumn(titleEditor, 1);
            Grid.SetColumn(hint, 2);
            Grid.SetColumn(closeButton, 3);
            titleGrid.Children.Add(accent);
            titleGrid.Children.Add(titleText);
            titleGrid.Children.Add(titleEditor);
            titleGrid.Children.Add(hint);
            titleGrid.Children.Add(closeButton);
            titleBorder.Child = titleGrid;
            Grid.SetRow(titleBorder, 0);
            root.Children.Add(titleBorder);

            var contentGrid = new Grid();
            var primaryColumn = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            var splitColumn = new ColumnDefinition { Width = new GridLength(0) };
            contentGrid.ColumnDefinitions.Add(primaryColumn);
            contentGrid.ColumnDefinitions.Add(splitColumn);
            var primaryEditor = new WrittenBookEditorView { DataContext = vm };
            Grid.SetColumn(primaryEditor, 0);
            contentGrid.Children.Add(primaryEditor);
            Grid.SetRow(contentGrid, 1);
            root.Children.Add(contentGrid);

            var entry = new WrittenBookWorkspaceEntry
            {
                ViewModel = vm,
                Root = root,
                TitleBorder = titleBorder,
                ActiveAccent = accent,
                TitleText = titleText,
                TitleEditor = titleEditor,
                CloseButton = closeButton,
                ContentGrid = contentGrid,
                PrimaryColumn = primaryColumn,
                SplitColumn = splitColumn,
                PrimaryEditor = primaryEditor
            };

            closeButton.Click += (_, e) =>
            {
                e.Handled = true;
                CloseWorkspaceEntry(entry);
            };
            titleEditor.PreviewKeyDown += (_, e) =>
            {
                if (!entry.IsRenaming)
                {
                    return;
                }
                if (e.Key == Key.Enter)
                {
                    CommitRenameEntry(entry);
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    CancelRenameEntry(entry);
                    e.Handled = true;
                }
            };
            titleEditor.LostKeyboardFocus += (_, _) =>
            {
                if (entry.IsRenaming)
                {
                    CommitRenameEntry(entry);
                }
            };
            titleBorder.MouseLeftButtonDown += (_, e) =>
            {
                if (e.OriginalSource is DependencyObject titleSource && (IsInsideElement(titleSource, closeButton) || IsInsideElement(titleSource, hint)))
                {
                    return;
                }
                if (!ReferenceEquals(activeEntry, entry))
                {
                    ActivateEntry(entry, updateLayout: false);
                }
                if (entry.IsRenaming)
                {
                    e.Handled = true;
                    return;
                }
                if (e.OriginalSource is DependencyObject renameSource && !IsInsideElement(renameSource, titleText) && IsInsideElement(renameSource, titleEditor))
                {
                    e.Handled = true;
                    return;
                }
                BeginRenameEntry(entry);
                e.Handled = true;
            };
            root.PreviewMouseDown += (_, e) =>
            {
                if (e.OriginalSource is DependencyObject pressSource && IsInsideElement(pressSource, closeButton))
                {
                    return;
                }
                if (!ReferenceEquals(activeEntry, entry))
                {
                    ActivateEntry(entry, updateLayout: false);
                }
            };
            root.AddHandler(UIElement.PreviewGotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, _) =>
            {
                if (!ReferenceEquals(activeEntry, entry))
                {
                    ActivateEntry(entry, updateLayout: false);
                }
            }), true);

            AttachWorkspaceEvents(entry);
            ApplyZeroToolTipDelaysToTree(titleGrid);
            return entry;
        }




        private void WrittenBookView_Closing(object sender, CancelEventArgs e)
        {
            if (e.Cancel) return;
            foreach (WrittenBookWorkspaceEntry entry in workspaceEntries)
            {
                WrittenBookViewModel viewModel = entry.ViewModel;
                string promptName = (viewModel.CurrentProjectDisplay ?? string.Empty).TrimStart('●', ' ');
                if (viewModel.PromptSavePendingChanges("关闭成书工程",
                    "工程“" + promptName + "”的左侧树视图数据已更改，是否保存工程文件？"))
                {
                    continue;
                }
                e.Cancel = true;
                ActivateEntry(entry, updateLayout: true);
                return;
            }
            if (immersiveWindowActive)
            {
                ApplyImmersiveWindowState(false);
            }
            foreach (WrittenBookWorkspaceEntry entry in workspaceEntries)
            {
                foreach (Action unsubscribe in entry.Unsubscribers)
                {
                    unsubscribe();
                }
                entry.Unsubscribers.Clear();
                entry.ViewModel.DetachProject();
            }
        }

    }
}
