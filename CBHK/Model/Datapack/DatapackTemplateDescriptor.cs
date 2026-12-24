using System.Collections.Generic;

namespace CBHK.Model.Datapack
{
    public enum DatapackTemplatePlatform
    {
        Local,
        Modrinth,
        CurseForge,
        Smithed,
        GitHub
    }

    public class DatapackTemplateDescriptor
    {
        public DatapackTemplatePlatform Platform { get; set; }
        public bool IsRemote { get; set; }
        public string Uid { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string Developer { get; set; } = "";
        public string Version { get; set; } = "";
        public string SolutionVersion { get; set; } = "";
        public string Type { get; set; } = "";
        public List<string> Tags { get; set; } = [];
        public string IconPath { get; set; }
        public string IconUrl { get; set; } = "";
        public string ProjectId { get; set; } = "";
        public string DownloadHint { get; set; } = "";
    }
}
