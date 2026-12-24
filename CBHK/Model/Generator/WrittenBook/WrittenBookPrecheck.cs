using CBHK.CustomControl.TextElement;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Documents;

namespace CBHK.Model.Generator.WrittenBook
{
    public sealed class WrittenBookPrecheckIssue
    {
        public string Category { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public int PageNumber { get; set; }

        public override string ToString()
        {
            return PageNumber > 0
                ? "[第 " + PageNumber.ToString() + " 页] " + Message
                : "[" + Category + "] " + Message;
        }
    }

    /// <summary>生成前检查：按目标版本列出不支持或失效的事件、样式字段与结构问题。</summary>
    public static class WrittenBookPrecheckService
    {
        public static List<WrittenBookPrecheckIssue> Check(
            IReadOnlyList<WrittenBookPage> pages,
            string versionText,
            IEnumerable<WrittenBookTocEntry> tocEntries,
            IEnumerable<WrittenBookBookmark> bookmarks,
            string title,
            string author,
            JToken bookRoot = null,
            IReadOnlyDictionary<Guid, List<WrittenBookParagraphSnapshot>> pageSnapshots = null)
        {
            List<WrittenBookPrecheckIssue> issues = [];
            WrittenBookVersionProfile profile = WrittenBookVersionProfile.Parse(versionText);
            pages ??= [];
            CheckBookLimits(pages, title, author, profile, issues);
            HashSet<Guid> bookmarkAnchors = CollectBookmarkAnchors(pages, pageSnapshots);
            HashSet<Guid> seenCrossReferences = [];
            HashSet<Guid> validBookmarkIds = new(bookmarks?.Where(item => item.IsValid).Select(item => item.Id) ?? []);
            CheckPageRuns(pages, profile, bookmarkAnchors, validBookmarkIds, seenCrossReferences, issues, pageSnapshots);
            CheckBookmarks(bookmarks, bookmarkAnchors, issues);
            CheckTocEntries(tocEntries, profile, issues);
            // Q13：工程 JSON 保持编辑档案（26.3 结构），目标版本差异在这里按页 token 逐项列出，
            // 与生成写出层的版本清洗规则一一对应（不静默降级，由用户确认跳过或取消生成）。
            CollectTokenCompatibilityIssues(bookRoot, pages, profile, issues);
            return DeduplicateIssues(issues);
        }

        private static void CheckBookLimits(
            IReadOnlyList<WrittenBookPage> pages,
            string title,
            string author,
            WrittenBookVersionProfile profile,
            List<WrittenBookPrecheckIssue> issues)
        {
            if (pages.Count > WrittenBookLimits.MaxPages)
            {
                issues.Add(new WrittenBookPrecheckIssue
                {
                    Category = "页数",
                    Message = "全书共 " + pages.Count.ToString() + " 页，超过上限 " + WrittenBookLimits.MaxPages.ToString() + " 页"
                });
            }
            if (!string.IsNullOrEmpty(title) && title.Length > 32)
            {
                issues.Add(new WrittenBookPrecheckIssue
                {
                    Category = "书籍信息",
                    Message = "标题超过 32 个字符，游戏可能拒绝该成书命令"
                });
            }
            if (!string.IsNullOrEmpty(author) && author.Length > 32)
            {
                issues.Add(new WrittenBookPrecheckIssue
                {
                    Category = "书籍信息",
                    Message = "作者超过 32 个字符，游戏可能拒绝该成书命令"
                });
            }
            if (profile.IsFallbackVersion)
            {
                issues.Add(new WrittenBookPrecheckIssue
                {
                    Category = "版本",
                    Message = "无法解析目标版本“" + profile.VersionText + "”，已按 1.21.5 处理"
                });
            }
        }

        private static Dictionary<WrittenBookPage, int> BuildPageIndex(IReadOnlyList<WrittenBookPage> pages)
        {
            Dictionary<WrittenBookPage, int> pageIndexByPage = new(ReferenceEqualityComparer.Instance);
            for (int pageIndex = 0; pageIndex < pages.Count; pageIndex++)
            {
                WrittenBookPage page = pages[pageIndex];
                if (page is not null)
                {
                    pageIndexByPage[page] = pageIndex;
                }
            }
            return pageIndexByPage;
        }

