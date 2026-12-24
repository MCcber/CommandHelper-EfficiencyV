using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CBHK.View.Component.WrittenBook;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;


namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        #region 插入面板：公式/符号/编号
        partial void OnFormulaInputChanged(string value) => UpdateFormulaState();

        private void UpdateFormulaState()
        {
            if (string.IsNullOrWhiteSpace(FormulaInput))
            {
                FormulaPreview = string.Empty;
                FormulaError = WrittenBookFormulaFormatter.EmptyInputMessage;
            }
            else if (WrittenBookFormulaFormatter.TryFormat(FormulaInput, out string output, out string error))
            {
                FormulaPreview = output;
                FormulaError = string.Empty;
            }
            else
            {
                FormulaPreview = string.Empty;
                FormulaError = error;
            }
            OnPropertyChanged(nameof(HasFormulaError));
        }

        partial void OnIsFormulaPanelOpenChanged(bool value)
        {
            if (!value) return;
            IsSymbolPanelOpen = false;
            IsNumberingPanelOpen = false;
            UpdateFormulaState();
        }

        partial void OnIsSymbolPanelOpenChanged(bool value)
        {
            if (!value) return;
            IsFormulaPanelOpen = false;
            IsNumberingPanelOpen = false;
        }

        partial void OnIsNumberingPanelOpenChanged(bool value)
        {
            if (!value) return;
            IsFormulaPanelOpen = false;
            IsSymbolPanelOpen = false;
        }

        [RelayCommand]
        private void ExitFocusMode() => IsFocusMode = false;

        [RelayCommand]
        private void ExitImmersiveReader() => IsImmersiveReader = false;

        [RelayCommand]
        private void ToggleFormulaPanel() => IsFormulaPanelOpen = !IsFormulaPanelOpen;

        [RelayCommand]
        private void ToggleSymbolPanel() => IsSymbolPanelOpen = !IsSymbolPanelOpen;

        [RelayCommand]
        private void ToggleNumberingPanel() => IsNumberingPanelOpen = !IsNumberingPanelOpen;

        [RelayCommand]
        private void CloseInsertPanels()
        {
            IsFormulaPanelOpen = false;
            IsSymbolPanelOpen = false;
            IsNumberingPanelOpen = false;
        }

        [RelayCommand]
        private void InsertFormula()
        {
            UpdateFormulaState();
            if (!string.IsNullOrEmpty(FormulaError) || string.IsNullOrEmpty(FormulaPreview))
            {
                Log("公式无法插入：" + (string.IsNullOrEmpty(FormulaError) ? WrittenBookFormulaFormatter.EmptyInputMessage : FormulaError));
                return;
            }
            if (InsertTextAtCaretOrSelected(FormulaPreview))
            {
                Log("已插入公式：" + FormulaPreview);
            }
        }

        [RelayCommand]
        private void InsertSymbol(string symbol)
        {
            if (string.IsNullOrEmpty(symbol)) return;
            if (InsertTextAtCaretOrSelected(symbol))
            {
                Log("已插入符号：" + symbol);
            }
        }

        [RelayCommand]
        private void SelectSymbolCategory(WrittenBookSymbolCategory category)
        {
            if (category is not null) SelectedSymbolCategory = category;
        }

        [RelayCommand]
        private void SelectNumberingStyle(string key)
        {
            if (!string.IsNullOrEmpty(key)) SelectedNumberingKey = key;
        }

        [RelayCommand]
        private void ApplySelectedNumbering()
        {
            ApplyNumbering(string.IsNullOrEmpty(SelectedNumberingKey) ? "decimal" : SelectedNumberingKey);
        }

        [RelayCommand]
        private void ApplyNumbering(string key)
        {
            WrittenBookNumberingOption option = NumberingStyles.FirstOrDefault(item => item.Key == key) ?? NumberingStyles[0];
            ChangeNumbering("应用编号", "已对选中文本节点应用编号 " + option.Label, "已对当前页非空段落应用编号 " + option.Label,
                "请先选中文本节点，或切换到正文页后再应用编号。", number => WrittenBookNumbering.BuildPrefix(option.Key, number));
        }

        [RelayCommand]
        private void ClearNumbering()
        {
            ChangeNumbering("清除编号", "已清除选中文本节点的编号", "已清除当前页段落编号",
                "请先选中文本节点，或切换到正文页后再清除编号。", _ => string.Empty);
        }

        private void ChangeNumbering(string undoLabel, string rowLog, string pageLog, string noTargetHint, Func<int, string> prefixFor)
        {
            McdocRow row = ResolveTextTargetRow();
            if (row is not null)
            {
                string original = row.Node.Value as string ?? string.Empty;
                string leadingBreaks = WrittenBookNumbering.GetLeadingLineBreaks(original);
                string stripped = WrittenBookNumbering.StripPrefix(original.Substring(leadingBreaks.Length));
                string previousPath = row.Node.JsonPath;
                string newValue = leadingBreaks + prefixFor(1) + stripped;
                PushUndoPoint(undoLabel);
                row.Node.Value = newValue;
                FlushPendingBookJson();
                FlushEditBurst();
                RefreshStableState();
                ReselectTextRowAfterFlush(previousPath, newValue);
                Log(rowLog);
                return;
            }
            WrittenBookPage page = GetActivePage();
            if (page is null || page.Kind != WrittenBookPageKind.Body)
            {
                Log(noTargetHint);
                return;
            }
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
            PushUndoPoint(undoLabel);
            int number = 0;
            foreach (WrittenBookParagraphSnapshot paragraph in snapshots)
            {
                string text = paragraph.GetText() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(text)) continue;
                number++;
                string prefix = prefixFor(number);
                string stripped = WrittenBookNumbering.StripPrefix(text);
                WrittenBookNumbering.RemoveLeadingCharacters(paragraph, text.Length - stripped.Length);
                if (prefix.Length > 0)
                {
                    if (paragraph.Runs.Count == 0) paragraph.Runs.Add(WrittenBookSnapshotText.CreateDefaultRun());
                    paragraph.Runs[0].Text = prefix + (paragraph.Runs[0].Text ?? string.Empty);
                    paragraph.Runs[0].UID = paragraph.Runs[0].Text;
                }
            }
            page.Document = WrittenBookDocumentCodec.BuildDocument(snapshots, false);
            RefreshStableState();
            Log(pageLog);
        }
        #endregion
    }
}
