using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CBHK.CustomControl.VectorComboBox;
using CBHK.Utility.Common;
using CBHK.Utility.Data;

namespace CBHK.CustomControl.TextElement
{
    public class RichRun : Run
    {
        #region Field
        public int CurrentVersion = 1202;
        /// <summary>
        /// 迭代内容序列
        /// </summary>
        private static List<char> Obfuscates = [];
        private static FontFamily commonFontFamily = new("Bitstream Vera Sans Mono");
        private FontFamily OriginFontFamily = new("Microsoft YaHei UI");

        #region 控制混淆
        private bool isObfuscated = false;
        private bool isObfuscationAnimationEnabled = true;
        /// <summary>
        /// 是否允许该片段自行计时播放混淆动画。模型文档必须保持原文，只在只读预览副本上开启；
        /// 否则定时改写 Text 会触发 TextChanged，导致左侧 mcdoc 树重建、成书 JSON 被随机字符回写。
        /// </summary>
        public bool IsObfuscationAnimationEnabled
        {
            get => isObfuscationAnimationEnabled;
            set
            {
                if (isObfuscationAnimationEnabled == value)
                {
                    return;
                }
                isObfuscationAnimationEnabled = value;
                if (!value)
                {
                    ObfuscateTimer.IsEnabled = false;
                    ObfuscateTimer.Stop();
                    if (isObfuscated && !string.IsNullOrEmpty(UID))
                    {
                        Text = UID;
                    }
                }
                else if (isObfuscated)
                {
                    ObfuscateTimer.IsEnabled = true;
                    ObfuscateTimer.Start();
                }
            }
        }
        public bool IsObfuscated
        {
            get => isObfuscated;
            set
            {
                isObfuscated = value;
                if (isObfuscated)
                {
                    FontFamily = commonFontFamily;
                    if (isObfuscationAnimationEnabled)
                    {
                        ObfuscateTimer.IsEnabled = true;
                        ObfuscateTimer.Start();
                    }
                    else
                    {
                        ObfuscateTimer.IsEnabled = false;
                        ObfuscateTimer.Stop();
                    }
                }
                else
                {
                    ObfuscateTimer.IsEnabled = false;
                    ObfuscateTimer.Stop();
                    FontFamily = OriginFontFamily;
                }
            }
        }
        #endregion

        /// <summary>
        /// 迭代结果
        /// </summary>
        readonly StringBuilder ObfuscatesResult = new();

        /// <summary>
        /// 迭代器
        /// </summary>
        readonly Random random = new();

        #region UID
        private string uid = "";
        public string UID
        {
            get => uid;
            set => uid = value;
        }
        #endregion

        //用于判断的下划线
        readonly TextDecoration underlined_style = System.Windows.TextDecorations.Baseline.First();

        //用于判断的删除线
        readonly TextDecoration strikethrough_style = System.Windows.TextDecorations.Strikethrough.First();

        public DispatcherTimer ObfuscateTimer = new()
        {
            Interval = TimeSpan.FromMilliseconds(10),
            IsEnabled = false
        };
        #endregion

        #region 保存事件数据
        /// <summary>
        /// 目录条目对应的稳定条目 Id；普通正文为空。
        /// </summary>
        public Guid? TocEntryId { get; set; }

        /// <summary>书签锚点：书签选区起点所在片段携带该 Id。</summary>
        public Guid? BookmarkId { get; set; }

        /// <summary>交叉引用实例 Id：同一引用的文字片段携带同一 Id。</summary>
        public Guid? CrossReferenceId { get; set; }

        /// <summary>交叉引用指向的书签 Id。</summary>
        public Guid? CrossReferenceBookmarkId { get; set; }

        private bool hasClickEvent = false;

        public bool HasClickEvent
        {
            get => hasClickEvent;
            set => hasClickEvent = value;
        }

        private bool hasHoverEvent = false;

        public bool HasHoverEvent
        {
            get => hasHoverEvent;
            set => hasHoverEvent = value;
        }

        private bool hasInsertion = false;

        public bool HasInsertion
        {
            get => hasInsertion;
            set => hasInsertion = value;
        }

        private string clickEventActionItem = "运行命令";
        public string ClickEventActionItem
        {
            get => clickEventActionItem;
            set => clickEventActionItem = value;
        }
        private string clickEventValue = "";
        public string ClickEventValue
        {
            get => clickEventValue;
            set => clickEventValue = value;
        }
        private string hoverEventActionItem = "显示文本";
        public string HoverEventActionItem
        {
            get => hoverEventActionItem;
            set => hoverEventActionItem = value;
        }
        private string hoverEventValue = "";
        public string HoverEventValue
        {
            get => hoverEventValue;
            set => hoverEventValue = value;
        }

