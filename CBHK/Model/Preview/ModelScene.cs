using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Windows;
using System.Windows.Media.Media3D;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Geo;
using CBHK.Utility.Data;
using HelixToolkit.Wpf.SharpDX;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;

namespace CBHK.Model.Preview
{
    /// <summary>一个部位在视口里的节点。</summary>
    public sealed record PartVisual(ArmorStandPart Part, string BoneName, GroupModel3D Visual, MeshGeometryModel3D Model);

    /// <summary>架体的层：头、躯干与双腿算躯干层，双臂一层，底盘一层。按层响应 ShowArms / NoBasePlate / Invisible。</summary>
    public enum StandLayer
    {
        Body,
        Arm,
        BasePlate,
    }

    /// <summary>
    /// 盔甲架的预览装配：在通用 <see cref="PreviewAssembly"/> 上绑定部位语义（部位键、层可见性、姿态、盔甲挂载与高亮）。
    /// <para>
    /// 它不认识 <c>ArmorStandState</c>：装备、NBT、撤销都由上层管；这里只接上层摊平之后的开关
    /// （哪些层可见、整架是否隐藏、放大缩小、是否描边发光）。
    /// </para>
    /// <para>
    /// 隐藏只把架体模型的材质撤掉，节点与几何都留着：盔甲挂成部位节点的子节点，架体隐身时装备照常渲染。
    /// </para>
    /// <para>
    /// 发光不往三维树里挂膨胀壳，而由继承的 <see cref="PreviewAssembly.BuildOutline"/> 把可见层按当前姿态与缩放投到屏幕上，
    /// 求凸包并成整架剪影，再沿剪影内侧收一圈细白边交给视口叠在模型上面：白边连成整架外轮廓且贴着身体边，不扩大体积。
    /// </para>
    /// </summary>
    public sealed class ModelScene : PreviewAssembly
    {
        /// <summary>正常尺寸（成人盔甲架）。</summary>
        public const double NormalScale = 1.0;

        /// <summary>小号尺寸：小僵尸是成人的一半（Java 0.975 高，成人 1.95）。</summary>
        public const double SmallScale = 0.5;

        private readonly Dictionary<ArmorStandPart, PartVisual> byPart = [];
        private readonly Dictionary<string, StandLayer> layerByKey = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ArmorStandPart?> partByKey = new(StringComparer.Ordinal);
        private StandAppearance appearance = StandAppearance.Default;

        /// <summary>
        /// 建一份盔甲架场景，把通用装配的部位键固定为 <see cref="ArmorStandPart"/> 名（未绑定骨骼用 "base:" 前缀），
        /// 并补上层可见性、外观与姿态、盔甲挂载等盔甲架语义。
        /// </summary>
        public ModelScene(GeoMeshSet meshes, ArmorStandPartBinding binding, DxMaterial material)
            : this(meshes, binding, material, BuildPreviewBindings(meshes, binding))
        {
        }

        private ModelScene(GeoMeshSet meshes, ArmorStandPartBinding binding, DxMaterial material, IReadOnlyList<PreviewPartBinding> previewBindings)
            : base(meshes, previewBindings, material)
        {
            Binding = binding;
            Dictionary<string, ArmorStandPart> boundParts = [];
            foreach (PartBinding partBinding in binding.Parts)
            {
                if (partBinding.HasBone)
                {
                    boundParts[partBinding.Part.ToString()] = partBinding.Part;
                }
            }

            Dictionary<string, PreviewPart> previews = [];
            foreach (PreviewPart preview in VisualParts)
            {
                previews[preview.Key] = preview;
            }

            List<PartVisual> parts = [];
            foreach (PreviewPartBinding previewBinding in previewBindings)
            {
                if (!previews.TryGetValue(previewBinding.Key, out PreviewPart preview))
                {
                    continue;
                }
                if (boundParts.TryGetValue(previewBinding.Key, out ArmorStandPart part))
                {
                    PartVisual visual = new(part, previewBinding.BoneName, preview.Visual, preview.Model);
                    parts.Add(visual);
                    byPart[part] = visual;
                    layerByKey[preview.Key] = LayerOf(part);
                    partByKey[preview.Key] = part;
                }
                else
                {
                    layerByKey[preview.Key] = StandLayer.BasePlate;
                    partByKey[preview.Key] = null;
                }
            }

            Parts = [.. parts];
            Notes = [.. binding.Notes, .. meshes.Diagnostics];
            ApplyStandAppearance();
        }

