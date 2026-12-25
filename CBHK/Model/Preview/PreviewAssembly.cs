using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CBHK.Model.Geo;
using CBHK.Utility.Data;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;
using DxGeometryModel3D = HelixToolkit.Wpf.SharpDX.GeometryModel3D;
using PerspectiveCamera = HelixToolkit.Wpf.SharpDX.PerspectiveCamera;

namespace CBHK.Model.Preview
{
    /// <summary>一条预览装配绑定：稳定键、骨骼名与已烘焙的网格。</summary>
    public sealed record PreviewPartBinding(string Key, string BoneName, GeoBoneMesh Mesh);

    /// <summary>通用装配里的一个部件节点。</summary>
    public sealed record PreviewPart(string Key, string BoneName, GeoBoneMesh Mesh, GroupModel3D Visual, MeshGeometryModel3D Model);

    /// <summary>
    /// 通用预览装配：把一组带键的网格装进三维根节点，提供可见性、材质、高亮、附加视觉、变换与整份轮廓。
    /// <para>
    /// 不绑定具体业务：根节点统一挂 <see cref="ModelOrientation.Rotation"/>；附加视觉挂在宿主部件节点下，随宿主变换一起动；
    /// 隐藏只撤掉宿主自身模型的材质，节点与附加视觉照常保留。
    /// <para>
    /// 发光轮廓由 <see cref="BuildOutline"/> 把可见部件按当前变换投到屏幕上，求凸包并成整份模型的剪影，
    /// 再沿剪影边界向内收一条细白边交给视口叠在模型上面；各部件交界处没有单独的面，白边连成整份模型的外轮廓且不向外撑大体积。
    /// </para>
    /// </summary>
    public class PreviewAssembly : IPreviewScene
    {
        /// <summary>
        /// 发光白边在屏幕上的目标宽度，按每个几何像素（1 像素 = 1/16 方块）在模型中心深度处投到屏幕上的长度计算。
        /// 取 0.25 与原先向外膨胀 0.25 个几何像素的线宽一致，但现在把白边画在模型剪影内侧，不再撑大整体体积。
        /// </summary>
        public const double GlowThicknessPixels = 0.25;

        /// <summary>置顶显示时给模型网格的深度偏移：足以盖住小景，同时保留模型自身的遮挡关系。</summary>
        public const int RenderOnTopDepthBias = -2_000_000;

        private sealed record AttachedVisual(string HostKey, Element3D Visual, MeshGeometryModel3D HitMesh, Rect3D Bounds);

        private sealed record OutlineSource(GeoBoneMesh Mesh, GroupModel3D Host, string Key);

        private readonly Dictionary<string, PreviewPart> byKey = new(StringComparer.Ordinal);
        private readonly HashSet<string> hiddenKeys = new(StringComparer.Ordinal);
        private readonly List<AttachedVisual> attachments = [];
        private readonly List<OutlineSource> outlineParts = [];
        private string highlightedKey;
        private DxMaterial highlightMaterial;
        private bool glowing;
        private bool renderOnTop;

        /// <summary>
        /// 建一份预览装配。空键、重复键、空网格的绑定会被跳过；每个有效绑定生成一个部件节点，轮廓直接取原始部件网格。
        /// </summary>
        public PreviewAssembly(GeoMeshSet meshes, IReadOnlyList<PreviewPartBinding> parts, DxMaterial material)
        {
            if (meshes is null)
            {
                throw new ArgumentNullException(nameof(meshes));
            }
            if (parts is null)
            {
                throw new ArgumentNullException(nameof(parts));
            }

            Meshes = meshes;
            BaseMaterial = material ?? DefaultBaseMaterial();
            // 统一朝向挂在根节点上：模型、附加视觉与变换都在这份变换下面。
            Root = new GroupModel3D { Transform = ModelOrientation.Rotation };

            List<PreviewPart> created = [];
            foreach (PreviewPartBinding partBinding in parts)
            {
                if (partBinding is null || string.IsNullOrEmpty(partBinding.Key) || partBinding.Mesh is null || byKey.ContainsKey(partBinding.Key))
                {
                    continue;
                }

                GroupModel3D visual = new();
                MeshGeometryModel3D model = partBinding.Mesh.CreateSharpDxVisual(BaseMaterial);
                visual.Children.Add(model);
                if (partBinding.Mesh.HasGeometry)
                {
                    outlineParts.Add(new OutlineSource(partBinding.Mesh, visual, partBinding.Key));
                }
                PreviewPart part = new(partBinding.Key, partBinding.BoneName, partBinding.Mesh, visual, model);
                created.Add(part);
                byKey[part.Key] = part;
                Root.Children.Add(visual);
            }
            VisualParts = [.. created];
        }

