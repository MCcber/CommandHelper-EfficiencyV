using Newtonsoft.Json.Linq;
using System;
using System.Text.RegularExpressions;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>剪贴板中的一个完整组件。过滤文本和工程元数据与正文分开保存。</summary>
    internal sealed record WrittenBookEntryTransfer(JToken Value, JToken Filtered, Guid? StyleId, int Spacing);

    /// <summary>只在待提交的 JSON 副本上定位并修改组件，列表元素和过滤镜像共用同一条路径。</summary>
    internal sealed class WrittenBookEntrySlot
    {
        private static readonly Regex ComponentPath = new(
            @"^\$\.pages\[(?<page>\d+)\](?:\.raw)?(?<step>\[\d+\]|\.extra|\.with)*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly JToken page;
        private readonly JToken value;
        private readonly JToken filtered;
        public int PageIndex { get; }
        public bool IsPage { get; }
        public bool IsList => value is JArray;

        private WrittenBookEntrySlot(JToken page, int pageIndex, JToken value, JToken filtered, bool isPage)
        {
            this.page = page;
            PageIndex = pageIndex;
            this.value = value;
            this.filtered = filtered;
            IsPage = isPage;
        }

        public static WrittenBookEntrySlot Resolve(JObject root, string path, bool requireMirror = false)
        {
            Match match = ComponentPath.Match(path);
            if (!match.Success || !int.TryParse(match.Groups["page"].Value, out int pageIndex)
                || root.GetValue("pages", StringComparison.OrdinalIgnoreCase) is not JArray pages
                || pageIndex >= pages.Count)
                throw new InvalidOperationException("请在左侧树中选中一个 Entry。");

            JToken page = pages[pageIndex];
            JToken raw = (page as JObject)?.GetValue("raw", StringComparison.OrdinalIgnoreCase);
            JToken mirror = raw == null ? null : ((JObject)page).GetValue("filtered", StringComparison.OrdinalIgnoreCase);
            JToken current = raw ?? page;
            if (requireMirror && mirror == null)
            {
                mirror = current.DeepClone();
                if (raw != null) ((JObject)page)["filtered"] = mirror;
                else
                {
                    var wrapper = new JObject { ["filtered"] = mirror };
                    page.Replace(wrapper);
                    wrapper["raw"] = page;
                    page = wrapper;
                }
            }

            var steps = match.Groups["step"].Captures;
            foreach (Capture step in steps)
            {
                if (current is JArray items && mirror != null && (mirror as JArray)?.Count != items.Count)
                    throw new InvalidOperationException("过滤文本与原文的 Entry 无法对应。");
                current = WrittenBookJsonPath.Resolve(current, step.Value)
                    ?? throw new InvalidOperationException("所选 Entry 已不存在。");
                if (mirror != null)
                    mirror = WrittenBookJsonPath.Resolve(mirror, step.Value)
                        ?? throw new InvalidOperationException("过滤文本中没有对应的 Entry。");
            }
            return new(page, pageIndex, current, mirror, steps.Count == 0);
        }

        public WrittenBookEntryTransfer Cut(Guid? styleId, int spacing)
        {
            if (value.Type == JTokenType.Null || filtered?.Type == JTokenType.Null)
                throw new InvalidOperationException("所选 Entry 没有可剪切的内容。");
            if (IsPage) page.Remove();
            else
            {
                if (value.Parent is not JArray || (filtered != null && filtered.Parent is not JArray))
                    throw new InvalidOperationException("请选中列表中的 Entry。");
                value.Remove();
                filtered?.Remove();
            }
            return new(value, filtered, styleId, spacing);
        }

        public string Paste(WrittenBookEntryTransfer entry)
        {
            // 新建过滤镜像后，目标路径可能新增 .raw 层。
            string path = "$." + value.Path;
            JToken other = entry.Filtered ?? entry.Value;
            if (filtered != null && (filtered is JArray) != IsList)
                throw new InvalidOperationException("过滤文本与原文的列表无法对应。");
            if (value is JArray list)
            {
                if (filtered != null && (filtered as JArray)?.Count != list.Count)
                    throw new InvalidOperationException("过滤文本与原文的列表无法对应。");
                int index = list.Count;
                list.Add(entry.Value.DeepClone());
                (filtered as JArray)?.Add(other.DeepClone());
                return path + "[" + index + "]";
            }
            value.Replace(entry.Value.DeepClone());
            filtered?.Replace(other.DeepClone());
            return path;
        }
    }
}
