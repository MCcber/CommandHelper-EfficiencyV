using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    public enum WrittenBookDiffGranularity
    {
        Character,
        Word
    }

    public static class WrittenBookDiffDisplayNames
    {
        public static string ToDisplayName(this WrittenBookDiffGranularity granularity)
        {
            return granularity == WrittenBookDiffGranularity.Word ? "词级" : "字符级";
        }
    }

    public class WrittenBookCompareOptions
    {
        public bool CompareText { get; set; } = true;
        public bool CompareFormat { get; set; } = true;
        public bool CompareEvents { get; set; } = true;
        public bool CompareComments { get; set; } = true;
        public bool CompareRevisions { get; set; } = true;
        public WrittenBookDiffGranularity Granularity { get; set; } = WrittenBookDiffGranularity.Character;
        public string MarkAuthor { get; set; } = string.Empty;
    }

    public class WrittenBookCompareResult
    {
        public WrittenBookProjectState State { get; set; }
        public int TextDifferenceCount { get; set; }
        public int FormatDifferenceCount { get; set; }
        public int EventDifferenceCount { get; set; }
        public int ImportedRevisionCount { get; set; }
        public int ImportedCommentCount { get; set; }
        public int ConflictCount { get; set; }
        public string Summary { get; set; } = string.Empty;
    }

    /// <summary>
    /// 文档比较与合并：
    /// 比较以原文档为正文基座，把修订文档的差异转成挂起的修订/批注；
    /// 合并把修订文档里的作者修订并入原文档，重叠修订并排保留供人工接受或拒绝。
    /// </summary>
    public static class WrittenBookCompareEngine
    {
        private static readonly JsonSerializerSettings CloneSettings = new()
        {
            Formatting = Formatting.None,
            NullValueHandling = NullValueHandling.Ignore
        };

        public static WrittenBookProjectState CloneState(WrittenBookProjectState state)
        {
            string json = JsonConvert.SerializeObject(state, CloneSettings);
            return JsonConvert.DeserializeObject<WrittenBookProjectState>(json, CloneSettings) ?? new WrittenBookProjectState();
        }

        public static WrittenBookCompareResult Compare(
            WrittenBookProjectFile originalFile,
            WrittenBookProjectFile revisedFile,
            WrittenBookCompareOptions options)
        {
            options ??= new WrittenBookCompareOptions();
            WrittenBookProjectState original = CloneState(originalFile?.State ?? new WrittenBookProjectState());
            WrittenBookProjectState revised = revisedFile?.State ?? new WrittenBookProjectState();
            WrittenBookProjectState result = CloneState(original);
            WrittenBookCompareResult summary = new() { State = result };
            string author = string.IsNullOrWhiteSpace(options.MarkAuthor) ? "比较" : options.MarkAuthor.Trim();

            PageCorrespondence correspondence = BuildPageCorrespondence(original, revised);
            List<WrittenBookPageDto> originalBody = correspondence.OriginalBody;
            List<WrittenBookPageDto> revisedBody = correspondence.RevisedBody;
            List<WrittenBookPageDto> resultBody = originalBody.Select(ClonePage).ToList();
            Guid[] revisedResultIds = new Guid[revisedBody.Count];
            Dictionary<Guid, Guid> revisedPageToResultId = [];
            Dictionary<Guid, Guid> tocPageMap = BuildTocPageMap(original, revised);

            for (int revisedIndex = 0; revisedIndex < revisedBody.Count; revisedIndex++)
            {
                int originalIndex = correspondence.RevisedToOriginal[revisedIndex];
                if (originalIndex < 0)
                {
                    continue;
                }
                Guid resultPageId = originalBody[originalIndex].Id;
                revisedResultIds[revisedIndex] = resultPageId;
                if (revisedBody[revisedIndex].Id != Guid.Empty)
                {
                    revisedPageToResultId[revisedBody[revisedIndex].Id] = resultPageId;
                }
            }

            // 修订文档中未按稳定身份匹配到原页的页面是新增页，按修订顺序相对相邻匹配页插入结果。
            for (int revisedIndex = 0; revisedIndex < revisedBody.Count; revisedIndex++)
            {
                if (correspondence.RevisedToOriginal[revisedIndex] >= 0)
                {
                    continue;
                }
                WrittenBookPageDto revisedPage = revisedBody[revisedIndex];
                WrittenBookPageDto addedPage = new()
                {
                    Id = Guid.NewGuid(),
                    Kind = revisedPage.Kind
                };
                addedPage.Paragraphs.Add(new WrittenBookParagraphDto());
                int insertIndex = -1;
                for (int previous = revisedIndex - 1; previous >= 0; previous--)
                {
                    if (revisedResultIds[previous] == Guid.Empty)
                    {
                        continue;
                    }
                    int existingIndex = resultBody.FindIndex(page => page.Id == revisedResultIds[previous]);
                    if (existingIndex >= 0)
                    {
                        insertIndex = existingIndex + 1;
                        break;
                    }
                }
                if (insertIndex < 0)
                {
                    for (int next = revisedIndex + 1; next < revisedBody.Count; next++)
                    {
                        if (revisedResultIds[next] == Guid.Empty)
                        {
                            continue;
                        }
                        int existingIndex = resultBody.FindIndex(page => page.Id == revisedResultIds[next]);
                        if (existingIndex >= 0)
                        {
                            insertIndex = existingIndex;
                            break;
                        }
                    }
                }
                if (insertIndex < 0)
                {
                    insertIndex = resultBody.Count;
                }
                resultBody.Insert(insertIndex, addedPage);
                revisedResultIds[revisedIndex] = addedPage.Id;
                if (revisedPage.Id != Guid.Empty)
                {
                    revisedPageToResultId[revisedPage.Id] = addedPage.Id;
                }
            }

            result.Pages.Clear();
            foreach (WrittenBookPageDto tocPage in original.Pages ?? [])
            {
                if (IsTocPage(tocPage))
                {
                    result.Pages.Add(ClonePage(tocPage));
                }
            }
            foreach (WrittenBookPageDto bodyPage in resultBody)
            {
                result.Pages.Add(bodyPage);
            }

            result.Revisions.Clear();
            if (options.CompareRevisions)
            {
                foreach (WrittenBookRevisionDto revision in original.Revisions ?? [])
                {
                    result.Revisions.Add(CloneRevision(revision));
                }
                foreach (WrittenBookRevisionDto revision in revised.Revisions ?? [])
                {
                    Guid mappedPageId;
                    if (!TryMapPage(revisedPageToResultId, tocPageMap, revision.PageId, out mappedPageId))
                    {
                        continue;
                    }
                    WrittenBookRevisionDto copy = CloneRevision(revision);
                    copy.PageId = mappedPageId;
                    if (!result.Revisions.Any(item => item.Id == copy.Id))
                    {
                        result.Revisions.Add(copy);
                        summary.ImportedRevisionCount++;
                    }
                }
            }
            if (options.CompareComments)
            {
                result.Comments.Clear();
                foreach (WrittenBookCommentDto comment in original.Comments ?? [])
                {
                    result.Comments.Add(CloneComment(comment));
                }
                foreach (WrittenBookCommentDto comment in revised.Comments ?? [])
                {
                    Guid mappedPageId;
                    if (!TryMapPage(revisedPageToResultId, tocPageMap, comment.PageId, out mappedPageId))
                    {
                        continue;
                    }
                    WrittenBookCommentDto copy = CloneComment(comment);
                    copy.PageId = mappedPageId;
                    copy.Id = Guid.NewGuid();
                    result.Comments.Add(copy);
                    summary.ImportedCommentCount++;
                }
            }

            for (int revisedIndex = 0; revisedIndex < revisedBody.Count; revisedIndex++)
            {
                WrittenBookPageDto revisedPage = revisedBody[revisedIndex];
                int originalIndex = correspondence.RevisedToOriginal[revisedIndex];
                Guid resultPageId = revisedResultIds[revisedIndex];
                if (originalIndex < 0)
                {
                    if (options.CompareText)
                    {
                        string addedText = GetPageFlatText(revisedPage);
                        if (!string.IsNullOrEmpty(addedText))
                        {
                            result.Revisions.Add(CreateTextRevision(
                                author,
                                WrittenBookRevisionKind.Insert,
                                resultPageId, 0, 0, string.Empty, addedText));
                            summary.TextDifferenceCount++;
                        }
                    }
                    continue;
                }
                WrittenBookPageDto originalPage = originalBody[originalIndex];
                if (!string.Equals(originalPage.Kind, "Body", StringComparison.Ordinal)
                    || !string.Equals(revisedPage.Kind, "Body", StringComparison.Ordinal))
                {
                    continue;
                }
                CompareMatchedPages(originalPage, revisedPage, options, author, result, summary);
            }

            // 原文档中被修订文档移除的页面生成整页删除修订。
            for (int originalIndex = 0; originalIndex < originalBody.Count; originalIndex++)
            {
                if (correspondence.OriginalToRevised[originalIndex] >= 0 || !options.CompareText)
                {
                    continue;
                }
                WrittenBookPageDto removedPage = originalBody[originalIndex];
                string removedText = GetPageFlatText(removedPage);
                if (string.IsNullOrEmpty(removedText))
                {
                    continue;
                }
                result.Revisions.Add(CreateTextRevision(
                    author,
                    WrittenBookRevisionKind.Delete,
                    removedPage.Id, 0, removedText.Length, removedText, string.Empty));
                summary.TextDifferenceCount++;
            }

            result.BookJson = SynchronizeResultBookJson(original, result);
            summary.Summary = "比较完成：文字差异 " + summary.TextDifferenceCount.ToString()
                + "，格式差异 " + summary.FormatDifferenceCount.ToString()
                + "，事件差异 " + summary.EventDifferenceCount.ToString()
                + "，导入修订 " + summary.ImportedRevisionCount.ToString()
                + "，导入批注 " + summary.ImportedCommentCount.ToString()
                + "（粒度：" + options.Granularity.ToDisplayName() + "）";
            return summary;
        }

        private static void CompareMatchedPages(
            WrittenBookPageDto originalPage,
            WrittenBookPageDto revisedPage,
            WrittenBookCompareOptions options,
            string author,
            WrittenBookProjectState result,
            WrittenBookCompareResult summary)
        {
            string originalText = GetPageFlatText(originalPage);
            string revisedText = GetPageFlatText(revisedPage);
            List<(int OriginalStart, int RevisedStart, int Length)> alignedSpans;
            if (originalText == revisedText)
            {
                alignedSpans = originalText.Length > 0 ? [(0, 0, originalText.Length)] : [];
            }
            else
            {
                List<DiffBlock> blocks = ComputeDiffBlocks(originalText, revisedText, options.Granularity);
                alignedSpans = BuildAlignedSpans(originalText, blocks);
                if (options.CompareText)
                {
                    foreach (DiffBlock block in blocks)
                    {
                        if (block.OriginalText == block.NewText)
                        {
                            continue;
                        }
                        WrittenBookRevisionKind kind = block.OriginalText.Length == 0
                            ? WrittenBookRevisionKind.Insert
                            : (block.NewText.Length == 0 ? WrittenBookRevisionKind.Delete : WrittenBookRevisionKind.Replace);
                        result.Revisions.Add(CreateTextRevision(
                            author,
                            kind,
                            originalPage.Id,
                            block.OriginalStart,
                            block.OriginalText.Length,
                            block.OriginalText,
                            block.NewText));
                        summary.TextDifferenceCount++;
                    }
                }
            }
            if (options.CompareFormat || options.CompareEvents)
            {
                CollectStyleAndEventDifferences(
                    originalPage, revisedPage, originalText, revisedText, alignedSpans,
                    options, author, result, summary);
            }
        }
        public static WrittenBookCompareResult Merge(
            WrittenBookProjectFile originalFile,
            WrittenBookProjectFile revisedFile,
            string markAuthor)
        {
            WrittenBookProjectState original = CloneState(originalFile?.State ?? new WrittenBookProjectState());
            WrittenBookProjectState revised = revisedFile?.State ?? new WrittenBookProjectState();
            WrittenBookProjectState result = CloneState(original);
            WrittenBookCompareResult summary = new() { State = result };
            string author = string.IsNullOrWhiteSpace(markAuthor) ? "合并" : markAuthor.Trim();

            // 1. 比较两份正文的直接改动，作为待处理修订加入（保留原作者未知时的“标记为”作者）
            WrittenBookCompareOptions diffOptions = new()
            {
                CompareText = true,
                CompareFormat = true,
                CompareEvents = true,
                CompareComments = false,
                CompareRevisions = false,
                Granularity = WrittenBookDiffGranularity.Character,
                MarkAuthor = author
            };
            WrittenBookProjectFile bodyOnlyRevised = new()
            {
                State = CloneState(revised)
            };
            // 修订文档当前正文就是它的基线，直接差异只用于导入未以修订形式存在的改动
            WrittenBookCompareResult directDiff = Compare(new WrittenBookProjectFile { State = CloneState(original) }, bodyOnlyRevised, diffOptions);
            // 比较引擎已按稳定身份建立一对一页面对应，并把新增页插入结果正确位置（含末尾、页中、页首）。
            // 结果页、直接差异修订、作者修订与批注都复用同一份页列表和页面映射。
            result.Pages.Clear();
            foreach (WrittenBookPageDto page in directDiff.State.Pages ?? [])
            {
                if (page is not null)
                {
                    result.Pages.Add(ClonePage(page));
                }
            }
            PageCorrespondence correspondence = BuildPageCorrespondence(original, revised);
            HashSet<Guid> originalPageIds = new(original.Pages.Where(page => page is not null && page.Id != Guid.Empty).Select(page => page.Id));
            List<WrittenBookPageDto> addedPages = (directDiff.State.Pages ?? []).Where(page => page is not null && page.Id != Guid.Empty && !originalPageIds.Contains(page.Id)).ToList();
            Dictionary<Guid, Guid> pageMap = BuildTocPageMap(original, revised);
            for (int revisedIndex = 0; revisedIndex < correspondence.RevisedBody.Count; revisedIndex++)
            {
                int originalIndex = correspondence.RevisedToOriginal[revisedIndex];
                Guid revisedPageId = correspondence.RevisedBody[revisedIndex].Id;
                if (originalIndex >= 0)
                {
                    if (revisedPageId != Guid.Empty)
                    {
                        pageMap[revisedPageId] = correspondence.OriginalBody[originalIndex].Id;
                    }
                }
            }
            int addedCursor = 0;
            for (int revisedIndex = 0; revisedIndex < correspondence.RevisedBody.Count; revisedIndex++)
            {
                if (correspondence.RevisedToOriginal[revisedIndex] >= 0)
                {
                    continue;
                }
                if (addedCursor >= addedPages.Count)
                {
                    break;
                }
                WrittenBookPageDto addedPage = addedPages[addedCursor++];
                Guid revisedPageId = correspondence.RevisedBody[revisedIndex].Id;
                if (revisedPageId != Guid.Empty)
                {
                    pageMap[revisedPageId] = addedPage.Id;
                }
            }
            foreach (WrittenBookRevisionDto revision in directDiff.State.Revisions ?? [])
            {
                if (!revision.IsOrphaned)
                {
                    result.Revisions.Add(CloneRevision(revision));
                }
            }
            summary.TextDifferenceCount = directDiff.TextDifferenceCount;
            summary.FormatDifferenceCount = directDiff.FormatDifferenceCount;
            summary.EventDifferenceCount = directDiff.EventDifferenceCount;

            // 2. 把修订文档里的作者修订并入结果，按稳定页面映射落到有效页面；已有作者的标记原样保留
            foreach (WrittenBookRevisionDto revision in revised.Revisions ?? [])
            {
                Guid targetPageId = revision.PageId;
                if (pageMap.TryGetValue(revision.PageId, out Guid mappedId))
                {
                    targetPageId = mappedId;
                }
                if (!result.Pages.Any(page => page.Id == targetPageId))
                {
                    continue;
                }
                if (result.Revisions.Any(existing => existing.Id == revision.Id))
                {
                    continue;
                }
                WrittenBookRevisionDto copy = CloneRevision(revision);
                copy.PageId = targetPageId;
                if (string.IsNullOrWhiteSpace(copy.Author))
                {
                    copy.Author = author;
                }
                MarkConflicts(result.Revisions, copy);
                result.Revisions.Add(copy);
                summary.ImportedRevisionCount++;
            }

            // 3. 批注全部保留，并按页面映射改挂到对应结果页
            foreach (WrittenBookCommentDto comment in revised.Comments ?? [])
            {
                WrittenBookCommentDto copy = CloneComment(comment);
                copy.Id = Guid.NewGuid();
                if (pageMap.TryGetValue(comment.PageId, out Guid mappedId))
                {
                    copy.PageId = mappedId;
                }
                result.Comments.Add(copy);
                summary.ImportedCommentCount++;
            }
            result.BookJson = SynchronizeResultBookJson(original, result);
            summary.ConflictCount = result.Revisions.Count(item => item.IsConflicting);
            result.RevisionAuthor = author;
            summary.Summary = "合并完成：导入修订 " + summary.ImportedRevisionCount.ToString()
                + "，直接差异 " + (summary.TextDifferenceCount + summary.FormatDifferenceCount + summary.EventDifferenceCount).ToString()
                + "，冲突并排保留 " + summary.ConflictCount.ToString()
                + "，导入批注 " + summary.ImportedCommentCount.ToString();
            return summary;
        }
        private static void MarkConflicts(List<WrittenBookRevisionDto> existing, WrittenBookRevisionDto candidate)
        {
            foreach (WrittenBookRevisionDto revision in existing)
            {
                if (revision.PageId != candidate.PageId)
                {
                    continue;
                }
                if (string.Equals(revision.Author, candidate.Author, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                int revisionEnd = revision.Start + Math.Max(revision.Length, 1);
                int candidateEnd = candidate.Start + Math.Max(candidate.Length, 1);
                if (revision.Start < candidateEnd && candidate.Start < revisionEnd)
                {
                    revision.IsConflicting = true;
                    candidate.IsConflicting = true;
                }
            }
        }

        private sealed class PageCorrespondence
        {
            public List<WrittenBookPageDto> OriginalBody { get; } = new List<WrittenBookPageDto>();
            public List<WrittenBookPageDto> RevisedBody { get; } = new List<WrittenBookPageDto>();
            public int[] RevisedToOriginal { get; set; } = Array.Empty<int>();
            public int[] OriginalToRevised { get; set; } = Array.Empty<int>();
        }

        private static bool IsTocPage(WrittenBookPageDto page)
        {
            return page is not null && string.Equals(page.Kind, "Toc", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetPageSignature(WrittenBookPageDto page)
        {
            return (page.Kind ?? string.Empty) + "\n" + GetPageFlatText(page);
        }

        /// <summary>
        /// 先按稳定页面身份（Id）建立一对一页面对应关系；双方完全没有 Id 匹配时才退回唯一内容匹配和位置回退。
        /// 有 Id 匹配时其余未匹配页一律视为新增/删除，绝不把同一个原页同时配给多个修订页。
        /// </summary>
        private static PageCorrespondence BuildPageCorrespondence(WrittenBookProjectState original, WrittenBookProjectState revised)
        {
            PageCorrespondence correspondence = new();
            foreach (WrittenBookPageDto page in original.Pages ?? [])
            {
                if (page is not null && !IsTocPage(page))
                {
                    correspondence.OriginalBody.Add(page);
                }
            }
            foreach (WrittenBookPageDto page in revised.Pages ?? [])
            {
                if (page is not null && !IsTocPage(page))
                {
                    correspondence.RevisedBody.Add(page);
                }
            }
            List<WrittenBookPageDto> originalBody = correspondence.OriginalBody;
            List<WrittenBookPageDto> revisedBody = correspondence.RevisedBody;
            int[] revisedToOriginal = Enumerable.Repeat(-1, revisedBody.Count).ToArray();
            int[] originalToRevised = Enumerable.Repeat(-1, originalBody.Count).ToArray();
            Dictionary<Guid, int> originalById = [];
            for (int originalIndex = 0; originalIndex < originalBody.Count; originalIndex++)
            {
                Guid pageId = originalBody[originalIndex].Id;
                if (pageId != Guid.Empty && !originalById.ContainsKey(pageId))
                {
                    originalById.Add(pageId, originalIndex);
                }
            }
            bool anyIdMatch = false;
            for (int revisedIndex = 0; revisedIndex < revisedBody.Count; revisedIndex++)
            {
                Guid pageId = revisedBody[revisedIndex].Id;
                if (pageId != Guid.Empty && originalById.TryGetValue(pageId, out int originalIndex) && originalToRevised[originalIndex] < 0)
                {
                    revisedToOriginal[revisedIndex] = originalIndex;
                    originalToRevised[originalIndex] = revisedIndex;
                    anyIdMatch = true;
                }
            }
            if (!anyIdMatch)
            {
                // 两份独立生成的工程没有任何相同页面 Id：先按唯一内容匹配，再在剩余页数相等时按顺序配对。
                Dictionary<string, List<int>> originalGroups = [];
                Dictionary<string, List<int>> revisedGroups = [];
                for (int originalIndex = 0; originalIndex < originalBody.Count; originalIndex++)
                {
                    string signature = GetPageSignature(originalBody[originalIndex]);
                    if (!originalGroups.TryGetValue(signature, out List<int> group))
                    {
                        group = [];
                        originalGroups.Add(signature, group);
                    }
                    group.Add(originalIndex);
                }
                for (int revisedIndex = 0; revisedIndex < revisedBody.Count; revisedIndex++)
                {
                    string signature = GetPageSignature(revisedBody[revisedIndex]);
                    if (!revisedGroups.TryGetValue(signature, out List<int> group))
                    {
                        group = [];
                        revisedGroups.Add(signature, group);
                    }
                    group.Add(revisedIndex);
                }
                foreach (KeyValuePair<string, List<int>> pair in revisedGroups)
                {
                    if (!originalGroups.TryGetValue(pair.Key, out List<int> originalGroup) || originalGroup.Count != pair.Value.Count)
                    {
                        continue;
                    }
                    for (int item = 0; item < pair.Value.Count; item++)
                    {
                        int originalIndex = originalGroup[item];
                        int revisedIndex = pair.Value[item];
                        if (originalToRevised[originalIndex] >= 0 || revisedToOriginal[revisedIndex] >= 0)
                        {
                            continue;
                        }
                        revisedToOriginal[revisedIndex] = originalIndex;
                        originalToRevised[originalIndex] = revisedIndex;
                    }
                }
                List<int> remainingOriginal = [];
                List<int> remainingRevised = [];
                for (int originalIndex = 0; originalIndex < originalBody.Count; originalIndex++)
                {
                    if (originalToRevised[originalIndex] < 0)
                    {
                        remainingOriginal.Add(originalIndex);
                    }
                }
                for (int revisedIndex = 0; revisedIndex < revisedBody.Count; revisedIndex++)
                {
                    if (revisedToOriginal[revisedIndex] < 0)
                    {
                        remainingRevised.Add(revisedIndex);
                    }
                }
                if (remainingOriginal.Count == remainingRevised.Count)
                {
                    for (int item = 0; item < remainingOriginal.Count; item++)
                    {
                        int originalIndex = remainingOriginal[item];
                        int revisedIndex = remainingRevised[item];
                        if (originalToRevised[originalIndex] >= 0 || revisedToOriginal[revisedIndex] >= 0)
                        {
                            continue;
                        }
                        revisedToOriginal[revisedIndex] = originalIndex;
                        originalToRevised[originalIndex] = revisedIndex;
                    }
                }
            }
            correspondence.RevisedToOriginal = revisedToOriginal;
            correspondence.OriginalToRevised = originalToRevised;
            return correspondence;
        }

        private static Dictionary<Guid, Guid> BuildTocPageMap(WrittenBookProjectState original, WrittenBookProjectState revised)
        {
            Dictionary<Guid, Guid> map = [];
            foreach (WrittenBookPageDto revisedPage in revised.Pages ?? [])
            {
                if (!IsTocPage(revisedPage) || revisedPage.Id == Guid.Empty)
                {
                    continue;
                }
                if ((original.Pages ?? []).Any(page => IsTocPage(page) && page.Id == revisedPage.Id))
                {
                    map[revisedPage.Id] = revisedPage.Id;
                }
            }
            return map;
        }

        private static bool TryMapPage(
            Dictionary<Guid, Guid> bodyMap,
            Dictionary<Guid, Guid> tocMap,
            Guid revisedPageId,
            out Guid resultPageId)
        {
            if (bodyMap.TryGetValue(revisedPageId, out resultPageId))
            {
                return true;
            }
            if (tocMap.TryGetValue(revisedPageId, out resultPageId))
            {
                return true;
            }
            resultPageId = Guid.Empty;
            return false;
        }

        /// <summary>把结果 State.Pages 同步为工程 JSON 的 pages 数组：原页保留原 token，新增页写入与原页相同 schema 的空页 token。</summary>
        private static string SynchronizeResultBookJson(WrittenBookProjectState original, WrittenBookProjectState result)
        {
            if (string.IsNullOrWhiteSpace(original?.BookJson))
            {
                return result.BookJson;
            }
            JObject root;
            try
            {
                root = JObject.Parse(original.BookJson);
            }
            catch (JsonException)
            {
                return string.Empty;
            }
            List<WrittenBookPageDto> originalBody = (original.Pages ?? []).Where(page => page is not null && !IsTocPage(page)).ToList();
            List<WrittenBookPageDto> resultBody = (result.Pages ?? []).Where(page => page is not null && !IsTocPage(page)).ToList();
            Dictionary<Guid, JToken> tokensById = [];
            JArray originalPages = root.GetValue("pages", StringComparison.OrdinalIgnoreCase) as JArray;
            if (originalPages is not null)
            {
                int count = Math.Min(originalPages.Count, originalBody.Count);
                for (int index = 0; index < count; index++)
                {
                    Guid pageId = originalBody[index].Id;
                    if (pageId != Guid.Empty && originalPages[index] is JToken token && token.Type != JTokenType.Null)
                    {
                        tokensById[pageId] = token.DeepClone();
                    }
                }
            }
            WrittenBookVersionProfile schemaProfile = WrittenBookVersionProfile.ParseSchemaVersion(original.SchemaVersion);
            JArray pages = [];
            foreach (WrittenBookPageDto page in resultBody)
            {
                if (page.Id != Guid.Empty && tokensById.TryGetValue(page.Id, out JToken existingToken))
                {
                    pages.Add(existingToken.DeepClone());
                }
                else
                {
                    pages.Add(CreatePageTokenFromState(page, schemaProfile));
                }
            }
            JProperty pagesProperty = root.Property("pages", StringComparison.OrdinalIgnoreCase);
            if (pagesProperty is not null)
            {
                pagesProperty.Value = pages;
            }
            else
            {
                root["pages"] = pages;
            }
            return root.ToString(Formatting.Indented);
        }

        private static JToken CreatePageTokenFromState(WrittenBookPageDto page, WrittenBookVersionProfile schemaProfile)
        {
            WrittenBookPage modelPage = page.ToPage();
            List<WrittenBookParagraphSnapshot> paragraphs = WrittenBookDocumentCodec.Flatten(modelPage.Document);
            string pageJson = WrittenBookCommandBuilder.BuildPageComponentJson(paragraphs, WrittenBookVersionProfile.EditorProfile);
            JToken parsed = JToken.Parse(pageJson);
            JToken normalized = WrittenBookBookJsonCodec.NormalizePageTokenForEditor(parsed);
            return WrittenBookBookJsonCodec.ConvertPageTokenForSchema(normalized, schemaProfile);
        }
        private sealed class DiffBlock
        {
            public int OriginalStart;
            public string OriginalText = string.Empty;
            public string NewText = string.Empty;
        }

        private enum DiffStepKind { Equal, Delete, Insert }

        private sealed class DiffStep
        {
            public DiffStepKind Kind;
            public string Original = string.Empty;
            public string New = string.Empty;
        }

        private static List<DiffBlock> ComputeDiffBlocks(string original, string revised, WrittenBookDiffGranularity granularity)
        {
            List<string> originalTokens = Tokenize(original, granularity);
            List<string> revisedTokens = Tokenize(revised, granularity);
            List<DiffStep> steps;
            if (originalTokens.Count > 1500 || revisedTokens.Count > 1500)
            {
                steps = ComputePrefixSuffixSteps(originalTokens, revisedTokens);
            }
            else
            {
                steps = ComputeLcsSteps(originalTokens, revisedTokens);
            }
            List<DiffBlock> blocks = [];
            int originalOffset = 0;
            int index = 0;
            while (index < steps.Count)
            {
                if (steps[index].Kind == DiffStepKind.Equal)
                {
                    originalOffset += steps[index].Original.Length;
                    index++;
                    continue;
                }
                int blockStart = originalOffset;
                StringBuilder deleted = new();
                StringBuilder inserted = new();
                while (index < steps.Count && steps[index].Kind != DiffStepKind.Equal)
                {
                    if (steps[index].Kind == DiffStepKind.Delete)
                    {
                        deleted.Append(steps[index].Original);
                        originalOffset += steps[index].Original.Length;
                    }
                    else
                    {
                        inserted.Append(steps[index].New);
                    }
                    index++;
                }
                blocks.Add(new DiffBlock
                {
                    OriginalStart = blockStart,
                    OriginalText = deleted.ToString(),
                    NewText = inserted.ToString()
                });
            }
            return blocks;
        }

        private static List<DiffStep> ComputePrefixSuffixSteps(List<string> originalTokens, List<string> revisedTokens)
        {
            List<DiffStep> steps = [];
            int prefix = 0;
            while (prefix < originalTokens.Count && prefix < revisedTokens.Count && originalTokens[prefix] == revisedTokens[prefix])
            {
                steps.Add(new DiffStep { Kind = DiffStepKind.Equal, Original = originalTokens[prefix], New = revisedTokens[prefix] });
                prefix++;
            }
            int originalEnd = originalTokens.Count - 1;
            int revisedEnd = revisedTokens.Count - 1;
            List<DiffStep> suffix = [];
            while (originalEnd >= prefix && revisedEnd >= prefix && originalTokens[originalEnd] == revisedTokens[revisedEnd])
            {
                suffix.Add(new DiffStep { Kind = DiffStepKind.Equal, Original = originalTokens[originalEnd], New = revisedTokens[revisedEnd] });
                originalEnd--;
                revisedEnd--;
            }
            for (int i = prefix; i <= originalEnd; i++)
            {
                steps.Add(new DiffStep { Kind = DiffStepKind.Delete, Original = originalTokens[i] });
            }
            for (int i = prefix; i <= revisedEnd; i++)
            {
                steps.Add(new DiffStep { Kind = DiffStepKind.Insert, New = revisedTokens[i] });
            }
            suffix.Reverse();
            steps.AddRange(suffix);
            return steps;
        }

        private static List<DiffStep> ComputeLcsSteps(List<string> originalTokens, List<string> revisedTokens)
        {
            int n = originalTokens.Count;
            int m = revisedTokens.Count;
            int[,] dp = new int[n + 1, m + 1];
            for (int i = 1; i <= n; i++)
            {
                for (int j = 1; j <= m; j++)
                {
                    if (originalTokens[i - 1] == revisedTokens[j - 1])
                    {
                        dp[i, j] = dp[i - 1, j - 1] + 1;
                    }
                    else
                    {
                        dp[i, j] = Math.Max(dp[i - 1, j], dp[i, j - 1]);
                    }
                }
            }
            List<DiffStep> steps = [];
            int x = n;
            int y = m;
            while (x > 0 || y > 0)
            {
                if (x > 0 && y > 0 && originalTokens[x - 1] == revisedTokens[y - 1])
                {
                    steps.Add(new DiffStep { Kind = DiffStepKind.Equal, Original = originalTokens[x - 1], New = revisedTokens[y - 1] });
                    x--;
                    y--;
                }
                else if (x > 0 && (y == 0 || dp[x - 1, y] >= dp[x, y - 1]))
                {
                    steps.Add(new DiffStep { Kind = DiffStepKind.Delete, Original = originalTokens[x - 1] });
                    x--;
                }
                else
                {
                    steps.Add(new DiffStep { Kind = DiffStepKind.Insert, New = revisedTokens[y - 1] });
                    y--;
                }
            }
            steps.Reverse();
            return steps;
        }

        private static List<string> Tokenize(string text, WrittenBookDiffGranularity granularity)
        {
            List<string> tokens = [];
            if (string.IsNullOrEmpty(text))
            {
                return tokens;
            }
            if (granularity == WrittenBookDiffGranularity.Word)
            {
                foreach (Match match in Regex.Matches(text, @"\w+|\s+|[^\w\s]"))
                {
                    tokens.Add(match.Value);
                }
                return tokens;
            }
            for (int index = 0; index < text.Length; index++)
            {
                if (char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
                {
                    tokens.Add(text.Substring(index, 2));
                    index++;
                }
                else
                {
                    tokens.Add(text[index].ToString());
                }
            }
            return tokens;
        }

        private static List<(int OriginalStart, int RevisedStart, int Length)> BuildAlignedSpans(
            string originalText, List<DiffBlock> blocks)
        {
            List<(int OriginalStart, int RevisedStart, int Length)> spans = [];
            int originalCursor = 0;
            int revisedCursor = 0;
            foreach (DiffBlock block in blocks)
            {
                int blockOriginalStart = block.OriginalStart;
                int blockRevisedStart = block.OriginalStart + (revisedCursor - originalCursor);
                int equalLength = blockOriginalStart - originalCursor;
                if (equalLength > 0)
                {
                    spans.Add((originalCursor, revisedCursor, equalLength));
                }
                string oldText = block.OriginalText ?? string.Empty;
                string newText = block.NewText ?? string.Empty;
                int prefix = 0;
                while (prefix < oldText.Length && prefix < newText.Length && oldText[prefix] == newText[prefix])
                {
                    prefix++;
                }
                int maxSuffix = Math.Min(oldText.Length, newText.Length) - prefix;
                int suffix = 0;
                while (suffix < maxSuffix
                    && oldText[oldText.Length - 1 - suffix] == newText[newText.Length - 1 - suffix])
                {
                    suffix++;
                }
                if (prefix > 0)
                {
                    spans.Add((blockOriginalStart, blockRevisedStart, prefix));
                }
                if (suffix > 0)
                {
                    spans.Add((blockOriginalStart + oldText.Length - suffix, blockRevisedStart + newText.Length - suffix, suffix));
                }
                originalCursor = blockOriginalStart + oldText.Length;
                revisedCursor = blockRevisedStart + newText.Length;
            }
            if (originalCursor < originalText.Length)
            {
                spans.Add((originalCursor, revisedCursor, originalText.Length - originalCursor));
            }
            return spans;
        }

        private static void CollectStyleAndEventDifferences(
            WrittenBookPageDto originalPage,
            WrittenBookPageDto revisedPage,
            string originalFlat,
            string revisedFlat,
            List<(int OriginalStart, int RevisedStart, int Length)> alignedSpans,
            WrittenBookCompareOptions options,
            string author,
            WrittenBookProjectState result,
            WrittenBookCompareResult summary)
        {
            List<WrittenBookParagraphSnapshot> originalSnapshots = ToSnapshots(originalPage);
            List<WrittenBookParagraphSnapshot> revisedSnapshots = ToSnapshots(revisedPage);
            foreach ((int originalStart, int revisedStart, int length) in alignedSpans)
            {
                int spanEnd = originalStart + length;
                int originalOffset = originalStart;
                int revisedOffset = revisedStart;
                while (originalOffset < spanEnd)
                {
                    if (originalOffset >= originalFlat.Length || revisedOffset >= revisedFlat.Length)
                    {
                        break;
                    }
                    if (originalFlat[originalOffset] == '\n' || revisedFlat[revisedOffset] == '\n')
                    {
                        originalOffset++;
                        revisedOffset++;
                        continue;
                    }
                    WrittenBookRunSnapshot originalRun = FindRunAtOffset(originalSnapshots, originalOffset);
                    WrittenBookRunSnapshot revisedRun = FindRunAtOffset(revisedSnapshots, revisedOffset);
                    if (originalRun is null || revisedRun is null)
                    {
                        originalOffset++;
                        revisedOffset++;
                        continue;
                    }
                    bool styleDifferent = options.CompareFormat && StyleDiffers(originalRun, revisedRun);
                    bool eventDifferent = options.CompareEvents && EventDiffers(originalRun, revisedRun);
                    if (!styleDifferent && !eventDifferent)
                    {
                        originalOffset++;
                        revisedOffset++;
                        continue;
                    }
                    int blockStart = originalOffset;
                    originalOffset++;
                    revisedOffset++;
                    while (originalOffset < spanEnd)
                    {
                        if (originalOffset >= originalFlat.Length || revisedOffset >= revisedFlat.Length
                            || originalFlat[originalOffset] == '\n' || revisedFlat[revisedOffset] == '\n')
                        {
                            break;
                        }
                        WrittenBookRunSnapshot nextOriginal = FindRunAtOffset(originalSnapshots, originalOffset);
                        WrittenBookRunSnapshot nextRevised = FindRunAtOffset(revisedSnapshots, revisedOffset);
                        if (nextOriginal is null || nextRevised is null)
                        {
                            break;
                        }
                        bool nextStyle = options.CompareFormat && StyleDiffers(nextOriginal, nextRevised);
                        bool nextEvent = options.CompareEvents && EventDiffers(nextOriginal, nextRevised);
                        if (nextStyle != styleDifferent || nextEvent != eventDifferent
                            || !WrittenBookSnapshotText.SameRunMetadata(nextOriginal, originalRun)
                            || !WrittenBookSnapshotText.SameRunMetadata(nextRevised, revisedRun))
                        {
                            break;
                        }
                        originalOffset++;
                        revisedOffset++;
                    }
                    int blockLength = originalOffset - blockStart;
                    string originalText = originalFlat.Substring(blockStart, blockLength);
                    if (styleDifferent)
                    {
                        WrittenBookRevisionDto styleRevision = CreateTextRevision(
                            author, WrittenBookRevisionKind.Style, originalPage.Id, blockStart, blockLength, originalText, originalText);
                        ApplyStylePayload(styleRevision, revisedRun);
                        result.Revisions.Add(styleRevision);
                        summary.FormatDifferenceCount++;
                    }
                    if (eventDifferent)
                    {
                        WrittenBookRevisionDto eventRevision = CreateTextRevision(
                            author, WrittenBookRevisionKind.Event, originalPage.Id, blockStart, blockLength, originalText, originalText);
                        ApplyEventPayload(eventRevision, revisedRun);
                        result.Revisions.Add(eventRevision);
                        summary.EventDifferenceCount++;
                    }
                }
            }
        }

        private static WrittenBookRunSnapshot FindRunAtOffset(List<WrittenBookParagraphSnapshot> paragraphs, int offset)
        {
            int baseOffset = 0;
            foreach (WrittenBookParagraphSnapshot paragraph in paragraphs)
            {
                string text = paragraph.GetText();
                if (offset < baseOffset + text.Length)
                {
                    int within = offset - baseOffset;
                    int cursor = 0;
                    foreach (WrittenBookRunSnapshot run in paragraph.Runs)
                    {
                        int runLength = (run.Text ?? string.Empty).Length;
                        if (within < cursor + runLength)
                        {
                            return run;
                        }
                        cursor += runLength;
                    }
                }
                baseOffset += text.Length + 1;
            }
            return null;
        }

        private static bool StyleDiffers(WrittenBookRunSnapshot left, WrittenBookRunSnapshot right)
        {
            return left.FontWeight != right.FontWeight
                || left.FontStyle != right.FontStyle
                || WrittenBookRunDto.ContainsDecoration(left.TextDecorations, TextDecorationLocation.Underline) != WrittenBookRunDto.ContainsDecoration(right.TextDecorations, TextDecorationLocation.Underline)
                || WrittenBookRunDto.ContainsDecoration(left.TextDecorations, TextDecorationLocation.Strikethrough) != WrittenBookRunDto.ContainsDecoration(right.TextDecorations, TextDecorationLocation.Strikethrough)
                || left.IsObfuscated != right.IsObfuscated
                || WrittenBookRunDto.ToColorText(left.Foreground) != WrittenBookRunDto.ToColorText(right.Foreground);
        }

        private static bool EventDiffers(WrittenBookRunSnapshot left, WrittenBookRunSnapshot right)
        {
            return left.HasClickEvent != right.HasClickEvent
                || (left.HasClickEvent && (left.ClickEventActionItem != right.ClickEventActionItem || left.ClickEventValue != right.ClickEventValue))
                || left.HasHoverEvent != right.HasHoverEvent
                || (left.HasHoverEvent && (left.HoverEventActionItem != right.HoverEventActionItem || left.HoverEventValue != right.HoverEventValue))
                || left.HasInsertion != right.HasInsertion
                || (left.HasInsertion && left.InsertionValue != right.InsertionValue);
        }

        private static void ApplyStylePayload(WrittenBookRevisionDto revision, WrittenBookRunSnapshot run)
        {
            revision.NewBold = run.FontWeight == FontWeights.Bold;
            revision.NewItalic = run.FontStyle == FontStyles.Italic;
            revision.NewUnderlined = WrittenBookRunDto.ContainsDecoration(run.TextDecorations, TextDecorationLocation.Underline);
            revision.NewStrikethrough = WrittenBookRunDto.ContainsDecoration(run.TextDecorations, TextDecorationLocation.Strikethrough);
            revision.NewObfuscated = run.IsObfuscated;
            revision.NewColor = WrittenBookRunDto.ToColorText(run.Foreground);
        }

        private static void ApplyEventPayload(WrittenBookRevisionDto revision, WrittenBookRunSnapshot run)
        {
            revision.NewHasClickEvent = run.HasClickEvent;
            revision.NewClickEventActionItem = run.ClickEventActionItem;
            revision.NewClickEventValue = run.ClickEventValue;
            revision.NewHasHoverEvent = run.HasHoverEvent;
            revision.NewHoverEventActionItem = run.HoverEventActionItem;
            revision.NewHoverEventValue = run.HoverEventValue;
            revision.NewHasInsertion = run.HasInsertion;
            revision.NewInsertionValue = run.InsertionValue;
        }

        private static WrittenBookRevisionDto CreateTextRevision(
            string author,
            WrittenBookRevisionKind kind,
            Guid pageId,
            int start,
            int length,
            string originalText,
            string newText)
        {
            return new WrittenBookRevisionDto
            {
                Id = Guid.NewGuid(),
                Kind = kind.ToString(),
                Author = author,
                PageId = pageId,
                Start = start,
                Length = length,
                OriginalText = originalText ?? string.Empty,
                NewText = newText ?? string.Empty,
                CreatedAtUtc = DateTime.UtcNow
            };
        }

        private static string GetPageFlatText(WrittenBookPageDto page)
        {
            return WrittenBookSnapshotText.GetFlatText(ToSnapshots(page));
        }

        private static List<WrittenBookParagraphSnapshot> ToSnapshots(WrittenBookPageDto page)
        {
            List<WrittenBookParagraphSnapshot> snapshots = [];
            foreach (WrittenBookParagraphDto paragraph in page?.Paragraphs ?? [])
            {
                snapshots.Add(paragraph.ToSnapshot());
            }
            if (snapshots.Count == 0)
            {
                snapshots.Add(new WrittenBookParagraphSnapshot());
            }
            return snapshots;
        }

        private static WrittenBookPageDto ClonePage(WrittenBookPageDto source)
        {
            return JsonConvert.DeserializeObject<WrittenBookPageDto>(
                JsonConvert.SerializeObject(source, CloneSettings), CloneSettings) ?? new WrittenBookPageDto();
        }

        private static WrittenBookRevisionDto CloneRevision(WrittenBookRevisionDto source)
        {
            return JsonConvert.DeserializeObject<WrittenBookRevisionDto>(
                JsonConvert.SerializeObject(source, CloneSettings), CloneSettings) ?? new WrittenBookRevisionDto();
        }

        private static WrittenBookCommentDto CloneComment(WrittenBookCommentDto source)
        {
            return JsonConvert.DeserializeObject<WrittenBookCommentDto>(
                JsonConvert.SerializeObject(source, CloneSettings), CloneSettings) ?? new WrittenBookCommentDto();
        }
    }
}
