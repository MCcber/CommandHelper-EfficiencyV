using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Geo;
using CBHK.Utility.Data;

namespace CBHK.Model.Preview
{
    /// <summary>一个部位在视口里的节点。</summary>
    public sealed record PartVisual(ArmorStandPart Part, string BoneName, ModelVisual3D Visual, GeometryModel3D Model);

    /// <summary>架体的层：头、躯干与双腿算躯干层，双臂一层，底盘一层。按层响应 ShowArms / NoBasePlate / Invisible。</summary>
    public enum StandLayer
    {
        Body,
        Arm,
        BasePlate,
    }

    /// <summary>
    /// 一份模型在视口里的装配：部位 → 节点、按姿态套变换、按命中的 <see cref="Model3D"/> 找回部位。
    /// <para>
    /// 它不认识 <c>ArmorStandState</c>：装备、NBT、撤销都由上层管；这里只接上层摊平之后的开关
    /// （哪些层可见、整架是否隐藏、放大缩小、是否描边发光）。
    /// </para>
    /// <para>
    /// 隐藏只把架体模型的材质撤掉，节点与几何都留着：盔甲挂成部位节点的子节点，架体隐身时装备照常渲染。
    /// </para>
    /// <para>
    /// 发光不再往三维树里挂膨胀壳，而是由 <see cref="BuildOutline"/> 把可见层按当前姿态与缩放投到屏幕上，
    /// 求凸包并成整架一块轮廓，交给视口垫在模型下面：各部位交界处没有单独的面，所以白边连成整架外轮廓。
    /// </para>
    /// </summary>
    public sealed class ModelScene
    {
        #region Field
        /// <summary>正常尺寸（成人盔甲架）。</summary>
        public const double NormalScale = 1.0;

        /// <summary>小号尺寸：小僵尸是成人的一半（Java 0.975 高，成人 1.95）。</summary>
        public const double SmallScale = 0.5;

        /// <summary>轮廓取投影前每个立方体往外胀的像素数（geo.json 的 16 像素 = 1 格）；让相邻部位投出来的轮廓互相叠住。</summary>
        public const double GlowInflatePixels = 1.0;
        #endregion

        #region 嵌套类型
        private sealed record StandModel(GeometryModel3D Model, StandLayer Layer, ArmorStandPart? Part);

        private sealed record OutlinePart(GeoBoneMesh Mesh, ModelVisual3D Host, StandLayer Layer);
        #endregion

        #region Field
        private readonly Dictionary<ArmorStandPart, PartVisual> byPart = [];
        private readonly List<ModelVisual3D> armorVisuals = [];
        private readonly Dictionary<Model3D, ArmorStandPart> armorModels = [];
        private readonly List<StandModel> standModels = [];
        private readonly List<OutlinePart> outlineParts = [];
        private StandAppearance appearance = StandAppearance.Default;
        private ArmorStandPart? highlightedPart;
        private Material highlightMaterial;
        #endregion

