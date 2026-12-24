using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    public class WrittenBookRunDto
    {
        public string Text { get; set; } = string.Empty;
        public string Uid { get; set; } = string.Empty;
        public string Color { get; set; } = "#FF000000";
        public bool Bold { get; set; }
        public bool Italic { get; set; }
        public bool Underlined { get; set; }
        public bool Strikethrough { get; set; }
        public int CurrentVersion { get; set; } = 1202;
        public bool IsObfuscated { get; set; }
        public bool HasClickEvent { get; set; }
        public string ClickEventActionItem { get; set; } = "运行命令";
        public string ClickEventValue { get; set; } = string.Empty;
        public bool HasHoverEvent { get; set; }
        public string HoverEventActionItem { get; set; } = "显示文本";
        public string HoverEventValue { get; set; } = string.Empty;
        public bool HasInsertion { get; set; }
        public string InsertionValue { get; set; } = string.Empty;
        public Guid? TocEntryId { get; set; }
        public Guid? BookmarkId { get; set; }
        public Guid? CrossReferenceId { get; set; }
        public Guid? CrossReferenceBookmarkId { get; set; }

        public static WrittenBookRunDto FromSnapshot(WrittenBookRunSnapshot snapshot)
        {
            snapshot ??= new WrittenBookRunSnapshot();
            return new WrittenBookRunDto
            {
                Text = snapshot.Text ?? string.Empty,
                Uid = snapshot.UID ?? string.Empty,
                Color = ToColorText(snapshot.Foreground),
                Bold = snapshot.FontWeight == FontWeights.Bold,
                Italic = snapshot.FontStyle == FontStyles.Italic,
                Underlined = ContainsDecoration(snapshot.TextDecorations, TextDecorationLocation.Underline),
                Strikethrough = ContainsDecoration(snapshot.TextDecorations, TextDecorationLocation.Strikethrough),
                CurrentVersion = snapshot.CurrentVersion,
                IsObfuscated = snapshot.IsObfuscated,
                HasClickEvent = snapshot.HasClickEvent,
                ClickEventActionItem = snapshot.ClickEventActionItem ?? "运行命令",
                ClickEventValue = snapshot.ClickEventValue ?? string.Empty,
                HasHoverEvent = snapshot.HasHoverEvent,
                HoverEventActionItem = snapshot.HoverEventActionItem ?? "显示文本",
                HoverEventValue = snapshot.HoverEventValue ?? string.Empty,
                HasInsertion = snapshot.HasInsertion,
                InsertionValue = snapshot.InsertionValue ?? string.Empty,
                TocEntryId = snapshot.TocEntryId,
                BookmarkId = snapshot.BookmarkId,
                CrossReferenceId = snapshot.CrossReferenceId,
                CrossReferenceBookmarkId = snapshot.CrossReferenceBookmarkId
            };
        }

        public WrittenBookRunSnapshot ToSnapshot()
        {
            WrittenBookRunSnapshot snapshot = new()
            {
                Text = Text ?? string.Empty,
                UID = Uid ?? string.Empty,
                Foreground = FromColorText(Color),
                FontWeight = Bold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = Italic ? FontStyles.Italic : FontStyles.Normal,
                CurrentVersion = CurrentVersion,
                IsObfuscated = IsObfuscated,
                HasClickEvent = HasClickEvent,
                ClickEventActionItem = ClickEventActionItem ?? "运行命令",
                ClickEventValue = ClickEventValue ?? string.Empty,
                HasHoverEvent = HasHoverEvent,
                HoverEventActionItem = HoverEventActionItem ?? "显示文本",
                HoverEventValue = HoverEventValue ?? string.Empty,
                HasInsertion = HasInsertion,
                InsertionValue = InsertionValue ?? string.Empty,
                TocEntryId = TocEntryId,
                BookmarkId = BookmarkId,
                CrossReferenceId = CrossReferenceId,
                CrossReferenceBookmarkId = CrossReferenceBookmarkId
            };
            TextDecorationCollection decorations = new();
            if (Underlined)
            {
                decorations.Add(TextDecorations.Baseline[0]);
            }
            if (Strikethrough)
            {
                decorations.Add(TextDecorations.Strikethrough[0]);
            }
            snapshot.TextDecorations = decorations;
            return snapshot;
        }

        public static string ToColorText(Brush brush)
        {
            Color color = brush is SolidColorBrush solid ? solid.Color : Colors.Black;
            return "#" + color.A.ToString("X2") + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
        }

        public static Brush FromColorText(string text)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    object converted = ColorConverter.ConvertFromString(text);
                    if (converted is Color color)
                    {
                        return new SolidColorBrush(color);
                    }
                }
            }
            catch (Exception)
            {
                // 损坏颜色按黑色处理
            }
            return new SolidColorBrush(Colors.Black);
        }

        public static bool ContainsDecoration(TextDecorationCollection decorations, TextDecorationLocation location)
        {
            if (decorations is null)
            {
                return false;
            }
            foreach (TextDecoration decoration in decorations)
            {
                if (decoration.Location == location)
                {
                    return true;
                }
            }
            return false;
        }
    }

    public class WrittenBookParagraphDto
    {
        public List<WrittenBookRunDto> Runs { get; set; } = [];

        public static WrittenBookParagraphDto FromSnapshot(WrittenBookParagraphSnapshot snapshot)
        {
            WrittenBookParagraphDto dto = new();
            if (snapshot?.Runs is not null)
            {
                foreach (WrittenBookRunSnapshot run in snapshot.Runs)
                {
                    dto.Runs.Add(WrittenBookRunDto.FromSnapshot(run));
                }
            }
            if (dto.Runs.Count == 0)
            {
                dto.Runs.Add(new WrittenBookRunDto());
            }
            return dto;
        }

        public WrittenBookParagraphSnapshot ToSnapshot()
        {
            WrittenBookParagraphSnapshot snapshot = new();
            foreach (WrittenBookRunDto run in Runs ?? [])
            {
                snapshot.Runs.Add(run.ToSnapshot());
            }
            if (snapshot.Runs.Count == 0)
            {
                snapshot.Runs.Add(new WrittenBookRunSnapshot());
            }
            return snapshot;
        }
    }

    public class WrittenBookPageDto
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Kind { get; set; } = "Body";
        public int Width { get; set; }
        public bool IsManualToc { get; set; }
        public bool IsTocGalleryPage { get; set; }
        public List<WrittenBookParagraphDto> Paragraphs { get; set; } = [];

        public static WrittenBookPageDto FromPage(WrittenBookPage page)
        {
            WrittenBookPageDto dto = new()
            {
                Id = page.Id,
                Kind = page.Kind.ToString(),
                IsManualToc = page.IsManualToc,
                IsTocGalleryPage = page.IsTocGalleryPage
            };
            List<WrittenBookParagraphSnapshot> paragraphs = WrittenBookDocumentCodec.Flatten(page.Document);
            foreach (WrittenBookParagraphSnapshot paragraph in paragraphs)
            {
                dto.Paragraphs.Add(WrittenBookParagraphDto.FromSnapshot(paragraph));
            }
            return dto;
        }

        public WrittenBookPage ToPage()
        {
            List<WrittenBookParagraphSnapshot> paragraphs = [];
            foreach (WrittenBookParagraphDto paragraph in Paragraphs ?? [])
            {
                paragraphs.Add(paragraph.ToSnapshot());
            }
            Enum.TryParse(Kind, true, out WrittenBookPageKind kind);
            return new WrittenBookPage
            {
                Id = Id == Guid.Empty ? Guid.NewGuid() : Id,
                Kind = kind,
                IsManualToc = IsManualToc,
                IsTocGalleryPage = IsTocGalleryPage,
                Document = WrittenBookDocumentCodec.BuildDocument(paragraphs)
            };
        }
    }

    public class WrittenBookTocEntryDto
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Title { get; set; } = string.Empty;
        public Guid? TargetPageId { get; set; }
        public int TargetPageNumber { get; set; }
        public bool HasValidTarget { get; set; }
        public bool IsAutoGenerated { get; set; }
    }

    public class WrittenBookTocStyleDto
    {
        public bool Bold { get; set; }
        public bool Italic { get; set; }
        public bool Underlined { get; set; }
        public bool Strikethrough { get; set; }
        public bool Obfuscated { get; set; }
        public string Color { get; set; } = "#FF000000";
    }

    public class WrittenBookTextStyleDto
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public bool IsTitle { get; set; }
        public bool IsBody { get; set; }
        public bool Bold { get; set; }
        public bool Italic { get; set; }
        public bool Underlined { get; set; }
        public bool Strikethrough { get; set; }
        public bool Obfuscated { get; set; }
        public string Color { get; set; } = "#FF000000";
    }

    /// <summary>工程侧 Entry 间换行数（不写入成书 JSON，仅预览与生成时应用）。</summary>
    public class WrittenBookEntrySpacingDto
    {
        public Guid PageId { get; set; }
        public int EntryIndex { get; set; }
        public int Count { get; set; }
    }

    /// <summary>工程侧 Entry 与样式库成员的显式关联。</summary>
    public class WrittenBookStyleBindingDto
    {
        public Guid PageId { get; set; }
        public int EntryIndex { get; set; }
        public Guid StyleId { get; set; }
    }

    public class WrittenBookTocOptionsDto
    {
        public bool ShowPageNumbers { get; set; } = true;
        public bool RightAlignPageNumbers { get; set; }
        public string Leader { get; set; } = "Dot";
    }

    public class WrittenBookTocGalleryEntryDto
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public List<string> Lines { get; set; } = [];
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    public class WrittenBookBookmarkDto
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = "书签";
        public Guid? PageId { get; set; }
        public int PageNumber { get; set; }
        public bool IsValid { get; set; }
    }

    public class WrittenBookCommentDto
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Author { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public Guid PageId { get; set; }
        public int Start { get; set; }
        public int Length { get; set; }
        public string AnchorText { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public bool IsOrphaned { get; set; }
    }

    public class WrittenBookRevisionDto
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Kind { get; set; } = "Replace";
        public string Author { get; set; } = string.Empty;
        public Guid PageId { get; set; }
        public int Start { get; set; }
        public int Length { get; set; }
        public string OriginalText { get; set; } = string.Empty;
        public string NewText { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public bool IsOrphaned { get; set; }
        public bool IsConflicting { get; set; }
        public bool NewBold { get; set; }
        public bool NewItalic { get; set; }
        public bool NewUnderlined { get; set; }
        public bool NewStrikethrough { get; set; }
        public bool NewObfuscated { get; set; }
        public string NewColor { get; set; } = "#FF000000";
        public bool NewHasClickEvent { get; set; }
        public string NewClickEventActionItem { get; set; } = "运行命令";
        public string NewClickEventValue { get; set; } = string.Empty;
        public bool NewHasHoverEvent { get; set; }
        public string NewHoverEventActionItem { get; set; } = "显示文本";
        public string NewHoverEventValue { get; set; } = string.Empty;
        public bool NewHasInsertion { get; set; }
        public string NewInsertionValue { get; set; } = string.Empty;
    }

    /// <summary>工程与撤销历史共用的完整可序列化状态。</summary>
    public class WrittenBookProjectState
    {
        public string ProjectName { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string TitleJson { get; set; } = string.Empty;
        public string Author { get; set; } = string.Empty;
        public string AuthorJson { get; set; } = string.Empty;
        public string TargetVersion { get; set; } = "1.21.5";
        public List<WrittenBookPageDto> Pages { get; set; } = [];
        public List<WrittenBookTocEntryDto> TocEntries { get; set; } = [];
        public List<WrittenBookTextStyleDto> TextStyles { get; set; } = [];
        public List<WrittenBookEntrySpacingDto> EntrySpacings { get; set; } = [];
        public List<WrittenBookStyleBindingDto> StyleBindings { get; set; } = [];
        public WrittenBookTocStyleDto TocStyle { get; set; } = new();
        public WrittenBookTocOptionsDto TocOptions { get; set; } = new();
        public List<WrittenBookTocGalleryEntryDto> TocGallery { get; set; } = [];
        public bool HasGeneratedToc { get; set; }
        public List<WrittenBookBookmarkDto> Bookmarks { get; set; } = [];
        public List<WrittenBookCommentDto> Comments { get; set; } = [];
        public List<WrittenBookRevisionDto> Revisions { get; set; } = [];
        public string RevisionAuthor { get; set; } = string.Empty;
        public int CurrentPageIndex { get; set; }

        /// <summary>旧版文本源码字段：只为兼容旧工程反序列化保留，新工程不再写入。</summary>
        public string SourceText { get; set; } = string.Empty;

        /// <summary>左侧 mcdoc 树编辑的成书 JSON。</summary>
        public string BookJson { get; set; } = string.Empty;

        /// <summary>BookJson 对应的目标版本（旧字段，保留兼容；BookJson 结构由 SchemaVersion 决定）。</summary>
        public string BookVersion { get; set; } = string.Empty;

        /// <summary>BookJson 与左侧 mcdoc 树使用的显式 schema 版本；只由显式迁移或载入工程改变，不随目标生成版本切换。</summary>
        public string SchemaVersion { get; set; } = WrittenBookVersionProfile.EditorVersionText;
    }

    public class WrittenBookProjectFile
    {
        public int FormatVersion { get; set; } = 1;
        public WrittenBookProjectState State { get; set; } = new();
        public List<WrittenBookProjectState> UndoHistory { get; set; } = [];
        public List<WrittenBookProjectState> RedoHistory { get; set; } = [];
        public DateTime SavedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>工程文件与最近文件存储。</summary>
    public static class WrittenBookProjectStore
    {
        public const string ProjectExtension = ".wbproj";
        public const int RecentFileLimit = 10;

        /// <summary>测试或便携场景可覆盖存储目录；为空时使用 LocalApplicationData\CBHK\WrittenBook。</summary>
        public static string StorageDirectoryOverride { get; set; }

        public static string SettingsDirectory => string.IsNullOrWhiteSpace(StorageDirectoryOverride)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CBHK", "WrittenBook")
            : StorageDirectoryOverride;

        private static string RecentFilesPath => Path.Combine(SettingsDirectory, "recent.json");

        private static JsonSerializerSettings SerializerSettings => new()
        {
            Formatting = Formatting.None,
            NullValueHandling = NullValueHandling.Ignore
        };

        public static bool SaveProject(string path, WrittenBookProjectFile file, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(path))
            {
                error = "工程路径为空";
                return false;
            }
            try
            {
                string directory = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                file.SavedAtUtc = DateTime.UtcNow;
                string json = JsonConvert.SerializeObject(file, SerializerSettings);
                WriteAtomically(path, json);
                AddRecentFile(path);
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        public static WrittenBookProjectFile LoadProject(string path, out string error)
        {
            error = string.Empty;
            try
            {
                if (!File.Exists(path))
                {
                    error = "工程文件不存在：" + path;
                    return null;
                }
                string json = File.ReadAllText(path);
                WrittenBookProjectFile file = JsonConvert.DeserializeObject<WrittenBookProjectFile>(json, SerializerSettings);
                if (file?.State is null)
                {
                    error = "工程文件内容为空或格式错误";
                    return null;
                }
                if (file.FormatVersion > 1)
                {
                    error = "工程文件版本高于当前支持版本";
                    return null;
                }
                AddRecentFile(path);
                return file;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return null;
            }
        }

        private static void WriteAtomically(string path, string json)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, json, new UTF8Encoding(false));
                File.Move(temp, path, true);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        public static List<string> GetRecentFiles()
        {
            try
            {
                if (!File.Exists(RecentFilesPath))
                {
                    return [];
                }
                List<string> loaded = JsonConvert.DeserializeObject<List<string>>(File.ReadAllText(RecentFilesPath)) ?? [];
                return loaded.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).Take(RecentFileLimit).ToList();
            }
            catch (Exception)
            {
                return [];
            }
        }

        public static void AddRecentFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                string fullPath = Path.GetFullPath(path);
                List<string> recent = GetRecentFiles();
                recent.RemoveAll(item => string.Equals(item, fullPath, StringComparison.OrdinalIgnoreCase));
                recent.Insert(0, fullPath);
                if (recent.Count > RecentFileLimit)
                {
                    recent = recent.Take(RecentFileLimit).ToList();
                }
                File.WriteAllText(RecentFilesPath, JsonConvert.SerializeObject(recent, Formatting.Indented), new UTF8Encoding(false));
            }
            catch (Exception)
            {
                // 最近文件记录失败不影响工程保存
            }
        }

        private static string SettingsPath => Path.Combine(SettingsDirectory, "settings.json");

        public static string LoadLastRevisionAuthor()
        {
            try
            {
                if (!File.Exists(SettingsPath))
                {
                    return string.Empty;
                }
                WrittenBookProjectSettings settings = JsonConvert.DeserializeObject<WrittenBookProjectSettings>(File.ReadAllText(SettingsPath));
                return settings?.LastRevisionAuthor ?? string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        public static void SaveLastRevisionAuthor(string author)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(author))
                {
                    return;
                }
                Directory.CreateDirectory(SettingsDirectory);
                WrittenBookProjectSettings settings = new() { LastRevisionAuthor = author.Trim() };
                File.WriteAllText(SettingsPath, JsonConvert.SerializeObject(settings, Formatting.Indented), new UTF8Encoding(false));
            }
            catch (Exception)
            {
                // 记录作者失败不影响保存
            }
        }
    }

    public class WrittenBookProjectSettings
    {
        public string LastRevisionAuthor { get; set; } = string.Empty;
    }
}