        private static DxMaterial DefaultBaseMaterial()
            => SharpDxPreviewFactory.CreateSolidLitMaterial(Color.FromRgb(0xB4, 0xB4, 0xB4));

        #region 事件
        /// <summary>根节点变换或装配布局变了报一次，视口据此重算依赖包围盒的叠加物。</summary>
        public event EventHandler LayoutChanged;

        /// <summary>影响发光轮廓的开关、可见性或变换变了报一声，视口据此在下一帧重投轮廓。</summary>
        public event EventHandler OutlineChanged;
        #endregion

        #region Property
        public GeoMeshSet Meshes { get; }

        /// <summary>当前所有部件共用的基础材质。高亮由场景临时替换，恢复时用它。</summary>
        public DxMaterial BaseMaterial { get; private set; }

        /// <summary>
        /// 是否让模型及附加视觉盖在小景之上。用网格的深度偏移实现：开启后整份模型仍保留自身遮挡关系，
        /// 但对小景里的物体按更靠前的深度参与深度测试；默认关闭。
        /// </summary>
        public bool RenderOnTop
        {
            get => renderOnTop;
            set
            {
                if (renderOnTop == value)
                {
                    return;
                }
                renderOnTop = value;
                ApplyRenderOnTop();
            }
        }

        /// <summary>可以直接挂进视口的根节点。</summary>
        public GroupModel3D Root { get; }

        /// <summary>有几何的部件，按绑定顺序排列。</summary>
        public ImmutableArray<PreviewPart> VisualParts { get; }

        /// <summary>当前挂在部件节点下的附加视觉数量。</summary>
        public int AttachmentCount => attachments.Count;

        /// <summary>
        /// 整份装配的包围盒：网格本身加上已挂的附加视觉（本地空间先合并），
        /// 再按根节点变换的 8 个角点取轴对齐包围盒；不考虑部件自身姿态。
        /// 没有任何几何时返回 <see cref="Rect3D.Empty"/>。
        /// </summary>
        public Rect3D Bounds
        {
            get
            {
                Rect3D bounds = Meshes.Bounds;
                if (bounds.IsEmpty)
                {
                    bounds = Rect3D.Empty;
                }
                foreach (AttachedVisual attachment in attachments)
                {
                    if (attachment.Bounds.IsEmpty)
                    {
                        continue;
                    }
                    if (bounds.IsEmpty)
                    {
                        bounds = attachment.Bounds;
                    }
                    else
                    {
                        bounds.Union(attachment.Bounds);
                    }
                }
                if (bounds.IsEmpty)
                {
                    return Rect3D.Empty;
                }
                Matrix3D matrix = Root.Transform is null ? Matrix3D.Identity : Root.Transform.Value;
                return TransformBounds(bounds, matrix);
            }
        }
        #endregion

        #region 方法
        /// <summary>按键找部件；未知键返回 null。</summary>
        public PreviewPart FindPart(string key)
            => !string.IsNullOrEmpty(key) && byKey.TryGetValue(key, out PreviewPart part) ? part : null;

