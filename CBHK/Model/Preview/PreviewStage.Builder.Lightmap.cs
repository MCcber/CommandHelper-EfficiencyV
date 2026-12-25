using System;
using System.Windows;
using System.Windows.Media.Media3D;
using CBHK.Lighting;
using DxCullMode = SharpDX.Direct3D11.CullMode;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;
using DxMeshGeometry = HelixToolkit.SharpDX.MeshGeometry3D;
using DxMeshModel = HelixToolkit.Wpf.SharpDX.MeshGeometryModel3D;

namespace CBHK.Model.Preview
{
    public sealed partial class PreviewStage
    {
        private sealed partial class Builder
        {
            private void AddLight(PreviewLightPreset preset, Point3D position)
            {
                lights.Add(preset.CreateLight(position));
            }

            /// <summary>把受光面交给独立模块排版并烘焙，建立图集网格与预览材质适配器；受控发光面另走实时槽。</summary>
            private StageLightingBinding BuildLightmap()
            {
                LightingSceneBuilder sceneBuilder = new();
                foreach (PreviewLightChannelSpec spec in PreviewLightChannels.All)
                {
                    sceneBuilder.AddChannel(spec.Key, PreviewLightChannels.ColorFor(lights, spec.Kind), spec.MaxLevel);
                }
                sceneBuilder.SetBounds(
                    new LightPoint(bounds.X, bounds.Y, bounds.Z),
                    new LightPoint(bounds.X + bounds.SizeX, bounds.Y + bounds.SizeY, bounds.Z + bounds.SizeZ));
                foreach ((Point3D min, Point3D max) in solids)
                {
                    sceneBuilder.AddSolid(new LightPoint(min.X, min.Y, min.Z), new LightPoint(max.X, max.Y, max.Z));
                }
                foreach (PreviewLight light in lights)
                {
                    sceneBuilder.AddEmitter(PreviewLightChannels.Index(light.Kind),
                        new LightPoint(light.Position.X, light.Position.Y, light.Position.Z));
                }
                foreach (StageSurface surface in surfaces)
                {
                    byte[] albedo = FillAlbedo(surface);
                    sceneBuilder.AddSurface(
                        new LightPoint(surface.P0.X, surface.P0.Y, surface.P0.Z),
                        new LightPoint(surface.P1.X, surface.P1.Y, surface.P1.Z),
                        new LightPoint(surface.P2.X, surface.P2.Y, surface.P2.Z),
                        new LightPoint(surface.P3.X, surface.P3.Y, surface.P3.Z),
                        new LightVector(surface.Normal.X, surface.Normal.Y, surface.Normal.Z),
                        surface.Paint.Emissive, surface.Width, surface.Height, albedo);
                }
                LightingScene scene = sceneBuilder.Build();
                LightmapLayout layout = scene.Layout;
                // 所有图集面合并进一个网格/一个模型：单个 MeshGeometryModel3D 交给 SharpDX 渲染。
                DxMeshGeometry atlasMesh = new()
                {
                    Positions = new HelixToolkit.Vector3Collection(),
                    TextureCoordinates = new HelixToolkit.Vector2Collection(),
                    TriangleIndices = new HelixToolkit.IntCollection(),
                };
                for (int i = 0; i < surfaces.Count; i++)
                {
                    StageSurface surface = surfaces[i];
                    LightmapPlacement placement = layout.Placements[i];
                    float u0 = (float)(placement.InnerX / (double)layout.Width);
                    float v0 = (float)(placement.InnerY / (double)layout.Height);
                    float u1 = (float)((placement.InnerX + placement.Width) / (double)layout.Width);
                    float v1 = (float)((placement.InnerY + placement.Height) / (double)layout.Height);
                    int b = atlasMesh.Positions.Count;
                    atlasMesh.Positions.Add(new System.Numerics.Vector3((float)surface.P0.X, (float)surface.P0.Y, (float)surface.P0.Z));
                    atlasMesh.Positions.Add(new System.Numerics.Vector3((float)surface.P1.X, (float)surface.P1.Y, (float)surface.P1.Z));
                    atlasMesh.Positions.Add(new System.Numerics.Vector3((float)surface.P2.X, (float)surface.P2.Y, (float)surface.P2.Z));
                    atlasMesh.Positions.Add(new System.Numerics.Vector3((float)surface.P3.X, (float)surface.P3.Y, (float)surface.P3.Z));
                    atlasMesh.TextureCoordinates.Add(new System.Numerics.Vector2(u0, v0));
                    atlasMesh.TextureCoordinates.Add(new System.Numerics.Vector2(u1, v0));
                    atlasMesh.TextureCoordinates.Add(new System.Numerics.Vector2(u1, v1));
                    atlasMesh.TextureCoordinates.Add(new System.Numerics.Vector2(u0, v1));
                    atlasMesh.TriangleIndices.Add(b);
                    atlasMesh.TriangleIndices.Add(b + 1);
                    atlasMesh.TriangleIndices.Add(b + 2);
                    atlasMesh.TriangleIndices.Add(b);
                    atlasMesh.TriangleIndices.Add(b + 2);
                    atlasMesh.TriangleIndices.Add(b + 3);
                }
                atlasMesh.UpdateBounds();
                DxMeshModel atlasModel = new()
                {
                    Geometry = atlasMesh,
                    Material = PlaceholderMaterial,
                    CullMode = DxCullMode.None,
                };
                group.Children.Add(atlasModel);
                models.Add(atlasModel);
                FinalizeLiveModels();
                return StageLightingBinding.Create(scene, atlasModel, glows, TorchMaxLightLevel, LanternMaxLightLevel,
                    CandleMaxLightLevel, FireplaceMaxLightLevel);
            }

