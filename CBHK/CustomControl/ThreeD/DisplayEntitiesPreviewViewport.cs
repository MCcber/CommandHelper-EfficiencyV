using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.Preview;
using CBHK.Utility.Data;
using CBHK.Utility.Data.DisplayEntities;
using HelixToolkit.Wpf.SharpDX;
using DxElement3D = HelixToolkit.Wpf.SharpDX.Element3D;
using DxHitTestResult = HelixToolkit.SharpDX.HitTestResult;
using DxRay = HelixToolkit.Maths.Ray;

namespace CBHK.CustomControl.ThreeD;

/// <summary>
/// 展示实体编辑视口：在通用 <see cref="PreviewViewport"/> 的 geo 解析模型上方叠一层屏幕空间手柄。
/// <para>
/// 左键点模型选中对应节点，点手柄拖动当前模式的变换（平移/轴心/旋转/缩放/切变）；
/// 手柄在屏幕空间绘制、按像素距离命中，拖拽把世界拖动量换算回节点的结构化变换并实时改预览，
/// 一次拖拽由上层包成一步撤销事务。
/// </para>
/// </summary>
public partial class DisplayEntitiesPreviewViewport : PreviewViewport
{
    private enum HandleKind
    {
        MoveAxis,
        MoveCenter,
        RotateRing,
        ScaleAxis,
        ScaleCenter,
        Shear,
        Pivot,
    }

    private sealed class HandleHit
    {
        public HandleKind Kind;
        public int Axis;
        public int AxisB;
        public Point Center;
        public List<Point> Path;

        public double DistanceTo(Point p)
        {
            if (Path is null || Path.Count == 0)
            {
                return (p - Center).Length;
            }
            if (Path.Count == 1)
            {
                return (p - Path[0]).Length;
            }
            double best = double.PositiveInfinity;
            for (int i = 0; i + 1 < Path.Count; i++)
            {
                best = Math.Min(best, DistanceToSegment(p, Path[i], Path[i + 1]));
            }
            if (Path.Count > 2)
            {
                best = Math.Min(best, DistanceToSegment(p, Path[Path.Count - 1], Path[0]));
            }
            return best;
        }
    }

    private sealed class DragState
    {
        public string NodeId;
        public DisplayEntitiesGizmoMode Mode;
        public HandleKind Kind;
        public int Axis;
        public int AxisB;
        public DisplayEntitiesTransform StartTransform;
        public DisplayEntitiesTransform CurrentTransform;
        public Matrix3D StartLocalMatrix;
        public Matrix3D ParentInverseLinear;
        public Matrix3D WorldMatrix;
        public Matrix3D WorldInverseLinear;
        public Matrix3D WorldRotationMatrix;
        public Vector3D StartPivot;
        public Vector3D CurrentPivot;
        public Point3D PivotWorld;
        public Point3D PlanePoint;
        public Vector3D AxisWorld;
        public Vector3D RingU;
        public Vector3D RingV;
        public double PixelsPerWorldUnit;
        public double HandlePixels = 80;
        public Point StartScreen;
        public Vector3D ScreenDirection;
        public double LastAngle;
        public double AccumulatedRadians;
    }

    private const double HandlePixels = 80;
    private const double HitTolerance = 11;
    private const double SnapTranslation = 1.0 / 16.0;
    private const double SnapRotationDegrees = 15;
    private const double SnapScale = 0.25;
    private const double SnapShear = 0.05;

    private readonly List<HandleHit> hits = [];
    private DragState drag;

    public DisplayEntitiesPreviewViewport()
    {
        // 与盔甲架视口一致：默认 4× MSAA 抗锯齿；平滑光照由 PreviewViewport.ApplyLighting 的
        // ModelLighting.ApplyForModel（自然光六向底光）承担，编辑页 XAML 已开启 NaturalLightEnabled。
        ViewHost.MSAA = HelixToolkit.SharpDX.MSAALevel.Four;
        ViewHost.FXAALevel = HelixToolkit.SharpDX.FXAALevel.None;
        Loaded += (_, _) => RefreshOverlay();
        Unloaded += (_, _) => CompleteDrag(false);
        ViewHost.SizeChanged += (_, _) => RefreshOverlay();
        ViewHost.PreviewKeyDown += OnDisplayPreviewKeyDown;
        if (ViewportCamera is not null)
        {
            ViewportCamera.Changed += (_, _) => RefreshOverlay();
        }
    }

    public static readonly DependencyProperty SelectedNodeIdProperty = DependencyProperty.Register(
        nameof(SelectedNodeId), typeof(string), typeof(DisplayEntitiesPreviewViewport),
        new PropertyMetadata(string.Empty, (d, _) => ((DisplayEntitiesPreviewViewport)d).RefreshOverlay()));