        private static List<WrittenBookParagraphSnapshot> GetEffectiveSnapshots(
            WrittenBookPage page,
            IReadOnlyDictionary<Guid, List<WrittenBookParagraphSnapshot>> pageSnapshots)
        {
            if (page?.Document is null)
            {
                return null;
            }
            if (pageSnapshots is not null && pageSnapshots.TryGetValue(page.Id, out List<WrittenBookParagraphSnapshot> effective)
                && effective is not null)
            {
                return effective;
            }
            return WrittenBookDocumentCodec.Flatten(page.Document);
        }

        private static HashSet<Guid> CollectBookmarkAnchors(
            IReadOnlyList<WrittenBookPage> pages,
            IReadOnlyDictionary<Guid, List<WrittenBookParagraphSnapshot>> pageSnapshots)
        {
            HashSet<Guid> bookmarkAnchors = [];
            // 第一遍先收集全书书签锚点，避免交叉引用出现在书签之前的页时被误报为失效
            foreach (WrittenBookPage page in pages)
            {
                List<WrittenBookParagraphSnapshot> snapshots = GetEffectiveSnapshots(page, pageSnapshots);
                if (snapshots is null)
                {
                    continue;
                }
                foreach (WrittenBookParagraphSnapshot paragraph in snapshots)
                {
                    foreach (WrittenBookRunSnapshot run in paragraph.Runs)
                    {
                        if (run.BookmarkId.HasValue && !string.IsNullOrEmpty(run.Text))
                        {
                            bookmarkAnchors.Add(run.BookmarkId.Value);
                        }
                    }
                }
            }
            return bookmarkAnchors;
        }

        private static void CheckPageRuns(
            IReadOnlyList<WrittenBookPage> pages,
            WrittenBookVersionProfile profile,
            HashSet<Guid> bookmarkAnchors,
            HashSet<Guid> validBookmarkIds,
            HashSet<Guid> seenCrossReferences,
            List<WrittenBookPrecheckIssue> issues,
            IReadOnlyDictionary<Guid, List<WrittenBookParagraphSnapshot>> pageSnapshots)
        {
            for (int pageIndex = 0; pageIndex < pages.Count; pageIndex++)
            {
                WrittenBookPage page = pages[pageIndex];
                if (page?.Document is null)
                {
                    continue;
                }
                int pageNumber = pageIndex + 1;
                // 预检与命令生成使用同一份应用 Entry 间距后的生效快照统计段落与字节数（不写回页面文档与原始 JSON）。
                List<WrittenBookParagraphSnapshot> paragraphs = GetEffectiveSnapshots(page, pageSnapshots);
                (int bytes, int lines) = WrittenBookDocumentCodec.MeasureParagraphs(paragraphs);
                if (WrittenBookLimits.IsOverLimit(bytes, lines))
                {
                    issues.Add(new WrittenBookPrecheckIssue
                    {
                        Category = "页面上限",
                        PageNumber = pageNumber,
                        Message = "页面 " + (bytes > WrittenBookLimits.MaxBytes ? "字节 " + bytes.ToString() + "/" + WrittenBookLimits.MaxBytes.ToString() + " " : "")
                            + (lines > WrittenBookLimits.MaxLines ? "段落 " + lines.ToString() + "/" + WrittenBookLimits.MaxLines.ToString() : "") + "超过成书上限"
                    });
                }
                foreach (WrittenBookParagraphSnapshot paragraph in paragraphs)
                {
                    foreach (WrittenBookRunSnapshot run in paragraph.Runs)
                    {
                        if (run.HasClickEvent)
                        {
                            string action = WrittenBookCommandBuilder.NormalizeClickAction(run.ClickEventActionItem);
                            if (action.Length == 0)
                            {
                                issues.Add(new WrittenBookPrecheckIssue
                                {
                                    Category = "事件",
                                    PageNumber = pageNumber,
                                    Message = "文字点击事件缺少动作"
                                });
                            }
                            else if (!profile.SupportsClickAction(action))
                            {
                                issues.Add(new WrittenBookPrecheckIssue
                                {
                                    Category = "版本兼容",
                                    PageNumber = pageNumber,
                                    Message = "点击事件 " + action + " 在 " + profile.VersionText + " 不受支持，将跳过该事件"
                                });
                            }
                        }
                        if (run.HasHoverEvent)
                        {
                            string action = WrittenBookCommandBuilder.NormalizeHoverAction(run.HoverEventActionItem);
                            if (action.Length == 0)
                            {
                                issues.Add(new WrittenBookPrecheckIssue
                                {
                                    Category = "事件",
                                    PageNumber = pageNumber,
                                    Message = "文字悬浮事件缺少动作"
                                });
                            }
                        }
                        if (run.CrossReferenceId is Guid crossReferenceId)
                        {
                            if (!seenCrossReferences.Add(crossReferenceId))
                            {
                                continue;
                            }
                            if (!run.CrossReferenceBookmarkId.HasValue
                                || !validBookmarkIds.Contains(run.CrossReferenceBookmarkId.Value)
                                || !bookmarkAnchors.Contains(run.CrossReferenceBookmarkId.Value))
                            {
                                issues.Add(new WrittenBookPrecheckIssue
                                {
                                    Category = "交叉引用",
                                    PageNumber = pageNumber,
                                    Message = "交叉引用指向的书签已失效"
                                });
                            }
                            else if (!profile.SupportsChangePage)
                            {
                                issues.Add(new WrittenBookPrecheckIssue
                                {
                                    Category = "版本兼容",
                                    PageNumber = pageNumber,
                                    Message = "交叉引用需要换页事件，但 " + profile.VersionText + " 不支持 change_page"
                                });
                            }
                        }
                    }
                }
            }
        }

