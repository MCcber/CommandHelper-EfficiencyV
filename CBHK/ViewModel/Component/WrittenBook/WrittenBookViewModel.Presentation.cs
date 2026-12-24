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
        #region 视图模式与呈现投影
        private readonly WrittenBookPresentationState presentationState = new();

        public bool IsPageViewSelected => presentationState.IsPageViewSelected;
        public string EffectiveViewMode => presentationState.EffectiveViewMode;
        public bool IsPageViewMode => presentationState.IsPageViewMode;
        public bool IsReadingViewMode => presentationState.IsReadingViewMode;
        public bool IsWebViewMode => presentationState.IsWebViewMode;
        public bool IsOutlineViewMode => presentationState.IsOutlineViewMode;
        public bool IsDraftViewMode => presentationState.IsDraftViewMode;
        public bool IsSinglePageMode => presentationState.IsSinglePageMode;
        public bool ShowTreePane => presentationState.ShowTreePane;
        public bool IsPreviewHeaderVisible => presentationState.IsPreviewHeaderVisible;
        public bool IsStatusBarVisible => presentationState.IsStatusBarVisible;
        public bool IsRibbonVisible => presentationState.IsRibbonVisible;
        public bool IsImmersiveChromeVisible => presentationState.IsImmersiveChromeVisible;
        public bool ShowNavigationPaneVisible => presentationState.ShowNavigationPaneVisible;
        public bool ShowWebView => presentationState.ShowWebView;
        public bool ShowOutlineView => presentationState.ShowOutlineView;
        public bool ShowDraftView => presentationState.ShowDraftView;
        public GridLength LeftPaneWidth => presentationState.LeftPaneWidth;
        public double LeftPaneMinWidth => presentationState.LeftPaneMinWidth;
        public GridLength SplitterWidth => presentationState.SplitterWidth;
        public GridLength PreviewPaneWidth => presentationState.PreviewPaneWidth;

        private void SyncPresentationState()
        {
            presentationState.Update(SelectedViewMode, IsImmersiveReader, IsFocusMode, IsImmersiveControlsVisible, ShowNavigationPane);
        }

        /// <summary>同步投影状态并通知全部呈现标志，供视图模式/专注/沉浸式切换调用。</summary>
        private void NotifyPresentationChanged()
        {
            SyncPresentationState();
            foreach (string propertyName in WrittenBookPresentationState.PropertyNames)
            {
                OnPropertyChanged(propertyName);
            }
        }

        private void OnViewModePresentationChanged()
        {
            NotifyPresentationChanged();
            RebuildPresentation();
        }

        private void AttachActivePageToSurfaces(WrittenBookPage page)
        {
            PrepareDisplaySnapshots(page);
            foreach (WrittenBookPageSurface surface in previewSurfaces.ToList())
            {
                surface.AttachPage(page);
            }
            UpdatePreviewPageNumbers();
            RefreshCommentVisuals();
        }

        private void UpdatePreviewPageNumbers()
        {
            int pageCount = WrittenBookPages.Count;
            int pageNumber = pageCount > 0 ? CurrentPageIndex + 1 : 0;
            foreach (WrittenBookPageSurface surface in previewSurfaces.ToList())
            {
                surface.SetPageNumber(pageNumber, pageCount);
            }
        }

        private void OnPresentationPageChanged()
        {
            if (!assistInitialized) return;
            RebuildPresentation();
        }

        private void RebuildPresentation()
        {
            List<WrittenBookPageSummary> summaries = BuildPageSummaries();
            RefreshWebPages(summaries);
            RefreshDraftPages(summaries);
            RefreshOutlineItems(summaries);
            RefreshNavigationItems(summaries);
            RefreshCurrentPageComments();
            RefreshCommentVisuals();
        }

        private void RefreshOutlineAndNavigation()
        {
            List<WrittenBookPageSummary> summaries = BuildPageSummaries();
            RefreshOutlineItems(summaries);
            RefreshNavigationItems(summaries);
        }

        private sealed class WrittenBookPageSummary
        {
            public int Index { get; init; }
            public WrittenBookPage Page { get; init; }
            public List<WrittenBookParagraphSnapshot> Snapshots { get; init; }
            public string DraftText { get; init; }
            public string FirstNonEmptyText { get; init; }
        }

        private List<WrittenBookPageSummary> BuildPageSummaries()
        {
            List<WrittenBookPageSummary> summaries = new(WrittenBookPages.Count);
            for (int index = 0; index < WrittenBookPages.Count; index++)
            {
                WrittenBookPage page = WrittenBookPages[index];
                List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
                snapshots = BuildDisplaySnapshots(page, snapshots);
                page.DisplaySnapshots = snapshots;
                string draftText = string.Join("\n", snapshots.Select(paragraph => paragraph.GetText()));
                string firstNonEmpty = snapshots.Select(paragraph => (paragraph.GetText() ?? string.Empty).Trim()).FirstOrDefault(text => text.Length > 0) ?? string.Empty;
                summaries.Add(new WrittenBookPageSummary
                {
                    Index = index,
                    Page = page,
                    Snapshots = snapshots,
                    DraftText = draftText,
                    FirstNonEmptyText = firstNonEmpty
                });
            }
            return summaries;
        }

        private void RefreshWebPages(List<WrittenBookPageSummary> summaries)
        {
            WebPages.Clear();
            foreach (WrittenBookPageSummary summary in summaries)
            {
                WrittenBookPage page = summary.Page;
                FlowDocument template = WrittenBookDocumentCodec.BuildDocument(summary.Snapshots, false);
                IReadOnlyList<WrittenBookComment> comments = ShowReviewComments
                    ? Comments.Where(comment => comment is { IsOrphaned: false } && comment.PageId == page.Id).ToList()
                    : Array.Empty<WrittenBookComment>();
                WebPages.Add(new WrittenBookWebPage { PageIndex = summary.Index, Header = "第 " + (summary.Index + 1) + " 页", Document = template, Comments = comments, FocusedComment = ResolveFocusedComment(page, comments) });
            }
        }

        private void RefreshDraftPages(List<WrittenBookPageSummary> summaries)
        {
            DraftPages.Clear();
            foreach (WrittenBookPageSummary summary in summaries)
            {
                DraftPages.Add(new WrittenBookDraftPage { PageIndex = summary.Index, Header = "第 " + (summary.Index + 1) + " 页", Text = summary.DraftText });
            }
        }

        private void RefreshOutlineItems(List<WrittenBookPageSummary> summaries)
        {
            OutlineItems.Clear();
            AddOutlineGroup("目录");
            foreach (WrittenBookTocEntry entry in TocEntries.Where(item => item.HasValidTarget && item.TargetPageNumber > 0))
            {
                OutlineItems.Add(new WrittenBookOutlineItem { PageIndex = entry.TargetPageNumber - 1, ParagraphIndex = -1, Title = entry.Title ?? string.Empty, Detail = "第 " + entry.TargetPageNumber + " 页", Margin = new Thickness(18, 2, 4, 2), TitleFontSize = 13 });
            }
            AddOutlineGroup("书签");
            foreach (WrittenBookBookmark bookmark in Bookmarks.Where(item => item.IsValid && item.PageNumber > 0))
            {
                OutlineItems.Add(new WrittenBookOutlineItem { PageIndex = bookmark.PageNumber - 1, ParagraphIndex = -1, Title = string.IsNullOrWhiteSpace(bookmark.Name) ? "书签" : bookmark.Name, Detail = "第 " + bookmark.PageNumber + " 页", Margin = new Thickness(18, 2, 4, 2), TitleFontSize = 13 });
            }
            foreach (WrittenBookPageSummary summary in summaries)
            {
                int pageIndex = summary.Index;
                List<WrittenBookParagraphSnapshot> snapshots = summary.Snapshots;
                OutlineItems.Add(new WrittenBookOutlineItem
                {
                    PageIndex = pageIndex,
                    ParagraphIndex = -1,
                    Title = "第 " + (pageIndex + 1) + " 页",
                    Detail = Truncate(summary.FirstNonEmptyText, 24, "（空页）"),
                    Margin = new Thickness(4, 5, 4, 2),
                    TitleWeight = FontWeights.SemiBold,
                    TitleFontSize = 13
                });
                for (int paragraphIndex = 0; paragraphIndex < snapshots.Count; paragraphIndex++)
                {
                    WrittenBookParagraphSnapshot paragraph = snapshots[paragraphIndex];
                    string text = (paragraph.GetText() ?? string.Empty).Trim();
                    if (text.Length == 0) continue;
                    string meta = BuildParagraphMeta(paragraph);
                    OutlineItems.Add(new WrittenBookOutlineItem
                    {
                        PageIndex = pageIndex,
                        ParagraphIndex = paragraphIndex,
                        Title = Truncate(text, 40, string.Empty),
                        Detail = meta,
                        Margin = new Thickness(26, 1, 4, 1),
                        TitleFontSize = 12
                    });
                }
            }
        }

        private void AddOutlineGroup(string title)
        {
            OutlineItems.Add(new WrittenBookOutlineItem { Title = title, IsGroup = true, IsClickable = false, Margin = new Thickness(2, 6, 4, 2), TitleWeight = FontWeights.Bold, TitleFontSize = 12, Foreground = Brushes.DimGray });
        }

        private static string BuildParagraphMeta(WrittenBookParagraphSnapshot paragraph)
        {
            int bold = 0, italic = 0, decoration = 0, colored = 0, obfuscated = 0, events = 0;
            foreach (WrittenBookRunSnapshot run in paragraph.Runs)
            {
                if (run.FontWeight >= FontWeights.SemiBold) bold++;
                if (run.FontStyle != FontStyles.Normal) italic++;
                if (run.TextDecorations is { Count: > 0 }) decoration++;
                if (run.Foreground is SolidColorBrush brush && brush.Color != Colors.Black) colored++;
                if (run.IsObfuscated) obfuscated++;
                if (run.HasClickEvent) events++;
                if (run.HasHoverEvent) events++;
                if (run.HasInsertion) events++;
            }
            List<string> parts = [];
            if (bold > 0) parts.Add("粗体 " + bold);
            if (italic > 0) parts.Add("斜体 " + italic);
            if (decoration > 0) parts.Add("下划线/删除线 " + decoration);
            if (colored > 0) parts.Add("颜色 " + colored);
            if (obfuscated > 0) parts.Add("混淆 " + obfuscated);
            if (events > 0) parts.Add("事件 " + events);
            return parts.Count == 0 ? "无样式/事件" : string.Join(" · ", parts);
        }

        private static string Truncate(string text, int max, string empty)
        {
            if (string.IsNullOrWhiteSpace(text)) return empty;
            text = text.Trim();
            return text.Length <= max ? text : text.Substring(0, max) + "…";
        }

        private void RefreshNavigationItems(List<WrittenBookPageSummary> summaries)
        {
            NavigationItems.Clear();
            foreach (WrittenBookPageSummary summary in summaries)
            {
                int pageIndex = summary.Index;
                NavigationItems.Add(new WrittenBookNavigationItem { PageIndex = pageIndex, ParagraphIndex = -1, Title = "第 " + (pageIndex + 1) + " 页", Detail = Truncate(summary.FirstNonEmptyText, 24, "（空页）"), Margin = new Thickness(2, 5, 2, 2), TitleWeight = FontWeights.SemiBold });
                foreach (WrittenBookTocEntry entry in TocEntries.Where(item => item.HasValidTarget && item.TargetPageNumber == pageIndex + 1))
                {
                    NavigationItems.Add(new WrittenBookNavigationItem { PageIndex = pageIndex, ParagraphIndex = -1, Title = "目录 · " + (entry.Title ?? string.Empty), Margin = new Thickness(18, 1, 2, 1) });
                }
                foreach (WrittenBookBookmark bookmark in Bookmarks.Where(item => item.IsValid && item.PageNumber == pageIndex + 1))
                {
                    NavigationItems.Add(new WrittenBookNavigationItem { PageIndex = pageIndex, ParagraphIndex = -1, Title = "书签 · " + (string.IsNullOrWhiteSpace(bookmark.Name) ? "书签" : bookmark.Name), Margin = new Thickness(18, 1, 2, 1) });
                }
            }
        }

        private void RefreshCurrentPageComments()
        {
            CurrentPageComments.Clear();
            WrittenBookPage page = GetActivePage();
            if (page is not null)
            {
                foreach (WrittenBookComment comment in Comments.Where(item => item is { IsOrphaned: false } && item.PageId == page.Id)) CurrentPageComments.Add(comment);
            }
            OnPropertyChanged(nameof(HasCurrentPageComments));
        }

        private void RefreshCommentsPresentation()
        {
            RefreshCurrentPageComments();
            RefreshCommentVisuals();
        }

        private void RefreshWebPageComments()
        {
            if (WebPages.Count == 0) return;
            for (int index = 0; index < WebPages.Count; index++)
            {
                WrittenBookWebPage webPage = WebPages[index];
                WrittenBookPage page = index < WrittenBookPages.Count ? WrittenBookPages[index] : null;
                IReadOnlyList<WrittenBookComment> comments = page is null || !ShowReviewComments
                    ? Array.Empty<WrittenBookComment>()
                    : Comments.Where(comment => comment is { IsOrphaned: false } && comment.PageId == page.Id).ToList();
                WrittenBookComment focused = ResolveFocusedComment(page, comments);
                if (webPage.Comments.Count == comments.Count && webPage.Comments.SequenceEqual(comments) && ReferenceEquals(webPage.FocusedComment, focused)) continue;
                WebPages[index] = new WrittenBookWebPage
                {
                    PageIndex = webPage.PageIndex,
                    Header = webPage.Header,
                    Document = webPage.Document,
                    Comments = comments,
                    FocusedComment = focused
                };
            }
        }

        private WrittenBookComment ResolveFocusedComment(WrittenBookPage page, IReadOnlyList<WrittenBookComment> visibleComments)
        {
            foreach (WrittenBookComment comment in visibleComments)
                comment.DisplayOffsets = page?.DisplayOffsets ?? WrittenBookDisplayOffsetMap.Empty;
            WrittenBookComment selected = SelectedComment;
            if (selected is null || page is null || selected.IsOrphaned || selected.PageId != page.Id) return null;
            foreach (WrittenBookComment comment in visibleComments)
            {
                if (ReferenceEquals(comment, selected) || comment.Id == selected.Id) return comment;
            }
            return null;
        }

        private void RefreshCommentVisuals()
        {
            RefreshWebPageComments();
            bool visible = ShowReviewComments && IsSinglePageMode;
            IReadOnlyList<WrittenBookComment> comments = visible ? CurrentPageComments.ToList() : Array.Empty<WrittenBookComment>();
            WrittenBookPage activePage = GetActivePage();
            WrittenBookComment focused = visible ? ResolveFocusedComment(activePage, comments) : null;
            foreach (WrittenBookPageSurface surface in previewSurfaces.ToList())
            {
                surface.SetCommentPresentation(comments, visible, focused);
            }
        }

        /// <summary>只刷新当前聚焦批注的淡黄底色（选中、悬停角标或清空选择时调用）。</summary>
        private void RefreshCommentHighlight()
        {
            RefreshWebPageComments();
            bool visible = ShowReviewComments && IsSinglePageMode;
            WrittenBookComment focused = visible ? ResolveFocusedComment(GetActivePage(), CurrentPageComments.ToList()) : null;
            foreach (WrittenBookPageSurface surface in previewSurfaces.ToList())
            {
                surface.SetCommentHighlight(focused);
            }
        }

        public void SelectCommentFromPreview(WrittenBookComment comment)
        {
            if (comment is null) return;
            SelectedComment = comment;
            Log("已选中批注：" + comment.Author);
        }

        /// <summary>鼠标悬停角标：把该批注设为当前聚焦批注（不写日志）。</summary>
        public void HoverCommentFromPreview(WrittenBookComment comment)
        {
            if (comment is null) return;
            if (ReferenceEquals(SelectedComment, comment) || (SelectedComment is not null && SelectedComment.Id == comment.Id)) return;
            SelectedComment = comment;
        }
        #endregion
    }
}
