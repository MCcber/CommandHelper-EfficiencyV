using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using System;
using System.Windows;
using System.Windows.Media;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>
    /// 补全列表中的一条候选适配器：只向 AvalonEdit 暴露显示信息，实际插入交给外部回调。
    /// </summary>
    public sealed class McFunctionCompletionItem : ICompletionData
    {
        private readonly McFunctionCompletionCandidate candidate;
        private readonly Action<TextArea, ISegment, McFunctionCompletionCandidate> complete;

        public McFunctionCompletionItem(McFunctionCompletionCandidate candidate, Action<TextArea, ISegment, McFunctionCompletionCandidate> complete)
        {
            this.candidate = candidate ?? new McFunctionCompletionCandidate();
            this.complete = complete;
            Content = this.candidate.DisplayText;
        }

        public McFunctionCompletionCandidate Candidate
        {
            get
            {
                return candidate;
            }
        }

        public ImageSource Image
        {
            get
            {
                string key = GetIconKey(candidate.Kind);
                if (Application.Current == null)
                {
                    return null;
                }
                return Application.Current.Resources[key] as ImageSource;
            }
        }

        public string Text
        {
            get
            {
                return candidate.InsertText;
            }
        }

        public object Content { get; set; }

        public object Description
        {
            get
            {
                return candidate.Description;
            }
        }

        public double Priority
        {
            get
            {
                switch (candidate.Kind)
                {
                    case McFunctionCompletionKind.Macro:
                    case McFunctionCompletionKind.Coordinate:
                        return 0;
                    case McFunctionCompletionKind.Snippet:
                    case McFunctionCompletionKind.Region:
                        return 1;
                    case McFunctionCompletionKind.Literal:
                        return 2;
                    default:
                        return 3;
                }
            }
        }

        public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
        {
            if (textArea == null || complete == null)
            {
                return;
            }
            complete(textArea, completionSegment, candidate);
        }

        private static string GetIconKey(McFunctionCompletionKind kind)
        {
            switch (kind)
            {
                case McFunctionCompletionKind.Literal:
                    return "LiteralIcon";
                case McFunctionCompletionKind.Snippet:
                case McFunctionCompletionKind.Region:
                    return "CodeBlockIcon";
                case McFunctionCompletionKind.Macro:
                    return "MacrosIcon";
                case McFunctionCompletionKind.Coordinate:
                case McFunctionCompletionKind.SelectorParameter:
                    return "RadicalIcon";
                default:
                    return "ReferenceIcon";
            }
        }
    }
}

