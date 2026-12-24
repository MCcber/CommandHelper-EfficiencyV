using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace CBHK.Lighting
{
    public sealed record LightmapLayoutOptions(int InitialWidth = 1024, int Padding = 2);

    /// <summary>一个受光面在运行时图集里的位置；内框坐标已经包含 padding，渲染网格直接使用内框。</summary>
    public sealed record LightmapPlacement(int SurfaceIndex, int OuterX, int OuterY, int InnerX, int InnerY, int Width, int Height);

    public sealed class LightmapLayout
    {
        internal LightmapLayout(int width, int height, int padding, IReadOnlyList<LightmapPlacement> placements)
        {
            Width = width;
            Height = height;
            Padding = padding;
            Placements = new ReadOnlyCollection<LightmapPlacement>(new List<LightmapPlacement>(placements));
        }

        public int Width { get; }

        public int Height { get; }

        public int Padding { get; }

        public IReadOnlyList<LightmapPlacement> Placements { get; }
    }
}
