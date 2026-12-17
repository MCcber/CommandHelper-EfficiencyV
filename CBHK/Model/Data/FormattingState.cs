namespace CBHK.Model.Data
{
    public class FormattingState
    {
        #region Property
        public bool? Bold { get; set; } // null = 混合状态
        public bool? Italic { get; set; }
        public bool? Underline { get; set; }
        public bool? Obfuscated { get; set; }
        #endregion

        public static readonly FormattingState None = new()
        {
            Bold = false,
            Italic = false,
            Underline = false
        };
    }
}
