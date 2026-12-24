using System;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>在页面平面文本中查找与首选偏移最近的锚点出现位置，重复文本不再总是迁移到第一处。</summary>
    public static class WrittenBookAnchorLocator
    {
        public static int FindNearest(string flatText, string anchorText, int preferredStart)
        {
            if (string.IsNullOrEmpty(flatText) || string.IsNullOrEmpty(anchorText) || anchorText.Length > flatText.Length)
            {
                return -1;
            }
            int best = -1;
            long bestDistance = long.MaxValue;
            int searchIndex = 0;
            while (searchIndex <= flatText.Length - anchorText.Length)
            {
                int index = flatText.IndexOf(anchorText, searchIndex, StringComparison.Ordinal);
                if (index < 0)
                {
                    break;
                }
                long distance = Math.Abs((long)index - preferredStart);
                if (distance < bestDistance)
                {
                    best = index;
                    bestDistance = distance;
                }
                searchIndex = index + 1;
            }
            return best;
        }
    }
}
