using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.Text;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>显式 schema 迁移预览中的一项转换说明（来自转换前后 JSON 的真实差异）。</summary>
    public sealed class WrittenBookSchemaMigrationItem
    {
        public int PageNumber { get; set; }
        public string Path { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        public override string ToString()
        {
            return (PageNumber > 0 ? "[第 " + PageNumber + " 页] " : string.Empty) + Path + "：" + Description;
        }
    }

    /// <summary>目标 mcdoc schema 中不存在但工程 JSON 仍会原样保留的字段。</summary>
    public sealed class WrittenBookSchemaMigrationMissingField
    {
        public int PageNumber { get; set; }
        public string Path { get; set; } = string.Empty;
        public string FieldName { get; set; } = string.Empty;

        public override string ToString()
        {
            return (PageNumber > 0 ? "[第 " + PageNumber + " 页] " : string.Empty) + Path
                + "（字段 " + FieldName + "）在目标 schema 中不存在，已原样保留在工程 JSON 中";
        }
    }

    /// <summary>显式 schema 迁移的只读预览：转换后的 JSON、转换项、目标 schema 缺失字段与生成兼容性。</summary>
    public sealed class WrittenBookSchemaMigrationPreview
    {
        public string TargetVersion { get; set; } = string.Empty;
        public string CurrentSchemaVersion { get; set; } = string.Empty;
        public string TargetRegistry { get; set; } = string.Empty;
        public string TargetEntry { get; set; } = string.Empty;
        public bool CanMigrate { get; set; } = true;
        public string FailureReason { get; set; } = string.Empty;
        public string ConvertedJson { get; set; } = string.Empty;
        public List<WrittenBookSchemaMigrationItem> ConvertedItems { get; set; } = [];
        public List<WrittenBookSchemaMigrationMissingField> MissingFields { get; set; } = [];
        public List<WrittenBookPrecheckIssue> GenerationCompatibility { get; set; } = [];

        public string BuildDialogMessage()
        {
            StringBuilder builder = new();
            builder.AppendLine("目标 schema：" + CurrentSchemaVersion + " → " + TargetVersion
                + "（" + TargetRegistry + " | " + TargetEntry + "）");
            builder.AppendLine("将按目标版本转换工程 JSON 中的页面文本组件，并重载左侧 mcdoc 树；生成目标版本仍为当前所选版本，不因迁移改变。");
            builder.AppendLine();
            builder.AppendLine("转换内容（" + ConvertedItems.Count + " 项）：");
            if (ConvertedItems.Count == 0)
            {
                builder.AppendLine("  （无）");
            }
            else
            {
                foreach (WrittenBookSchemaMigrationItem item in ConvertedItems)
                {
                    builder.AppendLine("  • " + item);
                }
            }
            builder.AppendLine();
            builder.AppendLine("目标版本不存在的字段（" + MissingFields.Count + " 个；原样保留在工程 JSON 中，目标 schema 不展示）：");
            if (MissingFields.Count == 0)
            {
                builder.AppendLine("  （无）");
            }
            else
            {
                foreach (WrittenBookSchemaMigrationMissingField field in MissingFields)
                {
                    builder.AppendLine("  • " + field);
                }
            }
            builder.AppendLine();
            builder.AppendLine("目标版本生成兼容告警（" + GenerationCompatibility.Count + " 项）：");
            if (GenerationCompatibility.Count == 0)
            {
                builder.AppendLine("  （无）");
            }
            else
            {
                foreach (WrittenBookPrecheckIssue issue in GenerationCompatibility)
                {
                    builder.AppendLine("  • " + issue);
                }
            }
            builder.AppendLine();
            builder.AppendLine("说明：本次迁移只影响编辑器 mcdoc 结构与工程 JSON，不改变模型文本、目录或书签；可用“撤销”回退。是否继续？");
            return builder.ToString();
        }
    }
}