        private static void CheckBookmarks(
            IEnumerable<WrittenBookBookmark> bookmarks,
            HashSet<Guid> bookmarkAnchors,
            List<WrittenBookPrecheckIssue> issues)
        {
            foreach (WrittenBookBookmark bookmark in bookmarks ?? [])
            {
                if (!bookmark.IsValid || !bookmarkAnchors.Contains(bookmark.Id))
                {
                    issues.Add(new WrittenBookPrecheckIssue
                    {
                        Category = "书签",
                        Message = "书签「" + bookmark.Name + "」锚定的文字已丢失或已删除"
                    });
                }
            }
        }

        private static void CheckTocEntries(
            IEnumerable<WrittenBookTocEntry> tocEntries,
            WrittenBookVersionProfile profile,
            List<WrittenBookPrecheckIssue> issues)
        {
            foreach (WrittenBookTocEntry entry in tocEntries ?? [])
            {
                if (!entry.HasValidTarget || entry.TargetPageNumber <= 0)
                {
                    issues.Add(new WrittenBookPrecheckIssue
                    {
                        Category = "目录",
                        Message = "目录条目「" + entry.Title + "」没有有效目标页"
                    });
                }
                else if (!profile.SupportsChangePage)
                {
                    issues.Add(new WrittenBookPrecheckIssue
                    {
                        Category = "版本兼容",
                        Message = "目录条目「" + entry.Title + "」的换页跳转在 " + profile.VersionText + " 不受支持"
                    });
                }
            }
        }

        /// <summary>
        /// 按目标版本扫描给定成书 JSON 中当前编辑结构里的版本兼容项，供生成前检查与显式 schema 迁移预览共用。
        /// 规则与生成写出层的 Sanitize 一一对应，不修改任何 token。
        /// </summary>
        public static List<WrittenBookPrecheckIssue> GetTokenCompatibilityIssues(
            JToken bookRoot,
            IReadOnlyList<WrittenBookPage> pages,
            string versionText)
        {
            List<WrittenBookPrecheckIssue> issues = [];
            WrittenBookVersionProfile profile = WrittenBookVersionProfile.Parse(versionText);
            CollectTokenCompatibilityIssues(bookRoot, pages ?? [], profile, issues);
            return DeduplicateIssues(issues);
        }

        private static List<WrittenBookPrecheckIssue> DeduplicateIssues(List<WrittenBookPrecheckIssue> issues)
        {
            List<WrittenBookPrecheckIssue> result = [];
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (WrittenBookPrecheckIssue issue in issues)
            {
                string key = issue.Category + "|" + issue.PageNumber.ToString() + "|" + issue.Message;
                if (seen.Add(key))
                {
                    result.Add(issue);
                }
            }
            return result;
        }