        /// <summary>命中测试拿到 <see cref="Element3D"/> 时找回它所属的部件；隐藏的部件自身点不中，附加视觉仍归宿主部件。</summary>
        public PreviewPart LocatePart(Element3D model)
        {
            if (model is null)
            {
                return null;
            }

            foreach (PreviewPart part in VisualParts)
            {
                if (!ReferenceEquals(part.Model, model))
                {
                    continue;
                }
                // 隐藏的部件画面上没有，点不中。
                return part.Model is null || part.Model.Material is null ? null : part;
            }

            foreach (AttachedVisual attachment in attachments)
            {
                if (ReferenceEquals(attachment.Visual, model) || ReferenceEquals(attachment.HitMesh, model))
                {
                    return FindPart(attachment.HostKey);
                }
            }
            return null;
        }

        /// <summary>换基础材质（例如版本切换时图集变化）。各部件与隐藏层状态一起刷新；附加视觉不动。</summary>
        public void SetBaseMaterial(DxMaterial material)
        {
            BaseMaterial = material ?? DefaultBaseMaterial();
            foreach (PreviewPart part in VisualParts)
            {
                RefreshMaterial(part);
            }
        }

        /// <summary>换根节点变换，并按顺序通知布局与轮廓。</summary>
        public void SetRootTransform(Transform3D transform)
        {
            Root.Transform = transform;
            NotifyLayoutChanged();
            NotifyOutlineChanged();
        }

        /// <summary>显示或隐藏一个部件自身的模型。未知键安全忽略；状态变化时通知轮廓。</summary>
        public void SetPartVisible(string key, bool visible)
        {
            if (UpdatePartVisibility(key, visible))
            {
                NotifyOutlineChanged();
            }
        }

        /// <summary>开关发光轮廓源；状态变化时通知轮廓。</summary>
        public void SetGlowing(bool value)
        {
            if (UpdateGlowing(value))
            {
                NotifyOutlineChanged();
            }
        }

        /// <summary>
        /// 选中高亮交给场景统一套：只给可见的宿主部件换材质，隐藏层不会被重新点亮；
        /// 附加视觉的材质不受影响。<paramref name="key"/> 为 null 时全部恢复基础材质。
        /// </summary>
        public void SetHighlight(string key, DxMaterial highlight)
        {
            if (string.Equals(highlightedKey, key, StringComparison.Ordinal) && ReferenceEquals(highlightMaterial, highlight))
            {
                return;
            }
            highlightedKey = key;
            highlightMaterial = highlight;
            foreach (PreviewPart part in VisualParts)
            {
                RefreshMaterial(part);
            }
        }

        /// <summary>给单个部件节点套变换。</summary>
        public void SetPartTransform(string key, Transform3D transform)
        {
            PreviewPart part = FindPart(key);
            if (part is null)
            {
                return;
            }
            part.Visual.Transform = transform;
            NotifyOutlineChanged();
        }

        /// <summary>批量套部件变换，结束后只通知一次轮廓。</summary>
        public void ApplyPartTransforms(IReadOnlyDictionary<string, Transform3D> transforms)
        {
            if (transforms is null)
            {
                return;
            }
            foreach (KeyValuePair<string, Transform3D> pair in transforms)
            {
                PreviewPart part = FindPart(pair.Key);
                if (part is not null)
                {
                    part.Visual.Transform = pair.Value;
                }
            }
            NotifyOutlineChanged();
        }

        /// <summary>把一个附加视觉挂到宿主部件节点下（随宿主变换一起动），并计入包围盒。</summary>
        public void AttachVisual(string hostKey, Element3D visual, MeshGeometryModel3D hitMesh, Rect3D bounds)
        {
            if (visual is null)
            {
                return;
            }
            PreviewPart host = FindPart(hostKey);
            if (host is null)
            {
                return;
            }
            foreach (AttachedVisual existing in attachments)
            {
                if (ReferenceEquals(existing.Visual, visual))
                {
                    return;
                }
            }
            host.Visual.Children.Add(visual);
            attachments.Add(new AttachedVisual(hostKey, visual, hitMesh, bounds));
            ApplyDepthBias(visual);
            if (hitMesh is not null && !ReferenceEquals(hitMesh, visual))
            {
                ApplyDepthBias(hitMesh);
            }
        }

