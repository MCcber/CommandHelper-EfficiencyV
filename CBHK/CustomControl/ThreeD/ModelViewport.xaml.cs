using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Preview;
using CBHK.Utility;
using CommunityToolkit.Mvvm.Input;
using HelixToolkit.Wpf;

namespace CBHK.CustomControl.ThreeD
{
    /// <summary>
    /// 模型视口：左列的 3D 预览区，盔甲架与将来的展示实体共用。
    /// <para>
    /// 它只认"场景（部位与几何）+ 姿态（六个部位的角度）"，不认识 <c>ArmorStandState</c>，
    /// 也不持有撤销栈：装备、NBT、撤销都是上层的事。
    /// </para>
    /// <para>
    /// 场景与姿态都是依赖属性：<c>Scene</c> 单向下发、<c>Pose</c> 双向回写。
    /// 左键先选中部位：选中后模型外面套上红(X)、绿(Y)、蓝(Z) 三个圆环，
    /// 拖环把当前部位的对应轴角写进 <c>Pose</c>——状态只有一份，控件不留副本。
    /// 拖环通过 <see cref="DragStarted"/> / <see cref="DragDelta"/> / <see cref="DragCompleted"/> 报出去，
    /// 上层在这三处接 <c>Begin</c> / <c>Apply</c> / <c>Commit</c>，"一次拖拽一步"才成立。
    /// 点空白处取消选中并收起圆环。
    /// </para>
    /// <para>
    /// 只保留两种机位：注视（Watch）借 Helix 的 <c>Inspect</c> 语义绕模型转，自由视角（Free）借
    /// <c>WalkAround</c> 原地转头加移动。右击拖拽由控件自己算：注视绕盔甲架身体中心（包围盒中心）
    /// 这个固定点转，自由视角原地转头；俯仰角统一锁在 ±90°（总范围 180°），不借用 Helix 会翻过头顶的 Turntable。
    /// 透视投影参照 Blockbench：垂直 FOV 45° 按视口比例换算成 WPF 的水平视场角，近裁 1/16、远裁 30000/16；
    /// 光照是环境光 + 六方向平行光（<see cref="ModelLighting"/>），不用 Helix 头灯。机位按钮直接绑控件自己的命令，不绕经视图模型。
    /// 滚轮缩放同样由控件自己算（<c>PreviewMouseWheel</c>）：每格改变固定的 0.25 格距离，夹在离注视点
    /// 0.5..12 格之间；所有滚轮事件（含带修饰键的）都在隧道阶段一律接管并标记 Handled，不再交给 Helix。
    /// 右下角视角立方体的面点击也由控件接管：注视模式下绕身体中心把相机插值转到该面（保持距离），
    /// 自由视角不响应；Helix 自带的 ViewCube 点击动画会被清掉。
    /// </para>
    /// </summary>
    public partial class ModelViewport : UserControl
    {
        private readonly PerspectiveCamera camera = new();

        private readonly Dictionary<GeometryModel3D, RotationRingAxis> ringModels = [];
        private readonly Stopwatch cameraTurnClock = new();
        private DispatcherTimer cameraTurnTimer;
        private CameraTurn cameraTurn;
        private CameraFrame cubeClickSnapshot;
        private bool cubeClickSnapshotValid;
        private bool viewCubeAttached;
        private RingDrag ringDrag;
        private CameraDrag cameraDrag;
        private RotationRingAxis? hoverRing;
        private ArmorStandPart? selected;
        private ModelVisual3D attachedRoot;
        private ModelScene attachedScene;
        private ModelVisual3D ringRoot;
        private bool outlineDirty;
        private readonly Model3DGroup stageLights = new();
        private readonly DispatcherTimer lightTimer;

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

        /// <summary>一次右击拖拽的状态：注视模式记固定锚点、距离与方位/俯仰；自由视角只记方位/俯仰（位置每帧读相机的当前值，键盘移动不会被拖拽抹掉）。</summary>
        private sealed class CameraDrag
        {
            public Point Last;
            public Point3D Anchor;
            public double Distance;
            public double Yaw;
            public double Pitch;
        }

        /// <summary>一次视角立方体点击后的旋转插值：起点/终点的方位与俯仰、固定锚点和距离。</summary>
        private sealed class CameraTurn
        {
            public Point3D Anchor;
            public double FromYaw;
            public double FromPitch;
            public double ToYaw;
            public double ToPitch;
            public double Distance;
        }

