using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using CBHK.Model.Preview;
using CBHK.Utility;
using CBHK.Utility.Data;
using CommunityToolkit.Mvvm.Input;
using HelixToolkit.Maths;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using DxCameraMode = HelixToolkit.SharpDX.CameraMode;
using DxGroupModel = HelixToolkit.Wpf.SharpDX.GroupModel3D;
using DxMaterial = HelixToolkit.Wpf.SharpDX.Material;
using DxPerspectiveCamera = HelixToolkit.Wpf.SharpDX.PerspectiveCamera;

namespace CBHK.CustomControl.ThreeD
{
    /// <summary>
    /// 通用模型视口：左列的 3D 预览区，各类生成器与将来的展示实体共用。
    /// <para>
    /// 它只认通用 <see cref="PreviewAssembly"/>（部件节点、材质、可见性、轮廓）与视口自身的相机、输入、灯光、室内小景，
    /// 不认识具体业务，也不持有撤销栈。
    /// </para>
    /// <para>
    /// 场景是依赖属性，单向下发；换成新装配会摘掉旧根节点、重新订阅事件并复位机位。
    /// 只保留两种机位：注视（Watch）借 Helix 的 <c>Inspect</c> 语义绕模型转，自由视角（Free）借
    /// <c>WalkAround</c> 原地转头加移动。右击拖拽由控件自己算：注视模式固定锚点绕轨，自由视角原地转头。
    /// 滚轮缩放独立实现，带固定上下限与固定步长；视角立方体与坐标轴用 Helix 内置控件。
    /// </para>
    /// <para>
    /// 派生视口可通过 <see cref="OnViewportLeftButtonDown"/>、<see cref="OnViewportPointerMove"/> 等钩子先处理指针输入，
    /// 并在 <see cref="OnSceneChanging"/> / <see cref="OnSceneAttached"/> / <see cref="OnAttachedSceneLayoutChanged"/> 中扩展自己的场景交互。
    /// </para>
    /// </summary>
    public partial class PreviewViewport : UserControl
    {
        private readonly DxPerspectiveCamera camera = new();

        private CameraDrag cameraDrag;
        private DxGroupModel attachedRoot;
        private PreviewAssembly attachedScene;
        private bool outlineDirty;
        private readonly DxGroupModel lightRoot = new();
        private readonly DispatcherTimer lightTimer;

        /// <summary>一次右击拖拽的状态：注视模式记固定锚点、距离与方位/俯仰；自由视角只记方位/俯仰（位置每帧读相机的当前值，键盘移动不会被拖拽抹掉）。</summary>
        private sealed class CameraDrag
        {
            public Point Last;
            public Point3D Anchor;
            public double Distance;
            public double Yaw;
            public double Pitch;
        }

        public PreviewViewport()
        {
            InitializeComponent();

            if (Viewport.EffectsManager is null)
            {
                Viewport.EffectsManager = new HelixToolkit.SharpDX.DefaultEffectsManager();
            }
            ModelCameraPresets.ApplyLens(camera, 1, 1);
            // 模型与室内小景共用同一个 Viewport3DX 和同一台相机；灯光统一挂在 lightRoot 下，由 ApplyLighting 重建（见 ModelLighting）。
            Viewport.Items.Add(lightRoot);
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
            Viewport.CameraMode = DxCameraMode.Inspect;
            // 旋转改由本控件自己算：Helix 的 Turntable 没有俯仰限位，还会绕当前目标点转。
            Viewport.IsRotationEnabled = false;
            Viewport.IsPanEnabled = false;
            Viewport.IsZoomEnabled = false;
            Viewport.PreviewMouseDown += OnPreviewMouseDown;
            PreviewMouseWheel += OnPreviewMouseWheel;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            Viewport.PreviewKeyDown += OnViewportPreviewKeyDown;
            Viewport.AddHandler(MouseLeftButtonDownEvent, new MouseButtonEventHandler(OnMouseLeftButtonDown), true);
            Viewport.AddHandler(MouseMoveEvent, new MouseEventHandler(OnMouseMove), true);
            Viewport.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler(OnMouseLeftButtonUp), true);
            Viewport.AddHandler(MouseRightButtonUpEvent, new MouseButtonEventHandler((_, _) => EndCameraDrag()), true);
            Viewport.AddHandler(MouseLeaveEvent, new MouseEventHandler((_, _) => OnViewportPointerLeave()), true);
            Viewport.LostMouseCapture += (_, _) => OnViewportLostCapture();

            SetViewModeCommand = new RelayCommand<ModelCameraMode>(mode => ViewMode = mode);
            ResetCameraCommand = new RelayCommand(ResetCamera);
            TogglePreviewMenuCommand = new RelayCommand(ToggleMenu);
            ToggleNaturalLightCommand = new RelayCommand(ToggleNaturalLight);
            ToggleKeepSceneOnTopCommand = new RelayCommand(ToggleKeepSceneOnTop);
        }

