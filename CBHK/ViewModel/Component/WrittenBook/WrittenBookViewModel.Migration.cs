using CBHK.Model.Generator.WrittenBook;
using CBHK.Utility.Data;
using CBHK.Utility.Data.Mcdoc;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CBHK.ViewModel.Generator
{
    /// <summary>
    /// mcdoc schema 自动迁移：切换目标生成版本时直接按目标版本转换工程 JSON 的文本组件结构并重载左侧树，
    /// 不再提供“迁移 schema”按钮或确认框；失败时回退原版本、原工程与原 schema。
    /// </summary>
    public partial class WrittenBookViewModel
    {
        private string lastSelectedVersionText;

        /// <summary>供探针替换真实 mcdoc 重载；参数为目标版本与转换后的工程 JSON，返回是否成功打开目标 schema。</summary>
        public Func<string, string, bool> SchemaMigrationReloadHandler { get; set; }

        /// <summary>版本选择变化入口：若目标生成版本与当前 mcdoc schema 不同，则自动迁移；否则只更新版本状态。</summary>
        public void ApplyVersionForSelection(bool markDirty)
        {
            if (isRestoringProject)
            {
                return;
            }
            if (!versionSelectionReady)
            {
                ApplyVersionToProject(false);
                return;
            }
            string previousSelection = string.IsNullOrEmpty(lastSelectedVersionText) ? activeSchemaVersion : lastSelectedVersionText;
            string targetVersion = WrittenBookVersionProfile.ParseSchemaVersion(CurrentVersionText).VersionText;
            string schemaVersion = WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion).VersionText;
            if (!string.Equals(targetVersion, schemaVersion, StringComparison.OrdinalIgnoreCase))
            {
                AutoMigrateSchemaOnVersionChange(previousSelection);
                return;
            }
            ApplyVersionToProject(false);
            if (markDirty && !suppressUndo)
            {
                MarkProjectDirty();
                CaptureStableStateWithoutSync();
            }
        }

        private void RevertVersionSelectionSilently(string versionText)
        {
            bool previousRestoring = isRestoringProject;
            isRestoringProject = true;
            try
            {
                SelectVersionWithoutUndo(versionText);
            }
            finally
            {
                isRestoringProject = previousRestoring;
            }
        }

        private void AutoMigrateSchemaOnVersionChange(string previousSelection)
        {
            string previousSchemaVersion = activeSchemaVersion;
            FlushPendingSourceEdit();
            FlushEditBurst();
            UpdatePrecheck();
            WrittenBookSchemaMigrationPreview preview = BuildSchemaMigrationPreview();
            if (preview is null || !preview.CanMigrate)
            {
                string reason = string.IsNullOrEmpty(preview?.FailureReason) ? "无法生成 schema 迁移预览" : preview.FailureReason;
                RevertVersionSelectionSilently(previousSelection);
                Log("自动迁移 mcdoc schema 失败，已保留原版本：" + reason);
                return;
            }

            // 失败回退需要完整快照：包括原 schema 版本、BookJson、页模型、目录/书签与原版本选择。
            WrittenBookProjectState snapshot = CaptureProjectState();
            snapshot.TargetVersion = previousSelection;
            WrittenBookMigrationCheckpoint checkpoint = new(
                snapshot,
                history.SnapshotUndo(),
                history.SnapshotRedo(),
                stableProjectState,
                isProjectDirty,
                CurrentProjectDisplay,
                ProjectStatusText);

            bool success;
            string failure = null;
            if (SchemaMigrationReloadHandler is not null)
            {
                try
                {
                    success = SchemaMigrationReloadHandler(preview.TargetVersion, preview.ConvertedJson);
                    if (!success)
                    {
                        failure = "目标 mcdoc schema 重载失败";
                    }
                }
                catch (Exception ex)
                {
                    success = false;
                    failure = ex.Message;
                }
            }
            else
            {
                // 预览里的 ConvertedJson 已按目标 schema 规范化过一次；重载时不能再规范化，否则会二次压缩文本组件。
                success = EnsureBookSchemaForVersion(preview.TargetVersion, preview.ConvertedJson, force: true, alreadyNormalized: true);
                if (!success)
                {
                    failure = "打开目标 mcdoc schema 失败";
                }
            }
            if (success)
            {
                failure = VerifySchemaMigration(preview);
                if (!string.IsNullOrEmpty(failure))
                {
                    success = false;
                }
            }
            if (!success)
            {
                RestoreAfterFailedSchemaMigration(checkpoint);
                Log("自动迁移到 " + preview.TargetVersion + " 的 mcdoc schema 失败，已回退原工程与原版本 " + previousSelection + "：" + (failure ?? "未知错误"));
                return;
            }

            // 成功：按新 schema 重新解析并刷新目录/预览；模型页签名未变时 AdoptParsedBook 会复用原页。
            RefreshParsedMetadata(JsonText, preview.TargetVersion);
            if (parsedBook is { IsValid: true })
            {
                AdoptParsedBook(parsedBook);
            }
            if (sourceModelDirty)
            {
                SyncSourceFromPages(force: true);
            }
            ResolveBookmarksAndCrossReferences();
            ValidateReviewAnchors();
            RefreshVisiblePages();
            UpdatePageViewDisplay();
            ApplyVersionToProject(false);

            history.PushUndo(snapshot);
            stableProjectState = CaptureProjectState();
            UpdateUndoStates();
            MarkProjectDirty();
            Log("已自动迁移到 " + preview.TargetVersion + " 的 mcdoc schema：转换 " + preview.ConvertedItems.Count
                + " 项，目标版本不存在字段 " + preview.MissingFields.Count + " 个（已原样保留）");
        }

        /// <summary>构建只读的 schema 迁移预览；不修改工程 JSON、模型、撤销栈或 mcdoc 树。</summary>
        public WrittenBookSchemaMigrationPreview BuildSchemaMigrationPreview()
        {
            string targetVersion = WrittenBookVersionProfile.NormalizeVersionText(CurrentVersionText);
            if (targetVersion.Length == 0)
            {
                targetVersion = WrittenBookVersionProfile.EditorVersionText;
            }
            WrittenBookVersionProfile targetProfile = WrittenBookVersionProfile.Parse(targetVersion);
            WrittenBookSchemaMigrationPreview preview = new()
            {
                TargetVersion = targetVersion,
                CurrentSchemaVersion = activeSchemaVersion,
                TargetRegistry = targetProfile.SchemaRegistry,
                TargetEntry = targetProfile.SchemaEntry
            };
            if (string.Equals(targetVersion, WrittenBookVersionProfile.ParseSchemaVersion(activeSchemaVersion).VersionText, StringComparison.OrdinalIgnoreCase))
            {
                preview.CanMigrate = false;
                preview.FailureReason = "当前编辑器 schema 已是目标版本 " + targetVersion + "，无需迁移";
                return preview;
            }
            string json = JsonText;
            if (string.IsNullOrWhiteSpace(json))
            {
                preview.CanMigrate = false;
                preview.FailureReason = "无法迁移到 " + targetVersion + "：工程 JSON 为空";
                return preview;
            }
            JObject currentRoot;
            try
            {
                currentRoot = JObject.Parse(json);
            }
            catch (JsonException ex)
            {
                preview.CanMigrate = false;
                preview.FailureReason = "无法迁移到 " + targetVersion + "：工程 JSON 解析失败：" + ex.Message;
                return preview;
            }
            string convertedJson;
            try
            {
                convertedJson = WrittenBookBookJsonCodec.NormalizeBookJsonForSchema(json, targetProfile);
                JObject convertedRoot = JObject.Parse(convertedJson);
                preview.ConvertedJson = convertedRoot.ToString(Formatting.Indented);
                CollectSchemaMigrationDiff(currentRoot, convertedRoot, "$", 0, preview.ConvertedItems);
            }
            catch (Exception ex)
            {
                preview.CanMigrate = false;
                preview.FailureReason = "无法迁移到 " + targetVersion + "：转换页面文本组件失败：" + ex.Message;
                return preview;
            }
            if (resource?.McdocTypes is null)
            {
                preview.CanMigrate = false;
                preview.FailureReason = "无法迁移到 " + targetVersion + "：mcdoc 符号表不可用";
                return preview;
            }
            try
            {
                McdocTreeDocument document = new(resource.McdocTypes)
                {
                    GameVersion = targetVersion,
                    DocumentUri = "file:///writtenbook/schema-migration-preview.json",
                    RegistryOptions = new MdocRegistryOptions(resource)
                };
                McdocType rootType = new()
                {
                    Kind = McdocTypeKind.Dispatcher,
                    Registry = targetProfile.SchemaRegistry,
                    Indices = [McdocIndex.Static(targetProfile.SchemaEntry)]
                };
                document.Load(rootType, preview.ConvertedJson);
                string buildFailure = document.Log.FirstOrDefault(line => line.Contains("构建失败", StringComparison.Ordinal));
                if (buildFailure is not null || document.Nodes.Count == 0)
                {
                    preview.CanMigrate = false;
                    preview.FailureReason = "无法迁移到 " + targetVersion + "：" + (buildFailure ?? ("目标 schema " + targetProfile.SchemaEntry + " 未解析出有效字段"));
                    return preview;
                }
                HashSet<string> seen = new(StringComparer.Ordinal);
                foreach (McdocTreeNode node in document.FindUnknownFields())
                {
                    string fieldPath = node.JsonPath ?? string.Empty;
                    string fieldName = node.FieldName ?? string.Empty;
                    string key = fieldPath + "|" + fieldName;
                    if (!seen.Add(key))
                    {
                        continue;
                    }
                    preview.MissingFields.Add(new WrittenBookSchemaMigrationMissingField
                    {
                        PageNumber = ExtractPageNumberFromPath(fieldPath),
                        Path = fieldPath,
                        FieldName = fieldName
                    });
                }
                preview.MissingFields.Sort((left, right) =>
                {
                    int page = left.PageNumber.CompareTo(right.PageNumber);
                    return page != 0 ? page : string.CompareOrdinal(left.Path, right.Path);
                });
            }
            catch (Exception ex)
            {
                preview.CanMigrate = false;
                preview.FailureReason = "无法迁移到 " + targetVersion + "：目标 schema 加载失败：" + ex.Message;
                return preview;
            }
            preview.GenerationCompatibility = WrittenBookPrecheckService.GetTokenCompatibilityIssues(currentRoot, WrittenBookPages, targetVersion);
            return preview;
        }

        private string VerifySchemaMigration(WrittenBookSchemaMigrationPreview preview)
        {
            string version = preview.TargetVersion;
            WrittenBookVersionProfile profile = WrittenBookVersionProfile.Parse(version);
            if (!string.Equals(activeSchemaVersion, version, StringComparison.OrdinalIgnoreCase))
            {
                return "活动 schema 未切换到 " + version;
            }
            if (!string.Equals(openedSchemaVersion, version, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(openedSchemaRegistry, profile.SchemaRegistry, StringComparison.Ordinal)
                || !string.Equals(openedSchemaIndex, profile.SchemaEntry, StringComparison.Ordinal))
            {
                return "mcdoc 会话仍停留在原 schema";
            }
            string status = MdocStatus ?? string.Empty;
            if (status.Contains("建树失败", StringComparison.Ordinal) || status.Contains("未解析", StringComparison.Ordinal))
            {
                return "目标 mcdoc schema 树无效：" + status;
            }
            if (!status.Contains(profile.SchemaEntry, StringComparison.Ordinal)
                && !status.Contains(profile.SchemaRegistry, StringComparison.Ordinal))
            {
                return "状态栏未显示目标 schema：" + status;
            }
            if (Rows.Count == 0)
            {
                return "目标 mcdoc schema 没有有效字段行";
            }
            try
            {
                JToken expected = JToken.Parse(preview.ConvertedJson);
                JToken actual = JToken.Parse(JsonText);
                if (!JToken.DeepEquals(expected, actual))
                {
                    return "加载后的工程 JSON 与迁移预览不一致";
                }
            }
            catch (Exception ex)
            {
                return "校验迁移结果失败：" + ex.Message;
            }
            return null;
        }

        private void RestoreAfterFailedSchemaMigration(WrittenBookMigrationCheckpoint checkpoint)
        {
            RestoreProjectState(checkpoint.Snapshot);
            history.RestoreUndo(checkpoint.Undo);
            history.RestoreRedo(checkpoint.Redo);
            stableProjectState = checkpoint.Stable ?? checkpoint.Snapshot;
            UpdateUndoStates();
            isProjectDirty = checkpoint.Dirty;
            CurrentProjectDisplay = checkpoint.Display;
            ProjectStatusText = checkpoint.Status;
        }

        private static int ExtractPageNumberFromPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return 0;
            }
            Match match = Regex.Match(path, @"pages(?:\[|\??\.)(\d+)");
            if (match.Success && int.TryParse(match.Groups[1].Value, out int index))
            {
                return index + 1;
            }
            return 0;
        }

        private static void CollectSchemaMigrationDiff(
            JToken before,
            JToken after,
            string path,
            int pageNumber,
            List<WrittenBookSchemaMigrationItem> items)
        {
            if (JToken.DeepEquals(before, after))
            {
                return;
            }
            if (before is null || after is null)
            {
                items.Add(CreateMigrationDiffItem(pageNumber, path, before is null
                    ? "新增 " + AbbreviateToken(after)
                    : "移除 " + AbbreviateToken(before)));
                return;
            }
            if (before is JObject beforeObject && after is JObject afterObject)
            {
                // 事件字段改名是 schema 迁移最核心的变化，单独成项并使用紧凑的 before→after 描述。
                List<(string OldName, string NewName)> renamedProperties = [];
                foreach ((string oldName, string newName) in new[]
                {
                    ("click_event", "clickEvent"),
                    ("hover_event", "hoverEvent"),
                    ("clickEvent", "click_event"),
                    ("hoverEvent", "hover_event")
                })
                {
                    if (FindProperty(beforeObject, oldName) is not null
                        && FindProperty(afterObject, oldName) is null
                        && FindProperty(beforeObject, newName) is null
                        && FindProperty(afterObject, newName) is not null)
                    {
                        renamedProperties.Add((oldName, newName));
                        items.Add(CreateMigrationDiffItem(pageNumber, path + "." + oldName, oldName + "→" + newName));
                    }
                }
                foreach (JProperty property in beforeObject.Properties())
                {
                    if (renamedProperties.Any(pair => property.Name.Equals(pair.OldName, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }
                    JProperty afterProperty = FindProperty(afterObject, property.Name);
                    string childPath = path + "." + property.Name;
                    if (afterProperty is null)
                    {
                        items.Add(CreateMigrationDiffItem(pageNumber, childPath, "移除字段 " + property.Name + "（" + AbbreviateToken(property.Value) + "）"));
                    }
                    else
                    {
                        CollectSchemaMigrationDiff(property.Value, afterProperty.Value, childPath, pageNumber, items);
                    }
                }
                foreach (JProperty property in afterObject.Properties())
                {
                    if (renamedProperties.Any(pair => property.Name.Equals(pair.NewName, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }
                    if (FindProperty(beforeObject, property.Name) is null)
                    {
                        items.Add(CreateMigrationDiffItem(pageNumber, path + "." + property.Name, "新增字段 " + property.Name + "（" + AbbreviateToken(property.Value) + "）"));
                    }
                }
                return;
            }
            if (before is JArray beforeArray && after is JArray afterArray)
            {
                if (beforeArray.Count != afterArray.Count)
                {
                    items.Add(CreateMigrationDiffItem(pageNumber, path, "文本组件数组项数 " + beforeArray.Count + " → " + afterArray.Count));
                }
                int count = Math.Min(beforeArray.Count, afterArray.Count);
                for (int i = 0; i < count; i++)
                {
                    CollectSchemaMigrationDiff(beforeArray[i], afterArray[i], path + "[" + i + "]", pageNumber, items);
                }
                return;
            }
            string description;
            if ((before is JObject || before is JArray) && after.Type == JTokenType.String)
            {
                description = "结构化文本组件→旧版文本组件字符串";
                items.Add(CreateMigrationDiffItem(pageNumber, path, description));
                // 旧版页面把组件序列化进一个字符串里；继续展开字符串内部，让事件字段改名与载荷变化逐项出现在预览里。
                JToken nestedAfter = TryParseLegacyStringToken(after.Value<string>());
                if (nestedAfter is JObject || nestedAfter is JArray)
                {
                    CollectSchemaMigrationDiff(before, nestedAfter, path + "（旧版字符串内）", pageNumber, items);
                }
                return;
            }
            if (before.Type == JTokenType.String && (after is JObject || after is JArray))
            {
                description = "旧版文本组件字符串→结构化文本组件";
                items.Add(CreateMigrationDiffItem(pageNumber, path, description));
                JToken nestedBefore = TryParseLegacyStringToken(before.Value<string>());
                if (nestedBefore is JObject || nestedBefore is JArray)
                {
                    CollectSchemaMigrationDiff(nestedBefore, after, path + "（旧版字符串内）", pageNumber, items);
                }
                return;
            }
            description = "值由 " + AbbreviateToken(before) + " 改为 " + AbbreviateToken(after);
            items.Add(CreateMigrationDiffItem(pageNumber, path, description));
        }

        private static JToken TryParseLegacyStringToken(string text)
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
            catch (JsonException)
            {
                return null;
            }
        }

        private static WrittenBookSchemaMigrationItem CreateMigrationDiffItem(int pageNumber, string path, string description)
        {
            return new WrittenBookSchemaMigrationItem
            {
                PageNumber = pageNumber,
                Path = path,
                Description = description
            };
        }

        private static JProperty FindProperty(JObject obj, string name)
        {
            foreach (JProperty property in obj.Properties())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return property;
                }
            }
            return null;
        }

        private static string AbbreviateToken(JToken token)
        {
            if (token is null)
            {
                return "null";
            }
            string text = token.ToString(Formatting.None);
            text = text.Replace("\r", " ").Replace("\n", " ");
            return text.Length > 64 ? text[..61] + "…" : text;
        }
    }
}