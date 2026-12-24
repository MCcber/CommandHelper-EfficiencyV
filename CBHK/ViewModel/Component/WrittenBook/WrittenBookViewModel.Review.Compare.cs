using CBHK.CustomControl.TextElement;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace CBHK.ViewModel.Generator
{
    public partial class WrittenBookViewModel
    {
        [RelayCommand]
        private void CompareDocuments()
        {
            if (!TryPickTwoProjectFiles("比较文档：请依次选择原文档和修订文档", out WrittenBookProjectFile original, out WrittenBookProjectFile revised))
            {
                return;
            }
            WrittenBookCompareOptions options = BuildCompareOptions();
            WrittenBookCompareResult result = WrittenBookCompareEngine.Compare(original, revised, options);
            ApplyCompareResult(result, "● 比较结果");
        }

        [RelayCommand]
        private void MergeDocuments()
        {
            if (!TryPickTwoProjectFiles("合并文档：请依次选择原文档和含修订的文档", out WrittenBookProjectFile original, out WrittenBookProjectFile revised))
            {
                return;
            }
            string author = string.IsNullOrWhiteSpace(CompareMarkAuthor) ? RevisionAuthor : CompareMarkAuthor.Trim();
            WrittenBookCompareResult result = WrittenBookCompareEngine.Merge(original, revised, author);
            ApplyCompareResult(result, "● 合并结果");
        }

        private WrittenBookCompareOptions BuildCompareOptions()
        {
            return new WrittenBookCompareOptions
            {
                CompareText = CompareText,
                CompareFormat = CompareFormat,
                CompareEvents = CompareEvents,
                CompareComments = CompareComments,
                CompareRevisions = CompareRevisions,
                Granularity = SelectedCompareGranularity?.Text == "词级" ? WrittenBookDiffGranularity.Word : WrittenBookDiffGranularity.Character,
                MarkAuthor = string.IsNullOrWhiteSpace(CompareMarkAuthor) ? RevisionAuthor : CompareMarkAuthor.Trim()
            };
        }

        private void ApplyCompareResult(WrittenBookCompareResult result, string displayName)
        {
            if (result?.State is null)
            {
                Log("比较/合并未产生结果");
                return;
            }
            // 比较/合并会替换当前工程：先询问是否保存未保存内容，取消或保存失败则保留当前工程不切换。
            if (!PromptSavePendingChanges("比较/合并", "当前工程的左侧树视图数据已更改，是否保存工程文件？"))
            {
                Log("已取消比较/合并");
                return;
            }
            RestoreProjectState(result.State);
            formatBrush.Clear();
            history.Clear();
            currentProjectPath = null;
            MarkProjectDirty(true);
            CurrentProjectDisplay = displayName;
            UpdateUndoStates();
            ReviewStatus = result.Summary;
            Log(result.Summary);
        }

        private bool TryPickTwoProjectFiles(string title, out WrittenBookProjectFile original, out WrittenBookProjectFile revised)
        {
            original = null;
            revised = null;
            OpenFileDialog dialog = new()
            {
                Title = title,
                Filter = "成书工程 (*" + WrittenBookProjectStore.ProjectExtension + ")|*" + WrittenBookProjectStore.ProjectExtension + "|所有文件 (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = true
            };
            if (dialog.ShowDialog() != true || dialog.FileNames.Length < 2)
            {
                Log("未选择两份工程文件");
                return false;
            }
            original = WrittenBookProjectStore.LoadProject(dialog.FileNames[0], out string firstError);
            revised = WrittenBookProjectStore.LoadProject(dialog.FileNames[1], out string secondError);
            if (original is null || revised is null)
            {
                Log("读取工程失败：" + firstError + " " + secondError);
                return false;
            }
            return true;
        }
    }
}