        private static IReadOnlyList<PreviewPartBinding> BuildPreviewBindings(GeoMeshSet meshes, ArmorStandPartBinding binding)
        {
            if (meshes is null)
            {
                throw new ArgumentNullException(nameof(meshes));
            }
            if (binding is null || binding.Parts.IsDefaultOrEmpty)
            {
                throw new ArgumentException("部位绑定是空的", nameof(binding));
            }

            List<PreviewPartBinding> result = [];
            HashSet<GeoBoneMesh> bound = [];
            foreach (PartBinding partBinding in binding.Parts)
            {
                if (!partBinding.HasBone)
                {
                    continue;
                }
                bound.Add(partBinding.Mesh);
                result.Add(new PreviewPartBinding(partBinding.Part.ToString(), partBinding.BoneName, partBinding.Mesh));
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
                    result.Add(new PreviewPartBinding("base:" + bone.Name, bone.Name, bone));
                }
            }
            return result;
        }

        #region Property
        public ArmorStandPartBinding Binding { get; }

        /// <summary>有几何的部位，顺序同部位声明顺序。缺骨骼的部位不在这里出现。</summary>
        public ImmutableArray<PartVisual> Parts { get; }

        /// <summary>绑定与构建时攒下的提示，界面要显示出来（例如骨骼名对不上、多了没用的骨骼）。</summary>
        public ImmutableArray<string> Notes { get; }

        /// <summary>当前架体缩放：正常 1.0，勾 Small 是 <see cref="SmallScale"/>（0.5，小僵尸的尺寸）。</summary>
        public double Scale => appearance.Small ? SmallScale : NormalScale;

        /// <summary>当前挂着的盔甲块数。门禁与界面提示都按它判断有没有真的画出来。</summary>
        public int ArmorCount => AttachmentCount;
        #endregion

        #region 方法
        /// <summary>
        /// 换架体图集（版本切换时木纹/底盘石纹会变）。各部位与底盘一起换，几何、姿态与盔甲都不动；
        /// 已隐藏的层保持隐藏，不会被这一下重新点亮。
        /// </summary>
        public void SetStandMaterial(DxMaterial material) => SetBaseMaterial(material);

        /// <summary>
        /// 五个外观开关一次落到场景：ShowArms 控双臂层、ShowBasePlate 控底盘层、HideStand（Invisible）撤掉整架材质
        /// （装备挂在部位节点下面，照常渲染）、Small 改根节点均匀缩放（架体与装备一起缩）、Glowing 让可见层参与整架轮廓。
        /// 尺寸变了才通知 <see cref="PreviewAssembly.LayoutChanged"/>；任何变化都通知 <see cref="PreviewAssembly.OutlineChanged"/> 重算轮廓。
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
                SetRootTransform(CreateRootTransform());
            }
            ApplyStandAppearance();
            if (!scaleChanged)
            {
                NotifyOutlineChanged();
            }
        }

        /// <summary>
        /// 选中高亮交给场景统一套：隐藏的层不会被这里重新点亮，换图集或恢复时也照旧尊重可见性。
        /// <paramref name="part"/> 为 null 时全部恢复基础材质。
        /// </summary>
        public void Highlight(ArmorStandPart? part, DxMaterial highlight)
        {
            SetHighlight(part?.ToString(), highlight);
        }

        public PartVisual Find(ArmorStandPart part)
            => byPart.TryGetValue(part, out PartVisual visual) ? visual : null;

        /// <summary>命中测试拿到的是 <see cref="Element3D"/>，这里换回是哪个部位。认不出或是当前隐藏的架体就是 null。</summary>
        public PartVisual Locate(Element3D model)
        {
            PreviewPart preview = LocatePart(model);
            if (preview is null || !partByKey.TryGetValue(preview.Key, out ArmorStandPart? part) || part is null)
            {
                return null;
            }
            return Find(part.Value);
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
            ClearAttachments();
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

                MeshGeometryModel3D visual = piece.CreateVisual();
                AttachVisual(piece.Part.ToString(), visual, visual, piece.Bounds);
            }
        }

        /// <summary>把一份姿态套到各个部位上。网格是冻结的，这里只换节点上的变换。</summary>
        public void ApplyPose(PoseState pose)
        {
            ImmutableArray<PartPose> poses = ArmorStandPoseTransform.Build(Binding, pose ?? PoseState.Default);
            Dictionary<string, Transform3D> transforms = new(StringComparer.Ordinal);
            foreach (PartPose partPose in poses)
            {
                if (byPart.TryGetValue(partPose.Part, out PartVisual visual))
                {
                    transforms[visual.Part.ToString()] = partPose.Transform;
                }
            }
            ApplyPartTransforms(transforms);
        }
        #endregion

        #region 私有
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

        /// <summary>可见性、发光与高亮状态同步到通用装配；返回是否有可见性或发光状态发生变化。</summary>
        private bool ApplyStandAppearance()
        {
            bool changed = false;
            foreach (KeyValuePair<string, StandLayer> pair in layerByKey)
            {
                changed |= UpdatePartVisibility(pair.Key, IsLayerVisible(pair.Value));
            }
            changed |= UpdateGlowing(appearance.Glowing);
            return changed;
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
        #endregion
    }
}
