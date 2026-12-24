using CBHK.CustomControl.TextElement;
using CBHK.Model.Generator.WrittenBook;
using CBHK.View.Component.WrittenBook;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>Web 版式视图的只读页面卡片：保留文字样式、事件与混淆动画，并支持批注高亮/右缘标记。</summary>
    public partial class WrittenBookRichPageView : UserControl
    {
        public event Action<WrittenBookComment> CommentInvoked;

        /// <summary>鼠标悬停批注角标。</summary>
        public event Action<WrittenBookComment> CommentHovered;

        /// <summary>卡片内点击了可执行片段（打开链接 / 换页 / 复制文本）。</summary>
        public event Action<WrittenBookPreviewEventInfo> PreviewEventInvoked;

        /// <summary>预览文档生成失败时上报错误信息。</summary>
        public event Action<string> PreviewBuildFailed;

        private readonly WrittenBookPreviewSurfaceBinder previewBinder;

        public WrittenBookRichPageView()
        {
            InitializeComponent();
            // 文档上下留白由 PagePadding 提供：整块宿主上移顶边留白，首行文字与页眉的间距不变；底边留白使卡片仅增高降部余量。
            RichViewHost.Margin = new Thickness(0, -WrittenBookFonts.PreviewTopLeading, 0, 0);
            previewBinder = new WrittenBookPreviewSurfaceBinder(RichView, PreviewEventLayer, CommentMarkers);
            DataContextChanged += OnDataContextChanged;
            Loaded += (_, _) =>
            {
                SetAnimation(true);
                previewBinder.ApplyPagePadding();
            };
            Unloaded += (_, _) => SetAnimation(false);
            CommentMarkers.CommentInvoked += comment => CommentInvoked?.Invoke(comment);
            CommentMarkers.CommentHovered += comment => CommentHovered?.Invoke(comment);
            CommentMarkers.AttachEditor(RichView);
            PreviewEventLayer.ClickInvoked += info => PreviewEventInvoked?.Invoke(info);
            PreviewEventLayer.AttachEditor(RichView);
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            previewBinder.SetObfuscationAnimation(false);
            if (e.NewValue is not WrittenBookWebPage page || page.Document is null)
            {
                previewBinder.Reset();
                return;
            }
            try
            {
                List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
                if (!previewBinder.Attach(snapshots, page.Comments, page.Comments is { Count: > 0 }, IsLoaded, out string error, page.FocusedComment))
                {
                    PreviewBuildFailed?.Invoke(error);
                }
            }
            catch (Exception exception)
            {
                previewBinder.Reset();
                PreviewBuildFailed?.Invoke(exception.Message);
            }
        }

        private void SetAnimation(bool enabled) => previewBinder.SetObfuscationAnimation(enabled);
    }
}
