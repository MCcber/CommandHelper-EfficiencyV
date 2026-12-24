using CBHK.Model.Generator.WrittenBook;

namespace CBHK.ViewModel.Generator
{
    /// <summary>schema 迁移失败回滚所需的完整工程现场。</summary>
    internal sealed record WrittenBookMigrationCheckpoint(
        WrittenBookProjectState Snapshot,
        WrittenBookProjectState[] Undo,
        WrittenBookProjectState[] Redo,
        WrittenBookProjectState Stable,
        bool Dirty,
        string Display,
        string Status);
}
