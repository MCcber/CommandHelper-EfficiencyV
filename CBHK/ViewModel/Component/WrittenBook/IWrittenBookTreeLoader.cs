using System;

namespace CBHK.ViewModel.Generator
{
    /// <summary>把校验后的成书 JSON 载入左侧 mcdoc 树；测试可替换以模拟树拒绝修改。</summary>
    public interface IWrittenBookTreeLoader
    {
        void Load(string json, Action<string> loadMcdocTree, Action<string> pushJsonText);
    }

    /// <summary>生产默认实现：直接由树重新解析 JSON。</summary>
    public sealed class WrittenBookMcdocTreeLoader : IWrittenBookTreeLoader
    {
        public void Load(string json, Action<string> loadMcdocTree, Action<string> pushJsonText)
        {
            loadMcdocTree(json);
        }
    }
}
