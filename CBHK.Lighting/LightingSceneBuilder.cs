using System;
using System.Collections.Generic;

namespace CBHK.Lighting
{
    /// <summary>
    /// 装配光照场景：收集灯种、边界、实体、发光体与受光面，Build 时一次完成体素化与图集排版后冻结。
    /// </summary>
    public sealed class LightingSceneBuilder
    {
        private readonly LightmapLayoutOptions options;
        private readonly List<LightChannel> channels = new();
        private readonly HashSet<string> channelKeys = new(StringComparer.Ordinal);
        private readonly List<SolidBox> solids = new();
        private readonly List<(int Channel, LightPoint Position)> emitters = new();
        private readonly List<LightSurface> surfaces = new();
        private LightPoint boundMin;
        private LightPoint boundMax;
        private bool hasBounds;
        private bool built;

        public LightingSceneBuilder(LightmapLayoutOptions? options = null)
        {
            this.options = options ?? new LightmapLayoutOptions();
            if (this.options.InitialWidth <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "图集初始宽度必须大于 0。");
            }
            if (this.options.Padding < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "图集 padding 不能为负。");
            }
        }

        public int AddChannel(string key, LightColor color, int maxLevel)
        {
            ThrowIfBuilt();
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("灯种键不能为空。", nameof(key));
            }
            if (maxLevel <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxLevel), "灯种最大等级必须大于 0。");
            }
            if (!channelKeys.Add(key))
            {
                throw new ArgumentException("灯种键重复：" + key, nameof(key));
            }
            channels.Add(new LightChannel(key, color, maxLevel));
            return channels.Count - 1;
        }

        public void SetBounds(LightPoint min, LightPoint max)
        {
            ThrowIfBuilt();
            boundMin = min;
            boundMax = max;
            hasBounds = true;
        }

        public void AddSolid(LightPoint min, LightPoint max)
        {
            ThrowIfBuilt();
            solids.Add(new SolidBox(min, max));
        }

        public void AddEmitter(int channel, LightPoint position)
        {
            ThrowIfBuilt();
            if (channel < 0 || channel >= channels.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(channel), "先定义灯种通道，再添加发光体。");
            }
            emitters.Add((channel, position));
        }

        public int AddSurface(LightPoint p0, LightPoint p1, LightPoint p2, LightPoint p3, LightVector normal,
            bool emissive, int width, int height, ReadOnlySpan<byte> albedoRgb)
        {
            ThrowIfBuilt();
            if (width <= 0 || height <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(width), "受光面宽高必须大于 0。");
            }
            int expected = width * height * 3;
            if (albedoRgb.Length != expected)
            {
                throw new ArgumentException("反照率长度必须是宽 × 高 × 3。", nameof(albedoRgb));
            }
            byte[] albedo = albedoRgb.ToArray();
            LightSurface surface = new(surfaces.Count, p0, p1, p2, p3, normal, emissive, width, height, albedo);
            surfaces.Add(surface);
            return surface.Index;
        }

        public LightingScene Build()
        {
            ThrowIfBuilt();
            if (!hasBounds)
            {
                throw new InvalidOperationException("构建光照场景前必须调用 SetBounds。");
            }
            VoxelGrid grid = VoxelGrid.Build(boundMin, boundMax, solids, emitters, channels.Count);
            LightmapLayout layout = LightmapPacker.Pack(surfaces, options);
            built = true;
            return new LightingScene(channels, surfaces, layout, grid);
        }

        private void ThrowIfBuilt()
        {
            if (built)
            {
                throw new InvalidOperationException("光照场景已构建，不能继续修改。");
            }
        }
    }
}