        private string insertionValue = "";
        public string InsertionValue
        {
            get => insertionValue;
            set => insertionValue = value;
        }
        #endregion

        #region 最终事件数据
        public string EventData
        {
            get
            {
                string clickEventAction = CBHK.Model.Generator.WrittenBook.WrittenBookCommandBuilder.NormalizeClickAction(ClickEventActionItem);
                string hoverEventAction = CBHK.Model.Generator.WrittenBook.WrittenBookCommandBuilder.NormalizeHoverAction(HoverEventActionItem);
                string clickValue = SnbtText.Escape(ClickEventValue ?? string.Empty, SnbtEscapeMode.Basic);
                string hoverValue = SnbtText.Escape(HoverEventValue ?? string.Empty, SnbtEscapeMode.Basic);
                string insertionValue = SnbtText.Escape(InsertionValue ?? string.Empty, SnbtEscapeMode.Basic);
                string clickEventString = HasClickEvent && clickEventAction.Length > 0
                    ? ",\"clickEvent\":{\"action\":\"" + clickEventAction + "\",\"value\":\"" + clickValue + "\"}"
                    : "";
                string hoverEventString = HasHoverEvent && hoverEventAction.Length > 0
                    ? ",\"hoverEvent\":{\"action\":\"" + hoverEventAction + "\",\"value\":\"" + hoverValue + "\"}"
                    : "";
                string insertionString = HasInsertion && !string.IsNullOrEmpty(InsertionValue)
                    ? ",\"insertion\":\"" + insertionValue + "\""
                    : "";
                return clickEventString + hoverEventString + insertionString;
            }
        }
        #endregion