        private static void CollectTokenCompatibilityIssues(
            JToken bookRoot,
            IReadOnlyList<WrittenBookPage> pages,
            WrittenBookVersionProfile profile,
            List<WrittenBookPrecheckIssue> issues)
        {
            if (bookRoot is not JObject root)
            {
                return;
            }
            if (root.GetValue("pages", StringComparison.OrdinalIgnoreCase) is not JArray jsonPages)
            {
                return;
            }
            List<WrittenBookPage> bodyPages = pages.Where(page => page?.Document is not null && !page.IsManagedToc).ToList();
            Dictionary<WrittenBookPage, int> pageIndexByPage = BuildPageIndex(pages);
            for (int i = 0; i < jsonPages.Count; i++)
            {
                JToken pageToken = jsonPages[i];
                if (pageToken is JObject wrapper && wrapper.GetValue("raw", StringComparison.OrdinalIgnoreCase) is JToken rawToken)
                {
                    // 生成写出对 Filterable 包装只取 raw 作为页面内容
                    pageToken = rawToken;
                }
                // 迁移到旧版 schema 后页面字段是 JSON 文本组件字符串；生成写出会先解析字符串再按目标版本清洗，
                // 生成前检查也展开字符串内部，保持与生成一致。
                if (pageToken is JValue stringPage && stringPage.Type == JTokenType.String)
                {
                    JToken parsedPage = TryParseLegacyComponentToken(stringPage.Value<string>());
                    if (parsedPage is not null)
                    {
                        pageToken = parsedPage;
                    }
                }
                int pageNumber = i + 1;
                if (i < bodyPages.Count && pageIndexByPage.TryGetValue(bodyPages[i], out int actualPageIndex))
                {
                    pageNumber = actualPageIndex + 1;
                }
                ScanTokenForVersionCompatibility(pageToken, profile, pageNumber, issues);
            }
        }

        private static JToken TryParseLegacyComponentToken(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }
            string trimmed = text.TrimStart();
            if (trimmed.Length == 0 || (trimmed[0] != '{' && trimmed[0] != '[' && trimmed[0] != '"'))
            {
                return null;
            }
            try
            {
                JToken token = JToken.Parse(text);
                return token is JObject || token is JArray ? token : null;
            }
            catch (Newtonsoft.Json.JsonException)
            {
                return null;
            }
        }

        private static void ScanTokenForVersionCompatibility(
            JToken token,
            WrittenBookVersionProfile profile,
            int pageNumber,
            List<WrittenBookPrecheckIssue> issues)
        {
            if (token is null)
            {
                return;
            }
            if (token is JArray array)
            {
                foreach (JToken item in array)
                {
                    ScanTokenForVersionCompatibility(item, profile, pageNumber, issues);
                }
                return;
            }
            if (token is not JObject obj)
            {
                return;
            }
            string version = profile.VersionText;
            string type = obj.GetValue("type", StringComparison.OrdinalIgnoreCase)?.ToString() ?? string.Empty;
            bool hasSprite = obj.GetValue("sprite", StringComparison.OrdinalIgnoreCase) is not null;
            bool hasPlayer = obj.GetValue("player", StringComparison.OrdinalIgnoreCase) is not null;
            if (!profile.SupportsSpritePlayerText && (hasSprite || hasPlayer || type == "sprite" || type == "player"))
            {
                AddVersionIssue(issues, pageNumber, "文本组件 sprite/player 在 " + version + " 不受支持，将跳过该组件");
                return;
            }
            if (type == "text" && !profile.SupportsTextTypeField && obj.GetValue("text", StringComparison.OrdinalIgnoreCase) is not null)
            {
                AddVersionIssue(issues, pageNumber, "文本组件的 type 字段在 " + version + " 不受支持，将忽略");
            }
            foreach (JProperty property in obj.Properties())
            {
                string name = property.Name;
                if (name.Equals("shadow_color", StringComparison.OrdinalIgnoreCase))
                {
                    if (!profile.SupportsShadowColor)
                    {
                        AddVersionIssue(issues, pageNumber, "文本样式 shadow_color 在 " + version + " 不受支持，将忽略");
                    }
                    continue;
                }
                if (name.Equals("font", StringComparison.OrdinalIgnoreCase))
                {
                    if (!profile.SupportsFont)
                    {
                        AddVersionIssue(issues, pageNumber, "文本样式 font 在 " + version + " 不受支持，将忽略");
                    }
                    continue;
                }
                if (name.Equals("fallback", StringComparison.OrdinalIgnoreCase))
                {
                    if (!profile.SupportsTranslateFallback)
                    {
                        AddVersionIssue(issues, pageNumber, "translate 的 fallback 在 " + version + " 不受支持，将忽略");
                    }
                    continue;
                }
                if (name.Equals("color", StringComparison.OrdinalIgnoreCase))
                {
                    if (property.Value.Type == JTokenType.String && !profile.SupportsHexColor)
                    {
                        string color = property.Value.Value<string>() ?? string.Empty;
                        if (color.StartsWith("#", StringComparison.Ordinal))
                        {
                            string mapped = WrittenBookCommandBuilder.MapColorForProfile(color, profile);
                            AddVersionIssue(issues, pageNumber, string.IsNullOrEmpty(mapped)
                                ? "颜色 " + color + " 在 " + version + " 不受支持，将按默认颜色输出"
                                : "颜色 " + color + " 在 " + version + " 不受支持，将降级为命名色 " + mapped);
                        }
                    }
                    continue;
                }
                if (name.Equals("click_event", StringComparison.OrdinalIgnoreCase) || name.Equals("clickEvent", StringComparison.OrdinalIgnoreCase))
                {
                    ScanClickEventToken(property.Value, profile, pageNumber, issues);
                }
                else if (name.Equals("hover_event", StringComparison.OrdinalIgnoreCase) || name.Equals("hoverEvent", StringComparison.OrdinalIgnoreCase))
                {
                    ScanHoverEventToken(property.Value, profile, pageNumber, issues);
                }
                ScanTokenForVersionCompatibility(property.Value, profile, pageNumber, issues);
            }
        }

