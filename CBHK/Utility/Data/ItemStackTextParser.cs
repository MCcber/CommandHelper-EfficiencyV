using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Text.RegularExpressions;
using CBHK.Model.Generator.ArmorStand;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 把物品生成器给出的一段文本还原成 <see cref="ItemStack"/>。
    /// <para>
    /// 那段文本是**整条命令**（<c>give</c>／<c>summon</c>），以前被直接塞进槽位字段，
    /// 写出时再拼进 <c>ArmorItems</c>，等于往 NBT 里塞了一张命令纸条。这里只取物品本体：
    /// id、数量、物品数据；项目内部用来记来源的 <c>oldID</c> 剥掉，它不是物品数据。
    /// </para>
    /// <para>
    /// 物品数据是 SNBT（<c>Count:1b</c>、裸键），所以走 <see cref="SnbtEditor"/> 而不是 JSON 库——
    /// 老实现借 <c>ExternalCommandParser</c> 那条路，它先 <see cref="SnbtEditor"/> 之外的正则把
    /// <c>2b</c> 削成 <c>2</c>，再 <c>JObject.Parse</c>，抛出来的异常被吞掉之后就表现为"槽位里没有东西"。
    /// 这里自己找花括号、自己拆键值对，字节与长整型的类型后缀一个都不动。
    /// </para>
    /// <para>
    /// 三种外壳都要剥：召唤写法的 <c>Item:{}</c>、物品数据自己的 <c>tag:{}</c>／<c>components:{}</c>、
    /// 以及 <c>give</c> 里直接铺开的那种。认不出返回 false，调用方当空槽处理。
    /// </para>
    /// </summary>
    public static class ItemStackTextParser
    {
        #region Field
        private static readonly string[] CountKeys = ["Count", "count"];
        private const string IdKey = "id";
        private const string OldIdKey = "oldID";

        /// <summary>物品数据的容器键：外面那层壳剥掉，里面才是物品数据。</summary>
        private static readonly string[] ContainerKeys = ["tag", "components"];

        /// <summary>召唤写法里包着物品本体的那个键。</summary>
        private const string ItemKey = "Item";

        /// <summary>give 的第 3 段是物品 id；后面紧跟花括号或方括号时不含空格，所以取到 <c>{</c>／<c>[</c> 为止。</summary>
        private static readonly Regex GiveItemId = new(@"^/?give\s+\S+\s+([^\s{\[]+)", RegexOptions.Compiled);

        /// <summary>summon 只给实体 id，物品本体在 NBT 里。</summary>
        private static readonly Regex SummonHead = new(@"^/?summon\s+\S+", RegexOptions.Compiled);

        /// <summary>
        /// give 尾部的数量：一位数字是数量（现代写法），两位是 数量 + 数据值（1.12 及更早的写法）。
        /// 只在去掉物品数据花括号后的文本上匹配。
        /// </summary>
        private static readonly Regex TrailingCount = new(@"\s(\d+)(?:\s+\d+)?\s*$", RegexOptions.Compiled);
        #endregion

        #region 方法
        /// <summary>解析一段 give／summon 文本。失败不抛，也不产生半成品。</summary>
        public static bool TryParse(string commandText, out ItemStack item)
        {
            item = null;
            if (string.IsNullOrWhiteSpace(commandText))
            {
                return false;
            }

            string text = commandText.Trim();
            string itemId = "";
            int count = 1;
            List<SnbtEntry> bracketEntries = [];

            // 1.20.5+ 的 give 把物品组件写在 id 后的方括号里。先摘出这一段，
            // 否则里面嵌套的花括号会被后面的 TryBraced 误当成老式物品数据。
            if (!SummonHead.IsMatch(text))
            {
                Match give = GiveItemId.Match(text);
                if (give.Success)
                {
                    itemId = give.Groups[1].Value;
                    int idEnd = give.Groups[1].Index + give.Groups[1].Length;
                    if (idEnd < text.Length && text[idEnd] == '[')
                    {
                        if (!TryBracketed(text, idEnd, out string componentText, out int componentEnd))
                        {
                            return false;
                        }
                        if (!TryParseComponents(componentText, bracketEntries))
                        {
                            return false;
                        }
                        text = text[..idEnd] + " " + text[componentEnd..];
                    }
                }
            }

            // 花括号不闭合的文本一律不认：宁可这次不换装备，也别把半条命令当成物品数据存下来。
            if (!TryBraced(text, out string nbt, out int bracedStart, out int bracedEnd))
            {
                return false;
            }

            // 数量与数据值在旧版 give 里写在花括号前面，在现代 give 里写在花括号后面，
            // 所以先去掉物品数据那一段，再从剩下的文本尾部读数字。
            string outside = bracedStart < 0 ? text : text[..bracedStart] + " " + text[bracedEnd..];

            if (!SummonHead.IsMatch(text))
            {
                Match give = GiveItemId.Match(text);
                if (give.Success)
                {
                    Match trailing = TrailingCount.Match(outside);
                    if (trailing.Success && int.TryParse(trailing.Groups[1].Value, out int digits))
                    {
                        count = digits;
                    }
                }
            }

            if (nbt.Length > 0 || bracketEntries.Count > 0)
            {
                List<SnbtEntry> source = [.. bracketEntries];
                if (nbt.Length > 0)
                {
                    if (!SnbtEditor.TryParseObject(nbt, out ImmutableArray<SnbtEntry> objectEntries))
                    {
                        return false;
                    }
                    source.AddRange(objectEntries);
                }

                ImmutableArray<SnbtEntry> entries = [.. source];
                entries = Unwrap(entries, ItemKey);

                List<SnbtEntry> components = [];
                string idValue = null;
                string oldIdValue = null;
                foreach (SnbtEntry entry in entries)
                {
                    // id 是新标识、oldID 是旧标识：两者同时在时一律 id 优先，与出现顺序无关。
                    if (string.Equals(entry.Key, IdKey, StringComparison.Ordinal))
                    {
                        idValue = SnbtEditor.Unquote(entry.ValueText);
                        continue;
                    }
                    if (string.Equals(entry.Key, OldIdKey, StringComparison.Ordinal))
                    {
                        oldIdValue = SnbtEditor.Unquote(entry.ValueText);
                        continue;
                    }
                    if (Array.IndexOf(CountKeys, entry.Key) >= 0)
                    {
                        count = ParseCount(entry.ValueText);
                        continue;
                    }
                    // tag:{} 与 components:{} 是同一份数据的两种外壳，剥掉后内容并入物品数据。
                    if (Array.IndexOf(ContainerKeys, entry.Key) >= 0
                        && SnbtEditor.TryParseObject(entry.ValueText, out ImmutableArray<SnbtEntry> inner))
                    {
                        components.AddRange(inner);
                        continue;
                    }
                    components.Add(entry);
                }

                itemId = idValue ?? oldIdValue ?? itemId;
                item = new ItemStack(itemId, count < 1 ? 1 : count, SnbtEditor.FormatObject(components));
                return !string.IsNullOrEmpty(itemId);
            }

            if (string.IsNullOrEmpty(itemId))
            {
                return false;
            }

            item = new ItemStack(itemId, count < 1 ? 1 : count, "");
            return true;
        }

        /// <summary>
        /// 取出跟在物品 id 后面的方括号组件：从 <c>[</c> 开始按方括号深度配对，引号里的括号与转义不参与配对。
        /// 不闭合返回 false。
        /// </summary>
        private static bool TryBracketed(string text, int start, out string inner, out int end)
        {
            inner = "";
            end = -1;
            int depth = 0;
            char quote = '\0';

            for (int index = start; index < text.Length; index++)
            {
                char symbol = text[index];

                if (quote != '\0')
                {
                    if (symbol == '\\')
                    {
                        index++;
                        continue;
                    }
                    if (symbol == quote)
                    {
                        quote = '\0';
                    }
                    continue;
                }

                switch (symbol)
                {
                    case '\"':
                    case '\'':
                        quote = symbol;
                        break;
                    case '[':
                        depth++;
                        break;
                    case ']':
                        depth--;
                        if (depth == 0)
                        {
                            inner = text[(start + 1)..index];
                            end = index + 1;
                            return true;
                        }
                        break;
                }
            }

            return false;
        }

        /// <summary>
        /// 解析方括号里的组件列表：顶层逗号分隔，每项是 <c>key=value</c>。<c>value</c> 原样保留（可以嵌套花括号／方括号）；
        /// 没有命名空间的键补上 <c>minecraft:</c>，与物品数据的写法一致。认不出返回 false。
        /// </summary>
        private static bool TryParseComponents(string text, List<SnbtEntry> entries)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return true;
            }

            int start = 0;
            int braceDepth = 0;
            int bracketDepth = 0;
            char quote = '\0';

            for (int index = 0; index <= text.Length; index++)
            {
                char symbol = index < text.Length ? text[index] : ',';

                if (quote != '\0')
                {
                    if (symbol == '\\')
                    {
                        index++;
                        continue;
                    }
                    if (symbol == quote)
                    {
                        quote = '\0';
                    }
                    continue;
                }

                switch (symbol)
                {
                    case '\"':
                    case '\'':
                        quote = symbol;
                        break;
                    case '{':
                        braceDepth++;
                        break;
                    case '}':
                        braceDepth--;
                        if (braceDepth < 0)
                        {
                            return false;
                        }
                        break;
                    case '[':
                        bracketDepth++;
                        break;
                    case ']':
                        bracketDepth--;
                        if (bracketDepth < 0)
                        {
                            return false;
                        }
                        break;
                    case ',' when braceDepth == 0 && bracketDepth == 0:
                        if (!TryParseComponent(text[start..index], entries))
                        {
                            return false;
                        }
                        start = index + 1;
                        break;
                }
            }

            return quote == '\0' && braceDepth == 0 && bracketDepth == 0;
        }

        private static bool TryParseComponent(string part, List<SnbtEntry> entries)
        {
            string trimmed = part.Trim();
            if (trimmed.Length == 0)
            {
                return false;
            }

            int equals = IndexOfTopLevelEquals(trimmed);
            if (equals <= 0 || equals == trimmed.Length - 1)
            {
                return false;
            }

            string key = SnbtEditor.Unquote(trimmed[..equals].Trim());
            string value = trimmed[(equals + 1)..].Trim();
            if (key.Length == 0 || value.Length == 0)
            {
                return false;
            }

            key = MinecraftId.WithNamespace(key);
            entries.Add(new SnbtEntry(key, value));
            return true;
        }

        private static int IndexOfTopLevelEquals(string entry)
        {
            int depth = 0;
            char quote = '\0';

            for (int index = 0; index < entry.Length; index++)
            {
                char symbol = entry[index];

                if (quote != '\0')
                {
                    if (symbol == '\\')
                    {
                        index++;
                        continue;
                    }
                    if (symbol == quote)
                    {
                        quote = '\0';
                    }
                    continue;
                }

                switch (symbol)
                {
                    case '\"':
                    case '\'':
                        quote = symbol;
                        break;
                    case '{':
                    case '[':
                        depth++;
                        break;
                    case '}':
                    case ']':
                        depth--;
                        break;
                    case '=' when depth == 0:
                        return index;
                }
            }
            return -1;
        }

        /// <summary>
         /// 取出物品数据那段花括号：从第一个 <c>{</c> 开始按深度配对，引号里的括号与转义不参与配对。
        /// 没有花括号算"没有物品数据"（返回 true 且空串）；有花括号但不闭合返回 false。
        /// </summary>
        private static bool TryBraced(string text, out string nbt, out int bracedStart, out int bracedEnd)
        {
            nbt = "";
            bracedStart = -1;
            bracedEnd = -1;
            int start = text.IndexOf('{');
            if (start < 0)
            {
                return true;
            }

            int depth = 0;
            char quote = '\0';
            for (int index = start; index < text.Length; index++)
            {
                char symbol = text[index];

                if (quote != '\0')
                {
                    if (symbol == '\\')
                    {
                        index++;
                        continue;
                    }
                    if (symbol == quote)
                    {
                        quote = '\0';
                    }
                    continue;
                }

                switch (symbol)
                {
                    case '"':
                    case '\'':
                        quote = symbol;
                        break;
                    case '{':
                        depth++;
                        break;
                    case '}':
                        depth--;
                        if (depth == 0)
                        {
                            bracedStart = start;
                            bracedEnd = index + 1;
                            nbt = text[start..bracedEnd];
                            return true;
                        }
                        break;
                }
            }

            return false;
        }

        /// <summary>把某个对象键里的那一层提上来；没有这个键（或值不是对象）就原样返回。</summary>
        private static ImmutableArray<SnbtEntry> Unwrap(ImmutableArray<SnbtEntry> entries, string key)
        {
            foreach (SnbtEntry entry in entries)
            {
                if (entry.Key != key)
                {
                    continue;
                }

                return SnbtEditor.TryParseObject(entry.ValueText, out ImmutableArray<SnbtEntry> inner)
                    ? inner
                    : entries;
            }
            return entries;
        }

        /// <summary>取数量：<c>1b</c>／<c>2</c>／<c>3L</c> 都认，认不出按 1 件。</summary>
        private static int ParseCount(string valueText)
        {
            if (string.IsNullOrEmpty(valueText))
            {
                return 1;
            }

            string digits = valueText.Trim().TrimEnd('b', 'B', 's', 'S', 'l', 'L');
            return int.TryParse(digits, out int count) ? count : 1;
        }
        #endregion
    }
}