        public ModelViewport()
        {
            InitializeComponent();

            ModelCameraPresets.ApplyLens(camera, 1, 1);
            // 小景层是纯 Viewport3D：与主视口共用同一台相机（缩放、转视角、视角立方体动画同时作用在两层），
            // 灯光作为固定子节点挂在最前面，与主视口一起按自然光开关和小景灯具重建（见 ApplyLighting）。
            StageViewport.Camera = camera;
            StageViewport.Children.Add(new ModelVisual3D { Content = stageLights });
            lightTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            lightTimer.Tick += OnLightTimerTick;
            ApplyLighting();
            Viewport.SizeChanged += (_, e) =>
            {
                ModelCameraPresets.ApplyLens(camera, e.NewSize.Width, e.NewSize.Height);
                outlineDirty = true;
            };
            Viewport.Camera = camera;
            camera.Changed += OnCameraChanged;
            Viewport.CameraMode = CameraMode.Inspect;
            // 旋转改由本控件自己算：Helix 的 Turntable 没有俯仰限位，还会绕当前目标点转。
            Viewport.IsRotationEnabled = false;
            Viewport.PreviewMouseDown += OnPreviewMouseDown;
            PreviewMouseWheel += OnPreviewMouseWheel;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            Viewport.PreviewKeyDown += OnViewportPreviewKeyDown;
            Viewport.MouseLeftButtonDown += OnMouseLeftButtonDown;
            Viewport.MouseMove += OnMouseMove;
            Viewport.MouseLeftButtonUp += OnMouseLeftButtonUp;
            Viewport.MouseRightButtonUp += (_, _) => EndCameraDrag();
            Viewport.MouseLeave += (_, _) => SetHoverRing(null);
            Viewport.LostMouseCapture += (_, _) =>
            {
                EndDrag();
                EndCameraDrag();
            };

            SetViewModeCommand = new RelayCommand<ModelCameraMode>(mode => ViewMode = mode);
            ResetCameraCommand = new RelayCommand(ResetCamera);
            TogglePreviewMenuCommand = new RelayCommand(ToggleMenu);
            ToggleNaturalLightCommand = new RelayCommand(ToggleNaturalLight);
        }

        #region 依赖属性

        /// <summary>要显示的模型。换场景会摘掉旧的根节点、按当前姿态套变换并复位机位。</summary>
        public static readonly DependencyProperty SceneProperty = DependencyProperty.Register(
            nameof(Scene), typeof(ModelScene), typeof(ModelViewport),
            new PropertyMetadata(null, OnSceneChanged));

        /// <summary>六个部位的角度。双向绑定：拖环时由控件写回上层状态。</summary>
        public static readonly DependencyProperty PoseProperty = DependencyProperty.Register(
            nameof(Pose), typeof(PoseState), typeof(ModelViewport),
            new PropertyMetadata(PoseState.Default, OnPoseChanged));

        public static readonly DependencyProperty ViewModeProperty = DependencyProperty.Register(
            nameof(ViewMode), typeof(ModelCameraMode), typeof(ModelViewport),
            new PropertyMetadata(ModelCameraMode.Watch, OnViewModeChanged));

        /// <summary>遮罩层（机位按钮）是否显示。用可见性而不是布尔，省掉一次转换器。</summary>
        public static readonly DependencyProperty MenuVisibilityProperty = DependencyProperty.Register(
            nameof(MenuVisibility), typeof(Visibility), typeof(ModelViewport),
            new PropertyMetadata(Visibility.Visible));

        /// <summary>底层室内小景；null 时不显示小景（旧行为）。不参与轮廓、旋转环与点击命中。</summary>
        public static readonly DependencyProperty StageProperty = DependencyProperty.Register(
            nameof(Stage), typeof(PreviewStage), typeof(ModelViewport),
            new PropertyMetadata(null, OnStageChanged));

        /// <summary>是否开启自然光（环境光 + 六向平行光）；关闭后只剩极暗环境光与小景灯具的点光源。</summary>
        public static readonly DependencyProperty NaturalLightEnabledProperty = DependencyProperty.Register(
            nameof(NaturalLightEnabled), typeof(bool), typeof(ModelViewport),
            new PropertyMetadata(true, OnNaturalLightChanged));

        /// <summary>火把光照等级（0..14），烘焙模式下按增益曲线重新合成图集光照层。</summary>
        public static readonly DependencyProperty TorchLightLevelProperty = DependencyProperty.Register(
            nameof(TorchLightLevel), typeof(int), typeof(ModelViewport),
            new PropertyMetadata(PreviewStage.TorchMaxLightLevel, OnLightLevelChanged, CoerceTorchLightLevel));

        /// <summary>灯笼光照等级（0..15）。</summary>
        public static readonly DependencyProperty LanternLightLevelProperty = DependencyProperty.Register(
            nameof(LanternLightLevel), typeof(int), typeof(ModelViewport),
            new PropertyMetadata(PreviewStage.LanternMaxLightLevel, OnLightLevelChanged, CoerceLanternLightLevel));

        /// <summary>单根蜡烛光照等级（0..3）。</summary>
        public static readonly DependencyProperty CandleLightLevelProperty = DependencyProperty.Register(
            nameof(CandleLightLevel), typeof(int), typeof(ModelViewport),
            new PropertyMetadata(PreviewStage.CandleMaxLightLevel, OnLightLevelChanged, CoerceCandleLightLevel));

        /// <summary>壁炉篝火光照等级（0..15）。</summary>
        public static readonly DependencyProperty FireplaceLightLevelProperty = DependencyProperty.Register(
            nameof(FireplaceLightLevel), typeof(int), typeof(ModelViewport),
            new PropertyMetadata(PreviewStage.FireplaceMaxLightLevel, OnLightLevelChanged, CoerceFireplaceLightLevel));

