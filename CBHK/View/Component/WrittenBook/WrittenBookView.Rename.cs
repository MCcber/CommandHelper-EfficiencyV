using System;
using System.Windows;
using System.Windows.Input;

namespace CBHK.View.Generator
{
    public partial class WrittenBookView
    {
        private void BeginRenameEntry(WrittenBookWorkspaceEntry entry)
        {
            if (entry is null || entry.IsRenaming)
            {
                return;
            }
            entry.IsRenaming = true;
            entry.TitleEditor.Text = entry.ViewModel.EditableProjectName;
            entry.TitleText.Visibility = Visibility.Collapsed;
            entry.TitleEditor.Visibility = Visibility.Visible;
            Keyboard.Focus(entry.TitleEditor);
            entry.TitleEditor.Focus();
            entry.TitleEditor.SelectAll();
        }

        private void CommitRenameEntry(WrittenBookWorkspaceEntry entry)
        {
            if (entry is null || !entry.IsRenaming)
            {
                return;
            }
            entry.IsRenaming = false;
            string name = (entry.TitleEditor.Text ?? string.Empty).Trim();
            entry.TitleEditor.Visibility = Visibility.Collapsed;
            entry.TitleText.Visibility = Visibility.Visible;
            if (!string.IsNullOrEmpty(name))
            {
                entry.ViewModel.RenameProject(name);
            }
            RefreshSwitchWindowListIfVisible();
        }

        private void CancelRenameEntry(WrittenBookWorkspaceEntry entry)
        {
            if (entry is null || !entry.IsRenaming)
            {
                return;
            }
            entry.IsRenaming = false;
            entry.TitleEditor.Visibility = Visibility.Collapsed;
            entry.TitleText.Visibility = Visibility.Visible;
        }

        private void RefreshSwitchWindowListIfVisible()
        {
            if (SwitchWindowPopup.Visibility == Visibility.Visible)
            {
                PopulateSwitchWindowList();
            }
        }
    }
}
