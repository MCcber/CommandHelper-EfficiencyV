using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media.Media3D;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Preview;
using CBHK.Utility;
using CBHK.Utility.Data;
using HelixToolkit.Maths;
using HelixToolkit.Wpf.SharpDX;
using DxGroupModel = HelixToolkit.Wpf.SharpDX.GroupModel3D;
using DxHitTestResult = HelixToolkit.SharpDX.HitTestResult;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;
using DxMeshModel = HelixToolkit.Wpf.SharpDX.MeshGeometryModel3D;
using DxRay = HelixToolkit.Maths.Ray;

namespace CBHK.CustomControl.ThreeD
{
    /// <summary>
    /// 盔甲架模型视口：在通用 <see cref="PreviewViewport"/> 上增加部位选择高亮、三色旋转环与姿态双向回写。
    /// <para>
    /// 场景是 <see cref="ModelScene"/>（通用装配的盔甲架适配）：<c>Scene</c> 单向下发、<c>Pose</c> 双向回写。
    /// 左键先选中部位：选中后模型外面套上红(X)、绿(Y)、蓝(Z) 三个圆环，
    /// 拖环把当前部位的对应轴角写进 <c>Pose</c>——状态只有一份，控件不留副本。
    /// 拖环通过 <see cref="DragStarted"/> / <see cref="DragDelta"/> / <see cref="DragCompleted"/> 报出去，
    /// 上层在这三处接 <c>Begin</c> / <c>Apply</c> / <c>Commit</c>，"一次拖拽一步"才成立。
    /// 点空白处取消选中并收起圆环。
    /// </para>
    /// </summary>
    public partial class ModelViewport : PreviewViewport
    {
        private readonly Dictionary<Element3D, RotationRingAxis> ringModels = [];
        private RingDrag ringDrag;
        private RotationRingAxis? hoverRing;
        private ArmorStandPart? selected;
        private DxGroupModel ringRoot;

        /// <summary>一次环拖拽的起点快照：起始角、上一帧的平面角、累计转过的弧度。</summary>
        private sealed class RingDrag
        {
            public ArmorStandPart Part;
            public RotationRingAxis Axis;
            public Point3D Center;
            public Vector3D U;
            public Vector3D V;
            public Vector3D Normal;
            public double StartDegrees;
            public double LastAngle;
            public double AccumulatedRadians;
        }

        #region 依赖属性

        /// <summary>六个部位的角度。双向绑定：拖环时由控件写回上层状态。</summary>
        public static readonly DependencyProperty PoseProperty = DependencyProperty.Register(
            nameof(Pose), typeof(PoseState), typeof(ModelViewport),
            new PropertyMetadata(PoseState.Default, OnPoseChanged));

        /// <summary>盔甲架场景（通用装配的派生类型）。</summary>
        public new ModelScene Scene
        {
            get => base.Scene as ModelScene;
            set => base.Scene = value;
        }

        public PoseState Pose
        {
            get => (PoseState)GetValue(PoseProperty);
            set => SetValue(PoseProperty, value);
        }

        #endregion

        /// <summary>点中某个部位。参数是部位本身，选中高亮与三色旋转环已经在控件里做好了。</summary>
        public event Action<ArmorStandPart> PartSelected;

        /// <summary>拖环按下。上层在这里压一份起点快照。</summary>
        public event Action DragStarted;

        /// <summary>拖环中的新角度（绝对值，不是增量）。上层据此更新状态，但不要入栈。</summary>
        public event Action<ArmorStandPart, EulerAngles> DragDelta;

        /// <summary>拖环抬起或被系统打断。上层在这里提交事务。</summary>
        public event Action DragCompleted;

        public ArmorStandPart? SelectedPart => selected;

        public void Select(ArmorStandPart? part)
        {
            selected = part;

            // 高亮交给场景统一管：隐藏的层（没勾 ShowArms 的双臂、NoBasePlate 的底盘、Invisible 的整架）不会被这里重新点亮。
            Scene?.Highlight(part, HighlightMaterial);

            RebuildRings();
            PreviewLog.Write("[环] 选中=" + (part?.ToString() ?? "无") + " 环数=" + ringModels.Count);
            if (part is not null)
            {
                PartSelected?.Invoke(part.Value);
            }
        }