        /// <summary>摘掉全部附加视觉，宿主部件与基础几何不动。</summary>
        public void ClearAttachments()
        {
            foreach (AttachedVisual attachment in attachments)
            {
                PreviewPart host = FindPart(attachment.HostKey);
                if (host is not null)
                {
                    host.Visual.Children.Remove(attachment.Visual);
                }
            }
            attachments.Clear();
        }

        /// <summary>
        /// 当前可见性、变换与相机下可见部件的屏幕轮廓（像素坐标）：整份剪影内侧的一圈白边。
        /// 不发光、没有相机或视口还没尺寸时返回 null。
        /// </summary>
        public Geometry BuildOutline(PerspectiveCamera camera, double width, double height)
        {
            if (camera is null || width <= 0 || height <= 0 || !glowing || outlineParts.Count == 0)
            {
                return null;
            }

            // 每个立方体 6 个面 × 4 个顶点 = 24 个不共享顶点；逐 24 个顶点求凸包得到该立方体的准确投影，
            // 再对整份模型所有可见立方体求并集：只保留真正的外轮廓，镂空与部件间空隙不会被填白，相邻立方体重叠处连成一片。
            // 白边沿这条真实剪影的内侧画：整条线落在模型轮廓上，不会像向外膨胀那样把架体视觉体积撑大。
            Matrix3D root = Root.Transform is null ? Matrix3D.Identity : Root.Transform.Value;
            List<Geometry> pieces = [];
            foreach (OutlineSource part in outlineParts)
            {
                if (hiddenKeys.Contains(part.Key) || !part.Mesh.HasGeometry)
                {
                    continue;
                }

                Matrix3D world = Matrix3D.Multiply(part.Host.Transform is null ? Matrix3D.Identity : part.Host.Transform.Value, root);
                AddProjectedPolys(part.Mesh, world, camera, width, height, pieces);
            }
            Geometry silhouette = ModelOutline.Union(pieces);
            if (silhouette is null)
            {
                return null;
            }
            double thickness = ProjectedGlowThickness(camera, width, height);
            return thickness > 0 ? ModelOutline.InsetBand(silhouette, thickness) : null;
        }

        /// <summary>把 <see cref="GlowThicknessPixels"/> 个几何像素（1/16 方块）换算成方块后，在模型中心深度处投到屏幕上的长度，作为白边宽度。</summary>
        private double ProjectedGlowThickness(PerspectiveCamera camera, double width, double height)
        {
            Rect3D bounds = Bounds;
            if (bounds.IsEmpty)
            {
                return 0;
            }
            Point3D center = new(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2);
            Vector3D forward = camera.LookDirection;
            if (forward.LengthSquared < 1e-18)
            {
                return 0;
            }
            forward.Normalize();
            Vector3D right = Vector3D.CrossProduct(forward, camera.UpDirection);
            if (right.LengthSquared < 1e-18)
            {
                return 0;
            }
            right.Normalize();
            if (!ModelOutline.TryProject(center, camera, width, height, out Point start) ||
                !ModelOutline.TryProject(center + right * (GlowThicknessPixels / GeoMeshBuilder.PixelsPerBlock), camera, width, height, out Point end))
            {
                return 0;
            }
            return (end - start).Length;
        }

        private static void AddProjectedPolys(GeoBoneMesh mesh, Matrix3D world, PerspectiveCamera camera, double width, double height, List<Geometry> pieces)
        {
            const int VerticesPerCube = 24;
            Point3DCollection positions = mesh.Geometry.Positions;
            bool perCube = positions.Count % VerticesPerCube == 0;
            int step = perCube ? VerticesPerCube : positions.Count;
            List<Point> points = [];
            for (int start = 0; start < positions.Count; start += step)
            {
                points.Clear();
                int end = Math.Min(start + step, positions.Count);
                for (int index = start; index < end; index++)
                {
                    if (ModelOutline.TryProject(world.Transform(positions[index]), camera, width, height, out Point screen))
                    {
                        points.Add(screen);
                    }
                }

                Geometry polygon = ModelOutline.CreatePolygon(ModelOutline.ConvexHull(points));
                if (polygon is not null)
                {
                    pieces.Add(polygon);
                }
            }
        }

