using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CBHK.CustomControl.VectorButton;
using CBHK.ViewModel.Generator;

namespace CBHK.View.Generator
{
    public partial class WrittenBookView
    {
        private void HandleSwitchWindowRequest()
        {
            if (workspaceEntries.Count == 0)
            {
                return;
            }
            if (SwitchWindowPopup.Visibility != Visibility.Visible)
            {
                PopulateSwitchWindowList();
                SwitchWindowPopup.Visibility = Visibility.Visible;
                return;
            }
            int index = activeEntry is null ? -1 : workspaceEntries.IndexOf(activeEntry);
            WrittenBookWorkspaceEntry next = workspaceEntries[(index + 1) % workspaceEntries.Count];
            ActivateEntry(next, updateLayout: true);
            PopulateSwitchWindowList();
        }

        private void PopulateSwitchWindowList()
        {
            SwitchWindowStack.Children.Clear();
            foreach (WrittenBookWorkspaceEntry entry in workspaceEntries)
            {
                bool active = ReferenceEquals(entry, activeEntry);
                string marker = active ? "▶ " : "　 ";
                string suffix = active ? "（活动）" : string.Empty;
                var button = new VectorFlatTextButton
                {
                    Height = 34,
                    Margin = new Thickness(0, 2, 0, 2),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 12,
                    Text = marker + entry.ViewModel.CurrentProjectDisplay + suffix
                };
                if (TryFindResource("VectorFlatTextButtonStyle") is Style flatStyle)
                {
                    button.Style = flatStyle;
                }
                WrittenBookWorkspaceEntry captured = entry;
                button.Click += (_, _) =>
                {
                    HideSwitchWindowPopup();
                    ActivateEntry(captured, updateLayout: true);
                };
                SwitchWindowStack.Children.Add(button);
            }
            ApplyZeroToolTipDelaysToTree(SwitchWindowStack);
        }

        private void HideSwitchWindowPopup()
        {
            SwitchWindowPopup.Visibility = Visibility.Collapsed;
        }
    }
}