        private static readonly DxMaterial HighlightMaterial =
            SharpDxPreviewFactory.CreateUnlitSolidMaterial(new Color4(1f, 0.65f, 0.2f, 1f));

        private static readonly DxMaterial[,] RingMaterials = CreateRingMaterials();

        private static DxMaterial[,] CreateRingMaterials()
        {
            DxMaterial[,] materials = new DxMaterial[3, 2];
            for (int axisIndex = 0; axisIndex < 3; axisIndex++)
            {
                RotationRingAxis axis = (RotationRingAxis)axisIndex;
                for (int activeIndex = 0; activeIndex < 2; activeIndex++)
                {
                    bool active = activeIndex == 1;
                    System.Windows.Media.Color color = RotationRingGizmo.ColorFor(axis, active);
                    byte alpha = RotationRingGizmo.AlphaOf(RotationRingGizmo.OpacityFor(active));
                    materials[axisIndex, activeIndex] = SharpDxPreviewFactory.CreateUnlitSolidMaterial(
                        new Color4(color.R / 255f, color.G / 255f, color.B / 255f, alpha / 255f));
                }
            }
            return materials;
        }

        private static DxMaterial RingMaterial(RotationRingAxis axis, bool active)
        {
            return RingMaterials[(int)axis, active ? 1 : 0];
        }

        /// <summary>鼠标指到哪个环（或正拖哪个环），哪个环用回原色并变 80% 透明度；其余保持淡一半的颜色和 30%。</summary>
        private RotationRingAxis? ActiveRing => ringDrag?.Axis ?? hoverRing;

        private void SetHoverRing(RotationRingAxis? axis)
        {
            if (hoverRing == axis)
            {
                return;
            }
            hoverRing = axis;
            ApplyRingOpacity();
        }

        private void ApplyRingOpacity()
        {
            if (ringModels.Count == 0)
            {
                return;
            }

            RotationRingAxis? active = ActiveRing;
            foreach (KeyValuePair<Element3D, RotationRingAxis> pair in ringModels)
            {
                DxMaterial material = RingMaterial(pair.Value, pair.Value == active);
                if (pair.Key is DxMeshModel model)
                {
                    model.Material = material;
                    model.IsTransparent = true;
                }
            }
            PreviewLog.Write("[环] 透明度 高亮轴=" + (active?.ToString() ?? "无")
                + " 默认=" + RotationRingGizmo.DefaultOpacity.ToString("P0", CultureInfo.InvariantCulture)
                + " 高亮=" + RotationRingGizmo.ActiveOpacity.ToString("P0", CultureInfo.InvariantCulture));
        }

        private void UpdateHover(Point position)
        {
            if (selected is null)
            {
                SetHoverRing(null);
                return;
            }
            SetHoverRing(HitRing(position));
        }

        private void RebuildRings()
        {
            RemoveRings();
            if (Scene is null || selected is null)
            {
                return;
            }

            Rect3D bounds = Scene.Bounds;
            Point3D center = RotationRingGizmo.Center(bounds);
            double radius = RotationRingGizmo.Radius(bounds);
            double tubeRadius = RotationRingGizmo.TubeRadius(radius);

            ringRoot = new DxGroupModel();
            int pointCount = 0;
            foreach (RotationRingAxis axis in RotationRingGizmo.Axes)
            {
                MeshGeometry3D mesh = RotationRingGizmo.BuildTorus(center, axis, radius, tubeRadius);
                pointCount += mesh.Positions.Count;
                DxMaterial material = RingMaterial(axis, axis == ActiveRing);
                DxMeshModel model = new()
                {
                    Geometry = SharpDxPreviewFactory.ToSharpDx(mesh),
                    Material = material,
                    CullMode = SharpDX.Direct3D11.CullMode.None,
                    IsTransparent = true,
                };
                ringModels[model] = axis;
                ringRoot.Children.Add(model);
            }
            ViewHost.Items.Add(ringRoot);
            PreviewLog.Write("[环] 重建 部位=" + selected + " 中心=" + PreviewLog.Point(center)
                + " 半径=" + PreviewLog.Number(radius) + " 管半径=" + PreviewLog.Number(tubeRadius)
                + " 环数=" + ringModels.Count + " 顶点=" + pointCount);
        }

