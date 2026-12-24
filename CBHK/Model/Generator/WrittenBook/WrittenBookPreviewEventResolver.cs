using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using CBHK.CustomControl.TextElement;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>
    /// 把富文本片段（RichRun）上的 ClickEvent / HoverEvent 解析成右侧预览区可执行或可展示的信息。
    /// 纯函数：只判断哪些 Action 适合在只读预览中出现，不执行任何副作用。
    /// 预览支持：点击 open_url / change_page / copy_to_clipboard；悬停 show_text / show_item / show_entity。
    /// 预览不支持：run_command / suggest_command（需要玩家在游戏中输入或执行，预览区不代劳）。
    /// </summary>
    public static class WrittenBookPreviewEventResolver
    {
        public const string OpenUrlAction = "open_url";
        public const string ChangePageAction = "change_page";
        public const string CopyToClipboardAction = "copy_to_clipboard";
        public const string ShowTextAction = "show_text";
        public const string ShowItemAction = "show_item";
        public const string ShowEntityAction = "show_entity";
        private const int MaxCardBodyLength = 600;

        public static bool TryGetClick(RichRun run, out WrittenBookPreviewEventInfo info)
        {
            info = null;
            if (run is null || !run.HasClickEvent)
            {
                return false;
            }
            string action = WrittenBookTextActionCatalog.NormalizeClickAction(run.ClickEventActionItem);
            string value = run.ClickEventValue ?? string.Empty;
            switch (action)
            {
                case OpenUrlAction:
                    info = new WrittenBookPreviewEventInfo(PreviewEventKind.Click, action, WrittenBookTextActionCatalog.GetClickLabel(action), value, true);
                    return true;
                case ChangePageAction:
                    info = new WrittenBookPreviewEventInfo(PreviewEventKind.Click, action, WrittenBookTextActionCatalog.GetClickLabel(action), value, true);
                    return true;
                case CopyToClipboardAction:
                    info = new WrittenBookPreviewEventInfo(PreviewEventKind.Click, action, WrittenBookTextActionCatalog.GetClickLabel(action), value, !string.IsNullOrWhiteSpace(value));
                    return true;
                default:
                    return false;
            }
        }

        public static bool TryGetHover(RichRun run, out WrittenBookPreviewEventInfo info)
        {
            info = null;
            if (run is null || !run.HasHoverEvent)
            {
                return false;
            }
            string action = WrittenBookTextActionCatalog.NormalizeHoverAction(run.HoverEventActionItem);
            string value = run.HoverEventValue ?? string.Empty;
            switch (action)
            {
                case ShowTextAction:
                    info = new WrittenBookPreviewEventInfo(PreviewEventKind.Hover, action, WrittenBookTextActionCatalog.GetHoverLabel(action), value, false);
                    return true;
                case ShowItemAction:
                    info = new WrittenBookPreviewEventInfo(PreviewEventKind.Hover, action, WrittenBookTextActionCatalog.GetHoverLabel(action), value, false);
                    return true;
                case ShowEntityAction:
                    info = new WrittenBookPreviewEventInfo(PreviewEventKind.Hover, action, WrittenBookTextActionCatalog.GetHoverLabel(action), value, false);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>组合悬停卡片：同时带可点击事件与悬停事件时两段都显示；两者都不可展示时返回 null。</summary>
        public static WrittenBookHoverCard BuildHoverCard(WrittenBookPreviewEventInfo click, WrittenBookPreviewEventInfo hover)
        {
            List<string> headers = [];
            List<string> bodies = [];
            WrittenBookHoverIconKind iconKind = WrittenBookHoverIconKind.None;
            string iconId = null;
            if (click is not null && click.IsActiveClick)
            {
                headers.Add(BuildClickHeader(click));
                bodies.Add(BuildClickBody(click));
            }
            if (hover is not null)
            {
                headers.Add(BuildHoverHeader(hover));
                bodies.Add(BuildHoverBody(hover));
                ResolveHoverIcon(hover, out iconKind, out iconId);
            }
            if (headers.Count == 0)
            {
                return null;
            }
            return new WrittenBookHoverCard(string.Join("\n", headers), Truncate(string.Join("\n", bodies), MaxCardBodyLength), iconKind, iconId);
        }

        /// <summary>
        /// 取悬停事件里用于找贴图的原始 id：show_item 取 id，show_entity 取 type。
        /// 值不是 JSON 对象时把原文当作 id；缺字段、空值或无法解析时不给图标（IconKind=None）。
        /// </summary>
        private static void ResolveHoverIcon(WrittenBookPreviewEventInfo hover, out WrittenBookHoverIconKind kind, out string iconId)
        {
            kind = WrittenBookHoverIconKind.None;
            iconId = null;
            if (hover is null || (hover.Action != ShowItemAction && hover.Action != ShowEntityAction))
            {
                return;
            }
            string raw = (hover.Value ?? string.Empty).Trim();
            if (raw.Length == 0)
            {
                return;
            }
            string id = null;
            JObject obj = TryParseObject(raw);
            if (obj is not null)
            {
                JToken token = GetPropertyValue(obj, hover.Action == ShowItemAction ? "id" : "type");
                if (token is not null && token.Type != JTokenType.Null)
                {
                    id = DescribeScalar(token);
                }
            }
            else if (raw[0] != '{' && raw[0] != '[')
            {
                id = raw;
            }
            if (string.IsNullOrWhiteSpace(id))
            {
                return;
            }
            kind = hover.Action == ShowItemAction ? WrittenBookHoverIconKind.Item : WrittenBookHoverIconKind.Entity;
            iconId = id.Trim();
        }

        private static string BuildClickHeader(WrittenBookPreviewEventInfo click)
        {
            switch (click.Action)
            {
                case OpenUrlAction:
                    return "点击：打开链接";
                case ChangePageAction:
                    string pageText = (click.Value ?? string.Empty).Trim();
                    return int.TryParse(pageText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pageNumber)
                        ? "点击：换到第 " + pageNumber.ToString(CultureInfo.InvariantCulture) + " 页"
                        : "点击：换页";
                case CopyToClipboardAction:
                    return "点击：复制文本";
                default:
                    return "点击：" + click.ActionLabel;
            }
        }

        private static string BuildClickBody(WrittenBookPreviewEventInfo click)
        {
            string value = (click.Value ?? string.Empty).Trim();
            switch (click.Action)
            {
                case ChangePageAction:
                    return value.Length == 0 ? "（未填写页码）" : "第 " + value + " 页";
                case CopyToClipboardAction:
                    return value.Length == 0 ? "（没有可复制的文本）" : value;
                default:
                    return value.Length == 0 ? "（未填写链接）" : value;
            }
        }

        private static string BuildHoverHeader(WrittenBookPreviewEventInfo hover)
        {
            switch (hover.Action)
            {
                case ShowTextAction:
                    return "悬停：显示文本";
                case ShowItemAction:
                    return "悬停：显示物品";
                case ShowEntityAction:
                    return "悬停：显示实体";
                default:
                    return "悬停：" + hover.ActionLabel;
            }
        }

        private static string BuildHoverBody(WrittenBookPreviewEventInfo hover)
        {
            string value = (hover.Value ?? string.Empty).Trim();
            switch (hover.Action)
            {
                case ShowTextAction:
                    return value.Length == 0 ? "（空）" : value;
                case ShowItemAction:
                    return DescribeShowItem(value);
                case ShowEntityAction:
                    return DescribeShowEntity(value);
                default:
                    return value;
            }
        }

        private static string DescribeShowItem(string raw)
        {
            if (raw.Length == 0)
            {
                return "（空）";
            }
            JObject obj = TryParseObject(raw);
            if (obj is null)
            {
                return raw;
            }
            List<string> lines = [];
            JToken id = GetPropertyValue(obj, "id");
            if (id is not null && id.Type != JTokenType.Null)
            {
                lines.Add("物品：" + DescribeScalar(id));
            }
            JToken count = GetPropertyValue(obj, "count");
            if (count is not null && count.Type != JTokenType.Null)
            {
                lines.Add("数量：" + DescribeScalar(count));
            }
            JToken components = GetPropertyValue(obj, "components");
            if (components is not null && components.Type != JTokenType.Null)
            {
                lines.Add("组件：" + components.ToString(Formatting.None));
            }
            foreach (JProperty property in obj.Properties())
            {
                if (IsAnyKey(property.Name, "id", "count", "components"))
                {
                    continue;
                }
                lines.Add(property.Name + "：" + property.Value.ToString(Formatting.None));
            }
            return lines.Count == 0 ? raw : string.Join("\n", lines);
        }

        private static string DescribeShowEntity(string raw)
        {
            if (raw.Length == 0)
            {
                return "（空）";
            }
            JObject obj = TryParseObject(raw);
            if (obj is null)
            {
                return raw;
            }
            List<string> lines = [];
            JToken type = GetPropertyValue(obj, "type");
            if (type is not null && type.Type != JTokenType.Null)
            {
                lines.Add("类型：" + DescribeScalar(type));
            }
            JToken name = GetPropertyValue(obj, "name");
            if (name is not null && name.Type != JTokenType.Null)
            {
                lines.Add("名称：" + DescribeScalar(name));
            }
            JToken uuid = GetPropertyValue(obj, "uuid");
            if (uuid is not null && uuid.Type != JTokenType.Null)
            {
                lines.Add("UUID：" + DescribeScalar(uuid));
            }
            foreach (JProperty property in obj.Properties())
            {
                if (IsAnyKey(property.Name, "type", "name", "uuid"))
                {
                    continue;
                }
                lines.Add(property.Name + "：" + property.Value.ToString(Formatting.None));
            }
            return lines.Count == 0 ? raw : string.Join("\n", lines);
        }

        private static JObject TryParseObject(string raw)
        {
            if (raw.Length == 0 || (raw[0] != '{' && raw[0] != '['))
            {
                return null;
            }
            try
            {
                JToken token = JToken.Parse(raw);
                return token as JObject;
            }
            catch (Exception ex) when (ex is Newtonsoft.Json.JsonException || ex is ArgumentException)
            {
                return null;
            }
        }

        private static JToken GetPropertyValue(JObject obj, string name)
        {
            foreach (JProperty property in obj.Properties())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return property.Value;
                }
            }
            return null;
        }

        private static bool IsAnyKey(string name, params string[] keys)
        {
            foreach (string key in keys)
            {
                if (string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string DescribeScalar(JToken token)
        {
            if (token is JValue value)
            {
                return value.Value is string text ? text : value.ToString();
            }
            return token.ToString(Formatting.None);
        }

        private static string Truncate(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLength)
            {
                return text ?? string.Empty;
            }
            int cut = maxLength;
            if (cut > 0 && char.IsHighSurrogate(text[cut - 1]))
            {
                cut--;
            }
            return text.Substring(0, cut) + "…";
        }

        /// <summary>把 change_page 的 1 起始页码换算为页面列表的 0 起始下标。</summary>
        public static bool TryResolvePageIndex(string value, int pageCount, out int index)
        {
            index = -1;
            if (pageCount <= 0 || string.IsNullOrWhiteSpace(value))
            {
                return false;
            }
            if (!int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int pageNumber))
            {
                return false;
            }
            if (pageNumber < 1 || pageNumber > pageCount)
            {
                return false;
            }
            index = pageNumber - 1;
            return true;
        }
    }
}
