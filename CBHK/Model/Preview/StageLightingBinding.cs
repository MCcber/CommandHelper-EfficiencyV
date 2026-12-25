using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CBHK.Lighting;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using DxColor4 = HelixToolkit.Maths.Color4;
using DxDiffuseMaterial = HelixToolkit.Wpf.SharpDX.DiffuseMaterial;
using DxFormat = SharpDX.DXGI.Format;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;
using DxMeshModel = HelixToolkit.Wpf.SharpDX.MeshGeometryModel3D;
using DxSampler = HelixToolkit.SharpDX.Shaders.DefaultSamplers;
using DxTextureModel = HelixToolkit.SharpDX.TextureModel;

namespace CBHK.Model.Preview
{
    /// <summary>一个受灯具等级控制的发光模型及亮/灭材质。</summary>
    internal sealed record StageGlow(DxMeshModel Model, DxMaterial Lit, DxMaterial Unlit, PreviewLightKind Kind);

    internal sealed record PreviewLightChannelSpec(PreviewLightKind Kind, string Key, int MaxLevel);

    /// <summary>预览灯种到平滑光照灯种通道的唯一映射表，顺序与枚举一致，数值从 <see cref="PreviewLightPreset"/> 派生。</summary>
    internal static class PreviewLightChannels
    {
        public const int TorchMaxLightLevel = PreviewLightPreset.TorchMaxLevel;
        public const int LanternMaxLightLevel = PreviewLightPreset.LanternMaxLevel;
        public const int CandleMaxLightLevel = PreviewLightPreset.CandleMaxLevel;
        public const int FireplaceMaxLightLevel = PreviewLightPreset.FireplaceMaxLevel;

        public static readonly PreviewLightChannelSpec[] All = CreateAll();

        private static PreviewLightChannelSpec[] CreateAll()
        {
            PreviewLightPreset[] presets = PreviewLightPreset.All;
            PreviewLightChannelSpec[] specs = new PreviewLightChannelSpec[presets.Length];
            for (int i = 0; i < presets.Length; i++)
            {
                PreviewLightPreset preset = presets[i];
                specs[i] = new PreviewLightChannelSpec(preset.Kind, preset.ChannelKey, preset.MaxLevel);
            }
            return specs;
        }

        public static PreviewLightChannelSpec For(PreviewLightKind kind) => All[Index(kind)];

        public static int Index(PreviewLightKind kind) => (int)kind;

        public static int Clamp(PreviewLightKind kind, int level)
            => Math.Clamp(level, 0, For(kind).MaxLevel);

        public static LightColor ColorFor(IReadOnlyList<PreviewLight> lights, PreviewLightKind kind)
        {
            foreach (PreviewLight light in lights)
            {
                if (light.Kind == kind)
                {
                    return new LightColor(light.Color.R, light.Color.G, light.Color.B);
                }
            }
            return LightColor.White;
        }
    }

    /// <summary>
    /// 把独立平滑光照模块的输出接到 SharpDX 图集材质与受控发光面。
    /// 只负责呈现、等级切换和异步版本控制，不包含任何光照计算。
    /// </summary>
    internal sealed class StageLightingBinding
    {
        private readonly LightingScene scene;
        private readonly SmoothLightmapPipeline pipeline = new();
        private readonly DxMeshModel atlasModel;
        private readonly IReadOnlyList<StageGlow> glows;
        private readonly int[] levels = new int[PreviewLightChannels.All.Length];
        private readonly SemaphoreSlim lightGate = new(1, 1);
        private DxMaterial dayMaterial;
        private DxMaterial nightMaterial;
        private bool naturalLight = true;
        private int lightVersion;

        private StageLightingBinding(LightingScene scene, DxMeshModel atlasModel, IReadOnlyList<StageGlow> glows,
            int torch, int lantern, int candle, int fireplace)
        {
            this.scene = scene;
            this.atlasModel = atlasModel;
            this.glows = glows;
            UpdateLevels(torch, lantern, candle, fireplace);
            LightmapBakeResult initial = pipeline.Bake(scene, Snapshot());
            dayMaterial = CreateAtlasMaterial(initial.Day);
            nightMaterial = CreateAtlasMaterial(initial.Night);
            ApplyLightmapMaterials();
        }

        public static StageLightingBinding Create(LightingScene scene, DxMeshModel atlasModel,
            IReadOnlyList<StageGlow> glows, int torch, int lantern, int candle, int fireplace)
            => new(scene, atlasModel, glows, torch, lantern, candle, fireplace);

        public int Level(PreviewLightKind kind) => levels[PreviewLightChannels.Index(kind)];

        public double Gain(PreviewLightKind kind)
        {
            PreviewLightChannelSpec spec = PreviewLightChannels.For(kind);
            return LightLevelCurve.Gain(Level(kind), spec.MaxLevel);
        }

        public void SetLevels(int torch, int lantern, int candle, int fireplace)
        {
            if (!UpdateLevels(torch, lantern, candle, fireplace))
            {
                return;
            }
            int version = ++lightVersion;
            LightmapBakeResult result = pipeline.Bake(scene, Snapshot());
            if (version != lightVersion)
            {
                return;
            }
            dayMaterial = CreateAtlasMaterial(result.Day);
            nightMaterial = CreateAtlasMaterial(result.Night);
            ApplyLightmapMaterials();
        }

        public async Task SetLevelsAsync(int torch, int lantern, int candle, int fireplace)
        {
            if (!UpdateLevels(torch, lantern, candle, fireplace))
            {
                return;
            }
            int version = ++lightVersion;
            LightLevels snapshot = Snapshot();
            await lightGate.WaitAsync();
            try
            {
                if (version != lightVersion)
                {
                    return;
                }
                LightmapBakeResult result = await Task.Run(() => pipeline.Bake(scene, snapshot));
                if (version != lightVersion)
                {
                    return;
                }
                DxMaterial day = CreateAtlasMaterial(result.Day);
                DxMaterial night = CreateAtlasMaterial(result.Night);
                if (version != lightVersion)
                {
                    return;
                }
                dayMaterial = day;
                nightMaterial = night;
                ApplyLightmapMaterials();
            }
            finally
            {
                lightGate.Release();
            }
        }

        public void SetNaturalLight(bool enabled)
        {
            naturalLight = enabled;
            ApplyLightmapMaterials();
        }

        private bool UpdateLevels(int torch, int lantern, int candle, int fireplace)
        {
            int[] incoming = [torch, lantern, candle, fireplace];
            bool changed = false;
            for (int i = 0; i < levels.Length; i++)
            {
                int next = PreviewLightChannels.Clamp(PreviewLightChannels.All[i].Kind, incoming[i]);
                if (next != levels[i])
                {
                    levels[i] = next;
                    changed = true;
                }
            }
            return changed;
        }

        private LightLevels Snapshot() => new(levels);

        private void ApplyLightmapMaterials()
        {
            atlasModel.Material = naturalLight ? dayMaterial : nightMaterial;
            foreach (StageGlow glow in glows)
            {
                glow.Model.Material = Level(glow.Kind) > 0 ? glow.Lit : glow.Unlit;
            }
        }

        private static DxMaterial CreateAtlasMaterial(LightmapImage image)
        {
            DxTextureModel texture = new(image.Pixels, DxFormat.B8G8R8A8_UNorm, image.Width, image.Height);
            return CBHK.Utility.Data.SharpDxPreviewFactory.CreateUnlitMaterial(texture);
        }
    }
}
