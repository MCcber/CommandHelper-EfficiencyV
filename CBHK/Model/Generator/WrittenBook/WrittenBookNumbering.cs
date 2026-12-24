using System;
using System.Text.RegularExpressions;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>段落编号前缀的识别、生成与移除规则。</summary>
    public static class WrittenBookNumbering
    {
        private static readonly Regex PrefixRegex = new(@"^\s*(?:\d+[\.、\)]|[①-⑳]|[A-Za-z][\.\)]|[•●▪◦·]|[一二三四五六七八九十百]+[、\.])\s*", RegexOptions.Compiled);

        public static string GetLeadingLineBreaks(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            int index = 0;
            while (index < text.Length && (text[index] == '\n' || text[index] == '\r')) index++;
            return text.Substring(0, index);
        }

        public static string StripPrefix(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string result = text;
            while (true)
            {
                Match match = PrefixRegex.Match(result);
                if (!match.Success || match.Length == 0) break;
                result = result.Substring(match.Length);
            }
            return result;
        }

        public static string BuildPrefix(string key, int number)
        {
            number = Math.Max(1, number);
            return key switch
            {
                "circle" => "①②③④⑤⑥⑦⑧⑨⑩⑪⑫⑬⑭⑮⑯⑰⑱⑲⑳"[Math.Min(number - 1, 19)].ToString() + " ",
                "alpha" => ((char)('a' + (number - 1) % 26)).ToString() + ") ",
                "bullet" => "• ",
                "cn" => ToChineseNumber(number) + "、",
                _ => number.ToString() + ". "
            };
        }

        public static void RemoveLeadingCharacters(WrittenBookParagraphSnapshot paragraph, int count)
        {
            int remaining = count;
            foreach (WrittenBookRunSnapshot run in paragraph.Runs)
            {
                if (remaining <= 0) break;
                string text = run.Text ?? string.Empty;
                int remove = Math.Min(remaining, text.Length);
                run.Text = text.Substring(remove);
                run.UID = run.Text;
                remaining -= remove;
            }
        }

        private static string ToChineseNumber(int number)
        {
            string digits = "零一二三四五六七八九";
            if (number <= 0) return "零";
            if (number < 10) return digits[number].ToString();
            if (number < 20) return "十" + (number == 10 ? "" : digits[number - 10].ToString());
            if (number < 100)
            {
                int tens = number / 10;
                int ones = number % 10;
                return digits[tens] + "十" + (ones == 0 ? "" : digits[ones].ToString());
            }
            return number.ToString();
        }
    }
}
