using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>
    /// 文本组件样式字段（bold/italic/underlined/strikethrough/obfuscated/color）的统一读写。
    /// 写回：true 只保留一个大小写不敏感键，false 删除全部同名键；黑色不写 color，其它写 #RRGGBB。
    /// 读取：布尔接受 bool 或 "true"/"false" 字符串；颜色非法时按黑色处理。
    /// </summary>
    public static class WrittenBookComponentStyleJson
    {
        public static void Apply(JObject obj, WrittenBookTextStyle style)
        {
            if (obj is null || style is null) return;
            Apply(obj, style.Bold, style.Italic, style.Underlined, style.Strikethrough, style.Obfuscated, style.Color);
        }

        public static void Apply(JObject obj, bool bold, bool italic, bool underlined, bool strikethrough, bool obfuscated, Color color)
        {
            if (obj is null) return;
            SetBool(obj, "bold", bold);
            SetBool(obj, "italic", italic);
            SetBool(obj, "underlined", underlined);
            SetBool(obj, "strikethrough", strikethrough);
            SetBool(obj, "obfuscated", obfuscated);
            Remove(obj, "color");
            if (color.R != 0 || color.G != 0 || color.B != 0)
            {
                obj["color"] = "#" + color.R.ToString("X2", CultureInfo.InvariantCulture)
                    + color.G.ToString("X2", CultureInfo.InvariantCulture)
                    + color.B.ToString("X2", CultureInfo.InvariantCulture);
            }
        }

        public static bool TryParseColor(string text, out Color color)
        {
            color = Colors.Black;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }
            string value = text.Trim();
            if (value.StartsWith('#'))
            {
                string hex = value[1..];
                if (hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
                {
                    color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                    return true;
                }
                if (hex.Length == 8 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint argb))
                {
                    color = Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
                    return true;
                }
                return false;
            }
            return WrittenBookNamedColorCatalog.TryGet(value, out color);
        }

        public static WrittenBookTextStyleData Read(JToken entry)
        {
            if (entry is not JObject obj)
            {
                return new WrittenBookTextStyleData(false, false, false, false, false, Colors.Black);
            }
            Color color = Colors.Black;
            JToken colorToken = obj.GetValue("color", StringComparison.OrdinalIgnoreCase);
            if (colorToken is not null && colorToken.Type != JTokenType.Null
                && TryParseColor(colorToken.ToString(), out Color parsed))
            {
                color = parsed;
            }
            return new WrittenBookTextStyleData(
                ReadBool(obj, "bold"),
                ReadBool(obj, "italic"),
                ReadBool(obj, "underlined"),
                ReadBool(obj, "strikethrough"),
                ReadBool(obj, "obfuscated"),
                color);
        }

        public static bool ReadBool(JObject obj, string name)
        {
            if (obj is null) return false;
            JToken token = obj.GetValue(name, StringComparison.OrdinalIgnoreCase);
            if (token is null || token.Type == JTokenType.Null) return false;
            if (token.Type == JTokenType.Boolean) return token.Value<bool>();
            return bool.TryParse(token.ToString(), out bool parsed) && parsed;
        }

        public static void SetBool(JObject obj, string name, bool value)
        {
            if (obj is null) return;
            if (!value)
            {
                Remove(obj, name);
                return;
            }
            JProperty first = null;
            foreach (JProperty property in obj.Properties().Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                if (first is null)
                {
                    first = property;
                    property.Value = true;
                }
                else
                {
                    property.Remove();
                }
            }
            if (first is null)
            {
                obj[name] = true;
            }
        }

        public static void Remove(JObject obj, string name)
        {
            if (obj is null) return;
            foreach (JProperty property in obj.Properties().Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                property.Remove();
            }
        }
    }
}
