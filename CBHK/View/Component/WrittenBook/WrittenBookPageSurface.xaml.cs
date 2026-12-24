using CBHK.CustomControl.TextElement;
using CBHK.Model.Generator.WrittenBook;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>
    /// 单页表面：完整成书纹理（不裁剪）+ 一个可复用的 RichTextBox 宿主。
    /// 左页文本框落在左侧红色装订线右边；右页镜像纹理并把页边距对调。
    /// </summary>
    public partial class WrittenBookPageSurface : UserControl
    {
        private static readonly string BackgroundFilePath = AppDomain.CurrentDomain.BaseDirectory + @"Resource\Configs\WrittenBook\Image\book.png";
        private static readonly Thickness LeftPageEditorMargin = WrittenBookPageMetrics.LeftPageEditorMargin;
        private static readonly Thickness RightPageEditorMargin = WrittenBookPageMetrics.RightPageEditorMargin;
        private bool isLeftPage = true;
        private bool backgroundReported;
        private IReadOnlyList<WrittenBookComment> currentComments = Array.Empty<WrittenBookComment>();
        private bool showComments;
        private WrittenBookComment focusedComment;
        private readonly WrittenBookPreviewSurfaceBinder previewBinder;

        public static readonly DependencyProperty ShowGridLinesProperty = DependencyProperty.Register(
            nameof(ShowGridLines), typeof(bool), typeof(WrittenBookPageSurface),
            new PropertyMetadata(false, (d, e) => ((WrittenBookPageSurface)d).CharacterGrid.ShowGridLines = (bool)e.NewValue));

        public bool ShowGridLines
        {
            get => (bool)GetValue(ShowGridLinesProperty);
            set => SetValue(ShowGridLinesProperty, value);
        }

        public RichTextBox Editor => PageEditor;

        public WrittenBookPage CurrentPage { get; private set; }

        public event Action<string> BackgroundMissing;

        public event Action<WrittenBookComment> CommentInvoked;

        /// <summary>鼠标悬停批注角标：把该批注设为当前聚焦批注。</summary>
        public event Action<WrittenBookComment> CommentHovered;

        /// <summary>预览文档生成失败时上报错误信息。</summary>
        public event Action<string> PreviewBuildFailed;

        /// <summary>预览区点击了可执行片段（打开链接 / 换页 / 复制文本）。</summary>
        public event Action<WrittenBookPreviewEventInfo> PreviewEventInvoked;

        public WrittenBookPageSurface()
        {
            InitializeComponent();
            PageNumberText.LineHeight = WrittenBookFonts.GetPreviewLineHeight(WrittenBookFonts.PreviewBaseFontSize);
            PageNumberText.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            previewBinder = new WrittenBookPreviewSurfaceBinder(PageEditor, PreviewEventLayer, CommentMarkers);
            ApplyPageSideLayout();
            Loaded += WrittenBookPageSurface_Loaded;
            Unloaded += WrittenBookPageSurface_Unloaded;
            CommentMarkers.CommentInvoked += comment => CommentInvoked?.Invoke(comment);
            CommentMarkers.CommentHovered += comment => CommentHovered?.Invoke(comment);
            CommentMarkers.AttachEditor(PageEditor);
            PreviewEventLayer.ClickInvoked += info => PreviewEventInvoked?.Invoke(info);
            PreviewEventLayer.AttachEditor(PageEditor);
        }

        /// <summary>应用批注高亮与右缘编号标记；关闭时只隐藏标记与高亮，不改批注数据。</summary>
        public void SetCommentPresentation(IReadOnlyList<WrittenBookComment> comments, bool visible, WrittenBookComment focusedComment = null)
        {
            currentComments = comments ?? Array.Empty<WrittenBookComment>();
            showComments = visible;
            this.focusedComment = focusedComment;
            WrittenBookCommentHighlighter.Apply(PageEditor.Document, currentComments, showComments && currentComments.Count > 0, focusedComment);
            CommentMarkers.UpdateMarkers(showComments ? currentComments : Array.Empty<WrittenBookComment>());
        }

        /// <summary>只切换当前聚焦批注的淡黄底色，不重建角标。</summary>
        public void SetCommentHighlight(WrittenBookComment focusedComment)
        {
            this.focusedComment = focusedComment;
            WrittenBookCommentHighlighter.Apply(PageEditor.Document, currentComments, showComments && currentComments.Count > 0, focusedComment);
        }

        private void WrittenBookPageSurface_Loaded(object sender, RoutedEventArgs e)
        {
            LoadBackground();
            previewBinder.SetObfuscationAnimation(true);
            previewBinder.ApplyPagePadding();
        }

        private void WrittenBookPageSurface_Unloaded(object sender, RoutedEventArgs e)
        {
            // 预览副本的混淆动画使用每片段 DispatcherTimer；控件卸载时必须停表，避免离屏片段继续闪烁。
            previewBinder.SetObfuscationAnimation(false);
        }

        /// <summary>设置当前表面是成对页面中的左页还是右页。</summary>
        public void SetPageSide(bool leftPage)
        {
            isLeftPage = leftPage;
            ApplyPageSideLayout();
            LoadBackground();
        }

        private void ApplyPageSideLayout()
        {
            EditorLayer.Margin = isLeftPage ? LeftPageEditorMargin : RightPageEditorMargin;
        }

        private void LoadBackground()
        {
            if (!IsLoaded)
            {
                return;
            }
            if (!File.Exists(BackgroundFilePath))
            {
                PageBackground.Background = Brushes.White;
                if (!backgroundReported)
                {
                    backgroundReported = true;
                    BackgroundMissing?.Invoke(BackgroundFilePath);
                }
                return;
            }
            try
            {
                BitmapImage image = new(new Uri(BackgroundFilePath, UriKind.Absolute));
                ImageBrush brush = new(image)
                {
                    Stretch = Stretch.Fill,
                    ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                    Viewbox = new Rect(0, 0, 1, 1)
                };
                if (!isLeftPage)
                {
                    brush.RelativeTransform = new ScaleTransform(-1, 1, 0.5, 0.5);
                }
                PageBackground.Background = brush;
            }
            catch (Exception exception)
            {
                PageBackground.Background = Brushes.White;
                if (!backgroundReported)
                {
                    backgroundReported = true;
                    BackgroundMissing?.Invoke(BackgroundFilePath + " (" + exception.Message + ")");
                }
            }
        }

        public void AttachPage(WrittenBookPage page)
        {
            CurrentPage = page;
            previewBinder.SetObfuscationAnimation(false);
            if (page is null)
            {
                PageNumberText.Visibility = Visibility.Collapsed;
                PageEditor.IsReadOnly = true;
                PageEditor.Visibility = Visibility.Collapsed;
                PreviewEventLayer.RefreshEvents();
                CommentMarkers.UpdateMarkers(Array.Empty<WrittenBookComment>());
                return;
            }
            PageEditor.Visibility = Visibility.Visible;
            PageEditor.IsReadOnly = true;
            try
            {
                List<WrittenBookParagraphSnapshot> snapshots = page.DisplaySnapshots ?? WrittenBookDocumentCodec.Flatten(page.Document);
                // 只读预览副本按可见状态播放混淆闪烁；模型文档保持静态原文，避免 TextChanged 回写成书 JSON。
                if (!previewBinder.Attach(snapshots, currentComments, showComments, IsLoaded, out string error, focusedComment))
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

        public void DetachPage()
        {
            previewBinder.SetObfuscationAnimation(false);
            CurrentPage = null;
            PageNumberText.Visibility = Visibility.Collapsed;
            EnabledFlowDocument placeholder = new();
            RichParagraph paragraph = new();
            placeholder.Blocks.Add(paragraph);
            PageEditor.Document = placeholder;
            PageEditor.IsReadOnly = true;
            PageEditor.Visibility = Visibility.Collapsed;
            PreviewEventLayer.RefreshEvents();
        }

        /// <summary>设置页面右上角页码（如“第1页，共1页”）；非正数时隐藏。</summary>
        public void SetPageNumber(int pageNumber, int pageCount)
        {
            PageNumberText.Inlines.Clear();
            if (pageNumber < 1 || pageCount < 1)
            {
                PageNumberText.Visibility = Visibility.Collapsed;
                return;
            }
            AppendPageNumberText("第");
            AppendPageNumberText(pageNumber.ToString(CultureInfo.InvariantCulture));
            AppendPageNumberText("页，共");
            AppendPageNumberText(pageCount.ToString(CultureInfo.InvariantCulture));
            AppendPageNumberText("页");
            PageNumberText.Visibility = Visibility.Visible;
        }

        private void AppendPageNumberText(string text)
        {
            bool usesFallback = WrittenBookFonts.PreviewUsesFallbackGlyphs(text, FontWeights.Normal, FontStyles.Normal);
            double fontSize = usesFallback
                ? WrittenBookFonts.PreviewBaseFontSize
                : WrittenBookFonts.PreviewBaseFontSize * WrittenBookFonts.PreviewPixelFontScale;
            PageNumberText.Inlines.Add(new Run(text)
            {
                FontSize = fontSize,
                FontFamily = usesFallback ? WrittenBookFonts.PreviewChinese : WrittenBookFonts.Preview
            });
        }

        public void FocusEditor()
        {
            if (PageEditor.Visibility == Visibility.Visible && !PageEditor.IsReadOnly)
            {
                PageEditor.Focus();
            }
        }
    }
}