        #region 依赖属性

        /// <summary>要显示的通用装配。换场景会摘掉旧的根节点、按当前状态应用附加变换并复位机位。</summary>
        public static readonly DependencyProperty SceneProperty = DependencyProperty.Register(
            nameof(Scene), typeof(PreviewAssembly), typeof(PreviewViewport),
            new PropertyMetadata(null, OnSceneChanged));

        public static readonly DependencyProperty ViewModeProperty = DependencyProperty.Register(
            nameof(ViewMode), typeof(ModelCameraMode), typeof(PreviewViewport),
            new PropertyMetadata(ModelCameraMode.Watch, OnViewModeChanged));

        /// <summary>遮罩层（机位按钮）是否显示。用可见性而不是布尔，省掉一次转换器。</summary>
        public static readonly DependencyProperty MenuVisibilityProperty = DependencyProperty.Register(
            nameof(MenuVisibility), typeof(Visibility), typeof(PreviewViewport),
            new PropertyMetadata(Visibility.Visible));

        /// <summary>底层室内小景；null 时不显示小景（旧行为）。不参与轮廓与点击命中。</summary>
        public static readonly DependencyProperty StageProperty = DependencyProperty.Register(
            nameof(Stage), typeof(PreviewStage), typeof(PreviewViewport),
            new PropertyMetadata(null, OnStageChanged));

        /// <summary>是否开启自然光（六向平行灯）；关闭后只剩六向极暗底光与小景灯具的点光源。</summary>
        public static readonly DependencyProperty NaturalLightEnabledProperty = DependencyProperty.Register(
            nameof(NaturalLightEnabled), typeof(bool), typeof(PreviewViewport),
            new PropertyMetadata(true, OnNaturalLightChanged));

        /// <summary>是否让模型与其附加视觉（盔甲等）盖在小景之上、不被场景遮挡；默认关闭。</summary>
        public static readonly DependencyProperty KeepSceneOnTopProperty = DependencyProperty.Register(
            nameof(KeepSceneOnTop), typeof(bool), typeof(PreviewViewport),
            new PropertyMetadata(false, OnKeepSceneOnTopChanged));

        /// <summary>火把光照等级（0..14），变化后按增益曲线重新合成小景的运行时图集光照。</summary>
        public static readonly DependencyProperty TorchLightLevelProperty = DependencyProperty.Register(
            nameof(TorchLightLevel), typeof(int), typeof(PreviewViewport),
            new PropertyMetadata(PreviewStage.TorchMaxLightLevel, OnLightLevelChanged, CoerceTorchLightLevel));

        /// <summary>灯笼光照等级（0..15）。</summary>
        public static readonly DependencyProperty LanternLightLevelProperty = DependencyProperty.Register(
            nameof(LanternLightLevel), typeof(int), typeof(PreviewViewport),
            new PropertyMetadata(PreviewStage.LanternMaxLightLevel, OnLightLevelChanged, CoerceLanternLightLevel));

        /// <summary>单根蜡烛光照等级（0..3）。</summary>
        public static readonly DependencyProperty CandleLightLevelProperty = DependencyProperty.Register(
            nameof(CandleLightLevel), typeof(int), typeof(PreviewViewport),
            new PropertyMetadata(PreviewStage.CandleMaxLightLevel, OnLightLevelChanged, CoerceCandleLightLevel));

        /// <summary>壁炉篝火光照等级（0..15）。</summary>
        public static readonly DependencyProperty FireplaceLightLevelProperty = DependencyProperty.Register(
            nameof(FireplaceLightLevel), typeof(int), typeof(PreviewViewport),
            new PropertyMetadata(PreviewStage.FireplaceMaxLightLevel, OnLightLevelChanged, CoerceFireplaceLightLevel));

        public PreviewAssembly Scene
        {
            get => (PreviewAssembly)GetValue(SceneProperty);
            set => SetValue(SceneProperty, value);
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

        public bool KeepSceneOnTop
        {
            get => (bool)GetValue(KeepSceneOnTopProperty);
            set => SetValue(KeepSceneOnTopProperty, value);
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

        public ICommand SetViewModeCommand { get; }

        public ICommand ResetCameraCommand { get; }

        public ICommand TogglePreviewMenuCommand { get; }

        public ICommand ToggleNaturalLightCommand { get; }

        public ICommand ToggleKeepSceneOnTopCommand { get; }

        /// <summary>当前挂载的通用装配。派生视口按具体场景类型读取。</summary>
        protected PreviewAssembly AttachedScene => attachedScene;

        protected DxPerspectiveCamera ViewportCamera => camera;

        protected Viewport3DX ViewHost => Viewport;

        /// <summary>最近一次算出的整份发光轮廓（2D 像素坐标）；不发光或整份隐藏时为 null。门禁与探针按它核对。</summary>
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
        /// 把机位拉回起始位置：挂了小景时整个房间都收进画面，同时注视点优先落回模型身体中心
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

        private static void OnSceneChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((PreviewViewport)d).AttachScene(e.NewValue as PreviewAssembly);
        }

        private static void OnStageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((PreviewViewport)d).AttachStage(e.OldValue as PreviewStage, e.NewValue as PreviewStage);
        }