        /// <summary>更新部件可见状态与自身材质，不触发通知；公开方法或适配层批量刷新时使用。</summary>
        protected bool UpdatePartVisibility(string key, bool visible)
        {
            if (string.IsNullOrEmpty(key) || !byKey.TryGetValue(key, out PreviewPart part))
            {
                return false;
            }
            bool hidden = hiddenKeys.Contains(key);
            bool shouldHide = !visible;
            if (hidden == shouldHide)
            {
                return false;
            }
            if (shouldHide)
            {
                hiddenKeys.Add(key);
            }
            else
            {
                hiddenKeys.Remove(key);
            }
            RefreshMaterial(part);
            return true;
        }

        /// <summary>更新发光开关但不起通知；调用方负责最终通知一次。</summary>
        protected bool UpdateGlowing(bool value)
        {
            if (glowing == value)
            {
                return false;
            }
            glowing = value;
            return true;
        }

        protected void NotifyLayoutChanged() => LayoutChanged?.Invoke(this, EventArgs.Empty);

        protected void NotifyOutlineChanged() => OutlineChanged?.Invoke(this, EventArgs.Empty);
        #endregion

        #region 私有
        private void RefreshMaterial(PreviewPart part)
        {
            DxMaterial material = null;
            if (!hiddenKeys.Contains(part.Key))
            {
                material = highlightedKey is not null && string.Equals(part.Key, highlightedKey, StringComparison.Ordinal)
                    ? highlightMaterial ?? BaseMaterial
                    : BaseMaterial;
            }
            part.Model.Material = material;
        }

        private void ApplyRenderOnTop()
        {
            foreach (PreviewPart part in VisualParts)
            {
                ApplyDepthBias(part.Visual);
            }
            foreach (AttachedVisual attachment in attachments)
            {
                ApplyDepthBias(attachment.Visual);
                if (attachment.HitMesh is not null && !ReferenceEquals(attachment.HitMesh, attachment.Visual))
                {
                    ApplyDepthBias(attachment.HitMesh);
                }
            }
        }

        /// <summary>递归给节点树里的网格写深度偏移；非网格节点（如分组）只向下找子节点。</summary>
        private void ApplyDepthBias(Element3D visual)
        {
            if (visual is null)
            {
                return;
            }
            int bias = renderOnTop ? RenderOnTopDepthBias : 0;
            if (visual is DxGeometryModel3D geometry)
            {
                geometry.DepthBias = bias;
            }
            if (visual is GroupModel3D group)
            {
                foreach (Element3D child in group.Children)
                {
                    ApplyDepthBias(child);
                }
            }
        }

        private static Rect3D TransformBounds(Rect3D local, Matrix3D matrix)
        {
            if (local.IsEmpty || double.IsNaN(local.X) || local.SizeX < 0 || local.SizeY < 0 || local.SizeZ < 0)
            {
                return Rect3D.Empty;
            }
            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double minZ = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;
            double maxZ = double.NegativeInfinity;
            for (int ix = 0; ix < 2; ix++)
            {
                for (int iy = 0; iy < 2; iy++)
                {
                    for (int iz = 0; iz < 2; iz++)
                    {
                        Point3D world = matrix.Transform(new Point3D(
                            local.X + ix * local.SizeX,
                            local.Y + iy * local.SizeY,
                            local.Z + iz * local.SizeZ));
                        minX = Math.Min(minX, world.X);
                        minY = Math.Min(minY, world.Y);
                        minZ = Math.Min(minZ, world.Z);
                        maxX = Math.Max(maxX, world.X);
                        maxY = Math.Max(maxY, world.Y);
                        maxZ = Math.Max(maxZ, world.Z);
                    }
                }
            }
            return new Rect3D(minX, minY, minZ, maxX - minX, maxY - minY, maxZ - minZ);
        }
        #endregion
    }
}
