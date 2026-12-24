using CBHK.Model.Generator.WrittenBook;
using System;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CBHK.View.Component.WrittenBook
{
    /// <summary>把预览文档、事件层与批注角标绑定到同一个只读 RichTextBox 的组合件。</summary>
    public sealed class WrittenBookPreviewSurfaceBinder
    {
        private readonly RichTextBox editor;
        private readonly WrittenBookPreviewEventLayer eventLayer;
        private readonly WrittenBookCommentMarkers commentMarkers;

        public WrittenBookPreviewSurfaceBinder(RichTextBox editor, WrittenBookPreviewEventLayer eventLayer, WrittenBookCommentMarkers commentMarkers)
        {
            this.editor = editor;
            this.eventLayer = eventLayer;
            this.commentMarkers = commentMarkers;
        }

        public FlowDocument Document => editor.Document;

        public void SetObfuscationAnimation(bool enabled) => WrittenBookPreviewDocument.SetObfuscationAnimation(editor.Document, enabled);

        public bool Attach(List<WrittenBookParagraphSnapshot> snapshots, IReadOnlyList<WrittenBookComment> comments, bool showComments, bool animateObfuscation, out string error, WrittenBookComment focusedComment = null)
        {
            SetObfuscationAnimation(false);
            try
            {
                FlowDocument document = WrittenBookPreviewDocument.Build(snapshots, comments, showComments, animateObfuscation, focusedComment, editor.FontSize);
                editor.Document = document;
                // RichTextBox 赋 Document 时会把 PagePadding 重置为默认 5,0,5,0，必须在赋值后重新应用预览留白。
                ApplyPagePadding();
                eventLayer.AttachEditor(editor);
                eventLayer.RefreshEvents();
                commentMarkers.UpdateMarkers(showComments ? comments ?? Array.Empty<WrittenBookComment>() : Array.Empty<WrittenBookComment>());
                error = null;
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                Reset();
                return false;
            }
        }

        public void SetCommentHighlight(IReadOnlyList<WrittenBookComment> comments, bool visible, WrittenBookComment focusedComment)
        {
            WrittenBookCommentHighlighter.Apply(editor.Document, comments, visible, focusedComment);
        }

        /// <summary>重新应用预览文档内边距：RichTextBox 在赋 Document 或首次加载模板时会把 PagePadding 重置为默认 5,0,5,0，绑定器在 Attach 后与预览控件 Loaded 时各调用一次。</summary>
        public void ApplyPagePadding()
        {
            WrittenBookPreviewDocument.ApplyPreviewPagePadding(editor.Document);
        }

        public void Reset()
        {
            editor.Document = new FlowDocument();
            eventLayer.RefreshEvents();
            commentMarkers.UpdateMarkers(Array.Empty<WrittenBookComment>());
        }
    }
}
