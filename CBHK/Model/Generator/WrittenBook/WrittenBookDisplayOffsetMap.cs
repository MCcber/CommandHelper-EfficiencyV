using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>区间为左闭右开，条目分界处的换行只计入下一条的起点。</summary>
    internal sealed class WrittenBookDisplayOffsetMap
    {
        private readonly List<(int Offset, int Count)> gaps = [];
        public static WrittenBookDisplayOffsetMap Empty { get; } = new();
        private WrittenBookDisplayOffsetMap() { }

        public WrittenBookDisplayOffsetMap(JArray entries, IReadOnlyDictionary<int, int> spacings)
        {
            int offset = 0;
            for (int i = 0; i + 1 < entries.Count; i++)
            {
                offset += WrittenBookBookJsonCodec.GetEntryPlainText(entries[i])?.Length ?? 0;
                if (spacings.TryGetValue(i, out int count) && count > 0)
                {
                    int desired = Math.Min(count, WrittenBookLimits.MaxEntryGap);
                    int delta = desired - WrittenBookEntrySpacing.Measure(entries, i);
                    if (delta != 0)
                        gaps.Add((offset, delta));
                }
            }
        }

        public int Map(int offset, bool start)
        {
            int result = offset;
            foreach (var gap in gaps)
            {
                if (gap.Offset > offset || (!start && gap.Offset == offset)) break;
                result += gap.Count;
            }
            return result;
        }
    }
}
