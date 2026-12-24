namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>目录前导符类型：无 / 点 / 短划线 / 实线。</summary>
    public enum WrittenBookTocLeader
    {
        None,
        Dot,
        Dash,
        SolidLine
    }

    /// <summary>目录显示选项：默认值等价旧行为（显示页码、前导符为点、不强制右对齐）。</summary>
    public class WrittenBookTocOptions
    {
        public bool ShowPageNumbers { get; set; } = true;

        public bool RightAlignPageNumbers { get; set; }

        public WrittenBookTocLeader Leader { get; set; } = WrittenBookTocLeader.Dot;

        public static WrittenBookTocOptions Default => new();

        public WrittenBookTocOptions Clone()
        {
            return new WrittenBookTocOptions
            {
                ShowPageNumbers = ShowPageNumbers,
                RightAlignPageNumbers = RightAlignPageNumbers,
                Leader = Leader
            };
        }
    }
}