        public ModelScene Scene
        {
            get => (ModelScene)GetValue(SceneProperty);
            set => SetValue(SceneProperty, value);
        }

        public PoseState Pose
        {
            get => (PoseState)GetValue(PoseProperty);
            set => SetValue(PoseProperty, value);
        }

        public ModelCameraMode ViewMode
        {
            get => (ModelCameraMode)GetValue(ViewModeProperty);
            set => SetValue(ViewModeProperty, value);
        }

        public Visibility MenuVisibility
        {
            get => (Visibility)GetValue(MenuVisibilityProperty);
            set => SetValue(MenuVisibilityProperty, value);
        }

        public PreviewStage Stage
        {
            get => (PreviewStage)GetValue(StageProperty);
            set => SetValue(StageProperty, value);
        }

        public bool NaturalLightEnabled
        {
            get => (bool)GetValue(NaturalLightEnabledProperty);
            set => SetValue(NaturalLightEnabledProperty, value);
        }

        public int TorchLightLevel
        {
            get => (int)GetValue(TorchLightLevelProperty);
            set => SetValue(TorchLightLevelProperty, value);
        }

        public int LanternLightLevel
        {
            get => (int)GetValue(LanternLightLevelProperty);
            set => SetValue(LanternLightLevelProperty, value);
        }

        public int CandleLightLevel
        {
            get => (int)GetValue(CandleLightLevelProperty);
            set => SetValue(CandleLightLevelProperty, value);
        }

        public int FireplaceLightLevel
        {
            get => (int)GetValue(FireplaceLightLevelProperty);
            set => SetValue(FireplaceLightLevelProperty, value);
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

        public ICommand SetViewModeCommand { get; }

        public ICommand ResetCameraCommand { get; }

        public ICommand TogglePreviewMenuCommand { get; }

        public ICommand ToggleNaturalLightCommand { get; }

        public ArmorStandPart? SelectedPart => selected;

        /// <summary>最近一次算出的整架发光轮廓（2D 像素坐标）；不发光或整架隐藏时为 null。门禁与探针按它核对。</summary>
        public Geometry OutlineGeometry
        {
            get
            {
                // 读之前先把还没被渲染帧冲刷的脏状态算掉：窗口不可见/未合成时也能拿到与当前状态一致的轮廓。
                if (outlineDirty)
                {
                    RefreshOutline();
                }
                return OutlinePath.Data;
            }
        }

        private void ToggleMenu()
        {
            MenuVisibility = MenuVisibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// 把机位拉回起始位置：挂了小景时整个房间都收进画面，同时注视点优先落回盔甲架身体中心
        /// （没有模型时才是小景中心）；没有小景时沿用旧规则注视模型包围盒中心。
        /// </summary>
        public void ResetCamera()
        {
            StopCameraTurn();
            if (Stage is not null)
            {
                if (Scene is not null)
                {
                    ModelCameraPresets.ForStage(Stage.Bounds, Scene.Bounds, Viewport.ActualWidth, Viewport.ActualHeight).ApplyTo(camera);
                }
                else
                {
                    ModelCameraPresets.ForStage(Stage.Bounds, Viewport.ActualWidth, Viewport.ActualHeight).ApplyTo(camera);
                }
                return;
            }
            Rect3D bounds = Scene is null ? Rect3D.Empty : Scene.Bounds;
            ModelCameraPresets.For(ViewMode, bounds).ApplyTo(camera);
        }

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

        private static Material HighlightMaterial
        {
            get
            {
                DiffuseMaterial material = new(new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xA5, 0x33)));
                material.Freeze();
                return material;
            }
        }