        private static void ScanClickEventToken(JToken payload, WrittenBookVersionProfile profile, int pageNumber, List<WrittenBookPrecheckIssue> issues)
        {
            if (payload is not JObject obj)
            {
                return;
            }
            string action = obj.GetValue("action", StringComparison.OrdinalIgnoreCase)?.ToString() ?? string.Empty;
            if (!profile.SupportsClickAction(action))
            {
                AddVersionIssue(issues, pageNumber, "点击事件 " + action + " 在 " + profile.VersionText + " 不受支持，将跳过该事件");
            }
        }

        private static void ScanHoverEventToken(JToken payload, WrittenBookVersionProfile profile, int pageNumber, List<WrittenBookPrecheckIssue> issues)
        {
            if (payload is not JObject obj)
            {
                return;
            }
            string action = obj.GetValue("action", StringComparison.OrdinalIgnoreCase)?.ToString() ?? string.Empty;
            if (action != "show_item")
            {
                return;
            }
            bool hasTag = false;
            bool hasComponents = false;
            if (obj.GetValue("tag", StringComparison.OrdinalIgnoreCase) is not null)
            {
                hasTag = true;
            }
            if (obj.GetValue("components", StringComparison.OrdinalIgnoreCase) is not null)
            {
                hasComponents = true;
            }
            if (obj.GetValue("contents", StringComparison.OrdinalIgnoreCase) is JObject contents)
            {
                hasTag |= contents.GetValue("tag", StringComparison.OrdinalIgnoreCase) is not null;
                hasComponents |= contents.GetValue("components", StringComparison.OrdinalIgnoreCase) is not null;
            }
            if (hasComponents && !profile.SupportsHoverField("components"))
            {
                AddVersionIssue(issues, pageNumber, "悬浮事件 show_item 的 components 在 " + profile.VersionText + " 不受支持，将忽略");
            }
            if (hasTag && !profile.SupportsHoverField("tag"))
            {
                AddVersionIssue(issues, pageNumber, "悬浮事件 show_item 的 tag 在 " + profile.VersionText + " 不受支持，将忽略");
            }
        }

        private static void AddVersionIssue(List<WrittenBookPrecheckIssue> issues, int pageNumber, string message)
        {
            issues.Add(new WrittenBookPrecheckIssue
            {
                Category = "版本兼容",
                PageNumber = pageNumber,
                Message = message
            });
        }
    }
}