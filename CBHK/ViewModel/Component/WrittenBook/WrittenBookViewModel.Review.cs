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
        public ObservableCollection<WrittenBookComment> Comments { get; } = [];

        public ObservableCollection<WrittenBookRevision> Revisions { get; } = [];

        public ObservableCollection<VectorTextComboBoxItem> CompareGranularities { get; } =
        [
            new VectorTextComboBoxItem { ItemID = "字符级", Text = "字符级" },
            new VectorTextComboBoxItem { ItemID = "词级", Text = "词级" }
        ];

        [ObservableProperty]
        private WrittenBookComment selectedComment;

        [ObservableProperty]
        private WrittenBookRevision selectedRevision;

        [ObservableProperty]
        private string newCommentText = string.Empty;

        [ObservableProperty]
        private string commentEditAuthor = string.Empty;

        [ObservableProperty]
        private string commentEditText = string.Empty;

        [ObservableProperty]
        private bool hasCommentSelection;

        [ObservableProperty]
        private string newRevisionText = string.Empty;

        [ObservableProperty]
        private bool isReviewPanelOpen;

        [ObservableProperty]
        private bool isComparePanelOpen;

        [ObservableProperty]
        private string reviewStatus = "审阅数据只保存在工程中，不写入成书命令";

        [ObservableProperty]
        private bool compareText = true;

        [ObservableProperty]
        private bool compareFormat = true;

        [ObservableProperty]
        private bool compareEvents = true;

        [ObservableProperty]
        private bool compareComments = true;

        [ObservableProperty]
        private bool compareRevisions = true;

        [ObservableProperty]
        private VectorTextComboBoxItem selectedCompareGranularity = new() { ItemID = "字符级", Text = "字符级" };

        [ObservableProperty]
        private string compareMarkAuthor = string.Empty;


        [RelayCommand]
        private void ToggleReviewPanel() => IsReviewPanelOpen = !IsReviewPanelOpen;

        [RelayCommand]
        private void ToggleComparePanel() => IsComparePanelOpen = !IsComparePanelOpen;

        #region 批注
        partial void OnSelectedCommentChanged(WrittenBookComment value)
        {
            HasCommentSelection = value is not null;
            CommentEditAuthor = value?.Author ?? string.Empty;
            CommentEditText = value?.Text ?? string.Empty;
            if (assistInitialized)
            {
                RefreshCommentHighlight();
            }
        }

        partial void OnIsReviewPanelOpenChanged(bool value)
        {
            // 关闭审阅面板时清除当前批注定位，从而取消淡黄高亮。
            if (!value && SelectedComment is not null)
            {
                SelectedComment = null;
            }
        }

        [RelayCommand]
        private void SaveSelectedComment()
        {
            if (SelectedComment is null)
            {
                Log("请先在批注列表中选择要编辑的批注");
                return;
            }
            string author = CommentEditAuthor?.Trim() ?? string.Empty;
            if (author.Length == 0)
            {
                Log("批注作者不能为空");
                return;
            }
            string text = CommentEditText?.Trim() ?? string.Empty;
            if (text.Length == 0)
            {
                Log("批注内容不能为空");
                return;
            }
            if (string.Equals(SelectedComment.Author, author, StringComparison.Ordinal)
                && string.Equals(SelectedComment.Text, text, StringComparison.Ordinal))
            {
                return;
            }
            PushUndoPoint("编辑批注");
            SelectedComment.Author = author;
            SelectedComment.Text = text;
            RefreshCommentVisuals();
            RefreshStableState();
            Log("已更新批注（" + author + "）");
        }

        [RelayCommand]
        private void NewCommentFromSelection()
        {
            McdocRow selectedBeforeFlush = ResolveBookmarkTreeRow();
            FlushPendingSourceEdit();
            McdocRow treeRow = ResolveBookmarkTreeRowAfterFlush(selectedBeforeFlush);
            WrittenBookPage page;
            int start;
            int end;
            string selectedText;
            if (treeRow is not null)
            {
                if (!TryResolveTreeCommentAnchor(treeRow, out page, out start, out end, out selectedText, out string error))
                {
                    Log(error);
                    return;
                }
            }
            else
            {
                // 兼容未挂接左侧成书数据树的宿主：没有树节点可选时才回退到编辑区选区。
                RichTextBox editor = GetEditableEditor();
                if (editor is null)
                {
                    Log("请先打开可编辑页面再新建批注");
                    return;
                }
                page = FindPageForEditor(editor);
                if (page is null || page.IsManagedToc)
                {
                    Log("目录页不能新建批注");
                    return;
                }
                (start, end, selectedText) = GetActiveSelectionOffsets();
                if (end <= start || string.IsNullOrEmpty(selectedText))
                {
                    Log("请先选中要批注的文字");
                    return;
                }
            }
            if (page is null || page.IsManagedToc)
            {
                Log("目录页不能新建批注");
                return;
            }
            PushUndoPoint("新建批注");
            WrittenBookComment comment = new()
            {
                Author = ResolveRevisionAuthor(),
                Text = string.IsNullOrWhiteSpace(NewCommentText) ? "批注" : NewCommentText.Trim(),
                PageId = page.Id,
                Start = start,
                Length = end - start,
                AnchorText = selectedText,
                CreatedAtUtc = DateTime.UtcNow
            };
            Comments.Add(comment);
            SelectedComment = comment;
            SelectedRevision = null;
            NewCommentText = string.Empty;
            int pageIndex = WrittenBookPages.IndexOf(page);
            if (pageIndex >= 0 && CurrentPageIndex != pageIndex)
            {
                CurrentPageIndex = pageIndex;
            }
            // 新建后立即打开显示批注，让预览区马上出现角标与高亮。
            ShowReviewComments = true;
            ValidateReviewAnchors();
            RefreshStableState();
            Log("已新建批注（" + comment.Author + "）");
        }

        [RelayCommand]
        private void DeleteSelectedComment()
        {
            if (SelectedComment is null)
            {
                return;
            }
            PushUndoPoint("删除批注");
            WrittenBookComment removed = SelectedComment;
            Comments.Remove(removed);
            SelectedComment = Comments.FirstOrDefault();
            RefreshStableState();
            Log("已删除批注");
        }
        #endregion

        #region 修订创建与跟踪
        #endregion

        #region 修订接受/拒绝与锚点校验

        #endregion

        #region 审阅导航
        [RelayCommand]
        private void PreviousReviewItem()
        {
            List<IWrittenBookReviewLocation> items = GetReviewItems();
            if (items.Count == 0)
            {
                return;
            }
            int currentIndex = items.FindIndex(item => ReferenceEquals(item, SelectedComment) || ReferenceEquals(item, SelectedRevision));
            int nextIndex = currentIndex <= 0 ? items.Count - 1 : currentIndex - 1;
            JumpToReviewItem(items[nextIndex]);
        }

        [RelayCommand]
        private void NextReviewItem()
        {
            List<IWrittenBookReviewLocation> items = GetReviewItems();
            if (items.Count == 0)
            {
                return;
            }
            int currentIndex = items.FindIndex(item => ReferenceEquals(item, SelectedComment) || ReferenceEquals(item, SelectedRevision));
            int nextIndex = currentIndex < 0 || currentIndex >= items.Count - 1 ? 0 : currentIndex + 1;
            JumpToReviewItem(items[nextIndex]);
        }

        private List<IWrittenBookReviewLocation> GetReviewItems()
        {
            List<IWrittenBookReviewLocation> items = [];
            items.AddRange(Comments);
            items.AddRange(Revisions);
            return items;
        }

        private void JumpToReviewItem(IWrittenBookReviewLocation item)
        {
            Guid pageId = item.PageId;
            int start = item.Start;
            int length = item.Length;
            switch (item)
            {
                case WrittenBookComment comment:
                    SelectedComment = comment;
                    SelectedRevision = null;
                    break;
                case WrittenBookRevision revision:
                    SelectedRevision = revision;
                    SelectedComment = null;
                    break;
            }
            WrittenBookPage page = WrittenBookPages.FirstOrDefault(candidate => candidate.Id == pageId);
            if (page is null)
            {
                ReviewStatus = "该审阅项的目标页已不存在（孤立待处理）";
                return;
            }
            SelectRangeOnPage(page, start, Math.Max(1, length));
            IsReviewPanelOpen = true;
            ReviewStatus = item is WrittenBookComment ? "已定位到批注" : "已定位到修订";
        }
        #endregion

    }
}
