using CBHK.CustomControl.Input.McFunction;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Xml;

namespace CBHK.CustomControl.Input
{
    /// <summary>
    /// 函数编辑器薄壳：只负责 AvalonEdit 外观、防抖调度与把扫描结果交给补全编排器。
    /// 语法分析在语言服务器，事实与候选映射在 McFunction 命名空间内的纯逻辑模块完成。
    /// </summary>
    public partial class McfunctionIntellisenseCodeEditor : TextEditor
    {
        private readonly McFunctionCompletionCatalog catalog;
        private readonly McFunctionCompletionCoordinator coordinator;
        private readonly McFunctionFoldingController foldingController;
        private readonly McFunctionCompletionPopup completionPopup;
        private readonly McFunctionInputAssist inputAssist;
        private readonly McFunctionEditorPalette palette;
        private CancellationTokenSource pendingCompletion;
        private bool suppressNextTextChange;

        public McfunctionIntellisenseCodeEditor(
            McFunctionCompletionCatalog catalog,
            IMcFunctionCompletionSource completionSource = null,
            string version = null,
            McFunctionEditorPalette palette = null)
        {
            this.catalog = catalog ?? new McFunctionCompletionCatalog();
            this.palette = palette ?? McFunctionEditorPalette.Default;
            coordinator = new McFunctionCompletionCoordinator(completionSource, version);
            AllowDrop = true;
            Foreground = this.palette.WhiteBrush;
            HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
            VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto;
            LineNumbersForeground = this.palette.WhiteBrush;
            ShowLineNumbers = true;
            WordWrap = true;
            FoldingManager foldingManager = FoldingManager.Install(TextArea);
            foldingController = new McFunctionFoldingController(foldingManager);
            LoadHighlighting();
            completionPopup = new McFunctionCompletionPopup(TextArea, this.palette);
            completionPopup.BeforeInsert += OnPopupBeforeInsert;
            inputAssist = new McFunctionInputAssist(TextArea);
            Loaded += TextBox_Loaded;
            TextChanged += Editor_TextChanged;
            PreviewKeyDown += Editor_PreviewKeyDown;
            TextArea.TextEntered += inputAssist.HandleTextEntered;
        }

        private void LoadHighlighting()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resource", "Configs", "Data", "Mcfunction.xshd");
            if (!File.Exists(path))
            {
                return;
            }
            using (XmlTextReader reader = new(path))
            {
                XshdSyntaxDefinition definition = HighlightingLoader.LoadXshd(reader);
                SyntaxHighlighting = HighlightingLoader.Load(definition, HighlightingManager.Instance);
            }
        }

        private void TextBox_Loaded(object sender, RoutedEventArgs e)
        {
            Focus();
        }

        private void OnPopupBeforeInsert(object sender, EventArgs e)
        {
            suppressNextTextChange = true;
            CancelPendingCompletion();
        }

        private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                _ = RunImmediateCompletionAsync();
            }
        }

        private void Editor_TextChanged(object sender, EventArgs e)
        {
            if (inputAssist.IsBusy)
            {
                return;
            }
            foldingController.Update(Document);
            if (suppressNextTextChange)
            {
                suppressNextTextChange = false;
                CancelPendingCompletion();
                return;
            }
            if (inputAssist.TryInsertSummary())
            {
                return;
            }
            CancelPendingCompletion();
            CancellationTokenSource source = new();
            pendingCompletion = source;
            _ = DelayAndCompleteAsync(source);
        }

        private void CancelPendingCompletion()
        {
            CancellationTokenSource previous = pendingCompletion;
            pendingCompletion = null;
            if (previous != null)
            {
                try
                {
                    previous.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        private async Task DelayAndCompleteAsync(CancellationTokenSource source)
        {
            try
            {
                await Task.Delay(220, source.Token);
                await RunCompletionAsync(source.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }
            finally
            {
                ReleaseCompletionSource(source);
            }
        }

        private async Task RunImmediateCompletionAsync()
        {
            CancelPendingCompletion();
            CancellationTokenSource source = new();
            pendingCompletion = source;
            try
            {
                await RunCompletionAsync(source.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }
            finally
            {
                ReleaseCompletionSource(source);
            }
        }

        private void ReleaseCompletionSource(CancellationTokenSource source)
        {
            if (object.ReferenceEquals(pendingCompletion, source))
            {
                pendingCompletion = null;
            }
            source.Dispose();
        }

        private async Task RunCompletionAsync(CancellationToken cancellationToken)
        {
            McFunctionDocumentSnapshot snapshot = McFunctionDocumentScanner.Scan(Document, TextArea.Caret.Offset);
            McFunctionCompletionResult result = await coordinator.AnalyzeAsync(snapshot, catalog, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (result == null)
            {
                return;
            }
            if (completionPopup.IsVisible && completionPopup.StartOffset == result.TypingStartOffset)
            {
                return;
            }
            if (result.Items == null || result.Items.Count == 0)
            {
                completionPopup.Close();
                return;
            }
            completionPopup.Show(result);
        }
    }
}

