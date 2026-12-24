using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;

namespace CBHK.ViewModel.Generator
{
    /// <summary>应用内多窗口工作区：视图本地状态，不写入成书 JSON、工程或应用设置。</summary>
    public partial class WrittenBookViewModel
    {
        [ObservableProperty]
        private bool isWorkspaceActive = true;

        [ObservableProperty]
        private bool isSplitView;

        public event Action NewWorkspaceWindowRequested;
        public event Action ArrangeWorkspaceWindowsRequested;
        public event Action ToggleWorkspaceSplitRequested;
        public event Action SideBySideWorkspaceRequested;
        public event Action SwitchWorkspaceWindowRequested;

        public WrittenBookViewModel CreateWorkspaceSibling()
        {
            return new WrittenBookViewModel(container, resource, dialogService, treeLoader);
        }

        public void LogMessage(string message)
        {
            Log(message);
        }

        [RelayCommand]
        private void NewWorkspaceWindow()
        {
            NewWorkspaceWindowRequested?.Invoke();
        }

        [RelayCommand]
        private void ArrangeWorkspaceWindows()
        {
            ArrangeWorkspaceWindowsRequested?.Invoke();
        }

        [RelayCommand]
        private void ToggleWorkspaceSplit()
        {
            ToggleWorkspaceSplitRequested?.Invoke();
        }

        [RelayCommand]
        private void SideBySideWorkspace()
        {
            SideBySideWorkspaceRequested?.Invoke();
        }

        [RelayCommand]
        private void SwitchWorkspaceWindow()
        {
            SwitchWorkspaceWindowRequested?.Invoke();
        }
    }
}