        private static void OnNaturalLightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((PreviewViewport)d).ApplyLighting();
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
            ((PreviewViewport)d).ScheduleLightLevels();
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

        private static void OnKeepSceneOnTopChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((PreviewViewport)d).ApplyRenderOnTop();
        }

        private void ToggleKeepSceneOnTop() => KeepSceneOnTop = !KeepSceneOnTop;

        /// <summary>把当前置顶开关下发给挂着的装配；换场景时 AttachScene 会再同步一次。</summary>
        private void ApplyRenderOnTop()
        {
            if (attachedScene is not null)
            {
                attachedScene.RenderOnTop = KeepSceneOnTop;
            }
        }

        private void ApplyLighting()
        {
            // 小景材质全部是 EnableUnLit 的无光照材质（光照已烘进运行时图集，非发光抠图面也在图集里），这里的灯光只照模型与附加视觉。
            // 主视口再叠一层按灯具等级缩放的正面反弹平行光：小景的灯都在墙上，模型可见面拿不到直射点光。
            // 底光由 ModelLighting 的六向平行灯承担（Helix 环境光为加色且不乘贴图，会污染受光贴图）。
            ModelLighting.ApplyForModel(lightRoot.Children, NaturalLightEnabled, Stage);
            Stage?.SetNaturalLight(NaturalLightEnabled);
        }

        /// <summary>换小景：只动底层小景视口；已有模型时重新取景（没有模型时等 Scene 挂上再取景）。</summary>
        private void AttachStage(PreviewStage oldStage, PreviewStage next)
        {
            if (oldStage is not null)
            {
                Viewport.Items.Remove(oldStage.Root);
            }
            if (next is not null)
            {
                Viewport.Items.Add(next.Root);
            }
            ApplyLightLevels();
            ApplyLighting();
            if (Scene is not null || Stage is not null)
            {
                ResetCamera();
            }
        }

        private static void OnViewModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            PreviewViewport viewport = (PreviewViewport)d;
            bool free = (ModelCameraMode)e.NewValue == ModelCameraMode.Free;
            viewport.Viewport.CameraMode = free
                ? DxCameraMode.WalkAround
                : DxCameraMode.Inspect;
            // 右下角的视角立方体只在注视模式有用，自由视角下隐藏（模板把 PART_ViewCubeViewport 的可见性绑到 ShowViewCube）。
            viewport.Viewport.ShowViewCube = !free;
            viewport.ResetCamera();
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            SubscribeScene();
            CompositionTarget.Rendering -= OnFrameRendering;
            CompositionTarget.Rendering += OnFrameRendering;
            RefreshOutline();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            lightTimer.Stop();
            StopCameraTurn();
            OnViewportLostCapture();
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

        private void AttachScene(PreviewAssembly value)
        {
            // 换一份模型。旧的根节点会被摘掉，新的按当前状态应用附加变换。
            // 先完整收尾进行中的相机插值：旧场景的捕获不能活过场景替换。
            EndCameraDrag();
            StopCameraTurn();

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
                Viewport.Items.Remove(attachedRoot);
                attachedRoot = null;
            }

            // 清场：派生视口在这里收尾自己的拖拽、选中与叠加物。
            OnSceneChanging();
            if (value is null)
            {
                outlineDirty = false;
                UpdateOutline();
                return;
            }

            attachedScene = value;
            // 置顶是视口级开关：新挂上的装配（含随后挂载的盔甲）都按当前开关写深度偏移。
            value.RenderOnTop = KeepSceneOnTop;
            // 卸载期间只记引用、不订阅，等 Loaded 再补一次；加载中换场景立即订阅一次。
            if (IsLoaded)
            {
                SubscribeScene();
            }
            attachedRoot = value.Root;
            Viewport.Items.Add(attachedRoot);
            // 派生视口在这里把自己的当前姿态/状态套到新场景上，再统一取景与更新轮廓。
            OnSceneAttached();
            ResetCamera();
            RefreshOutline();
        }

        private void OnSceneLayoutChanged(object sender, EventArgs e) => OnAttachedSceneLayoutChanged();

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
        /// 重算整份轮廓并贴到视口下面。相机拖拽、视角立方体动画、自由视角移动都会改相机，
        /// 这里不在每条变更通知里同步重算，而是标脏后由 CompositionTarget.Rendering 每帧最多重算一次。
        /// </summary>
        private void UpdateOutline()
        {
            Geometry geometry = attachedScene?.BuildOutline(camera, Viewport.ActualWidth, Viewport.ActualHeight);
            OutlinePath.Data = geometry;
            OutlinePath.Visibility = geometry is null ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// 把键盘焦点收进视口（HelixToolkit.SharpDX 的 Viewport3DX 内置相机键位）。它只在收到 MouseDown 时自己 Focus()，
        /// 而视口的左右键都会被本控件先一步接管（Handled），不手动收焦点的话 W/A/S/D/Q 根本到不了它。
        /// </summary>
        protected void FocusViewportInput()
        {
            Viewport.Focus();
            Keyboard.Focus(Viewport);
        }

        /// <summary>
        /// 自由视角的下降键：Viewport3DX 的键位里只有 Q（上升）/ Z（下降），没有 E。
        /// 这里照它 Q 的算法补一个反方向的力（Ctrl 减速，惯性衰减仍走 Viewport3DX 自己那套），只在自由视角生效。
        /// </summary>
        private void OnViewportPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.E || e.Handled || ViewMode != ModelCameraMode.Free)
            {
                return;
            }

            double factor = (Keyboard.Modifiers & ModifierKeys.Control) != 0 ? 0.25 : 1;
            Viewport.AddMoveForce(new Vector3D(0, -0.1 * factor, 0));
            e.Handled = true;
        }

        #region 派生扩展钩子
        /// <summary>换场景、摘旧根节点之后、挂新场景之前调用；派生类在这里结束自己的拖拽并清理叠加物。</summary>
        protected virtual void OnSceneChanging()
        {
        }

        /// <summary>新场景根节点已挂进视口并订阅事件之后、取景之前调用；派生类在这里应用当前姿态或其它状态。</summary>
        protected virtual void OnSceneAttached()
        {
        }

        /// <summary>当前场景发出 LayoutChanged 时调用（例如根节点缩放改变）。</summary>
        protected virtual void OnAttachedSceneLayoutChanged()
        {
        }

        /// <summary>派生类是否正进行自己的拖拽（例如旋转环）；为 true 时右键不启动相机拖动。</summary>
        protected virtual bool IsExternalDragActive => false;

        /// <summary>左键按下（已先聚焦视口）。返回 true 表示已处理并标记 Handled；返回 false 让视口继续默认处理。</summary>
        protected virtual bool OnViewportLeftButtonDown(Point position) => false;

        /// <summary>鼠标移动（未在相机右拖拽中）。<paramref name="leftButtonPressed"/> 为当前左键状态。</summary>
        protected virtual void OnViewportPointerMove(Point position, bool leftButtonPressed)
        {
        }

        /// <summary>左键抬起。</summary>
        protected virtual void OnViewportLeftButtonUp()
        {
        }

        /// <summary>鼠标离开视口。</summary>
        protected virtual void OnViewportPointerLeave()
        {
        }

        /// <summary>视口丢失鼠标捕获；默认结束相机拖动，派生类先结束自己的拖拽再调用基类实现。</summary>
        protected virtual void OnViewportLostCapture()
        {
            EndCameraDrag();
        }
        #endregion

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            FocusViewportInput();
            Point position = e.GetPosition(Viewport);
            if (OnViewportLeftButtonDown(position))
            {
                e.Handled = true;
            }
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
            if (IsExternalDragActive || cameraDrag is not null)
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

        /// <summary>注视模式的环绕/缩放锚点：模型身体中心；没有模型时才退回小景中心。</summary>
        private Point3D CameraAnchor
            => Scene is not null
                ? ModelCameraPresets.Target(Scene.Bounds)
                : Stage is not null
                    ? ModelCameraPresets.Target(Stage.Bounds)
                    : new Point3D(0, 0, 0);

        /// <summary>右击按下：注视模式把固定锚点记为模型身体中心（没有模型时退回小景中心）；自由视角原地转头。</summary>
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
        /// 注视模式绕固定锚点（模型身体中心；没有模型时退回小景中心）收放距离；自由视角沿当前视线前后移动。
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

        /// <summary>中断相机上可能残留的动画（开始拖拽/滚轮缩放/重置/切场景/切机位时调用）。</summary>
        protected void StopCameraTurn()
        {
            camera.BeginAnimation(DxPerspectiveCamera.PositionProperty, null);
            camera.BeginAnimation(DxPerspectiveCamera.LookDirectionProperty, null);
            camera.BeginAnimation(DxPerspectiveCamera.UpDirectionProperty, null);
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (cameraDrag is not null)
            {
                UpdateCameraDrag(e);
                return;
            }
            OnViewportPointerMove(e.GetPosition(Viewport), e.LeftButton is MouseButtonState.Pressed);
        }

        private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => OnViewportLeftButtonUp();
    }
}
