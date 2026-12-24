using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace CBHK.Lighting
{
    /// <summary>由 Builder 冻结的不可变烘焙输入：灯种、受光面、图集布局与体素网格。</summary>
    public sealed class LightingScene
    {
        internal LightingScene(IReadOnlyList<LightChannel> channels, IReadOnlyList<LightSurface> surfaces,
            LightmapLayout layout, VoxelGrid grid)
        {
            Channels = new ReadOnlyCollection<LightChannel>(new List<LightChannel>(channels));
            Surfaces = new ReadOnlyCollection<LightSurface>(new List<LightSurface>(surfaces));
            Layout = layout;
            Grid = grid;
        }

        public IReadOnlyList<LightChannel> Channels { get; }

        public IReadOnlyList<LightSurface> Surfaces { get; }

        public LightmapLayout Layout { get; }

        internal VoxelGrid Grid { get; }
    }
}