    public string SelectedNodeId
    {
        get => (string)GetValue(SelectedNodeIdProperty);
        set => SetValue(SelectedNodeIdProperty, value ?? string.Empty);
    }

    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
        nameof(Mode), typeof(DisplayEntitiesGizmoMode), typeof(DisplayEntitiesPreviewViewport),
        new PropertyMetadata(DisplayEntitiesGizmoMode.Select, OnModeChanged));

    public DisplayEntitiesGizmoMode Mode
    {
        get => (DisplayEntitiesGizmoMode)GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    public static readonly DependencyProperty SnapEnabledProperty = DependencyProperty.Register(
        nameof(SnapEnabled), typeof(bool), typeof(DisplayEntitiesPreviewViewport),
        new PropertyMetadata(true));

    public bool SnapEnabled
    {
        get => (bool)GetValue(SnapEnabledProperty);
        set => SetValue(SnapEnabledProperty, value);
    }

    /// <summary>场景里被点中的节点 id；点空白处报 null。</summary>
    public event Action<string> NodeSelected;

    /// <summary>拖拽开始：节点 id 与当前模式，上层在这里开启撤销事务。</summary>
    public event Action<string, DisplayEntitiesGizmoMode> DragStarted;

    /// <summary>拖拽中节点变换（平移/旋转/缩放/切变）。</summary>
    public event Action<string, DisplayEntitiesTransform> TransformChanged;

    /// <summary>拖拽中节点轴心（轴心模式）。</summary>
    public event Action<string, Vector3D> PivotChanged;

    /// <summary>拖拽提交：上层在这里提交撤销事务。</summary>
    public event Action<string> DragCompleted;

    /// <summary>拖拽取消（Esc/丢捕获）：上层在这里回滚撤销事务。</summary>
    public event Action<string> DragCancelled;

    public new DisplayEntitiesPreviewScene Scene
    {
        get => base.Scene as DisplayEntitiesPreviewScene;
        set => base.Scene = value;
    }

    protected override bool IsExternalDragActive => drag is not null;

    protected override void OnSceneChanging()
    {
        CompleteDrag(false);
        base.OnSceneChanging();
    }

    protected override void OnSceneAttached()
    {
        base.OnSceneAttached();
        RefreshOverlay();
    }

    protected override void OnAttachedSceneLayoutChanged()
    {
        base.OnAttachedSceneLayoutChanged();
        RefreshOverlay();
    }

    protected override bool OnViewportLeftButtonDown(Point position)
    {
        HandleHit hit = FindHandle(position);
        if (hit is not null && !string.IsNullOrEmpty(SelectedNodeId))
        {
            BeginDrag(hit, position);
            return true;
        }

        DisplayEntitiesPreviewScene scene = Scene;
        if (scene is null)
        {
            return false;
        }
        foreach (DxHitTestResult result in ViewportExtensions.FindHits(ViewHost, position))
        {
            if (result.ModelHit is DxElement3D element)
            {
                string id = scene.LocateNode(element);
                if (!string.IsNullOrEmpty(id))
                {
                    NodeSelected?.Invoke(id);
                    return true;
                }
            }
        }
        NodeSelected?.Invoke(null);
        return false;
    }

    protected override void OnViewportPointerMove(Point position, bool leftButtonPressed)
    {
        if (drag is null)
        {
            return;
        }
        if (!leftButtonPressed)
        {
            CompleteDrag(true);
            return;
        }
        UpdateDrag(position);
    }

    protected override void OnViewportLeftButtonUp()
    {
        if (drag is not null)
        {
            CompleteDrag(true);
        }
    }

    protected override void OnViewportLostCapture()
    {
        if (drag is not null)
        {
            CompleteDrag(false);
        }
        base.OnViewportLostCapture();
    }

    protected override void OnViewportPointerLeave()
    {
        if (drag is null)
        {
            return;
        }
        // 拖拽中鼠标离开视口仍由捕获继续送事件，不主动结束。
    }

    private static void OnModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        DisplayEntitiesPreviewViewport viewport = (DisplayEntitiesPreviewViewport)d;
        if (viewport.drag is not null)
        {
            viewport.CompleteDrag(false);
        }
        viewport.RefreshOverlay();
    }

    private void OnDisplayPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && drag is not null)
        {
            CompleteDrag(false);
            e.Handled = true;
        }
    }

    #region 拖拽计算

    private void BeginDrag(HandleHit hit, Point position)
    {
        DisplayEntitiesPreviewScene scene = Scene;
        string id = SelectedNodeId;
        if (scene is null || string.IsNullOrEmpty(id) || drag is not null)
        {
            return;
        }
        DisplayEntitiesNodeSnapshot snapshot = scene.GetNodeSnapshot(id);
        if (snapshot is null)
        {
            return;
        }
        DisplayEntitiesTransform start = snapshot.Transform ?? DisplayEntitiesTransform.Identity;
        Matrix3D world = scene.GetNodeWorldMatrix(id);
        Matrix3D parentWorld = scene.GetParentWorldMatrix(id);
        Vector3D pivot = snapshot.Pivot;
        Point3D pivotWorld = world.Transform(new Point3D(pivot.X, pivot.Y, pivot.Z));
        Matrix3D worldRot = WorldRotation(world);
        Vector3D axisWorld = Normalize(AxisWorld(worldRot, hit.Axis));
        Point3D axisEndWorld = pivotWorld + axisWorld;
        double pixelsPerUnit = 20;
        if (TryProject(axisEndWorld, out Point axisEndScreen) && TryProject(pivotWorld, out Point pivotScreen))
        {
            double projected = (axisEndScreen - pivotScreen).Length;
            if (projected > 0.05)
            {
                pixelsPerUnit = projected;
            }
        }
        Point p0 = ProjectOrOrigin(pivotWorld);
        ProjectedAxisEnd(pivotWorld, axisWorld, out Point axisScreen, out double screenPixelsPerUnit);
        Vector3D screenDirection = NormalizeScreen(new Vector3D(axisScreen.X - p0.X, axisScreen.Y - p0.Y, 0), new Vector3D(1, 0, 0));

        DragState state = new()
        {
            NodeId = id,
            Mode = Mode,
            Kind = hit.Kind,
            Axis = hit.Axis,
            AxisB = hit.AxisB,
            StartTransform = start,
            CurrentTransform = start,
            StartLocalMatrix = start.Compose(),
            ParentInverseLinear = TryInvertLinear(parentWorld, out Matrix3D parentInv) ? parentInv : Matrix3D.Identity,
            WorldMatrix = world,
            WorldInverseLinear = TryInvertLinear(world, out Matrix3D worldInv) ? worldInv : Matrix3D.Identity,
            WorldRotationMatrix = worldRot,
            StartPivot = pivot,
            CurrentPivot = pivot,
            PivotWorld = pivotWorld,
            PlanePoint = pivotWorld,
            AxisWorld = axisWorld,
            PixelsPerWorldUnit = screenPixelsPerUnit > 0.05 ? screenPixelsPerUnit : pixelsPerUnit,
            StartScreen = position,
            ScreenDirection = screenDirection,
        };
        GetRingBasis(worldRot, hit.Axis, out Vector3D ringU, out Vector3D ringV);
        state.RingU = ringU;
        state.RingV = ringV;
        if (TryScreenToPlane(position, pivotWorld, CameraForward, out Point3D initialPlane))
        {
            state.PlanePoint = initialPlane;
        }
        if (Mode == DisplayEntitiesGizmoMode.Rotate && TryScreenToPlane(position, pivotWorld, axisWorld, out Point3D ringHit))
        {
            state.LastAngle = RotationRingGizmo.AngleRadians(ringHit, pivotWorld, ringU, ringV);
        }
        else
        {
            state.LastAngle = 0;
        }

        ViewHost.IsRotationEnabled = false;
        ViewHost.CaptureMouse();
        drag = state;
        RefreshOverlay();
        DragStarted?.Invoke(id, Mode);
    }

    private void UpdateDrag(Point position)
    {
        DragState state = drag;
        if (state is null)
        {
            return;
        }
        if (state.Mode == DisplayEntitiesGizmoMode.Move)
        {
            DisplayEntitiesTransform next = ComputeMove(state, position);
            state.CurrentTransform = next;
            Scene?.UpdateNodeTransform(state.NodeId, next);
            TransformChanged?.Invoke(state.NodeId, next);
        }
        else if (state.Mode == DisplayEntitiesGizmoMode.Rotate)
        {
            DisplayEntitiesTransform next = ComputeRotate(state, position);
            if (next is not null)
            {
                state.CurrentTransform = next;
                Scene?.UpdateNodeTransform(state.NodeId, next);
                TransformChanged?.Invoke(state.NodeId, next);
            }
        }
        else if (state.Mode == DisplayEntitiesGizmoMode.Scale)
        {
            DisplayEntitiesTransform next = ComputeScale(state, position);
            state.CurrentTransform = next;
            Scene?.UpdateNodeTransform(state.NodeId, next);
            TransformChanged?.Invoke(state.NodeId, next);
        }
        else if (state.Mode == DisplayEntitiesGizmoMode.Shear)
        {
            DisplayEntitiesTransform next = ComputeShear(state, position);
            if (next is not null)
            {
                state.CurrentTransform = next;
                Scene?.UpdateNodeTransform(state.NodeId, next);
                TransformChanged?.Invoke(state.NodeId, next);
            }
        }
        else if (state.Mode == DisplayEntitiesGizmoMode.Pivot)
        {
            Vector3D nextPivot = ComputePivot(state, position);
            state.CurrentPivot = nextPivot;
            Point3D nextWorld = state.WorldMatrix.Transform(new Point3D(nextPivot.X, nextPivot.Y, nextPivot.Z));
            state.PivotWorld = nextWorld;
            PivotChanged?.Invoke(state.NodeId, nextPivot);
        }
        RefreshOverlay();
    }

    private DisplayEntitiesTransform ComputeMove(DragState state, Point position)
    {
        if (state.Kind == HandleKind.MoveAxis)
        {
            double along = Vector3D.DotProduct(ScreenDelta(position, state.StartScreen), state.ScreenDirection);
            double units = along / state.PixelsPerWorldUnit;
            if (SnapEnabled)
            {
                units = Math.Round(units / SnapTranslation) * SnapTranslation;
            }
            Vector3D axisParent = state.ParentInverseLinear.Transform(state.AxisWorld);
            Vector3D translation = state.StartTransform.Translation + axisParent * units;
            return state.StartTransform with { Translation = translation };
        }
        if (TryScreenToPlane(position, state.PlanePoint, CameraForward, out Point3D planeHit))
        {
            Vector3D deltaWorld = planeHit - state.PlanePoint;
            if (SnapEnabled)
            {
                deltaWorld = new Vector3D(
                    Math.Round(deltaWorld.X / SnapTranslation) * SnapTranslation,
                    Math.Round(deltaWorld.Y / SnapTranslation) * SnapTranslation,
                    Math.Round(deltaWorld.Z / SnapTranslation) * SnapTranslation);
            }
            Vector3D deltaParent = state.ParentInverseLinear.Transform(deltaWorld);
            Vector3D translation = state.StartTransform.Translation + deltaParent;
            return state.StartTransform with { Translation = translation };
        }
        return state.CurrentTransform;
    }

    private DisplayEntitiesTransform ComputeRotate(DragState state, Point position)
    {
        if (!TryScreenToPlane(position, state.PivotWorld, state.AxisWorld, out Point3D ringHit))
        {
            return state.CurrentTransform;
        }
        double angle = RotationRingGizmo.AngleRadians(ringHit, state.PivotWorld, state.RingU, state.RingV);
        double delta = RotationRingGizmo.FrameDeltaRadians(state.LastAngle, angle);
        state.LastAngle = angle;
        state.AccumulatedRadians += delta;
        double degrees = state.AccumulatedRadians * 180.0 / Math.PI;
        if (SnapEnabled)
        {
            degrees = Math.Round(degrees / SnapRotationDegrees) * SnapRotationDegrees;
        }
        if (Math.Abs(degrees) < 1e-6)
        {
            return state.StartTransform;
        }
        Vector3D localAxis = LocalAxis(state.Axis);
        Quaternion deltaRotation = new(localAxis, degrees);
        if (!DisplayEntitiesTransform.TryNormalize(state.StartTransform.RightRotation * deltaRotation, out Quaternion rightRotation))
        {
            return state.CurrentTransform;
        }
        DisplayEntitiesTransform rotated = state.StartTransform with { RightRotation = rightRotation };
        Point3D pivotPoint = new(state.StartPivot.X, state.StartPivot.Y, state.StartPivot.Z);
        Point3D before = state.StartTransform.Compose().Transform(pivotPoint);
        Point3D after = rotated.Compose().Transform(pivotPoint);
        Vector3D adjust = before - after;
        DisplayEntitiesTransform result = rotated with { Translation = rotated.Translation + adjust };
        if (!DisplayEntitiesTransform.IsFinite(result.Translation.X) || !DisplayEntitiesTransform.IsFinite(result.Translation.Y)
            || !DisplayEntitiesTransform.IsFinite(result.Translation.Z))
        {
            return state.CurrentTransform;
        }
        return result;
    }

    private DisplayEntitiesTransform ComputeScale(DragState state, Point position)
    {
        Vector3D startScale = state.StartTransform.Scale;
        Vector3D targetScale = startScale;
        if (state.Kind == HandleKind.ScaleCenter)
        {
            double dx = position.X - state.StartScreen.X;
            double factor = 1.0 + dx / state.HandlePixels;
            targetScale = new Vector3D(startScale.X * factor, startScale.Y * factor, startScale.Z * factor);
            if (SnapEnabled)
            {
                targetScale = new Vector3D(
                    Math.Round(targetScale.X / SnapScale) * SnapScale,
                    Math.Round(targetScale.Y / SnapScale) * SnapScale,
                    Math.Round(targetScale.Z / SnapScale) * SnapScale);
            }
        }
        else
        {
            double along = Vector3D.DotProduct(ScreenDelta(position, state.StartScreen), state.ScreenDirection);
            double factor = 1.0 + along / state.HandlePixels;
            double current = Component(startScale, state.Axis) * factor;
            if (SnapEnabled)
            {
                current = Math.Round(current / SnapScale) * SnapScale;
            }
            targetScale = WithComponent(startScale, state.Axis, current);
        }
        return ScaleAroundPivot(state.StartTransform, state.StartPivot, targetScale);
    }

    private DisplayEntitiesTransform ComputeShear(DragState state, Point position)
    {
        double along = Vector3D.DotProduct(ScreenDelta(position, state.StartScreen), state.ScreenDirection);
        double coefficient = along / state.HandlePixels * 0.8;
        if (SnapEnabled)
        {
            coefficient = Math.Round(coefficient / SnapShear) * SnapShear;
        }
        if (Math.Abs(coefficient) < 1e-9)
        {
            return state.StartTransform;
        }
        Matrix3D shear = ShearingMatrix(state.Axis, state.AxisB, coefficient);
        Matrix3D candidate = LocalAroundPivot(state.StartPivot, shear, state.StartLocalMatrix);
        return SafeFromMatrix(candidate, state.CurrentTransform);
    }

    private Vector3D ComputePivot(DragState state, Point position)
    {
        if (!TryScreenToPlane(position, state.PlanePoint, CameraForward, out Point3D planeHit))
        {
            return state.CurrentPivot;
        }
        Vector3D deltaWorld = planeHit - state.PlanePoint;
        if (SnapEnabled)
        {
            deltaWorld = new Vector3D(
                Math.Round(deltaWorld.X / SnapTranslation) * SnapTranslation,
                Math.Round(deltaWorld.Y / SnapTranslation) * SnapTranslation,
                Math.Round(deltaWorld.Z / SnapTranslation) * SnapTranslation);
        }
        Vector3D deltaLocal = state.WorldInverseLinear.Transform(deltaWorld);
        return state.StartPivot + deltaLocal;
    }

    private void CompleteDrag(bool commit)
    {
        DragState state = drag;
        if (state is null)
        {
            return;
        }
        drag = null;
        ViewHost.IsRotationEnabled = true;
        if (ViewHost.IsMouseCaptured)
        {
            ViewHost.ReleaseMouseCapture();
        }
        if (commit)
        {
            DragCompleted?.Invoke(state.NodeId);
        }
        else
        {
            if (state.Mode != DisplayEntitiesGizmoMode.Pivot && state.Mode != DisplayEntitiesGizmoMode.Select)
            {
                Scene?.UpdateNodeTransform(state.NodeId, state.StartTransform);
            }
            DragCancelled?.Invoke(state.NodeId);
        }
        RefreshOverlay();
    }

    #endregion

    #region 手柄绘制

    private void RefreshOverlay()
    {
        Canvas overlay = GizmoOverlay;
        if (overlay is null)
        {
            return;
        }
        overlay.Children.Clear();
        hits.Clear();
        DisplayEntitiesPreviewScene scene = Scene;
        string id = SelectedNodeId;
        if (scene is null || string.IsNullOrEmpty(id) || Mode == DisplayEntitiesGizmoMode.Select)
        {
            return;
        }
        DisplayEntitiesNodeSnapshot snapshot = scene.GetNodeSnapshot(id);
        if (snapshot is null)
        {
            return;
        }
        bool draggingSelected = drag is not null && string.Equals(drag.NodeId, id, StringComparison.Ordinal);
        Vector3D pivotLocal = draggingSelected ? drag.CurrentPivot : snapshot.Pivot;
        Matrix3D world = scene.GetNodeWorldMatrix(id);
        Matrix3D displayWorld = draggingSelected && drag.Mode != DisplayEntitiesGizmoMode.Move
            ? drag.WorldMatrix
            : world;
        Point3D pivotWorld = displayWorld.Transform(new Point3D(pivotLocal.X, pivotLocal.Y, pivotLocal.Z));
        if (!TryProject(pivotWorld, out Point p0))
        {
            return;
        }
        Matrix3D worldRot = draggingSelected ? drag.WorldRotationMatrix : WorldRotation(displayWorld);
        Point[] axisEnds = new Point[3];
        bool[] axisVisible = new bool[3];
        for (int axis = 0; axis < 3; axis++)
        {
            Vector3D a = Normalize(AxisWorld(worldRot, axis));
            if (TryProject(pivotWorld + a, out Point projected) && (projected - p0).Length > 2)
            {
                axisVisible[axis] = true;
                axisEnds[axis] = ProjectedAxisEnd(pivotWorld, a, out _, out _);
            }
            else
            {
                axisEnds[axis] = p0;
            }
        }

        switch (Mode)
        {
            case DisplayEntitiesGizmoMode.Move:
                DrawMoveHandles(p0, axisEnds, axisVisible);
                break;
            case DisplayEntitiesGizmoMode.Rotate:
                DrawRotateHandles(pivotWorld, worldRot, p0);
                break;
            case DisplayEntitiesGizmoMode.Scale:
                DrawScaleHandles(p0, axisEnds, axisVisible);
                break;
            case DisplayEntitiesGizmoMode.Shear:
                DrawShearHandles(p0, axisEnds, axisVisible);
                break;
            case DisplayEntitiesGizmoMode.Pivot:
                DrawPivotHandle(p0);
                break;
        }
    }

    private void DrawMoveHandles(Point p0, Point[] axisEnds, bool[] axisVisible)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            if (!axisVisible[axis])
            {
                continue;
            }
            Brush brush = BrushOf(RotationRingGizmo.ColorOf((RotationRingAxis)axis));
            AddLine(p0, axisEnds[axis], brush, 2.5);
            DrawArrowHead(p0, axisEnds[axis], brush);
            hits.Add(new HandleHit
            {
                Kind = HandleKind.MoveAxis,
                Axis = axis,
                Center = axisEnds[axis],
                Path = [p0, axisEnds[axis]],
            });
        }
        AddCircle(p0, 7, Brushes.White, BrushOf(Color.FromArgb(220, 255, 255, 255)), 1);
        hits.Add(new HandleHit { Kind = HandleKind.MoveCenter, Center = p0 });
    }

    private void DrawRotateHandles(Point3D pivotWorld, Matrix3D worldRot, Point p0)
    {
        double pixelsPerWanted = 70;
        for (int axis = 0; axis < 3; axis++)
        {
            GetRingBasis(worldRot, axis, out Vector3D u, out Vector3D v);
            double px = AveragePixelsPerUnit(pivotWorld, u, v);
            double radiusWorld = Math.Clamp(pixelsPerWanted / Math.Max(px, 0.02), 0.15, 200);
            List<Point> path = [];
            bool valid = true;
            const int segments = 48;
            for (int i = 0; i < segments; i++)
            {
                double theta = 2 * Math.PI * i / segments;
                Point3D worldPoint = pivotWorld + radiusWorld * (Math.Cos(theta) * u + Math.Sin(theta) * v);
                if (!TryProject(worldPoint, out Point screen))
                {
                    valid = false;
                    break;
                }
                path.Add(screen);
            }
            if (!valid || path.Count < 3)
            {
                continue;
            }
            Brush brush = BrushOf(RotationRingGizmo.ColorOf((RotationRingAxis)axis));
            AddPolyline(path, brush, 2.2, close: true);
            hits.Add(new HandleHit
            {
                Kind = HandleKind.RotateRing,
                Axis = axis,
                Center = p0,
                Path = path,
            });
        }
    }

    private void DrawScaleHandles(Point p0, Point[] axisEnds, bool[] axisVisible)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            if (!axisVisible[axis])
            {
                continue;
            }
            Brush brush = BrushOf(RotationRingGizmo.ColorOf((RotationRingAxis)axis));
            AddLine(p0, axisEnds[axis], brush, 2.2);
            AddSquare(axisEnds[axis], 11, brush, Brushes.White);
            hits.Add(new HandleHit
            {
                Kind = HandleKind.ScaleAxis,
                Axis = axis,
                Center = axisEnds[axis],
                Path = [p0, axisEnds[axis]],
            });
        }
        AddSquare(p0, 11, Brushes.White, BrushOf(Color.FromRgb(0xE0, 0xE0, 0xE0)));
        hits.Add(new HandleHit { Kind = HandleKind.ScaleCenter, Center = p0 });
    }

    private void DrawShearHandles(Point p0, Point[] axisEnds, bool[] axisVisible)
    {
        string[] letters = ["X", "Y", "Z"];
        for (int sheared = 0; sheared < 3; sheared++)
        {
            for (int reference = 0; reference < 3; reference++)
            {
                if (sheared == reference)
                {
                    continue;
                }
                if (!axisVisible[sheared] || !axisVisible[reference])
                {
                    continue;
                }
                Vector directionA = axisEnds[sheared] - p0;
                Vector directionB = axisEnds[reference] - p0;
                Point anchor = new(p0.X + directionA.X * 0.58 + directionB.X * 0.32, p0.Y + directionA.Y * 0.58 + directionB.Y * 0.32);
                Vector3D dragDirection = NormalizeScreen(new Vector3D(directionA.X, directionA.Y, 0), new Vector3D(1, 0, 0));
                Point tip = new(anchor.X + dragDirection.X * 20, anchor.Y + dragDirection.Y * 20);
                Color pairColor = RotationRingGizmo.ColorOf((RotationRingAxis)sheared);
                Brush brush = BrushOf(pairColor);
                AddLine(anchor, tip, brush, 2.0);
                DrawArrowHead(anchor, tip, brush);
                AddSquare(anchor, 8, brush, Brushes.White);
                AddText(new Point(anchor.X + 6, anchor.Y - 14), $"{letters[sheared]}←{letters[reference]}", brush);
                hits.Add(new HandleHit
                {
                    Kind = HandleKind.Shear,
                    Axis = sheared,
                    AxisB = reference,
                    Center = anchor,
                    Path = [anchor, tip],
                });
            }
        }
    }

    private void DrawPivotHandle(Point p0)
    {
        Brush brush = BrushOf(Color.FromRgb(0xF2, 0xB1, 0x3C));
        AddCircle(p0, 11, Brushes.Transparent, brush, 2.2);
        AddLine(new Point(p0.X - 15, p0.Y), new Point(p0.X + 15, p0.Y), brush, 1.8);
        AddLine(new Point(p0.X, p0.Y - 15), new Point(p0.X, p0.Y + 15), brush, 1.8);
        hits.Add(new HandleHit { Kind = HandleKind.Pivot, Center = p0 });
    }

    private HandleHit FindHandle(Point position)
    {
        HandleHit best = null;
        double bestDistance = HitTolerance;
        foreach (HandleHit hit in hits)
        {
            double distance = hit.DistanceTo(position);
            if (distance <= bestDistance)
            {
                bestDistance = distance;
                best = hit;
            }
        }
        return best;
    }

    private void AddLine(Point a, Point b, Brush brush, double thickness)
    {
        Line line = new()
        {
            X1 = a.X,
            Y1 = a.Y,
            X2 = b.X,
            Y2 = b.Y,
            Stroke = brush,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        GizmoOverlay.Children.Add(line);
    }

    private void AddPolyline(IList<Point> points, Brush brush, double thickness, bool close)
    {
        Polyline polyline = new()
        {
            Stroke = brush,
            StrokeThickness = thickness,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        foreach (Point point in points)
        {
            polyline.Points.Add(point);
        }
        if (close && points.Count > 0)
        {
            polyline.Points.Add(points[0]);
        }
        GizmoOverlay.Children.Add(polyline);
    }

    private void AddCircle(Point center, double radius, Brush fill, Brush stroke, double thickness)
    {
        Ellipse ellipse = new()
        {
            Width = radius * 2,
            Height = radius * 2,
            Fill = fill,
            Stroke = stroke,
            StrokeThickness = thickness,
        };
        Canvas.SetLeft(ellipse, center.X - radius);
        Canvas.SetTop(ellipse, center.Y - radius);
        GizmoOverlay.Children.Add(ellipse);
    }

    private void AddSquare(Point center, double size, Brush fill, Brush stroke)
    {
        Rectangle rect = new()
        {
            Width = size,
            Height = size,
            Fill = fill,
            Stroke = stroke,
            StrokeThickness = 1.2,
        };
        Canvas.SetLeft(rect, center.X - size / 2);
        Canvas.SetTop(rect, center.Y - size / 2);
        GizmoOverlay.Children.Add(rect);
    }

    private void AddText(Point position, string text, Brush brush)
    {
        TextBlock label = new()
        {
            Text = text,
            Foreground = brush,
            FontSize = 9,
            FontWeight = FontWeights.SemiBold,
        };
        Canvas.SetLeft(label, position.X);
        Canvas.SetTop(label, position.Y);
        GizmoOverlay.Children.Add(label);
    }

    private void DrawArrowHead(Point start, Point end, Brush brush)
    {
        Vector3D direction = Normalize(new Point(end.X - start.X, end.Y - start.Y));
        Vector3D perpendicular = new(-direction.Y, direction.X, 0);
        const double size = 10;
        Point left = new(end.X - direction.X * size + perpendicular.X * size * 0.5, end.Y - direction.Y * size + perpendicular.Y * size * 0.5);
        Point right = new(end.X - direction.X * size - perpendicular.X * size * 0.5, end.Y - direction.Y * size - perpendicular.Y * size * 0.5);
        AddLine(end, left, brush, 2.2);
        AddLine(end, right, brush, 2.2);
    }

    #endregion

    #region 数学工具

    private Vector3D CameraForward
    {
        get
        {
            Vector3D forward = ViewportCamera?.LookDirection ?? new Vector3D(0, 0, -1);
            return Normalize(forward);
        }
    }

    private Point ProjectedAxisEnd(Point3D pivotWorld, Vector3D axisWorld, out Point screen, out double pixelsPerUnit)
    {
        screen = default;
        pixelsPerUnit = 0;
        if (!TryProject(pivotWorld, out Point origin))
        {
            return default;
        }
        if (!TryProject(pivotWorld + axisWorld, out Point projected))
        {
            return origin;
        }
        Vector2Screen(origin, projected, out pixelsPerUnit, out Vector3D direction);
        screen = new Point(origin.X + direction.X * HandlePixels, origin.Y + direction.Y * HandlePixels);
        return screen;
    }

    private Point ProjectOrOrigin(Point3D world)
    {
        return TryProject(world, out Point screen) ? screen : new Point(ViewHost.ActualWidth / 2, ViewHost.ActualHeight / 2);
    }

    private bool TryProject(Point3D world, out Point screen)
    {
        return ModelOutline.TryProject(world, ViewportCamera, ViewHost.ActualWidth, ViewHost.ActualHeight, out screen);
    }

    private bool TryScreenToPlane(Point screen, Point3D planePoint, Vector3D planeNormal, out Point3D hit)
    {
        DxRay ray = ViewportExtensions.UnProject(ViewHost, screen);
        Point3D origin = new(ray.Position.X, ray.Position.Y, ray.Position.Z);
        Vector3D direction = new(ray.Direction.X, ray.Direction.Y, ray.Direction.Z);
        return RotationRingGizmo.LinePlaneIntersection(origin, direction, planePoint, planeNormal, out hit);
    }

    private double AveragePixelsPerUnit(Point3D pivotWorld, Vector3D u, Vector3D v)
    {
        double sum = 0;
        int count = 0;
        foreach (Vector3D axis in new[] { u, v })
        {
            if (TryProject(pivotWorld, out Point p0) && TryProject(pivotWorld + axis, out Point p1))
            {
                sum += (p1 - p0).Length;
                count++;
            }
        }
        return count > 0 ? sum / count : 20;
    }

    private static Matrix3D WorldRotation(Matrix3D world)
    {
        try
        {
            MatrixDecomposition decomposition = MatrixDecomposer.Decompose(world);
            return MatrixDecomposer.ToRotationMatrix(decomposition.LeftRotation);
        }
        catch
        {
            return Matrix3D.Identity;
        }
    }

    private static Vector3D AxisWorld(Matrix3D worldRot, int axis)
    {
        Vector3D unit = LocalAxis(axis);
        return Normalize(worldRot.Transform(unit));
    }

    private static Vector3D LocalAxis(int axis)
    {
        return axis switch
        {
            0 => new Vector3D(1, 0, 0),
            1 => new Vector3D(0, 1, 0),
            _ => new Vector3D(0, 0, 1),
        };
    }

    private static void GetRingBasis(Matrix3D worldRot, int axis, out Vector3D u, out Vector3D v)
    {
        Vector3D normal = AxisWorld(worldRot, axis);
        int first = axis == 0 ? 1 : axis == 1 ? 2 : 0;
        int second = axis == 0 ? 2 : axis == 1 ? 0 : 1;
        u = AxisWorld(worldRot, first);
        v = AxisWorld(worldRot, second);
        if (Vector3D.DotProduct(Vector3D.CrossProduct(u, v), normal) < 0)
        {
            v = -v;
        }
    }

    private static Matrix3D LocalAroundPivot(Vector3D pivot, Matrix3D delta, Matrix3D startLocal)
    {
        Matrix3D neg = new(
            1, 0, 0, 0,
            0, 1, 0, 0,
            0, 0, 1, 0,
            -pivot.X, -pivot.Y, -pivot.Z, 1);
        Matrix3D pos = new(
            1, 0, 0, 0,
            0, 1, 0, 0,
            0, 0, 1, 0,
            pivot.X, pivot.Y, pivot.Z, 1);
        return Matrix3D.Multiply(Matrix3D.Multiply(Matrix3D.Multiply(neg, delta), pos), startLocal);
    }

    private static DisplayEntitiesTransform ScaleAroundPivot(DisplayEntitiesTransform start, Vector3D pivot, Vector3D targetScale)
    {
        DisplayEntitiesTransform candidate = start with { Scale = targetScale };
        Point3D pivotPoint = new(pivot.X, pivot.Y, pivot.Z);
        Point3D before = start.Compose().Transform(pivotPoint);
        Point3D after = candidate.Compose().Transform(pivotPoint);
        Vector3D adjust = before - after;
        return candidate with { Translation = candidate.Translation + adjust };
    }

    private static DisplayEntitiesTransform SafeFromMatrix(Matrix3D matrix, DisplayEntitiesTransform fallback)
    {
        try
        {
            DisplayEntitiesTransform result = DisplayEntitiesTransform.FromMatrix(matrix);
            if (DisplayEntitiesTransform.IsFinite(result.Scale.X) && DisplayEntitiesTransform.IsFinite(result.Scale.Y)
                && DisplayEntitiesTransform.IsFinite(result.Scale.Z) && DisplayEntitiesTransform.IsFinite(result.Translation.X)
                && DisplayEntitiesTransform.IsFinite(result.Translation.Y) && DisplayEntitiesTransform.IsFinite(result.Translation.Z))
            {
                return result;
            }
        }
        catch
        {
        }
        return fallback;
    }

    private static Matrix3D ShearingMatrix(int shearedAxis, int referenceAxis, double coefficient)
    {
        Matrix3D matrix = Matrix3D.Identity;
        int row = referenceAxis + 1;
        int column = shearedAxis + 1;
        if (row == 1 && column == 1) matrix.M11 = coefficient;
        else if (row == 1 && column == 2) matrix.M12 = coefficient;
        else if (row == 1 && column == 3) matrix.M13 = coefficient;
        else if (row == 2 && column == 1) matrix.M21 = coefficient;
        else if (row == 2 && column == 2) matrix.M22 = coefficient;
        else if (row == 2 && column == 3) matrix.M23 = coefficient;
        else if (row == 3 && column == 1) matrix.M31 = coefficient;
        else if (row == 3 && column == 2) matrix.M32 = coefficient;
        else if (row == 3 && column == 3) matrix.M33 = coefficient;
        return matrix;
    }

    private static bool TryInvertLinear(Matrix3D matrix, out Matrix3D inverse)
    {
        inverse = Matrix3D.Identity;
        double a = matrix.M11, b = matrix.M12, c = matrix.M13;
        double d = matrix.M21, e = matrix.M22, f = matrix.M23;
        double g = matrix.M31, h = matrix.M32, i = matrix.M33;
        double inv11 = e * i - f * h;
        double inv12 = c * h - b * i;
        double inv13 = b * f - c * e;
        double inv21 = f * g - d * i;
        double inv22 = a * i - c * g;
        double inv23 = c * d - a * f;
        double inv31 = d * h - e * g;
        double inv32 = b * g - a * h;
        double inv33 = a * e - b * d;
        double det = a * inv11 + b * inv21 + c * inv31;
        if (Math.Abs(det) < 1e-12 || !DisplayEntitiesTransform.IsFinite(det))
        {
            return false;
        }
        double factor = 1.0 / det;
        inverse = new Matrix3D(
            inv11 * factor, inv12 * factor, inv13 * factor, 0,
            inv21 * factor, inv22 * factor, inv23 * factor, 0,
            inv31 * factor, inv32 * factor, inv33 * factor, 0,
            0, 0, 0, 1);
        return true;
    }

    private static void Vector2Screen(Point origin, Point projected, out double length, out Vector3D direction)
    {
        double dx = projected.X - origin.X;
        double dy = projected.Y - origin.Y;
        length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 1e-6)
        {
            direction = new Vector3D(1, 0, 0);
            return;
        }
        direction = new Vector3D(dx / length, dy / length, 0);
    }

    private static Vector3D ScreenDelta(Point current, Point start)
    {
        return new Vector3D(current.X - start.X, current.Y - start.Y, 0);
    }

    private static Vector3D NormalizeScreen(Vector3D vector, Vector3D fallback)
    {
        double length = Math.Sqrt(vector.X * vector.X + vector.Y * vector.Y);
        return length < 1e-6 ? fallback : new Vector3D(vector.X / length, vector.Y / length, 0);
    }

    private static Vector3D Normalize(Vector3D vector)
    {
        double length = vector.Length;
        return length < 1e-9 || double.IsNaN(length) ? new Vector3D(1, 0, 0) : new Vector3D(vector.X / length, vector.Y / length, vector.Z / length);
    }

    private static Vector3D Normalize(Point vector)
    {
        double length = Math.Sqrt(vector.X * vector.X + vector.Y * vector.Y);
        return length < 1e-6 ? new Vector3D(1, 0, 0) : new Vector3D(vector.X / length, vector.Y / length, 0);
    }

    private static double DistanceToSegment(Point p, Point a, Point b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double lengthSquared = dx * dx + dy * dy;
        if (lengthSquared < 1e-9)
        {
            return (p - a).Length;
        }
        double t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lengthSquared;
        t = Math.Clamp(t, 0, 1);
        return (p - new Point(a.X + t * dx, a.Y + t * dy)).Length;
    }

    private static double Component(Vector3D vector, int axis)
    {
        return axis == 0 ? vector.X : axis == 1 ? vector.Y : vector.Z;
    }

    private static Vector3D WithComponent(Vector3D vector, int axis, double value)
    {
        return axis == 0 ? new Vector3D(value, vector.Y, vector.Z)
            : axis == 1 ? new Vector3D(vector.X, value, vector.Z)
            : new Vector3D(vector.X, vector.Y, value);
    }

    private static Brush BrushOf(Color color)
    {
        SolidColorBrush brush = new(color);
        brush.Freeze();
        return brush;
    }

    #endregion
}