            /// <summary>把按材质合并的受控发光实时面冻结成一个几何模型并登记切换关系；非发光抠图面已并入运行时图集，不再在这里建模型。</summary>
            private void FinalizeLiveModels()
            {
                foreach (LiveSlot slot in liveSlots)
                {
                    DxMeshGeometry mesh = new()
                    {
                        Positions = new HelixToolkit.Vector3Collection(),
                        TextureCoordinates = new HelixToolkit.Vector2Collection(),
                        TriangleIndices = new HelixToolkit.IntCollection(),
                    };
                    foreach (Point3D position in slot.Positions)
                    {
                        mesh.Positions.Add(new System.Numerics.Vector3((float)position.X, (float)position.Y, (float)position.Z));
                    }
                    foreach (Point textureCoordinate in slot.TextureCoordinates)
                    {
                        mesh.TextureCoordinates.Add(new System.Numerics.Vector2((float)textureCoordinate.X, (float)textureCoordinate.Y));
                    }
                    foreach (int index in slot.TriangleIndices)
                    {
                        mesh.TriangleIndices.Add(index);
                    }
                    DxMeshModel model = new()
                    {
                        Geometry = mesh,
                        Material = slot.Lit,
                        CullMode = DxCullMode.None,
                    };
                    if (slot.Kind is PreviewLightKind kind)
                    {
                        glows.Add(new StageGlow(model, slot.Lit, slot.Unlit, kind));
                    }
                    group.Children.Add(model);
                    models.Add(model);
                }
            }

            private static int NextPowerOfTwo(int value)
            {
                return (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(1, value));
            }

            /// <summary>取受控发光面的实时槽：亮材质即 <paramref name="material"/>，灭灯材质由 <see cref="CreateUnlitGlowMaterial"/> 生成；只服务 <see cref="StagePaint.Light"/> 非空的面。</summary>
            private LiveSlot GetPaintSlot(DxMaterial material, StagePaint paint)
            {
                if (paintSlots.TryGetValue(material, out LiveSlot cached))
                {
                    return cached;
                }
                LiveSlot slot = new(material, CreateUnlitGlowMaterial(material), paint.Light.Value);
                paintSlots[material] = slot;
                liveSlots.Add(slot);
                return slot;
            }

            private LiveSlot GetCustomGlowSlot(string key, DxMaterial lit, DxMaterial unlit, PreviewLightKind kind)
            {
                if (customSlots.TryGetValue(key, out LiveSlot cached))
                {
                    return cached;
                }
                LiveSlot slot = new(lit, unlit, kind);
                customSlots[key] = slot;
                liveSlots.Add(slot);
                return slot;
            }
        }
    }
}
