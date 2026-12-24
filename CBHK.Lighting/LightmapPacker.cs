using System;
using System.Collections.Generic;

namespace CBHK.Lighting
{
    internal static class LightmapPacker
    {
        public static LightmapLayout Pack(IReadOnlyList<LightSurface> surfaces, LightmapLayoutOptions options)
        {
            int padding = Math.Max(0, options.Padding);
            int atlasWidth = Math.Max(1, options.InitialWidth);
            int minWidth = 0;
            foreach (LightSurface surface in surfaces)
            {
                minWidth = Math.Max(minWidth, surface.Width + 2 * padding);
            }
            if (minWidth > atlasWidth)
            {
                atlasWidth = NextPowerOfTwo(minWidth);
            }
            List<LightmapPlacement> placements = new(surfaces.Count);
            int cursorX = 0;
            int cursorY = 0;
            int rowHeight = 0;
            foreach (LightSurface surface in surfaces)
            {
                if (cursorX + surface.Width + 2 * padding > atlasWidth)
                {
                    cursorX = 0;
                    cursorY += rowHeight;
                    rowHeight = 0;
                }
                int outerX = cursorX;
                int outerY = cursorY;
                placements.Add(new LightmapPlacement(surface.Index, outerX, outerY, outerX + padding, outerY + padding,
                    surface.Width, surface.Height));
                cursorX += surface.Width + 2 * padding;
                rowHeight = Math.Max(rowHeight, surface.Height + 2 * padding);
            }
            int atlasHeight = NextPowerOfTwo(Math.Max(1, cursorY + rowHeight));
            return new LightmapLayout(atlasWidth, atlasHeight, padding, placements);
        }

        private static int NextPowerOfTwo(int value)
        {
            int result = 1;
            while (result < value)
            {
                result <<= 1;
            }
            return result;
        }
    }
}
