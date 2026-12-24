using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace CBHK.CustomControl.Input.McFunction
{
    /// <summary>
    /// 补全之外的轻量输入辅助：成对引号/括号、越过已有闭合符，以及行首 ### 的签名注释展开。
    /// </summary>
    public sealed class McFunctionInputAssist
    {
        private const string SummaryContinuation = " <summary>\r\n### \r\n###</summary>\r\n### <param name=\"sender\"></param>\r\n### <param name=\"e\"></param>";
        private static readonly Dictionary<char, char> ClosingCharacters = new()
        {
            ['\''] = '\'',
            ['"'] = '"',
            ['['] = ']',
            ['{'] = '}',
            ['('] = ')',
            ['<'] = '>'
        };
        private static readonly HashSet<char> ClosingBrackets = new() { ']', '}', ')', '>' };
        private readonly TextArea textArea;
        private bool isBusy;

        public McFunctionInputAssist(TextArea textArea)
        {
            this.textArea = textArea;
        }

        public bool IsBusy
        {
            get
            {
                return isBusy;
            }
        }

        /// <summary>在 TextArea.TextEntered 中调用：输入字符已经写入文档后，再补闭合符或越过已有的闭合符。</summary>
        public void HandleTextEntered(object sender, TextCompositionEventArgs e)
        {
            if (e == null || e.Text == null || e.Text.Length != 1)
            {
                return;
            }
            HandleCharacter(e.Text[0]);
        }

        /// <summary>处理一个已经写入文档的单字符输入。</summary>
        public void HandleCharacter(char typed)
        {
            if (isBusy || textArea == null || textArea.Document == null)
            {
                return;
            }
            TextDocument document = textArea.Document;
            int caret = textArea.Caret.Offset;
            if (caret < 0 || caret > document.TextLength)
            {
                return;
            }
            if (ClosingCharacters.TryGetValue(typed, out char close))
            {
                bool hasFollowingClose = caret < document.TextLength && document.GetText(caret, 1)[0] == close;
                if (typed == '\'' || typed == '"')
                {
                    if (hasFollowingClose)
                    {
                        document.Remove(caret, 1);
                    }
                    else
                    {
                        InsertClosing(document, close, caret);
                    }
                    return;
                }
                if (!hasFollowingClose)
                {
                    InsertClosing(document, close, caret);
                }
                return;
            }
            if (ClosingBrackets.Contains(typed) && caret < document.TextLength && document.GetText(caret, 1)[0] == typed)
            {
                document.Remove(caret, 1);
            }
        }

        /// <summary>在 TextChanged 中调用：第一行恰好输入 ### 后展开注释签名。调用方应先检查 IsBusy。</summary>
        public bool TryInsertSummary()
        {
            if (isBusy || textArea == null || textArea.Document == null)
            {
                return false;
            }
            TextDocument document = textArea.Document;
            if (document.LineCount < 1 || textArea.Caret.Line != 1)
            {
                return false;
            }
            DocumentLine firstLine = document.GetLineByNumber(1);
            if (textArea.Caret.Offset != firstLine.EndOffset || document.GetText(firstLine) != "###")
            {
                return false;
            }
            isBusy = true;
            try
            {
                document.Insert(textArea.Caret.Offset, SummaryContinuation);
            }
            finally
            {
                isBusy = false;
            }
            return true;
        }

        private void InsertClosing(TextDocument document, char close, int caret)
        {
            try
            {
                document.Insert(caret, close.ToString());
                textArea.Caret.Offset = caret;
            }
            catch (Exception)
            {
            }
        }
    }
}