        /// <summary>
        /// 建一份场景。<paramref name="glowSource"/> 传原始 <see cref="GeoModel"/> 时顺带按同一套骨骼备一份膨胀网格，
        /// 只作为 <see cref="BuildOutline"/> 求屏幕轮廓的输入，不挂进三维树、不改三维节点结构。
        /// WPF 3D 没有自定义着色器，描边发白光改由二维投影轮廓垫在模型下面实现。
        /// </summary>
        public ModelScene(GeoMeshSet meshes, ArmorStandPartBinding binding, Material material, GeoModel glowSource = null)
        {
            if (meshes is null)
            {
                throw new ArgumentNullException(nameof(meshes));
            }
            if (binding is null || binding.Parts.IsDefaultOrEmpty)
            {
                throw new ArgumentException("部位绑定是空的", nameof(binding));
            }

            Meshes = meshes;
            Binding = binding;
            BaseMaterial = material ?? new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4)));
            // 统一朝向挂在根节点上：架体、盔甲、摆姿轴与旋转环都在这份变换下面。
            Root = new ModelVisual3D { Transform = ModelOrientation.Rotation };

            GeoMeshSet glowMeshes = glowSource is null ? null : GeoMeshBuilder.Build(glowSource, GlowInflatePixels);

            List<PartVisual> parts = [];
            HashSet<GeoBoneMesh> bound = [];
            foreach (PartBinding partBinding in binding.Parts)
            {
                if (!partBinding.HasBone)
                {
                    continue;
                }

                bound.Add(partBinding.Mesh);
                StandLayer layer = LayerOf(partBinding.Part);
                ModelVisual3D visual = partBinding.Mesh.CreateVisual(BaseMaterial);
                GeometryModel3D model = visual.Content as GeometryModel3D;
                if (model is not null)
                {
                    standModels.Add(new StandModel(model, layer, partBinding.Part));
                }
                AddOutlinePart(visual, partBinding.BoneName, layer, glowMeshes);
                PartVisual part = new(partBinding.Part, partBinding.BoneName, visual, model);
                parts.Add(part);
                byPart[part.Part] = part;
                Root.Children.Add(visual);
            }

            // 没绑到部位、但带几何的骨骼（盔甲架的底盘）照样画出来，它只是不参与摆姿。
            // 名字是部位别名的剩骨（如 hat）是盔甲外层的挂载锚点，不是架子自己的块，不能画出来。
            if (!meshes.Bones.IsDefaultOrEmpty)
            {
                foreach (GeoBoneMesh bone in meshes.Bones)
                {
                    if (!bone.HasGeometry || bound.Contains(bone))
                    {
                        continue;
                    }
                    if (ArmorPartMap.PartOf(bone.Name) is not null)
                    {
                        continue;
                    }
                    ModelVisual3D rest = bone.CreateVisual(BaseMaterial);
                    if (rest.Content is GeometryModel3D restModel)
                    {
                        standModels.Add(new StandModel(restModel, StandLayer.BasePlate, null));
                    }
                    AddOutlinePart(rest, bone.Name, StandLayer.BasePlate, glowMeshes);
                    Root.Children.Add(rest);
                }
            }

            Parts = [.. parts];
            Notes = [.. binding.Notes, .. meshes.Diagnostics];
            ApplyStandAppearance();
        }

        #region 事件
        /// <summary>每换一次尺寸（Small 开关）报一次，视口据此重算旋转环的中心与半径。</summary>
        public event EventHandler LayoutChanged;

        /// <summary>影响发光轮廓的开关或姿态变了报一声，视口据此在下一帧重投轮廓。</summary>
        public event EventHandler OutlineChanged;
        #endregion

        #region Property
        public GeoMeshSet Meshes { get; }

        public ArmorStandPartBinding Binding { get; }

        /// <summary>所有部位共用的基础材质（一张图集）。高亮由视口临时替换，恢复时用它。</summary>
        public Material BaseMaterial { get; private set; }

        /// <summary>当前架体缩放：正常 1.0，勾 Small 是 <see cref="SmallScale"/>（0.5，小僵尸的尺寸）。</summary>
        public double Scale => appearance.Small ? SmallScale : NormalScale;
        #endregion

        #region 方法
        /// <summary>
        /// 换架体图集（版本切换时木纹/底盘石纹会变）。各部位与底盘一起换，几何、姿态与盔甲都不动；
        /// 已隐藏的层保持隐藏，不会被这一下重新点亮。
        /// </summary>
        public void SetStandMaterial(Material material)
        {
            BaseMaterial = material ?? new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4)));
            ApplyStandAppearance();
        }

        /// <summary>
        /// 五个外观开关一次落到场景：ShowArms 控双臂层、ShowBasePlate 控底盘层、HideStand（Invisible）撤掉整架材质
        /// （装备挂在部位节点下面，照常渲染）、Small 改根节点均匀缩放（架体与装备一起缩）、Glowing 让可见层参与整架轮廓。
        /// 尺寸变了才通知 <see cref="LayoutChanged"/>；任何变化都通知 <see cref="OutlineChanged"/> 重算轮廓。
        /// </summary>
        public void SetAppearance(StandAppearance next)
        {
            if (appearance == next)
            {
                return;
            }

            bool scaleChanged = appearance.Small != next.Small;
            appearance = next;
            if (scaleChanged)
            {
                Root.Transform = CreateRootTransform();
            }
            ApplyStandAppearance();
            if (scaleChanged)
            {
                LayoutChanged?.Invoke(this, EventArgs.Empty);
            }
            OutlineChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// 选中高亮交给场景统一套：隐藏的层不会被这里重新点亮，换图集或恢复时也照旧尊重可见性。
        /// <paramref name="part"/> 为 null 时全部恢复基础材质。
        /// </summary>
        public void Highlight(ArmorStandPart? part, Material highlight)
        {
            if (highlightedPart == part && ReferenceEquals(highlightMaterial, highlight))
            {
                return;
            }

            highlightedPart = part;
            highlightMaterial = highlight;
            ApplyStandAppearance();
        }
        #endregion

        #region Property
        /// <summary>可以直接挂进 <c>HelixViewport3D.Children</c> 的根节点。</summary>
        public ModelVisual3D Root { get; }

        /// <summary>有几何的部位，顺序同部位声明顺序。缺骨骼的部位不在这里出现。</summary>
        public ImmutableArray<PartVisual> Parts { get; }

        /// <summary>绑定与构建时攒下的提示，界面要显示出来（例如骨骼名对不上、多了没用的骨骼）。</summary>
        public ImmutableArray<string> Notes { get; }
        #endregion

        #region 方法
        public PartVisual Find(ArmorStandPart part)
            => byPart.TryGetValue(part, out PartVisual visual) ? visual : null;

        /// <summary>命中测试拿到的是 <see cref="Model3D"/>，这里换回是哪个部位。认不出或是当前隐藏的架体就是 null。</summary>
        public PartVisual Locate(Model3D model)
        {
            if (model is null)
            {
                return null;
            }

            foreach (PartVisual part in Parts)
            {
                if (!ReferenceEquals(part.Model, model))
                {
                    continue;
                }

                // 隐藏的架体（没勾 ShowArms 的双臂、Invisible 的整架等）画面上没有，点不中。
                return part.Model is null || part.Model.Material is null ? null : part;
            }

            // 盔甲盖在架体外面：点中盔甲也要选中它所在的那个部位，否则上身之后拖不动。
            return armorModels.TryGetValue(model, out ArmorStandPart owner) ? Find(owner) : null;
        }

        /// <summary>
        /// 换一身盔甲。每次整份换掉（旧的子节点摘干净），不做增量——装备一变就是新的一份状态快照。
        /// <para>
        /// 挂成部位节点的子节点而不是兄弟节点：部位的摆姿变换会自动传到盔甲上，
        /// 不再需要第二套"盔甲跟着姿态转"的逻辑。已经挂上去的节点不会被这里改动。
        /// </para>
        /// </summary>
        public void SetArmor(ImmutableArray<ArmorPiece> pieces)
        {
            foreach (ModelVisual3D visual in armorVisuals)
            {
                foreach (PartVisual part in Parts)
                {
                    if (part.Visual.Children.Remove(visual))
                    {
                        break;
                    }
                }
            }
            armorVisuals.Clear();
            armorModels.Clear();

            if (pieces.IsDefaultOrEmpty)
            {
                return;
            }

            foreach (ArmorPiece piece in pieces)
            {
                PartVisual host = Find(piece.Part);
                if (host is null)
                {
                    continue;
                }

                ModelVisual3D visual = piece.CreateVisual();
                host.Visual.Children.Add(visual);
                armorVisuals.Add(visual);

                if (visual.Content is Model3D model)
                {
                    armorModels[model] = piece.Part;
                }
            }
        }
        #endregion

        #region Property
        /// <summary>当前挂着的盔甲块数。门禁与界面提示都按它判断有没有真的画出来。</summary>
        public int ArmorCount => armorVisuals.Count;

        /// <summary>
        /// 整份场景的包围盒：裸架体加上已经挂上去的盔甲，再乘当前缩放。
        /// 取景只按裸架体算的话，穿上盔甲之后头盔会被裁在画面外（盔甲比架体大一圈）。
        /// </summary>
        public Rect3D Bounds
        {
            get
            {
                Rect3D bounds = ModelOrientation.ToWorld(Meshes.Bounds);
                foreach (ModelVisual3D visual in armorVisuals)
                {
                    if (visual.Content is Model3D model)
                    {
                        bounds.Union(ModelOrientation.ToWorld(model.Bounds));
                    }
                }

                double scale = Scale;
                if (Math.Abs(scale - NormalScale) < 1e-12)
                {
                    return bounds;
                }
                return new Rect3D(bounds.X * scale, bounds.Y * scale, bounds.Z * scale,
                    bounds.SizeX * scale, bounds.SizeY * scale, bounds.SizeZ * scale);
            }
        }
        #endregion

        #region 方法
        /// <summary>把一份姿态套到各个部位上。网格是冻结的，这里只换节点上的变换。</summary>
        public void ApplyPose(PoseState pose)
        {
            ImmutableArray<PartPose> poses = ArmorStandPoseTransform.Build(Binding, pose ?? PoseState.Default);
            foreach (PartPose partPose in poses)
            {
                if (byPart.TryGetValue(partPose.Part, out PartVisual visual))
                {
                    visual.Visual.Transform = partPose.Transform;
                }
            }
            OutlineChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// 当前外观、姿态与相机下整架可见层的屏幕轮廓（像素坐标，一块合并后的填充区域）。
        /// 不发光、整架隐藏、没有相机或视口还没尺寸时返回 null。
        /// </summary>
        public Geometry BuildOutline(PerspectiveCamera camera, double width, double height)
        {
            if (camera is null || width <= 0 || height <= 0 || !appearance.Glowing || outlineParts.Count == 0)
            {
                return null;
            }

            // GeoMeshBuilder 按立方体顺序追加顶点：每个立方体 6 个面 × 4 个顶点 = 24 个，顶点不共享。
            // 一个立方体的投影是凸的，所以逐 24 个顶点求凸包就是该立方体的准确投影，再对整架所有立方体求并集：
            // 只保留真正的外轮廓，躯干镂空、两腿之间这类真正的空隙不会被填白，相邻立方体重叠处则连成一片。
            const int VerticesPerCube = 24;
            Matrix3D root = Root.Transform is null ? Matrix3D.Identity : Root.Transform.Value;
            List<Geometry> pieces = [];
            List<Point> points = [];
            foreach (OutlinePart part in outlineParts)
            {
                if (!IsLayerVisible(part.Layer) || !part.Mesh.HasGeometry)
                {
                    continue;
                }

                Matrix3D world = Matrix3D.Multiply(part.Host.Transform is null ? Matrix3D.Identity : part.Host.Transform.Value, root);
                Point3DCollection positions = part.Mesh.Geometry.Positions;
                bool perCube = positions.Count % VerticesPerCube == 0;
                int step = perCube ? VerticesPerCube : positions.Count;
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
            return ModelOutline.Union(pieces);
        }

        private static StandLayer LayerOf(ArmorStandPart part)
            => part == ArmorStandPart.LeftArm || part == ArmorStandPart.RightArm ? StandLayer.Arm : StandLayer.Body;

        private bool IsLayerVisible(StandLayer layer)
        {
            if (appearance.HideStand)
            {
                return false;
            }
            return layer switch
            {
                StandLayer.Arm => appearance.ShowArms,
                StandLayer.BasePlate => appearance.ShowBasePlate,
                _ => true,
            };
        }

        /// <summary>材质只有这一处定：可见的层按基础/高亮上色，不可见的层撤成 null。</summary>
        private void ApplyStandAppearance()
        {
            foreach (StandModel stand in standModels)
            {
                Material material = null;
                if (IsLayerVisible(stand.Layer))
                {
                    material = highlightedPart is not null && stand.Part == highlightedPart
                        ? highlightMaterial ?? BaseMaterial
                        : BaseMaterial;
                }
                stand.Model.Material = material;
                stand.Model.BackMaterial = material;
            }
        }

        private Transform3D CreateRootTransform()
        {
            double scale = Scale;
            if (Math.Abs(scale - NormalScale) < 1e-12)
            {
                return ModelOrientation.Rotation;
            }

            Transform3DGroup group = new();
            group.Children.Add(ModelOrientation.Rotation);
            group.Children.Add(new ScaleTransform3D(scale, scale, scale));
            group.Freeze();
            return group;
        }

        private void AddOutlinePart(ModelVisual3D host, string boneName, StandLayer layer, GeoMeshSet meshes)
        {
            GeoBoneMesh bone = meshes?.Find(boneName);
            if (host is null || bone is null || !bone.HasGeometry)
            {
                return;
            }

            outlineParts.Add(new OutlinePart(bone, host, layer));
        }
        #endregion
    }
}
