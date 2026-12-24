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
        private bool ValidateRevisionAnchor(WrittenBookRevision revision, out WrittenBookPage page, out List<WrittenBookParagraphSnapshot> snapshots)
        {
            page = WrittenBookPages.FirstOrDefault(item => item.Id == revision.PageId);
            snapshots = null;
            if (page is null || page.IsManagedToc)
            {
                return false;
            }
            snapshots = WrittenBookDocumentCodec.Flatten(page.Document);
            string flat = WrittenBookSnapshotText.GetFlatText(snapshots);
            if (revision.Kind == WrittenBookRevisionKind.Insert)
            {
                if (revision.Start < 0 || revision.Start > flat.Length)
                {
                    int preferred = Math.Clamp(revision.Start, 0, flat.Length);
                    int relocated = string.IsNullOrEmpty(revision.NewText)
                        ? -1
                        : WrittenBookAnchorLocator.FindNearest(flat, revision.NewText, preferred);
                    revision.Start = relocated >= 0 ? relocated : preferred;
                }
                revision.IsOrphaned = false;
                return true;
            }
            if (revision.Start < 0 || revision.Start + revision.Length > flat.Length
                || WrittenBookSnapshotText.GetRangeText(snapshots, revision.Start, revision.Length) != revision.OriginalText)
            {
                if (!string.IsNullOrEmpty(revision.OriginalText))
                {
                    int relocated = WrittenBookAnchorLocator.FindNearest(flat, revision.OriginalText, revision.Start);
                    if (relocated >= 0)
                    {
                        revision.Start = relocated;
                        revision.Length = revision.OriginalText.Length;
                        revision.IsOrphaned = false;
                        return true;
                    }
                }
                return false;
            }
            revision.IsOrphaned = false;
            return true;
        }

        /// <summary>
        /// 页面结构变化（拆分/合并/自动分页）时，把被移动到目标页的批注与修订锚点按平面偏移迁移过去。
        /// 删除页不调用此方法，留在已删除页上的锚点会在校验中标记为孤立待处理。
        /// </summary>
        private void MigrateReviewAnchors(WrittenBookPage sourcePage, WrittenBookPage targetPage, int sourceStart, int targetStartDelta)
        {
            if (sourcePage is null || targetPage is null || sourcePage.Id == targetPage.Id)
            {
                return;
            }
            foreach (WrittenBookComment comment in Comments)
            {
                if (comment.PageId == sourcePage.Id && comment.Start >= sourceStart)
                {
                    comment.PageId = targetPage.Id;
                    comment.Start = Math.Max(0, comment.Start - sourceStart + targetStartDelta);
                }
            }
            foreach (WrittenBookRevision revision in Revisions)
            {
                if (revision.PageId == sourcePage.Id && revision.Start >= sourceStart)
                {
                    revision.PageId = targetPage.Id;
                    revision.Start = Math.Max(0, revision.Start - sourceStart + targetStartDelta);
                }
            }
        }

        public void ValidateReviewAnchors()
        {
            foreach (WrittenBookComment comment in Comments)
            {
                if (TryLocateAnchor(comment.PageId, comment.Start, comment.Length, comment.AnchorText,
                        out WrittenBookPage page, out int newStart))
                {
                    comment.PageId = page.Id;
                    comment.Start = newStart;
                    comment.Length = comment.AnchorText.Length;
                    comment.IsOrphaned = false;
                }
                else
                {
                    comment.IsOrphaned = true;
                }
            }
            foreach (WrittenBookRevision revision in Revisions)
            {
                if (ValidateRevisionAnchor(revision, out _, out _))
                {
                    revision.IsOrphaned = false;
                }
                else
                {
                    revision.IsOrphaned = true;
                }
            }
        }

        private bool TryLocateAnchor(Guid pageId, int start, int length, string anchorText, out WrittenBookPage page, out int newStart)
        {
            page = null;
            newStart = start;
            if (string.IsNullOrEmpty(anchorText))
            {
                return false;
            }
            WrittenBookPage preferred = WrittenBookPages.FirstOrDefault(item => item.Id == pageId && !item.IsManagedToc);
            if (preferred is null)
            {
                return false;
            }
            List<WrittenBookParagraphSnapshot> snapshots = WrittenBookDocumentCodec.Flatten(preferred.Document);
            string flat = WrittenBookSnapshotText.GetFlatText(snapshots);
            if (start >= 0 && start + length <= flat.Length
                && WrittenBookSnapshotText.GetRangeText(snapshots, start, length) == anchorText)
            {
                page = preferred;
                newStart = start;
                return true;
            }
            int relocated = WrittenBookAnchorLocator.FindNearest(flat, anchorText, start);
            if (relocated >= 0)
            {
                page = preferred;
                newStart = relocated;
                return true;
            }
            return false;
        }
    }
}
