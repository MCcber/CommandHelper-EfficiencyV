using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using CBHK.ViewModel.Generator;

namespace CBHK.View.Generator
{
    public partial class WrittenBookView
    {
        private void WrittenBookView_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (DataContext is not WrittenBookViewModel viewModel)
            {
                return;
            }
            ModifierKeys modifiers = Keyboard.Modifiers;
            bool controlOnly = modifiers == ModifierKeys.Control;
            bool controlShift = modifiers == (ModifierKeys.Control | ModifierKeys.Shift);
            if (controlOnly && e.Key == Key.Z)
            {
                if (viewModel.CanUndo)
                {
                    viewModel.UndoCommand.Execute(null);
                }
                e.Handled = true;
            }
            else if ((controlOnly && e.Key == Key.Y) || (controlShift && e.Key == Key.Z))
            {
                if (viewModel.CanRedo)
                {
                    viewModel.RedoCommand.Execute(null);
                }
                e.Handled = true;
            }
            else if (controlOnly && e.Key == Key.S)
            {
                viewModel.SaveProjectCommand.Execute(null);
                e.Handled = true;
            }
            else if (controlShift && e.Key == Key.S)
            {
                viewModel.SaveProjectAsCommand.Execute(null);
                e.Handled = true;
            }
            else if (controlOnly && e.Key == Key.O)
            {
                viewModel.OpenProjectCommand.Execute(null);
                e.Handled = true;
            }
            else if (controlOnly && e.Key == Key.N)
            {
                viewModel.NewProjectCommand.Execute(null);
                e.Handled = true;
            }
            else if (controlOnly && e.Key == Key.F)
            {
                viewModel.ShowFindCommand.Execute(null);
                e.Handled = true;
            }
            else if (controlOnly && e.Key == Key.H)
            {
                viewModel.ShowReplaceCommand.Execute(null);
                e.Handled = true;
            }
            if (e.Handled)
            {
                return;
            }

            if (activeEntry is { IsRenaming: true } && (e.Key == Key.Escape || e.Key == Key.Enter))
            {
                return;
            }

            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (SwitchWindowPopup.Visibility == Visibility.Visible)
                {
                    HideSwitchWindowPopup();
                }
                else if (viewModel.IsImmersiveReader)
                {
                    viewModel.IsImmersiveReader = false;
                }
                else if (viewModel.IsFocusMode)
                {
                    viewModel.IsFocusMode = false;
                }
                else if (viewModel.IsFormulaPanelOpen || viewModel.IsSymbolPanelOpen || viewModel.IsNumberingPanelOpen)
                {
                    viewModel.CloseInsertPanelsCommand.Execute(null);
                }
                else
                {
                    e.Handled = false;
                }
                return;
            }

            // 正在左侧树文本框中输入时不抢占方向键 / PageUp / PageDown。
            if (Keyboard.FocusedElement is TextBoxBase)
            {
                return;
            }
            if (activeEntry?.PrimaryEditor is not null && activeEntry.PrimaryEditor.HandleNavigationKey(e.Key))
            {
                e.Handled = true;
            }
        }
    }
}
