using CBHK.CustomControl.TextElement;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data.Mcdoc;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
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
        private void AcceptSelectedRevision()
        {
            if (SelectedRevision is null)
            {
                return;
            }
            AcceptRevision(SelectedRevision);
        }

        [RelayCommand]
        private void RejectSelectedRevision()
        {
            if (SelectedRevision is null)
            {
                return;
            }
            PushUndoPoint("拒绝修订");
            WrittenBookRevision removed = SelectedRevision;
            Revisions.Remove(removed);
            SelectedRevision = Revisions.FirstOrDefault();
            RefreshStableState();
            Log("已拒绝" + removed.KindDisplay + "修订");
        }

        [RelayCommand]
        private void AcceptAndMoveToNextRevision()
        {
            if (SelectedRevision is null)
            {
                return;
            }
            WrittenBookRevision current = SelectedRevision;
            if (!ValidateRevisionAnchor(current, out _, out _))
            {
                current.IsOrphaned = true;
                RefreshStableState();
                Log("修订锚点已失效（孤立待处理），无法接受");
                return;
            }
            int index = Revisions.IndexOf(current);
            if (!AcceptRevision(current)) return;
            WrittenBookRevision next = index >= 0 && index < Revisions.Count ? Revisions[index] : null;
            if (next is null)
            {
                SelectedRevision = null;
                Log("已接受修订，没有下一条修订");
                return;
            }
            JumpToReviewItem(next);
        }

        [RelayCommand]
        private void RejectAndMoveToNextRevision()
        {
            if (SelectedRevision is null)
            {
                return;
            }
            PushUndoPoint("拒绝修订");
            WrittenBookRevision removed = SelectedRevision;
            int index = Revisions.IndexOf(removed);
            Revisions.Remove(removed);
            RefreshStableState();
            Log("已拒绝" + removed.KindDisplay + "修订");
            WrittenBookRevision next = index >= 0 && index < Revisions.Count ? Revisions[index] : null;
            if (next is null)
            {
                SelectedRevision = null;
                Log("已拒绝修订，没有下一条修订");
                return;
            }
            JumpToReviewItem(next);
        }

        [RelayCommand]
        private void AcceptAllRevisions()
        {
            if (Revisions.Count == 0)
            {
                return;
            }
            int accepted = 0;
            if (RunEdit("接受全部修订", () =>
            {
                foreach (WrittenBookRevision revision in Revisions.OrderByDescending(item => item.Start).ToList())
                {
                    if (!Revisions.Contains(revision)) continue;
                    if (!AcceptRevisionCore(revision)) return false;
                    accepted++;
                }
                SelectedRevision = Revisions.FirstOrDefault();
                return accepted > 0;
            })) Log("已接受 " + accepted.ToString() + " 条修订");
            else Log("接受全部修订失败，未提交任何修改");
        }

        [RelayCommand]
        private void RejectAllRevisions()
        {
            if (Revisions.Count == 0)
            {
                return;
            }
            PushUndoPoint("拒绝全部修订");
            int count = Revisions.Count;
            Revisions.Clear();
            SelectedRevision = null;
            RefreshStableState();
            Log("已拒绝 " + count.ToString() + " 条修订");
        }

        private bool AcceptRevision(WrittenBookRevision revision)
        {
            if (!ValidateRevisionAnchor(revision, out WrittenBookPage page, out List<WrittenBookParagraphSnapshot> snapshots))
            {
                revision.IsOrphaned = true;
                Log("修订锚点已失效（孤立待处理），无法接受");
                return false;
            }
            return RunEdit("接受修订", () => AcceptRevisionCore(revision));
        }

        private bool AcceptRevisionCore(WrittenBookRevision revision)
        {
            if (!ValidateRevisionAnchor(revision, out WrittenBookPage page, out List<WrittenBookParagraphSnapshot> snapshots))
            {
                revision.IsOrphaned = true;
                return false;
            }
            if (TryAcceptRevisionInPlace(revision, page, out bool handledInPlace))
            {
                return true;
            }
            if (handledInPlace)
            {
                return false;
            }
            WrittenBookRunSnapshot prototype = GetRunStyleAtOffset(snapshots, revision.Start);
            int caretOffset = revision.Start;
            List<WrittenBookParagraphSnapshot> transformed;
            switch (revision.Kind)
            {
                case WrittenBookRevisionKind.Insert:
                    transformed = WrittenBookSnapshotText.ReplaceRange(snapshots, revision.Start, 0, revision.NewText, prototype);
                    caretOffset = revision.Start + (revision.NewText ?? string.Empty).Length;
                    break;
                case WrittenBookRevisionKind.Delete:
                    transformed = WrittenBookSnapshotText.ReplaceRange(snapshots, revision.Start, revision.Length, string.Empty, prototype);
                    break;
                case WrittenBookRevisionKind.Replace:
                    transformed = WrittenBookSnapshotText.ReplaceRange(snapshots, revision.Start, revision.Length, revision.NewText, prototype);
                    caretOffset = revision.Start + (revision.NewText ?? string.Empty).Length;
                    break;
                case WrittenBookRevisionKind.Style:
                    transformed = WrittenBookSnapshotText.TransformRange(snapshots, revision.Start, revision.Start + revision.Length, run =>
                    {
                        run.FontWeight = revision.NewBold ? FontWeights.Bold : FontWeights.Normal;
                        run.FontStyle = revision.NewItalic ? FontStyles.Italic : FontStyles.Normal;
                        TextDecorationCollection decorations = new();
                        if (revision.NewUnderlined)
                        {
                            decorations.Add(TextDecorations.Baseline[0]);
                        }
                        if (revision.NewStrikethrough)
                        {
                            decorations.Add(TextDecorations.Strikethrough[0]);
                        }
                        run.TextDecorations = decorations;
                        run.IsObfuscated = revision.NewObfuscated;
                        run.Foreground = WrittenBookRunDto.FromColorText(revision.NewColor);
                    });
                    caretOffset = revision.Start + revision.Length;
                    break;
                case WrittenBookRevisionKind.Event:
                    transformed = WrittenBookSnapshotText.TransformRange(snapshots, revision.Start, revision.Start + revision.Length, run =>
                    {
                        run.HasClickEvent = revision.NewHasClickEvent;
                        run.ClickEventActionItem = revision.NewClickEventActionItem;
                        run.ClickEventValue = revision.NewClickEventValue;
                        run.HasHoverEvent = revision.NewHasHoverEvent;
                        run.HoverEventActionItem = revision.NewHoverEventActionItem;
                        run.HoverEventValue = revision.NewHoverEventValue;
                        run.HasInsertion = revision.NewHasInsertion;
                        run.InsertionValue = revision.NewInsertionValue;
                    });
                    caretOffset = revision.Start + revision.Length;
                    break;
                default:
                    return false;
            }
            Revisions.Remove(revision);
            ReplacePageDocument(page, transformed, caretOffset);
            Log("已接受" + revision.KindDisplay + "修订（" + revision.Author + "）");
            return true;
        }

        /// <summary>
        /// 修订接受的优先路径：直接在修订锚点所在的 Entry JSON 节点上就地改写（文本/样式/事件），
        /// 经与成书树编辑相同的校验、树重载、采用与锚点刷新管线提交，不重编码页面、不在前后新增 Entry。
        /// handledInPlace=false 表示结构无法就地表达（如合成文本），调用方回退旧快照管线；
        /// handledInPlace=true 且返回 false 表示已给出失败结论，不再回退。
        /// </summary>
        private bool TryAcceptRevisionInPlace(WrittenBookRevision revision, WrittenBookPage page, out bool handledInPlace)
        {
            handledInPlace = false;
            FlushPendingSourceEdit();
            JObject root;
            try
            {
                root = JObject.Parse(JsonText);
            }
            catch (Exception)
            {
                return false;
            }
            int bodyIndex = GetBodyPages().FindIndex(item => item.Id == page.Id);
            if (bodyIndex < 0)
            {
                return false;
            }
            string version = WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion).VersionText;
            WrittenBookVersionProfile profile = WrittenBookVersionProfile.Parse(version);
            if (!WrittenBookRevisionEntryEditor.TryApply(root, bodyIndex, revision, profile, out bool applied, out string error))
            {
                if (!string.IsNullOrEmpty(error))
                {
                    Log("接受修订失败：" + error);
                    handledInPlace = true;
                }
                return false;
            }
            string selectedPath = (bookTree?.SelectedItem as McdocRow)?.Node?.JsonPath;
            if (!applied)
            {
                return false;
            }
            handledInPlace = true;
            if (!TryCommitTree(root, "接受修订", "接受修订失败：", selectedPath,
                applyState: () => Revisions.Remove(revision))) return false;
            Log("已接受" + revision.KindDisplay + "修订（" + revision.Author + "）");
            return true;
        }
    }
}
