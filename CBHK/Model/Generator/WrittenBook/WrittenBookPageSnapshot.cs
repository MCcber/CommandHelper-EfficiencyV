using CBHK.CustomControl.TextElement;
using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>可序列化回 RichRun 的一枚文本片段快照。</summary>
    public class WrittenBookRunSnapshot
    {
        public string Text { get; set; } = string.Empty;

        public string UID { get; set; } = string.Empty;

        public Brush Foreground { get; set; } = Brushes.Black;

        public FontWeight FontWeight { get; set; } = FontWeights.Normal;

        public FontStyle FontStyle { get; set; } = FontStyles.Normal;

        public TextDecorationCollection TextDecorations { get; set; } = new();

        public int CurrentVersion { get; set; } = 1202;

        public bool IsObfuscated { get; set; }

        private WrittenBookEventData clickEvent;
        private WrittenBookEventData hoverEvent;
        private string clickEventActionItem = "运行命令";
        private string clickEventValue = string.Empty;
        private string hoverEventActionItem = "显示文本";
        private string hoverEventValue = string.Empty;
        private string insertion = string.Empty;

        public bool HasClickEvent
        {
            get => clickEvent is not null;
            set
            {
                if (value)
                {
                    clickEvent ??= new WrittenBookEventData(clickEventActionItem, clickEventValue);
                }
                else
                {
                    clickEvent = null;
                    clickEventValue = string.Empty;
                }
            }
        }

        public string ClickEventActionItem
        {
            get => clickEvent?.ActionItem ?? clickEventActionItem;
            set
            {
                clickEventActionItem = value ?? string.Empty;
                if (clickEvent is not null) clickEvent = clickEvent with { ActionItem = clickEventActionItem };
            }
        }

        public string ClickEventValue
        {
            get => clickEvent?.Value ?? clickEventValue;
            set
            {
                clickEventValue = value ?? string.Empty;
                if (clickEvent is not null) clickEvent = clickEvent with { Value = clickEventValue };
            }
        }

        public bool HasHoverEvent
        {
            get => hoverEvent is not null;
            set
            {
                if (value)
                {
                    hoverEvent ??= new WrittenBookEventData(hoverEventActionItem, hoverEventValue);
                }
                else
                {
                    hoverEvent = null;
                    hoverEventValue = string.Empty;
                }
            }
        }

        public string HoverEventActionItem
        {
            get => hoverEvent?.ActionItem ?? hoverEventActionItem;
            set
            {
                hoverEventActionItem = value ?? string.Empty;
                if (hoverEvent is not null) hoverEvent = hoverEvent with { ActionItem = hoverEventActionItem };
            }
        }

        public string HoverEventValue
        {
            get => hoverEvent?.Value ?? hoverEventValue;
            set
            {
                hoverEventValue = value ?? string.Empty;
                if (hoverEvent is not null) hoverEvent = hoverEvent with { Value = hoverEventValue };
            }
        }

        public bool HasInsertion
        {
            get => !string.IsNullOrEmpty(insertion);
            set
            {
                if (!value) insertion = string.Empty;
            }
        }

        public string InsertionValue
        {
            get => insertion;
            set => insertion = value ?? string.Empty;
        }

        public string Insertion
        {
            get => insertion;
            set => insertion = value ?? string.Empty;
        }

        /// <summary>点击事件（规范存储）；未启用时为 null。</summary>
        public WrittenBookEventData ClickEvent
        {
            get => clickEvent;
            set
            {
                clickEvent = value;
                if (value is not null)
                {
                    clickEventActionItem = value.ActionItem ?? string.Empty;
                    clickEventValue = value.Value ?? string.Empty;
                }
                else
                {
                    clickEventValue = string.Empty;
                }
            }
        }

        /// <summary>悬停事件（规范存储）；未启用时为 null。</summary>
        public WrittenBookEventData HoverEvent
        {
            get => hoverEvent;
            set
            {
                hoverEvent = value;
                if (value is not null)
                {
                    hoverEventActionItem = value.ActionItem ?? string.Empty;
                    hoverEventValue = value.Value ?? string.Empty;
                }
                else
                {
                    hoverEventValue = string.Empty;
                }
            }
        }

        /// <summary>点击事件的五项样式数据视图。</summary>
        public WrittenBookTextStyleData StyleData
        {
            get => new(FontWeight == FontWeights.Bold, FontStyle == FontStyles.Italic, HasUnderline(), HasStrikethrough(), IsObfuscated, (Foreground as SolidColorBrush)?.Color ?? Colors.Black);
        }

        private bool HasUnderline()
        {
            if (TextDecorations is null) return false;
            foreach (TextDecoration decoration in TextDecorations)
            {
                if (decoration.Location == TextDecorationLocation.Underline) return true;
            }
            return false;
        }

        private bool HasStrikethrough()
        {
            if (TextDecorations is null) return false;
            foreach (TextDecoration decoration in TextDecorations)
            {
                if (decoration.Location == TextDecorationLocation.Strikethrough) return true;
            }
            return false;
        }

        public Guid? TocEntryId { get; set; }

        public Guid? BookmarkId { get; set; }

        public Guid? CrossReferenceId { get; set; }

        public Guid? CrossReferenceBookmarkId { get; set; }

        public WrittenBookRunSnapshot Clone()
        {
            WrittenBookRunSnapshot copy = CloneWithText(Text, UID);
            return copy;
        }

        public WrittenBookRunSnapshot CloneWithText(string text, string uid)
        {
            return new WrittenBookRunSnapshot
            {
                Text = text ?? string.Empty,
                UID = uid ?? string.Empty,
                Foreground = Foreground,
                FontWeight = FontWeight,
                FontStyle = FontStyle,
                TextDecorations = TextDecorations,
                CurrentVersion = CurrentVersion,
                IsObfuscated = IsObfuscated,
                ClickEvent = clickEvent,
                HoverEvent = hoverEvent,
                Insertion = insertion,
                TocEntryId = TocEntryId,
                BookmarkId = BookmarkId,
                CrossReferenceId = CrossReferenceId,
                CrossReferenceBookmarkId = CrossReferenceBookmarkId
            };
        }

        public RichRun ToRichRun(bool animateObfuscation = false, FontFamily fontFamily = null)
        {
            string text = Text ?? string.Empty;
            RichRun run = new()
            {
                IsObfuscationAnimationEnabled = animateObfuscation,
                Text = text,
                UID = string.IsNullOrEmpty(UID) ? text : UID,
                Foreground = CloneBrush(Foreground ?? Brushes.Black),
                FontWeight = FontWeight,
                FontStyle = FontStyle,

                CurrentVersion = CurrentVersion,
                TocEntryId = TocEntryId,
                BookmarkId = BookmarkId,
                CrossReferenceId = CrossReferenceId,
                CrossReferenceBookmarkId = CrossReferenceBookmarkId
            };
            if (TextDecorations is not null && TextDecorations.Count > 0)
            {
                TextDecorationCollection decorations = new();
                foreach (TextDecoration decoration in TextDecorations)
                {
                    decorations.Add(decoration);
                }
                run.TextDecorations = decorations;
            }
            WrittenBookEventData clickEvent = ClickEvent;
            run.HasClickEvent = clickEvent is not null;
            run.ClickEventActionItem = clickEvent?.ActionItem ?? ClickEventActionItem;
            run.ClickEventValue = clickEvent?.Value ?? string.Empty;
            WrittenBookEventData hoverEvent = HoverEvent;
            run.HasHoverEvent = hoverEvent is not null;
            run.HoverEventActionItem = hoverEvent?.ActionItem ?? HoverEventActionItem;
            run.HoverEventValue = hoverEvent?.Value ?? string.Empty;
            run.HasInsertion = HasInsertion;
            run.InsertionValue = InsertionValue;
            run.BookmarkId = BookmarkId;
            run.CrossReferenceId = CrossReferenceId;
            run.CrossReferenceBookmarkId = CrossReferenceBookmarkId;
            if (IsObfuscated)
            {
                run.IsObfuscated = true;
            }
            if (fontFamily is not null)
            {
                run.FontFamily = fontFamily;
            }
            return run;
        }

        private static Brush CloneBrush(Brush brush)
        {
            if (brush is SolidColorBrush solidColorBrush)
            {
                return new SolidColorBrush(solidColorBrush.Color);
            }
            return brush;
        }
    }

    public class WrittenBookParagraphSnapshot
    {
        public List<WrittenBookRunSnapshot> Runs { get; set; } = [];

        public string GetText()
        {
            StringBuilder builder = new();
            foreach (WrittenBookRunSnapshot run in Runs)
            {
                builder.Append(run.Text);
            }
            return builder.ToString();
        }

        public WrittenBookParagraphSnapshot Clone()
        {
            WrittenBookParagraphSnapshot copy = new();
            foreach (WrittenBookRunSnapshot run in Runs)
            {
                copy.Runs.Add(run.Clone());
            }
            return copy;
        }
    }
}
