using System;

namespace CBHK.Lighting
{
    /// <summary>
    /// 平滑光照烘焙的公共入口：光场传播 → 顶点光照与 AO → 图集像素合成。
    /// 无共享可变状态，可在后台线程并发调用；只返回纯像素结果，不接触渲染材质。
    /// </summary>
    public sealed class SmoothLightmapPipeline
    {
        public LightmapBakeResult Bake(LightingScene scene, LightLevels levels)
        {
            ArgumentNullException.ThrowIfNull(scene);
            ArgumentNullException.ThrowIfNull(levels);
            if (levels.Count != scene.Channels.Count)
            {
                throw new ArgumentException("等级数量必须与场景灯种通道数量一致。", nameof(levels));
            }
            byte[][] fields = LightFieldSolver.Solve(scene.Grid, scene.Channels, levels);
            SurfaceCornerLight[] samples = SmoothLightSampler.Sample(scene.Grid, scene.Channels, scene.Surfaces, fields);
            return LightmapRasterizer.Rasterize(scene, samples);
        }
    }
}