        #region 当前文本数据
        public string Result
        {
            get
            {
                Paragraph CurrentParagraph = Parent as RichParagraph;
                if (CurrentParagraph is not null)
                {
                    string result = "";
                    bool IsLastRun = Equals(CurrentParagraph.Inlines.LastInline, this);
                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        string textString = ObfuscateTimer.IsEnabled ? UID : Text;
                        textString = textString.Replace("\\", "\\\\\\\\").Replace("\"", "\\\\\"");
                        if (textString.Length > 0)
                        {
                            string colorString = Foreground.ToString().Remove(1, 2);
                            if (CurrentVersion >= 1130)
                            {
                                result = "{\"text\":\"" + textString + (IsLastRun ? "\\\\n" : "") + "\"" + (colorString != "#000000" ? ",\"color\":\"" + colorString + "\"" : "") + (FontStyle == FontStyles.Italic ? ",\"italic\":true" : "") + (FontWeight == FontWeights.Bold ? ",\"bold\":true" : "") + (TextDecorations.Contains(underlined_style) ? ",\"underlined\":true" : "") + (TextDecorations.Contains(strikethrough_style) ? ",\"strikethrough\":true" : "") + (IsObfuscated && ObfuscateTimer.IsEnabled ? ",\"obfuscated\":true" : "") + EventData + "},";
                            }
                            else
                            {
                                Color currentColor = (Foreground as SolidColorBrush).Color;
                                Color systemColor = currentColor;
                                string colorKey = "";
                                //if (ColorPickers.PresetColorList.TryGetValue(systemColor, out string value))
                                //    colorKey = value;
                                //else
                                //{
                                //    systemColor = currentColor.ToNearestPredefinedColor();
                                //    colorKey = ColorPickers.PresetColorList[systemColor];
                                //}
                                result = (colorKey.Length > 0 && colorKey != @"\\u00a7f" ? colorKey : "") +
                                    (FontStyle == FontStyles.Italic ? @"\\u00a7o" : "") +
                                    (FontWeight == FontWeights.Bold ? @"\\u00a7l" : "") +
                                    (TextDecorations.Contains(underlined_style) ? @"\\u00a7n" : "") +
                                    (TextDecorations.Contains(strikethrough_style) ? @"\\u00a7m" : "") +
                                    (IsObfuscated ? @"\\u00a7k" : "") + textString;
                            }
                            if (result.Length > textString.Length && CurrentVersion < 1130)
                            {
                                result += @"\\u00a7r";
                            }
                        }
                    });
                    return result;
                }
                else
                {
                    return "";
                }
            }
        }
        #endregion

        #region 事件数据
        //点击事件数据源
        public static ObservableCollection<VectorTextComboBoxItem> clickEventSource { get; set; } = [];
        //悬浮事件数据源
        public static ObservableCollection<VectorTextComboBoxItem> hoverEventSource { get; set; } = [];
        //点击事件数据源文件路径
        string clickEventSourceFilePath = AppDomain.CurrentDomain.BaseDirectory + @"Resource\Configs\WrittenBook\Data\clickEventActions.ini";
        //悬浮事件数据源文件路径
        string hoverEventSourceFilePath = AppDomain.CurrentDomain.BaseDirectory + @"Resource\Configs\WrittenBook\Data\hoverEventActions.ini";
        //事件数据库
        private static Dictionary<string, string> EventDataBase = [];
        #endregion

        /// <summary>
        /// 混淆文字控件
        /// </summary>
        public RichRun()
        {
            FontFamily = OriginFontFamily;
            ObfuscateTimer.Tick += ObfuscateTick;
            MouseEnter += ObfuscateTextMouseEnter;
            MouseLeave += ObfuscateTextMouseLeave;
            MouseLeftButtonDown += ObfuscateTextMouseLeftButtonDown;
            MouseLeftButtonUp += ObfuscateTextMouseLeftButtonUp;

            #region 读取混淆文本配置
            if (File.Exists(AppDomain.CurrentDomain.BaseDirectory + @"Resource\Configs\WrittenBook\Data\obfuscateChars.ini"))
            {
                Obfuscates =
                [
                    .. File.ReadAllText(AppDomain.CurrentDomain.BaseDirectory + @"Resource\Configs\WrittenBook\Data\obfuscateChars.ini").ToCharArray(),
                ];
            }
            #endregion

            #region 读取点击事件
            if (File.Exists(clickEventSourceFilePath) && clickEventSource.Count == 0)
            {
                string[] source = File.ReadAllLines(clickEventSourceFilePath);
                for (int i = 0; i < source.Length; i++)
                {
                    string[] data = source[i].Split('.');
                    clickEventSource.Add(new VectorTextComboBoxItem() { Text = data[1] });
                    if (!EventDataBase.ContainsKey(data[0]))
                    {
                        EventDataBase.Add(data[0], data[1]);
                    }
                }
            }
            #endregion

            #region 读取悬浮事件
            if (File.Exists(hoverEventSourceFilePath) && hoverEventSource.Count == 0)
            {
                string[] source = File.ReadAllLines(hoverEventSourceFilePath);
                for (int i = 0; i < source.Length; i++)
                {
                    string[] data = source[i].Split('.');
                    hoverEventSource.Add(new VectorTextComboBoxItem() { Text = data[1] });
                    if (!EventDataBase.ContainsKey(data[0]))
                    {
                        EventDataBase.Add(data[0], data[1]);
                    }
                }
            }
            #endregion
        }

        /// <summary>
        /// 鼠标抬起时启用混淆效果
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ObfuscateTextMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if(IsObfuscated && IsObfuscationAnimationEnabled)
            {
                ObfuscateTimer.IsEnabled = true;
            }
        }

        /// <summary>
        /// 鼠标按下时关闭混淆效果
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ObfuscateTextMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsObfuscated)
            {
                ObfuscateTimer.IsEnabled = false;
                Text = UID;
            }
        }

        /// <summary>
        /// 鼠标移出时启用混淆效果
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ObfuscateTextMouseLeave(object sender, MouseEventArgs e)
        {
            if (IsObfuscated && IsObfuscationAnimationEnabled)
            {
                ObfuscateTimer.IsEnabled = true;
            }
        }

        /// <summary>
        /// 鼠标移入时关闭混淆效果
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ObfuscateTextMouseEnter(object sender, MouseEventArgs e)
        {
            if (IsObfuscated)
            {
                ObfuscateTimer.IsEnabled = false;
                Text = UID;
            }
        }

        /// <summary>
        /// 混淆效果
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void ObfuscateTick(object sender, EventArgs e)
        {
            if (!IsObfuscated || !IsObfuscationAnimationEnabled)
            {
                return;
            }
            ObfuscatesResult.Clear();
            for (int i = 0; i < UID.Length; i++)
                ObfuscatesResult.Append(Obfuscates[random.Next(0, Obfuscates.Count - 1)]);
            Text = ObfuscatesResult.ToString();
        }
    }
}