        private void RemoveRings()
        {
            if (ringRoot is not null)
            {
                ViewHost.Items.Remove(ringRoot);
                ringRoot = null;
            }
            ringModels.Clear();
            hoverRing = null;
        }

        private static void OnPoseChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ModelViewport)d).ApplyPose(e.NewValue as PoseState ?? PoseState.Default);
        }

        private void ApplyPose(PoseState value) => Scene?.ApplyPose(value);

        protected override void OnSceneChanging()
        {
            EndDrag();
            SetHoverRing(null);
            selected = null;
            ringDrag = null;
            RemoveRings();
            base.OnSceneChanging();
        }

        protected override void OnSceneAttached()
        {
            ApplyPose(Pose ?? PoseState.Default);
            base.OnSceneAttached();
        }

        /// <summary>场景换了尺寸（Small 缩放开关）：旋转环的中心与半径跟着包围盒重算；相机不动。</summary>
        protected override void OnAttachedSceneLayoutChanged()
        {
            if (selected is not null)
            {
                RebuildRings();
            }
            base.OnAttachedSceneLayoutChanged();
        }

        protected override bool IsExternalDragActive => ringDrag is not null;

        protected override bool OnViewportLeftButtonDown(Point position)
        {
            FindHit(position, out RotationRingAxis? ring, out PartVisual hit);
            if (ring is not null && selected is not null)
            {
                BeginRingDrag(selected.Value, ring.Value, position);
                return ringDrag is not null;
            }
            if (hit is null)
            {
                // 点空白处只取消选中并收起圆环，不拦截事件，让视口自己的点击/聚焦处理继续。
                Select(null);
                return false;
            }

            Select(hit.Part);
            return true;
        }

        protected override void OnViewportPointerMove(Point position, bool leftButtonPressed)
        {
            if (ringDrag is null)
            {
                UpdateHover(position);
                return;
            }
            if (!leftButtonPressed)
            {
                EndDrag();
                return;
            }

            if (!TryPlanePoint(position, ringDrag.Center, ringDrag.Normal, out Point3D onPlane))
            {
                return;
            }

            double angle = RotationRingGizmo.AngleRadians(onPlane, ringDrag.Center, ringDrag.U, ringDrag.V);
            ringDrag.AccumulatedRadians += ArmorStandPoseTransform.RotationSign(ringDrag.Axis) * RotationRingGizmo.FrameDeltaRadians(ringDrag.LastAngle, angle);
            ringDrag.LastAngle = angle;

            double degrees = RotationRingGizmo.DraggedDegrees(ringDrag.StartDegrees, ringDrag.AccumulatedRadians);
            PoseState pose = Pose ?? PoseState.Default;
            EulerAngles angles = RotationRingGizmo.With(pose[ringDrag.Part], ringDrag.Axis, degrees);
            Pose = pose.With(ringDrag.Part, angles);
            ApplyPose(Pose);
            PreviewLog.Write("[环] 拖拽 部位=" + ringDrag.Part + " 轴=" + ringDrag.Axis
                + " 角度=" + PreviewLog.Number(degrees) + "° 累计=" + PreviewLog.Number(ringDrag.AccumulatedRadians) + " rad");
            DragDelta?.Invoke(ringDrag.Part, angles);
        }

        protected override void OnViewportLeftButtonUp() => EndDrag();

        protected override void OnViewportPointerLeave() => SetHoverRing(null);

        protected override void OnViewportLostCapture()
        {
            EndDrag();
            base.OnViewportLostCapture();
        }

        private void BeginRingDrag(ArmorStandPart part, RotationRingAxis axis, Point position)
        {
            StopCameraTurn();

            Rect3D bounds = Scene is null ? Rect3D.Empty : Scene.Bounds;
            Point3D center = RotationRingGizmo.Center(bounds);
            (Vector3D u, Vector3D v, Vector3D normal) = RotationRingGizmo.Basis(axis);
            if (!TryPlanePoint(position, center, normal, out Point3D onPlane))
            {
                return;
            }

            // NBT 的正角在网格局部空间里对 X、Y 是左手方向（与 Java 同号）：拖拽累计量按轴符号折算，
            // 写进 NBT 的角度才会让模型继续跟着鼠标转。
            RingDrag drag = new RingDrag
            {
                Part = part,
                Axis = axis,
                Center = center,
                U = u,
                V = v,
                Normal = normal,
                StartDegrees = RotationRingGizmo.ValueOf((Pose ?? PoseState.Default)[part], axis),
                LastAngle = RotationRingGizmo.AngleRadians(onPlane, center, u, v),
            };

            // 拖环时不能同时让相机绕着转，否则模型会在手底下飞走。
            ViewHost.IsRotationEnabled = false;
            // 先拿鼠标捕获再登记拖拽：CaptureMouse 会同步触发一次鼠标移动（WPF 重新判定鼠标下的元素），
            // 若此时 ringDrag 已经生效，那次移动会按“左键没按着”把刚开的拖拽直接结束掉。
            ViewHost.CaptureMouse();
            ringDrag = drag;
            ApplyRingOpacity();
            PreviewLog.Write("[环] 拖拽开始 部位=" + part + " 轴=" + axis
                + " 起始角=" + PreviewLog.Number(ringDrag.StartDegrees) + "° 落点=" + PreviewLog.Point(onPlane));
            DragStarted?.Invoke();
        }

        private bool TryPlanePoint(Point position, Point3D center, Vector3D normal, out Point3D hit)
        {
            DxRay ray = ViewportExtensions.UnProject(ViewHost, position);
            Point3D origin = new(ray.Position.X, ray.Position.Y, ray.Position.Z);
            Vector3D direction = new(ray.Direction.X, ray.Direction.Y, ray.Direction.Z);
            return RotationRingGizmo.LinePlaneIntersection(origin, direction, center, normal, out hit);
        }

        private void EndDrag()
        {
            if (ringDrag is null)
            {
                return;
            }

            PreviewLog.Write("[环] 拖拽结束 部位=" + ringDrag.Part + " 轴=" + ringDrag.Axis
                + " 起始角=" + PreviewLog.Number(ringDrag.StartDegrees) + "° 累计=" + PreviewLog.Number(ringDrag.AccumulatedRadians) + " rad");
            ringDrag = null;
            if (ViewHost.IsMouseCaptured)
            {
                ViewHost.ReleaseMouseCapture();
            }
            ApplyRingOpacity();
            DragCompleted?.Invoke();
        }

        /// <summary>命中测试先看有没有点到旋转环；点中返回它对应的轴。</summary>
        private RotationRingAxis? HitRing(Point position)
        {
            FindHit(position, out RotationRingAxis? ring, out _);
            return ring;
        }

        /// <summary>一次遍历同时收集首个环命中与首个部位命中；环优先于部位由调用方判断。</summary>
        private void FindHit(Point position, out RotationRingAxis? ring, out PartVisual part)
        {
            ring = null;
            part = null;
            if (ringModels.Count == 0 && Scene is null)
            {
                return;
            }
            foreach (DxHitTestResult hit in ViewportExtensions.FindHits(ViewHost, position))
            {
                if (hit.ModelHit is not Element3D model)
                {
                    continue;
                }
                if (ring is null && ringModels.TryGetValue(model, out RotationRingAxis axis))
                {
                    ring = axis;
                }
                if (part is null && Scene is not null)
                {
                    part = Scene.Locate(model);
                }
                if (ring is not null && (part is not null || Scene is null))
                {
                    break;
                }
            }
        }
    }
}
