using System;

using CBHK.Model.Generator.WrittenBook;

namespace CBHK.ViewModel.Generator
{
    /// <summary>成书工程的当前路径、显示名、脏标志与稳定快照。</summary>
    internal sealed class WrittenBookProjectSession
    {
        public string CurrentPath { get; set; } = string.Empty;
        public string ProjectName { get; set; } = string.Empty;
        public bool IsDirty { get; set; }
        public WrittenBookProjectState StableState { get; set; }
        public string DisplayName { get; set; } = "未保存";

        public string DefaultNameFromPath()
        {
            if (string.IsNullOrWhiteSpace(CurrentPath)) return "未保存";
            string name = System.IO.Path.GetFileNameWithoutExtension(CurrentPath);
            return string.IsNullOrWhiteSpace(name) ? "未保存" : name;
        }

        public string EditableName()
        {
            if (!string.IsNullOrWhiteSpace(ProjectName)) return ProjectName;
            string display = DisplayName ?? string.Empty;
            return display.TrimStart('●', ' ');
        }

        public void ResetForNew(string display = "未保存", string status = "新工程")
        {
            CurrentPath = string.Empty;
            ProjectName = string.Empty;
            IsDirty = false;
            StableState = null;
            DisplayName = display;
            Status = status;
        }

        public string Status { get; set; } = "新工程";
    }
}
