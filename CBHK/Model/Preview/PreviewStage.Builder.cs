using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using DxGroupModel = HelixToolkit.Wpf.SharpDX.GroupModel3D;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;
using DxMeshModel = HelixToolkit.Wpf.SharpDX.MeshGeometryModel3D;

namespace CBHK.Model.Preview
{
    public sealed partial class PreviewStage
    {
        private sealed partial class Builder
        {
            #region Field
            private readonly string textureDirectory;
            private readonly List<StageSurface> surfaces = [];
            private readonly List<DxMeshModel> models = [];
            private readonly List<string> textures = [];
            private readonly List<PreviewLight> lights = [];
            private readonly List<string> missing = [];
            private readonly Dictionary<string, DxMaterial> materials = new(StringComparer.Ordinal);
            private readonly Dictionary<string, PixelBuffer> pixelBuffers = new(StringComparer.Ordinal);
            private readonly Dictionary<DxMaterial, StagePaint> paints = new(ReferenceEqualityComparer.Instance);
            private readonly Dictionary<string, BitmapSource> rawBitmaps = new(StringComparer.Ordinal);
            private readonly Dictionary<DxMaterial, LiveSlot> paintSlots = new(ReferenceEqualityComparer.Instance);
            private readonly Dictionary<string, LiveSlot> customSlots = new(StringComparer.Ordinal);
            private readonly List<LiveSlot> liveSlots = [];
            private readonly List<StageGlow> glows = [];
            private readonly List<(Point3D Min, Point3D Max)> solids = [];
            private readonly DxGroupModel group = new();
            private Rect3D bounds = Rect3D.Empty;
            #endregion

            public Builder(string textureDirectory)
            {
                this.textureDirectory = textureDirectory;
            }

            public string Note => missing.Count == 0 ? "" : "缺少小景贴图：" + string.Join("、", missing) + "，已改用纯色代替";

            /// <summary>受控发光面按材质合并成的一个网格：按灯具等级在 Lit/Unlit 间切换。</summary>
            private sealed class LiveSlot
            {
                public LiveSlot(DxMaterial lit, DxMaterial unlit, PreviewLightKind? kind)
                {
                    Lit = lit;
                    Unlit = unlit;
                    Kind = kind;
                }

                public List<Point3D> Positions { get; } = [];

                public List<Point> TextureCoordinates { get; } = [];

                public List<int> TriangleIndices { get; } = [];

                public DxMaterial Lit { get; }

                public DxMaterial Unlit { get; }

                public PreviewLightKind? Kind { get; }
            }

            /// <summary>进入运行时图集的四边形：几何、UV、法线与材质描述在预览侧收集，反照率和光照由独立模块处理。</summary>
            private sealed class StageSurface
            {
                public Point3D P0 { get; init; }

                public Point3D P1 { get; init; }

                public Point3D P2 { get; init; }

                public Point3D P3 { get; init; }

                public Point T0 { get; init; }

                public Point T1 { get; init; }

                public Point T2 { get; init; }

                public Point T3 { get; init; }

                public Vector3D Normal { get; init; }

                public StagePaint Paint { get; init; }

                public int Width { get; init; }

                public int Height { get; init; }
            }

            #region 方法
            public PreviewStage Build()
            {
                BuildRoom();
                BuildFurniture();
                StageLightingBinding lighting = BuildLightmap();
                return new PreviewStage(group, bounds, models, textures, lights, lighting);
            }
            #endregion
        }
    }
}
