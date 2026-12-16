namespace CBHK.ViewModel.Component.Item
{
    /// <summary>生成之后结果往哪去：弹结果窗、复制到剪贴板，或者只把命令留在 Result 上不出声。</summary>
    public enum ItemOutputMode
    {
        /// <summary>打开结果窗口显示。</summary>
        ShowResult,
        /// <summary>复制到剪贴板并弹一条「已复制」提示。</summary>
        CopyToClipboard,
        /// <summary>不弹窗也不复制，只把命令写进 Result 供调用方取用。</summary>
        Silent,
    }
}