        private static Material RingMaterial(RotationRingAxis axis, bool active)
        {
            Color color = RotationRingGizmo.ColorFor(axis, active);
            byte alpha = RotationRingGizmo.AlphaOf(RotationRingGizmo.OpacityFor(active));
            SolidColorBrush brush = new(Color.FromArgb(alpha, color.R, color.G, color.B));
            brush.Freeze();
            Color glowColor = Color.Multiply(color, 0.45f);
            SolidColorBrush glow = new(Color.FromArgb(alpha, glowColor.R, glowColor.G, glowColor.B));
            glow.Freeze();
            MaterialGroup group = new();
            group.Children.Add(new DiffuseMaterial(brush));
            group.Children.Add(new EmissiveMaterial(glow));
            group.Freeze();
            return group;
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
            foreach (KeyValuePair<GeometryModel3D, RotationRingAxis> pair in ringModels)
            {
                Material material = RingMaterial(pair.Value, pair.Value == active);
                pair.Key.Material = material;
                pair.Key.BackMaterial = material;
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

            ringRoot = new ModelVisual3D();
            int pointCount = 0;
            foreach (RotationRingAxis axis in RotationRingGizmo.Axes)
            {
                MeshGeometry3D mesh = RotationRingGizmo.BuildTorus(center, axis, radius, tubeRadius);
                pointCount += mesh.Positions.Count;
                Material material = RingMaterial(axis, axis == ActiveRing);
                GeometryModel3D model = new(mesh, material) { BackMaterial = material };
                ringModels[model] = axis;
                ringRoot.Children.Add(new ModelVisual3D { Content = model });
            }
            Viewport.Children.Add(ringRoot);
            PreviewLog.Write("[环] 重建 部位=" + selected + " 中心=" + PreviewLog.Point(center)
                + " 半径=" + PreviewLog.Number(radius) + " 管半径=" + PreviewLog.Number(tubeRadius)
                + " 环数=" + ringModels.Count + " 顶点=" + pointCount);
        }

        private void RemoveRings()
        {
            if (ringRoot is not null)
            {
                Viewport.Children.Remove(ringRoot);
                ringRoot = null;
            }
            ringModels.Clear();
            hoverRing = null;
        }

        private static void OnSceneChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ModelViewport)d).AttachScene(e.NewValue as ModelScene);
        }

        private static void OnStageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ModelViewport)d).AttachStage(e.OldValue as PreviewStage, e.NewValue as PreviewStage);
        }

        private static void OnNaturalLightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ModelViewport)d).ApplyLighting();
        }

        private static object CoerceTorchLightLevel(DependencyObject d, object baseValue)
            => Math.Clamp((int)baseValue, 0, PreviewStage.TorchMaxLightLevel);

        private static object CoerceLanternLightLevel(DependencyObject d, object baseValue)
            => Math.Clamp((int)baseValue, 0, PreviewStage.LanternMaxLightLevel);

        private static object CoerceCandleLightLevel(DependencyObject d, object baseValue)
            => Math.Clamp((int)baseValue, 0, PreviewStage.CandleMaxLightLevel);

        private static object CoerceFireplaceLightLevel(DependencyObject d, object baseValue)
            => Math.Clamp((int)baseValue, 0, PreviewStage.FireplaceMaxLightLevel);

        private static void OnLightLevelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ModelViewport)d).ScheduleLightLevels();
        }

        private void ScheduleLightLevels()
        {
            lightTimer.Stop();
            lightTimer.Start();
        }

        private void OnLightTimerTick(object sender, EventArgs e)
        {
            lightTimer.Stop();
            ApplyLightLevels();
        }

        private void ApplyLightLevels()
        {
            _ = ApplyLightLevelsAsync();
        }

        private async Task ApplyLightLevelsAsync()
        {
            try
            {
                PreviewStage stage = Stage;
                if (stage is null)
                {
                    return;
                }
                Task task = stage.SetLightLevelsAsync(TorchLightLevel, LanternLightLevel, CandleLightLevel, FireplaceLightLevel);
                if (ReferenceEquals(Stage, stage))
                {
                    ApplyLighting();
                }
                await task;
                if (ReferenceEquals(Stage, stage))
                {
                    ApplyLighting();
                }
            }
            catch (Exception exception)
            {
                PreviewLog.Write("[灯光] 刷新失败：" + exception.Message);
            }
        }

        private void ToggleNaturalLight() => NaturalLightEnabled = !NaturalLightEnabled;

        private void ApplyLighting()
        {
            // 主视口再叠一层按灯具等级缩放的正面反弹平行光：小景的灯都在墙上，模型可见面拿不到直射点光。
            ModelLighting.ApplyForModel(Viewport.Lights, NaturalLightEnabled, Stage);
            if (Stage?.IsBaked == true)
            {
                // 烘焙小景自带光照，用纯白环境光按图集原色显示；点光只保留给主视口里的盔甲架。
                Stage.SetNaturalLight(NaturalLightEnabled);
                stageLights.Children.Clear();
                stageLights.Children.Add(new AmbientLight(Colors.White));
            }
            else
            {
                ModelLighting.Apply(stageLights, NaturalLightEnabled, Stage);
            }
        }

        /// <summary>换小景：只动底层小景视口；已有模型时重新取景（没有模型时等 Scene 挂上再取景）。</summary>
        private void AttachStage(PreviewStage oldStage, PreviewStage next)
        {
            if (oldStage is not null)
            {
                StageViewport.Children.Remove(oldStage.Root);
            }
            if (next is not null)
            {
                StageViewport.Children.Add(next.Root);
            }
            ApplyLightLevels();
            ApplyLighting();
            if (Scene is not null)
            {
                ResetCamera();
            }
        }

        private static void OnPoseChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((ModelViewport)d).ApplyPose(e.NewValue as PoseState ?? PoseState.Default);
        }

        private static void OnViewModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ModelViewport viewport = (ModelViewport)d;
            bool free = (ModelCameraMode)e.NewValue == ModelCameraMode.Free;
            viewport.Viewport.CameraMode = free
                ? CameraMode.WalkAround
                : CameraMode.Inspect;
            // 右下角的视角立方体只在注视模式有用，自由视角下隐藏（模板把 PART_ViewCubeViewport 的可见性绑到 ShowViewCube）。
            viewport.Viewport.ShowViewCube = !free;
            viewport.ResetCamera();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            AttachViewCube();
            SubscribeScene();
            CompositionTarget.Rendering -= OnFrameRendering;
            CompositionTarget.Rendering += OnFrameRendering;
            RefreshOutline();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            lightTimer.Stop();
            StopCameraTurn();
            cameraTurnTimer?.Stop();
            EndDrag();
            EndCameraDrag();
            CompositionTarget.Rendering -= OnFrameRendering;
            if (attachedScene is not null)
            {
                attachedScene.LayoutChanged -= OnSceneLayoutChanged;
                attachedScene.OutlineChanged -= OnSceneOutlineChanged;
            }
        }

        /// <summary>场景的 LayoutChanged / OutlineChanged 同时只挂一个处理器：先摘再挂，加载/换场景重复调用也不会重复订阅。</summary>
        private void SubscribeScene()
        {
            if (attachedScene is null)
            {
                return;
            }
            attachedScene.LayoutChanged -= OnSceneLayoutChanged;
            attachedScene.LayoutChanged += OnSceneLayoutChanged;
            attachedScene.OutlineChanged -= OnSceneOutlineChanged;
            attachedScene.OutlineChanged += OnSceneOutlineChanged;
        }

        private void AttachScene(ModelScene value)
        {
            // 换一份模型。旧的根节点会被摘掉，新的按当前姿态套好变换。
            // 先完整收尾进行中的拖拽与相机插值：旧场景的拖拽、捕获、悬停不能活过场景替换。
            EndDrag();
            EndCameraDrag();
            StopCameraTurn();
            SetHoverRing(null);

            // 记录挂上去的是哪个根，换场景时才能把旧的摘干净：依赖属性里读到的是新值，
            // 旧场景从这里已经看不到了。
            if (attachedScene is not null)
            {
                attachedScene.LayoutChanged -= OnSceneLayoutChanged;
                attachedScene.OutlineChanged -= OnSceneOutlineChanged;
                attachedScene = null;
            }

            if (attachedRoot is not null)
            {
                Viewport.Children.Remove(attachedRoot);
                attachedRoot = null;
            }

            selected = null;
            ringDrag = null;
            RemoveRings();
            if (value is null)
            {
                outlineDirty = false;
                UpdateOutline();
                return;
            }

            attachedScene = value;
            // 卸载期间只记引用、不订阅，等 Loaded 再补一次；加载中换场景立即订阅一次。
            if (IsLoaded)
            {
                SubscribeScene();
            }
            attachedRoot = value.Root;
            Viewport.Children.Add(attachedRoot);
            ApplyPose(Pose ?? PoseState.Default);
            ResetCamera();
            RefreshOutline();
        }

        /// <summary>场景换了尺寸（Small 缩放开关）：旋转环的中心与半径跟着包围盒重算；相机不动。</summary>
        private void OnSceneLayoutChanged(object sender, EventArgs e)
        {
            if (selected is not null)
            {
                RebuildRings();
            }
        }

        private void ApplyPose(PoseState value) => Scene?.ApplyPose(value);

        private void OnCameraChanged(object sender, EventArgs e) => outlineDirty = true;

        private void OnSceneOutlineChanged(object sender, EventArgs e) => outlineDirty = true;

        private void RefreshOutline()
        {
            outlineDirty = false;
            UpdateOutline();
        }

        private void OnFrameRendering(object sender, EventArgs e)
        {
            if (!outlineDirty)
            {
                return;
            }
            RefreshOutline();
        }

        /// <summary>
        /// 重算整架轮廓并贴到视口下面。相机拖拽、视角立方体动画、自由视角移动都会改相机，
        /// 这里不在每条变更通知里同步重算，而是标脏后由 CompositionTarget.Rendering 每帧最多重算一次。
        /// </summary>
        private void UpdateOutline()
        {
            Geometry geometry = attachedScene?.BuildOutline(camera, Viewport.ActualWidth, Viewport.ActualHeight);
            OutlinePath.Data = geometry;
            OutlinePath.Visibility = geometry is null ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// 把键盘焦点收进视口（Helix 的 <see cref="CameraController"/>）。它只在收到 MouseDown 时自己 Focus()，
        /// 而视口的左右键都被本控件先一步接管（Handled），不手动收焦点的话 W/A/S/D/Q 根本到不了它。
        /// </summary>
        private void FocusViewportInput()
        {
            Viewport.CameraController?.Focus();
        }

        /// <summary>
        /// 自由视角的下降键：Helix 的 CameraController 的 OnKeyDown 只认 Q（上升）/ Z（下降），没有 E。
        /// 这里照它 Q 的算法补一个反方向的力（同一个灵敏度、Ctrl 减速、惯性衰减仍走 Helix 自己那套），只在自由视角生效。
        /// </summary>
        private void OnViewportPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.E || e.Handled || ViewMode != ModelCameraMode.Free)
            {
                return;
            }

            CameraController controller = Viewport.CameraController;
            if (controller is null)
            {
                return;
            }

            double factor = (Keyboard.Modifiers & ModifierKeys.Control) != 0 ? 0.25 : 1;
            controller.AddMoveForce(new Vector3D(0, -0.1 * factor * controller.LeftRightPanSensitivity, 0));
            e.Handled = true;
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            FocusViewportInput();
            Point position = e.GetPosition(Viewport);

            RotationRingAxis? ring = HitRing(position);
            if (ring is not null && selected is not null)
            {
                BeginRingDrag(selected.Value, ring.Value, position);
                if (ringDrag is not null)
                {
                    e.Handled = true;
                }
                return;
            }

            PartVisual hit = HitPart(position);
            if (hit is null)
            {
                // 点空白处只取消选中并收起圆环，不标记 Handled，让 Helix 自己的点击/聚焦处理继续。
                Select(null);
                return;
            }

            Select(hit.Part);
            e.Handled = true;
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
            ringDrag = new RingDrag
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
            Viewport.IsRotationEnabled = false;
            Viewport.CaptureMouse();
            ApplyRingOpacity();
            PreviewLog.Write("[环] 拖拽开始 部位=" + part + " 轴=" + axis
                + " 起始角=" + PreviewLog.Number(ringDrag.StartDegrees) + "° 落点=" + PreviewLog.Point(onPlane));
            DragStarted?.Invoke();
        }

        private bool TryPlanePoint(Point position, Point3D center, Vector3D normal, out Point3D hit)
        {
            Ray3D ray = Viewport3DHelper.GetRay(Viewport.Viewport, position);
            return RotationRingGizmo.LinePlaneIntersection(ray.Origin, ray.Direction, center, normal, out hit);
        }

        private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Right || e.Handled)
            {
                return;
            }
            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt)) != 0)
            {
                return;
            }
            if (ringDrag is not null || cameraDrag is not null)
            {
                return;
            }

            FocusViewportInput();
            BeginCameraDrag(e.GetPosition(Viewport));
            if (cameraDrag is not null)
            {
                e.Handled = true;
            }
        }

        /// <summary>注视模式的环绕/缩放锚点：盔甲架身体中心；没有模型时才退回小景中心。</summary>
        private Point3D CameraAnchor
            => Scene is not null
                ? ModelCameraPresets.Target(Scene.Bounds)
                : Stage is not null
                    ? ModelCameraPresets.Target(Stage.Bounds)
                    : new Point3D(0, 0, 0);

        /// <summary>右击按下：注视模式把固定锚点记为盔甲架身体中心（没有模型时退回小景中心）；自由视角原地转头。</summary>
        private void BeginCameraDrag(Point position)
        {
            StopCameraTurn();

            CameraDrag drag;
            if (ViewMode == ModelCameraMode.Watch)
            {
                Point3D anchor = CameraAnchor;
                Vector3D offset = camera.Position - anchor;
                double distance = offset.Length;
                if (distance < 1e-6)
                {
                    return;
                }

                drag = new CameraDrag
                {
                    Last = position,
                    Anchor = anchor,
                    Distance = distance,
                    Yaw = ModelCameraPresets.YawOf(offset),
                    Pitch = ModelCameraPresets.PitchOf(offset),
                };
            }
            else
            {
                drag = new CameraDrag
                {
                    Last = position,
                    Yaw = ModelCameraPresets.YawOf(camera.LookDirection),
                    Pitch = ModelCameraPresets.PitchOf(camera.LookDirection),
                };
            }

            // 先拿鼠标捕获再登记拖拽：CaptureMouse 会同步触发一次鼠标移动（WPF 重新判定鼠标下的元素），
            // 若此时 cameraDrag 已经生效，那次移动会按“右键没按着”把刚开的拖拽直接结束掉。
            Viewport.CaptureMouse();
            cameraDrag = drag;
        }

        private void UpdateCameraDrag(MouseEventArgs e)
        {
            if (e.RightButton is not MouseButtonState.Pressed)
            {
                EndCameraDrag();
                return;
            }

            Point current = e.GetPosition(Viewport);
            double dx = current.X - cameraDrag.Last.X;
            double dy = current.Y - cameraDrag.Last.Y;
            cameraDrag.Last = current;
            ApplyCameraDrag(dx, dy);
        }

        /// <summary>
        /// 把这次鼠标位移折算进当前拖拽：注视模式绕固定锚点轨道，自由视角原地转头。
        /// 与事件来源分开，键盘移动和鼠标拖拽同时发生时，自由视角每帧读相机的当前位置（键盘移动一直在改它），
        /// 取拖拽起点的位置会把移动每帧抹回去。
        /// </summary>
        private void ApplyCameraDrag(double dx, double dy)
        {
            if (ViewMode == ModelCameraMode.Watch)
            {
                cameraDrag.Yaw += dx * ModelCameraPresets.OrbitDegreesPerPixel;
                cameraDrag.Pitch = ModelCameraPresets.ClampPitch(cameraDrag.Pitch + dy * ModelCameraPresets.OrbitDegreesPerPixel);
                ModelCameraPresets.Orbit(cameraDrag.Anchor, cameraDrag.Yaw, cameraDrag.Pitch, cameraDrag.Distance).ApplyTo(camera);
            }
            else
            {
                cameraDrag.Yaw += dx * ModelCameraPresets.LookDegreesPerPixel;
                cameraDrag.Pitch = ModelCameraPresets.ClampPitch(cameraDrag.Pitch - dy * ModelCameraPresets.LookDegreesPerPixel);
                ModelCameraPresets.TurnInPlace(camera.Position, camera.LookDirection, cameraDrag.Yaw, cameraDrag.Pitch).ApplyTo(camera);
            }
        }

        private void EndCameraDrag()
        {
            if (cameraDrag is null)
            {
                return;
            }

            cameraDrag = null;
            if (Viewport.IsMouseCaptured)
            {
                Viewport.ReleaseMouseCapture();
            }
        }

        /// <summary>
        /// 滚轮缩放由视口自己接管：在隧道阶段先一步处理并标记 Handled，事件不再传到 Helix 的缩放器
        /// （它没有上下限、带惯性且步长按指数衰减）。所有滚轮事件都一律接管并标记 Handled，带修饰键的也一样。
        /// </summary>
        private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            ZoomByWheel(e.Delta);
            e.Handled = true;
        }

        /// <summary>
        /// 滚轮缩放：向上（正 delta）拉近，每格固定走 <see cref="ModelCameraPresets.ZoomStepPerNotch"/> 格，
        /// 离注视点的距离夹在 [<see cref="ModelCameraPresets.MinZoomDistance"/>, <see cref="ModelCameraPresets.MaxZoomDistance"/>] 内
        /// （有室内小景时上限用 <see cref="ModelCameraPresets.StageMaxZoomDistance"/>，否则大房间取景后滚轮会被拉回 12 格）。
        /// 注视模式绕固定锚点（盔甲架身体中心；没有模型时退回小景中心）收放距离；自由视角沿当前视线前后移动。
        /// </summary>
        private void ZoomByWheel(int delta)
        {
            if (delta == 0)
            {
                return;
            }
            StopCameraTurn();

            double notches = delta / 120.0;
            Point3D target = CameraAnchor;
            double maxDistance = Stage is not null ? ModelCameraPresets.StageMaxZoomDistance : ModelCameraPresets.MaxZoomDistance;

            if (ViewMode == ModelCameraMode.Watch)
            {
                Vector3D offset = camera.Position - target;
                double distance = offset.Length;
                if (distance < 1e-9)
                {
                    return;
                }

                double zoomed = ModelCameraPresets.ZoomedDistance(distance, notches, maxDistance);
                if (Math.Abs(zoomed - distance) < 1e-9)
                {
                    return;
                }

                ModelCameraPresets.Orbit(target, ModelCameraPresets.YawOf(offset), ModelCameraPresets.PitchOf(offset), zoomed)
                    .ApplyTo(camera);
            }
            else
            {
                camera.Position = ModelCameraPresets.ZoomedPosition(camera.Position, camera.LookDirection, target, notches, maxDistance);
            }
        }

        /// <summary>
        /// 从模板里取到右下角视角立方体并接上点击响应。Helix 的 ViewCube 自带「点了面就改相机再抛 Clicked」，
        /// 这里要在点击前留机位快照、在 Clicked 里清掉它自带的动画再换成自己的插值。模板没暴露 ViewCube 控件本身，
        /// 只能从模板部件 PART_ViewCubeViewport 的 3D 子元素里取。
        /// </summary>
        private void AttachViewCube()
        {
            if (viewCubeAttached)
            {
                return;
            }
            Viewport.ApplyTemplate();
            if (Viewport.Template?.FindName("PART_ViewCubeViewport", Viewport) is not Viewport3D host)
            {
                return;
            }

            ViewCubeVisual3D cube = null;
            foreach (Visual3D child in host.Children)
            {
                if (child is ViewCubeVisual3D found)
                {
                    cube = found;
                    break;
                }
            }
            if (cube is null)
            {
                return;
            }

            // Helix 的模板把立方体的 IsEnabled 绑在视口的 IsRotationEnabled 上；视口为了自己接管旋转把它关了，
            // 这条绑定会连带把面点击也禁掉（FaceMouseLeftButtonDown 第一行就 return）。摘掉它，
            // 让面点击只归这里「只有注视模式响应」的规则管。
            BindingOperations.ClearBinding(cube, ViewCubeVisual3D.IsEnabledProperty);
            cube.IsEnabled = true;

            host.PreviewMouseLeftButtonDown += OnViewCubePreviewMouseLeftButtonDown;
            cube.Clicked += OnViewCubeClicked;
            viewCubeAttached = true;
            PreviewLog.Write("[视角立方体] 点击已接线");
        }

        private void OnViewCubePreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Helix 自带的点击处理会在同步抛 Clicked 之前就改相机并启动 500ms 动画，先留一份点击前的机位。
            cubeClickSnapshot = new CameraFrame(camera.Position, camera.LookDirection, camera.UpDirection);
            cubeClickSnapshotValid = true;

            // 只有注视模式响应面点击；自由视角吞掉这次点击，Helix 自己也不动相机。
            if (ViewMode != ModelCameraMode.Watch)
            {
                e.Handled = true;
            }
        }

        private void OnViewCubeClicked(object sender, ViewCubeVisual3D.ClickedEventArgs e)
        {
            if (!cubeClickSnapshotValid)
            {
                return;
            }

            cubeClickSnapshotValid = false;
            // 清掉 Helix 自带的相机动画：它把 LookDirection.Length 当距离，而注视模式的长度本身就是离注视点距离，
            // 直接放行会把相机吸到身体中心。先恢复点击前的机位，自由视角到这里就结束（相机不动）。
            camera.BeginAnimation(PerspectiveCamera.PositionProperty, null);
            camera.BeginAnimation(PerspectiveCamera.LookDirectionProperty, null);
            camera.BeginAnimation(PerspectiveCamera.UpDirectionProperty, null);
            CameraFrame from = cubeClickSnapshot;
            from.ApplyTo(camera);
            if (ViewMode != ModelCameraMode.Watch)
            {
                return;
            }

            Point3D anchor = CameraAnchor;
            Vector3D offset = from.Position - anchor;
            double distance = offset.Length;
            if (distance < 1e-6)
            {
                return;
            }

            (double toYaw, double toPitch) = ModelCameraPresets.OrbitAnglesFor(e.LookDirection, e.UpDirection);
            StartCameraTurn(new CameraTurn
            {
                Anchor = anchor,
                FromYaw = ModelCameraPresets.YawOf(offset),
                FromPitch = ModelCameraPresets.PitchOf(offset),
                ToYaw = toYaw,
                ToPitch = toPitch,
                Distance = distance,
            });
            PreviewLog.Write("[视角立方体] 注视模式点击 目标方位=" + PreviewLog.Number(toYaw)
                + "° 俯仰=" + PreviewLog.Number(toPitch) + "° 距离=" + PreviewLog.Number(distance));
        }

        private void StartCameraTurn(CameraTurn turn)
        {
            StopCameraTurn();
            cameraTurn = turn;
            cameraTurnClock.Restart();
            if (cameraTurnTimer is null)
            {
                cameraTurnTimer = new DispatcherTimer(DispatcherPriority.Render)
                {
                    Interval = TimeSpan.FromMilliseconds(15),
                };
                cameraTurnTimer.Tick += OnCameraTurnTick;
            }
            cameraTurnTimer.Start();
        }

        private void OnCameraTurnTick(object sender, EventArgs e)
        {
            if (cameraTurn is null)
            {
                cameraTurnTimer?.Stop();
                return;
            }

            double progress = cameraTurnClock.Elapsed.TotalMilliseconds / ModelCameraPresets.ViewCubeTurnMilliseconds;
            bool finished = progress >= 1;
            ModelCameraPresets.OrbitTransition(cameraTurn.Anchor, cameraTurn.FromYaw, cameraTurn.FromPitch,
                cameraTurn.ToYaw, cameraTurn.ToPitch, cameraTurn.Distance, progress).ApplyTo(camera);
            if (finished)
            {
                StopCameraTurn();
            }
        }

        /// <summary>中断正在进行的视角立方体插值（开始拖拽/滚轮缩放/重置/切场景/切机位时调用）。</summary>
        private void StopCameraTurn()
        {
            if (cameraTurn is null)
            {
                return;
            }
            cameraTurn = null;
            cameraTurnTimer?.Stop();
            cameraTurnClock.Reset();
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (cameraDrag is not null)
            {
                UpdateCameraDrag(e);
                return;
            }
            if (ringDrag is null)
            {
                UpdateHover(e.GetPosition(Viewport));
                return;
            }
            if (e.LeftButton is not MouseButtonState.Pressed)
            {
                EndDrag();
                return;
            }

            if (!TryPlanePoint(e.GetPosition(Viewport), ringDrag.Center, ringDrag.Normal, out Point3D onPlane))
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

        private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => EndDrag();

        private void EndDrag()
        {
            if (ringDrag is null)
            {
                return;
            }

            PreviewLog.Write("[环] 拖拽结束 部位=" + ringDrag.Part + " 轴=" + ringDrag.Axis
                + " 起始角=" + PreviewLog.Number(ringDrag.StartDegrees) + "° 累计=" + PreviewLog.Number(ringDrag.AccumulatedRadians) + " rad");
            ringDrag = null;
            if (Viewport.IsMouseCaptured)
            {
                Viewport.ReleaseMouseCapture();
            }
            ApplyRingOpacity();
            DragCompleted?.Invoke();
        }

        /// <summary>命中测试先看有没有点到旋转环；点中返回它对应的轴。</summary>
        private RotationRingAxis? HitRing(Point position)
        {
            if (ringModels.Count == 0)
            {
                return null;
            }

            foreach (Viewport3DHelper.HitResult hit in Viewport3DHelper.FindHits(Viewport.Viewport, position))
            {
                if (hit.Model is GeometryModel3D model && ringModels.TryGetValue(model, out RotationRingAxis axis))
                {
                    return axis;
                }
            }
            return null;
        }

        /// <summary>命中测试拿到的 <see cref="Model3D"/> 换回部位；没点中任何部位就是 null。</summary>
        private PartVisual HitPart(Point position)
        {
            if (Scene is null)
            {
                return null;
            }

            foreach (Viewport3DHelper.HitResult hit in Viewport3DHelper.FindHits(Viewport.Viewport, position))
            {
                if (hit.Model is null)
                {
                    continue;
                }

                PartVisual part = Scene.Locate(hit.Model);
                if (part is not null)
                {
                    return part;
                }
            }
            return null;
        }
    }
}
