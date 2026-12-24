using System.Text;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>
    /// 成书一页的文本上限，口径与重构前一致：整页 TextRange 文本的 UTF-8 字节数（含段落换行）与段落块数。
    /// </summary>
    public static class WrittenBookLimits
    {
        public const int MaxBytes = 1024;
        public const int MaxLines = 7;
        public const int MaxPages = 100;
        public const int TocDotCount = 6;
        /// <summary>两个相邻 Entry 之间允许设置的换行符上限（0 = 紧接下一 Entry，1 = 换行，2 = 空一行）。</summary>
        public const int MaxEntryGap = 10;

        public static int CountBytes(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }
            return Encoding.UTF8.GetByteCount(text);
        }

        public static int CountLines(int blockCount) => blockCount;

        public static bool IsOverLimit(int bytes, int lines) => bytes > MaxBytes || lines > MaxLines;
    }
}