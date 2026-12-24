using CBHK.Model.Data;
using CBHK.Model.Generator.FireworkRokect;
using CBHK.Model.Preview;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual;
using CBHK.Utility.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;
using CBHK.Utility.Visual.FireworkRocket.Models;
using CBHK.Utility.Visual.FireworkRocket.Simulation;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace CBHK.ViewModel.Component.FireworkRocket
{
    public partial class PreviewExplosionViewModel : ObservableObject
    {
        #region Field
        /// <summary>
        /// 粒子光点在屏幕上的尺寸（像素），不随窗口放大而变糊
        /// </summary>
        const double particlePixelWidth = 3.2;
        const double particlePixelHeight = 4.0;
        /// <summary>
        /// 烟花上升高度倍率
        /// </summary>
        public int FireworkFlyHeight = 10;
        /// <summary>
        /// 预览窗口默认视口尺寸：窗口 800x450 减去 30 高的标题栏
        /// </summary>
        const double defaultViewportWidth = 800;
        const double defaultViewportHeight = 420;
        /// <summary>
        /// 预览粒子场固定随机种子，保证每次预览的形状和配色可复现
        /// </summary>
        const int previewSeed = 42;
        /// <summary>
        /// 每单位 Flight Duration 对应的火箭上升时长（秒），与实际高度倍率配合保持约 20 格/秒的上升速度
        /// </summary>
        const double rocketSecondsPerFlightUnit = 0.5;
        /// <summary>
        /// 从爆炸点展开到最终形状的时长（秒）
        /// </summary>
        const double expansionDuration = 0.8;
        /// <summary>
        /// 粒子用淡出颜色渐隐到消失的时长（秒）
        /// </summary>
        const double fadeOutDuration = 0.5;
        /// <summary>
        /// 拖尾副本从发射时刻起的存活时长（秒）
        /// </summary>
        const double trailLifetimeSeconds = 0.5;
        /// <summary>
        /// 爆炸闪光球从出现到消失的时长（秒）
        /// </summary>
        const double flashDuration = 0.2;
        /// <summary>
        /// 爆炸闪光球最大半径（世界单位，即 3 个方块）
        /// </summary>
        const double flashMaxRadius = 3.0;
        /// <summary>
        /// 仿真固定步长：任意时间定位都按相同步长重放，来回拖动收束结果完全一致
        /// </summary>
        const double simulationStep = 1.0 / 120.0;
        /// <summary>
        /// 拖尾副本的发射间隔（仿真步数）：每 10 步（约 0.0833s）在原粒子当前位置复制一份静态拖尾
        /// </summary>
        const int trailEmissionStepInterval = 10;
        /// <summary>
        /// 闪烁时间槽长度（秒）：每 10 个仿真步重新决定一次各成员显隐
        /// </summary>
        const double flickerSlotDuration = trailEmissionStepInterval * simulationStep;
        /// <summary>
        /// 闪烁隐藏阈值（0..1000）：哈希值小于该阈值的成员在当前时间槽隐藏
        /// </summary>
        const int flickerHideThreshold = 350;
        /// <summary>
        /// 淡出下坠加速度（世界单位/秒²），仅作用于勾选拖尾时的主粒子
        /// </summary>
        const double trailFallAcceleration = 4.5;
        const double initialCameraYaw = 45;
        static readonly double initialCameraPitch = Math.Asin(1 / Math.Sqrt(3)) * 180 / Math.PI;
        /// <summary>
        /// Helix 视口允许的缩放距离区间（世界单位）：近处可观察结构但不会钻进粒子团，远处仍能看全草地与烟花
        /// </summary>
        const double minCameraDistance = 10;
        const double maxCameraDistance = 120;
        /// <summary>
        /// 烟花爆炸粒子渲染组，展开阶段由 ParticleContent 显示到视口里
        /// </summary>
        public Model3DGroup ParticleContainer { get; }
        /// <summary>
        /// 粒子四边形共享的屏幕像素尺寸缩放，窗口缩放时按当前投影比例换算成世界尺寸
        /// </summary>
        private readonly ScaleTransform3D particleScale = new(0.2, 0.25, 1);
        /// <summary>
        /// 所有粒子共用的公告板朝向，随轨道镜头更新，转到侧后方粒子光点仍正对镜头
        /// </summary>
        private readonly MatrixTransform3D billboardTransform = new();
        private readonly FireworkExplosionDataContext context;
        private readonly string fireworkModelRoot;
        private readonly Dispatcher dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        private IExplosionSimulation simulation;
        private IReadOnlyList<ParticleState> simulatedParticles;
        private readonly List<ParticleMember> mainMembers = [];
        private readonly List<ParticleMember> trailMembers = [];
        private readonly Dictionary<Color, ImageBrush> mainColorBrushes = [];
        private readonly Dictionary<Color, ImageBrush> fadeColorBrushes = [];
        private readonly SolidColorBrush flashBrush = new(Colors.White);
        private readonly ScaleTransform3D flashScale = new(0, 0, 0);
        private readonly TranslateTransform3D flashTranslate = new();
        private Model3D flashModel;
        private Point3D explosionOrigin;
        private DispatcherTimer playbackTimer;
        private Stopwatch playbackClock;
        private double playbackTime;
        private double lastTickSeconds;
        private double currentTimelineTime;
        private double cameraAnchorY = 1;
        private double orbitYawDegrees = initialCameraYaw;
        private bool cameraConstraintPending;
        private double viewportWidth = defaultViewportWidth;
        private double viewportHeight = defaultViewportHeight;
        private double appliedMainOpacity = -1;
        private double appliedFadeOpacity = -1;
        private double appliedFlashOpacity = -1;
        private bool syncingCamera;
        private bool syncingTimeline;
        private Model3D fireworkModel;
        private double timelineSeconds;
        private string timelineText = "0.00";

        /// <summary>
        /// 一个可独立显隐的粒子成员：主粒子或某个发射时刻的静态拖尾副本
        /// </summary>
        private sealed class ParticleMember
        {
            public ParticleMember(TranslateTransform3D translate, ScaleTransform3D visibility, int flickerId, double emitTime)
            {
                Translate = translate;
                Visibility = visibility;
                FlickerId = flickerId;
                EmitTime = emitTime;
            }

            #region Property
            public TranslateTransform3D Translate { get; }
            public ScaleTransform3D Visibility { get; }
            public int FlickerId { get; }
            public double EmitTime { get; }
            public double Scale { get; set; } = 1;
            #endregion
        }
        #endregion

        #region Property
        [ObservableProperty]
        private string title = "预览烟花爆炸效果";

        /// <summary>
        /// 预览场景的 16 个草方块模型，顶/侧/底分别使用 FireworkRocketScene 下的三张纹理，由 Helix MeshBuilder 生成
        /// </summary>
        public Model3D GrassBlocksContent { get; }

        /// <summary>
        /// 烟花火箭模型；爆炸阶段置空以隐藏火箭贴图
        /// </summary>
        [ObservableProperty]
        private Model3D fireworkContent;

        /// <summary>
        /// 粒子整体显隐：升空前为空；有淡出颜色时淡出完毕后为空；无淡出颜色时展开完毕后保持可见
        /// </summary>
        [ObservableProperty]
        private Model3D particleContent;

        /// <summary>
        /// 爆炸闪光球：爆炸瞬间从火箭位置出现，0.2 秒内扩大并淡出，时间轴窗口外为空
        /// </summary>
        [ObservableProperty]
        private Model3D flashContent;

        /// <summary>
        /// Helix 视口绑定的相机；旋转/平移/缩放由 Helix 相机控制器驱动，时间轴只负责垂直锚点平移
        /// </summary>
        public PerspectiveCamera Camera { get; } = new() { FieldOfView = 45 };

        /// <summary>
        /// 有淡出颜色时是否启用展开后的渐隐
        /// </summary>
        private bool HasFadeColors => context.FadeColorList.Count > 0;

        /// <summary>
        /// 有效的 Flight Duration：非正数或非有限值按 1 个飞行刻度处理
        /// </summary>
        private double EffectiveFlightDuration
            => FireworkConfig.NormalizeDuration(context.Duration);

        /// <summary>
        /// 火箭从地面升到爆炸点的时长（秒），由 Flight Duration 决定
        /// </summary>
        private double RocketAscentDuration => rocketSecondsPerFlightUnit * EffectiveFlightDuration;

        /// <summary>
        /// 粒子完全展开的时刻（火箭贴图消失并执行爆炸的时刻，秒）
        /// </summary>
        private double ExpansionEndSeconds => RocketAscentDuration + expansionDuration;

        /// <summary>
        /// 开始换成淡出颜色并渐隐的时刻（秒）：展开完毕立即淡出，无主色停留延迟
        /// </summary>
        private double FadeStartSeconds => ExpansionEndSeconds;

        /// <summary>
        /// 淡出完毕、粒子消失的时刻（秒）
        /// </summary>
        private double FadeEndSeconds => FadeStartSeconds + fadeOutDuration;

        /// <summary>
        /// 滑块与数字框最大值：有淡出颜色时为淡出完毕时刻，无淡出颜色时为粒子展开完毕时刻（单位秒）
        /// </summary>
        public double ScrubMaxSeconds => HasFadeColors ? FadeEndSeconds : ExpansionEndSeconds;

        /// <summary>
        /// 当前时间轴位置（秒，0..当前最大值），滑块与自动播放共用
        /// </summary>
        public double TimelineSeconds
        {
            get => timelineSeconds;
            set
            {
                double clamped = SanitizeTimeline(value);
                if (syncingTimeline)
                {
                    timelineSeconds = clamped;
                    return;
                }
                if (Math.Abs(clamped - timelineSeconds) < 1e-9)
                {
                    return;
                }
                SeekFromUser(clamped);
            }
        }

        /// <summary>
        /// 数字框文本（两位小数秒数），合法输入直接定位时间轴，非法输入恢复当前值
        /// </summary>
        public string TimelineText
        {
            get => timelineText;
            set
            {
                string newText = value ?? string.Empty;
                if (timelineText == newText)
                {
                    return;
                }
                if (syncingTimeline)
                {
                    timelineText = newText;
                    return;
                }
                if (TryParseTimeline(newText, out double parsed))
                {
                    SeekFromUser(parsed);
                }
                else
                {
                    ResetTimelineText();
                }
            }
        }

        /// <summary>
        /// 烟花火箭模型的位置，升空阶段按时间轴直接设置高度
        /// </summary>
        public TranslateTransform3D FireworkModel { get; } = new() { OffsetX = 1.5, OffsetY = 1, OffsetZ = 1.5 };

        /// <summary>
        /// 绑在火箭变换上的不可见空对象：不含任何几何体，只作为聚焦相机的注视锚点
        /// </summary>
        public Model3DGroup RocketFocusAnchor { get; } = new();

        /// <summary>
        /// 空对象原点在世界空间的位置；火箭升空和回拖下落时它随火箭一起起落
        /// </summary>
        public Point3D RocketFocusPoint
        {
            get
            {
                Matrix3D matrix = RocketFocusAnchor.Transform is null ? Matrix3D.Identity : RocketFocusAnchor.Transform.Value;
                return matrix.Transform(new Point3D(0, 0, 0));
            }
        }
        #endregion

        #region Method
        /// <summary>
        /// 用当前分页的烟花数据构造预览视图模型
        /// </summary>
        public PreviewExplosionViewModel(FireworkExplosionDataContext context)
        {
            this.context = context;
            //每次预览都重建粒子容器，否则上一次的粒子会留在场景里
            ParticleContainer = new Model3DGroup();

            string sceneImageRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resource", "Common", "Image", "FireworkRocketScene");
            fireworkModelRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resource", "Common", "Model", "FireworkRocket");
            GrassBlocksContent = FireworkPreviewSceneFactory.CreateGrassBlocksModel(sceneImageRoot);
            fireworkModel = FireworkPreviewSceneFactory.CreateFireworkModel(fireworkModelRoot, FireworkModel);
            flashModel = FireworkPreviewSceneFactory.CreateFlashModel(flashBrush, flashScale, flashTranslate);
            FireworkContent = fireworkModel;
            RocketFocusAnchor.Transform = FireworkModel;
            Camera.Changed += Camera_Changed;
            ResetCamera();
        }

        private double GetFlyHeight() => FireworkFlyHeight * EffectiveFlightDuration;

        /// <summary>
        /// 当前形状在阻力下能达到的爆炸半径上限，用来给镜头取景留边
        /// </summary>
        private double GetExplosionRadius() => context.Shape switch
        {
            FireworkExplosionShape.SmallBall => 2.2,
            FireworkExplosionShape.None => 5.4,
            _ => 4.2,
        };

        private double SanitizeTimeline(double value)
        {
            return double.IsNaN(value) ? 0 : Math.Clamp(value, 0, ScrubMaxSeconds);
        }

        private static string FormatTimeline(double value)
            => value.ToString("0.00", CultureInfo.InvariantCulture);

        private static bool TryParseTimeline(string text, out double value)
        {
            string trimmed = text.Trim().TrimEnd('s', 'S').Trim();
            value = 0;
            if (trimmed.Length == 0)
            {
                return false;
            }
            bool parsed = double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
                || double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            return parsed && double.IsFinite(value);
        }

        private void ResetTimelineText()
        {
            syncingTimeline = true;
            timelineText = FormatTimeline(timelineSeconds);
            OnPropertyChanged(nameof(TimelineText));
            syncingTimeline = false;
        }

        private void UpdateTimelineText(double value)
        {
            string text = FormatTimeline(value);
            if (timelineText == text)
            {
                return;
            }
            syncingTimeline = true;
            timelineText = text;
            OnPropertyChanged(nameof(TimelineText));
            syncingTimeline = false;
        }

        private void SetTimelineDisplay(double value)
        {
            double clamped = SanitizeTimeline(value);
            if (Math.Abs(clamped - timelineSeconds) > 1e-9)
            {
                syncingTimeline = true;
                timelineSeconds = clamped;
                OnPropertyChanged(nameof(TimelineSeconds));
                syncingTimeline = false;
            }
            UpdateTimelineText(clamped);
        }

        /// <summary>
        /// 用户拖动滑块或在数字框提交后：暂停自动播放并直接定位到该时刻
        /// </summary>
        private void SeekFromUser(double value)
        {
            double clamped = SanitizeTimeline(value);
            StopPlaybackTimer();
            playbackTime = clamped;
            if (Math.Abs(timelineSeconds - clamped) > 1e-9)
            {
                timelineSeconds = clamped;
                OnPropertyChanged(nameof(TimelineSeconds));
            }
            UpdateTimelineText(clamped);
            ApplyTimeline(clamped);
        }















        /// <summary>
        /// 视口尺寸变化时只更新粒子像素缩放，不重置用户通过 Helix 调整好的相机。
        /// </summary>
        public void UpdateViewportSize(double width, double height)
        {
            if (double.IsNaN(width) || double.IsNaN(height) || width <= 0 || height <= 0)
            {
                return;
            }
            viewportWidth = width;
            viewportHeight = height;
            UpdateBillboardTransform();
            UpdateParticleScale();
        }

        /// <summary>
        /// 按初始朝向把草地平台与爆炸包围球完整装进画面所需的最小镜头距离。
        /// </summary>
        private double ComputeFitDistance()
        {
            double flyHeight = GetFlyHeight();
            double explosionRadius = GetExplosionRadius();
            Point3D explosionCenter = new(1.5, 1 + flyHeight, 1.5);

            //WPF 的 PerspectiveCamera.FieldOfView 是水平全视场角，竖直方向还要乘以视口高宽比
            double tanHalfHorizontal = Math.Tan(22.5 * Math.PI / 180);
            double tanHalfVertical = tanHalfHorizontal * viewportHeight / viewportWidth;
            const double verticalFill = 0.92;
            const double horizontalFill = 0.94;

            CameraFrame unitFrame = ModelCameraPresets.Orbit(explosionCenter, initialCameraYaw, initialCameraPitch, 1);
            Vector3D lookDirection = unitFrame.LookDirection;
            lookDirection.Normalize();
            Vector3D cameraUp = unitFrame.UpDirection;
            Vector3D cameraRight = Vector3D.CrossProduct(lookDirection, cameraUp);
            cameraRight.Normalize();

            double distance = 9;
            void FitPoint(Point3D point)
            {
                Vector3D offset = point - explosionCenter;
                double depth = Vector3D.DotProduct(offset, lookDirection);
                double vertical = Vector3D.DotProduct(offset, cameraUp);
                double horizontal = Vector3D.DotProduct(offset, cameraRight);
                distance = Math.Max(distance, Math.Abs(vertical) / (verticalFill * tanHalfVertical) - depth);
                distance = Math.Max(distance, Math.Abs(horizontal) / (horizontalFill * tanHalfHorizontal) - depth);
            }

            //草地平台 8 个角点
            for (int x = 0; x <= 4; x += 4)
            {
                for (int y = 0; y <= 1; y++)
                {
                    for (int z = 0; z <= 4; z += 4)
                    {
                        FitPoint(new Point3D(x, y, z));
                    }
                }
            }

            //爆炸包围球在屏幕横竖方向上的极值点，球面散开的三维形状要完整入镜
            FitPoint(explosionCenter + cameraUp * explosionRadius);
            FitPoint(explosionCenter - cameraUp * explosionRadius);
            FitPoint(explosionCenter + cameraRight * explosionRadius);
            FitPoint(explosionCenter - cameraRight * explosionRadius);
            return distance;
        }

        /// <summary>
        /// 每次预览从火箭落地的初始机位开始：初始水平/俯仰角与适配当前视口和形状的镜头距离。
        /// </summary>
        private void ResetCamera()
        {
            double distance = ComputeFitDistance();
            Point3D anchor = RocketFocusPoint;
            CameraFrame frame = ModelCameraPresets.Orbit(anchor, initialCameraYaw, initialCameraPitch, distance);
            syncingCamera = true;
            Camera.Position = frame.Position;
            Camera.LookDirection = frame.LookDirection;
            Camera.UpDirection = frame.UpDirection;
            syncingCamera = false;
            orbitYawDegrees = initialCameraYaw;
            cameraAnchorY = anchor.Y;
            UpdateBillboardTransform();
            UpdateParticleScale();
        }

        /// <summary>
        /// Helix 相机变化后：始终对准火箭上的空对象，并把俯仰与缩放距离夹紧到合法区间。
        /// 约束延迟到 Helix 完成本次旋转（LookDirection/Position/UpDirection 三项全部写完）后合并执行，
        /// 避免在 Helix 赋值中途重写相机导致极点处来回翻转。
        /// </summary>
        private void Camera_Changed(object sender, EventArgs e)
        {
            if (syncingCamera || cameraConstraintPending)
            {
                return;
            }
            cameraConstraintPending = true;
            dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(ApplyPendingCameraConstraint));
        }

        private void ApplyPendingCameraConstraint()
        {
            cameraConstraintPending = false;
            if (syncingCamera)
            {
                return;
            }
            ConstrainCameraOrbit();
            UpdateBillboardTransform();
            UpdateParticleScale();
        }

        /// <summary>
        /// 以火箭空对象为固定注视点重算相机：水平可转 360°，俯仰锁在 -90°..+90°（总计 180°），
        /// 距离限制在合理缩放区间内；任何 Helix 旋转/缩放最终都会回到看向空对象的轨道上。
        /// 连续俯仰角由 direction.Y=sin(P) 与 up.Y=cos(P) 的 atan2 恢复，越过 ±90° 极点时不会像 asin 那样折叠，
        /// 因而继续同向拖拽只会稳定停在极点，而不是翻转 yaw/up 后反复回弹。
        /// </summary>
        private void ConstrainCameraOrbit()
        {
            Point3D focus = RocketFocusPoint;
            Vector3D offset = Camera.Position - focus;
            double distance = offset.Length;
            if (double.IsNaN(distance) || double.IsInfinity(distance) || distance < 1e-6)
            {
                return;
            }
            Vector3D direction = offset / distance;
            Vector3D up = Camera.UpDirection;
            double upLength = up.Length;
            if (double.IsNaN(upLength) || double.IsInfinity(upLength) || upLength < 1e-6)
            {
                ApplyCameraOrbit(focus, ModelCameraPresets.YawOf(offset), ModelCameraPresets.ClampPitch(ModelCameraPresets.PitchOf(offset)), distance);
                return;
            }
            up /= upLength;
            double sinPitch = direction.Y;
            double cosPitch = up.Y;
            double pitchDegrees = Math.Abs(sinPitch) + Math.Abs(cosPitch) < 1e-9
                ? ModelCameraPresets.PitchOf(offset)
                : Math.Atan2(sinPitch, cosPitch) * 180 / Math.PI;
            Vector3D radial = new Vector3D(direction.X, 0, direction.Z) * cosPitch
                - new Vector3D(up.X, 0, up.Z) * sinPitch;
            double yaw;
            if (radial.Length > 1e-6)
            {
                yaw = Math.Atan2(radial.Z, radial.X) * 180 / Math.PI;
                orbitYawDegrees = yaw;
            }
            else
            {
                yaw = orbitYawDegrees;
            }
            ApplyCameraOrbit(focus, yaw, ModelCameraPresets.ClampPitch(pitchDegrees), distance);
        }

        private void ApplyCameraOrbit(Point3D focus, double yaw, double clampedPitch, double distance)
        {
            double clampedDistance = Math.Clamp(distance, minCameraDistance, maxCameraDistance);
            CameraFrame frame = ModelCameraPresets.Orbit(focus, yaw, clampedPitch, clampedDistance);
            syncingCamera = true;
            Camera.Position = frame.Position;
            Camera.LookDirection = frame.LookDirection;
            Camera.UpDirection = frame.UpDirection;
            syncingCamera = false;
        }

        /// <summary>用户拖拽视口：以火箭空对象为注视点，按鼠标位移环绕旋转（俯仰夹在 ±90°，距离不变）。</summary>
        public void OrbitCamera(double dx, double dy)
        {
            Point3D focus = RocketFocusPoint;
            Vector3D offset = Camera.Position - focus;
            double distance = offset.Length;
            if (double.IsNaN(distance) || double.IsInfinity(distance) || distance < 1e-6)
            {
                return;
            }
            double yaw = ModelCameraPresets.YawOf(offset) + dx * ModelCameraPresets.OrbitDegreesPerPixel;
            double pitch = ModelCameraPresets.ClampPitch(ModelCameraPresets.PitchOf(offset) + dy * ModelCameraPresets.OrbitDegreesPerPixel);
            orbitYawDegrees = yaw;
            ApplyCameraOrbit(focus, yaw, pitch, distance);
            UpdateBillboardTransform();
            UpdateParticleScale();
        }

        /// <summary>用户滚动滚轮：沿视线方向拉近/推远，距离夹在 [minCameraDistance, maxCameraDistance]。</summary>
        public void ZoomCamera(double notches)
        {
            if (Math.Abs(notches) < 1e-9)
            {
                return;
            }
            Point3D focus = RocketFocusPoint;
            Vector3D offset = Camera.Position - focus;
            double distance = offset.Length;
            if (double.IsNaN(distance) || double.IsInfinity(distance) || distance < 1e-6)
            {
                return;
            }
            double zoomed = Math.Clamp(distance * Math.Pow(0.9, notches), minCameraDistance, maxCameraDistance);
            ApplyCameraOrbit(focus, ModelCameraPresets.YawOf(offset), ModelCameraPresets.PitchOf(offset), zoomed);
            UpdateBillboardTransform();
            UpdateParticleScale();
        }

        /// <summary>
        /// 让火箭空对象随时间轴起落，并在高度变化时通知 Helix 更新固定旋转中心。
        /// </summary>
        private void UpdateRocketFocusPoint(double time)
        {
            double flyHeight = GetFlyHeight();
            double progress = Math.Clamp(time / RocketAscentDuration, 0, 1);
            SetRocketFocusHeight(1 + flyHeight * progress);
        }

        private void ResetRocketFocusPoint()
        {
            SetRocketFocusHeight(1);
        }

        private void SetRocketFocusHeight(double height)
        {
            if (Math.Abs(FireworkModel.OffsetY - height) <= 1e-9)
            {
                return;
            }
            FireworkModel.OffsetY = height;
            OnPropertyChanged(nameof(RocketFocusPoint));
        }

        /// <summary>
        /// 按时间轴更新火箭和空对象的高度：升空时向上，回拖时向下，爆炸后停在爆炸点；
        /// 空对象移动多少，相机就跟着平移多少，保持用户当前旋转角度与缩放距离不变。
        /// </summary>
        private void ApplyCameraAnchor()
        {
            Point3D focus = RocketFocusPoint;
            double deltaY = focus.Y - cameraAnchorY;
            if (Math.Abs(deltaY) <= 1e-9)
            {
                cameraAnchorY = focus.Y;
                return;
            }
            syncingCamera = true;
            Point3D movedPosition = new(Camera.Position.X, Camera.Position.Y + deltaY, Camera.Position.Z);
            Camera.Position = movedPosition;
            Camera.LookDirection = focus - movedPosition;
            syncingCamera = false;
            cameraAnchorY = focus.Y;
            UpdateBillboardTransform();
            UpdateParticleScale();
        }

        /// <summary>
        /// 让粒子公告板所在平面始终与屏幕平面平行，局部 Z 轴朝向镜头。
        /// </summary>
        private void UpdateBillboardTransform()
        {
            Vector3D look = Camera.LookDirection;
            double lookLengthSquared = look.LengthSquared;
            if (double.IsNaN(lookLengthSquared) || lookLengthSquared < 1e-12)
            {
                return;
            }
            look.Normalize();
            Vector3D up = Camera.UpDirection;
            double upLengthSquared = up.LengthSquared;
            if (double.IsNaN(upLengthSquared) || upLengthSquared < 1e-12)
            {
                return;
            }
            up.Normalize();
            Vector3D right = Vector3D.CrossProduct(look, up);
            double rightLengthSquared = right.LengthSquared;
            if (double.IsNaN(rightLengthSquared) || rightLengthSquared < 1e-12)
            {
                return;
            }
            right.Normalize();
            Vector3D cameraUp = Vector3D.CrossProduct(right, look);
            cameraUp.Normalize();
            Vector3D normal = -look;
            billboardTransform.Matrix = new Matrix3D(
                right.X, right.Y, right.Z, 0,
                cameraUp.X, cameraUp.Y, cameraUp.Z, 0,
                normal.X, normal.Y, normal.Z, 0,
                0, 0, 0, 1);
        }

        /// <summary>
        /// 按爆炸点到当前镜头的景深换算屏幕像素对应的世界尺寸；粒子像素随窗口亚线性放大，
        /// 正常窗口下光点保持细小清晰，放大窗口后也不会变成大团柔光。
        /// </summary>
        private void UpdateParticleScale()
        {
            Vector3D look = Camera.LookDirection;
            double distance = look.Length;
            if (double.IsNaN(distance) || double.IsInfinity(distance) || distance < 1e-6)
            {
                return;
            }
            Vector3D viewDirection = look / distance;
            Point3D explosionCenter = new(1.5, 1 + GetFlyHeight(), 1.5);
            double explosionDepth = Vector3D.DotProduct(explosionCenter - Camera.Position, viewDirection);
            if (explosionDepth <= 0 || double.IsNaN(explosionDepth))
            {
                return;
            }
            double tanHalfHorizontal = Math.Tan(22.5 * Math.PI / 180);
            double pixelsPerWorldUnit = viewportWidth / (2 * explosionDepth * tanHalfHorizontal);
            if (pixelsPerWorldUnit <= 0)
            {
                return;
            }
            double pixelScale = Math.Clamp(Math.Sqrt(viewportWidth / defaultViewportWidth), 0.8, 2.4);
            particleScale.ScaleX = particlePixelWidth * pixelScale / pixelsPerWorldUnit;
            particleScale.ScaleY = particlePixelHeight * pixelScale / pixelsPerWorldUnit;
        }

        /// <summary>
        /// 启动时间轴：从火箭落地开始自动播放到时间轴终点（有淡出颜色时淡出消失，无淡出颜色时展开完毕），窗口显示后调用
        /// </summary>
        public void StartPreview()
        {
            StopPreview();
            PrepareParticles();
            fireworkModel ??= FireworkPreviewSceneFactory.CreateFireworkModel(fireworkModelRoot, FireworkModel);
            playbackTime = 0;
            currentTimelineTime = 0;
            SetTimelineDisplay(0);
            ResetCamera();
            ApplyTimeline(0);
            StartPlaybackTimer();
        }

        /// <summary>
        /// 用户开始编辑时间轴数字框时暂停自动播放，保持当前画面与时间不动，避免自动播放覆盖输入
        /// </summary>
        public void PausePlayback()
        {
            StopPlaybackTimer();
            playbackTime = currentTimelineTime;
        }

        /// <summary>
        /// 点击播放按钮：从当前时间轴位置继续播放；若已在终点则从 0 重新播放。
        /// </summary>
        public void Play()
        {
            if (currentTimelineTime >= ScrubMaxSeconds - 1e-9)
            {
                SeekFromUser(0);
            }
            playbackTime = currentTimelineTime;
            StartPlaybackTimer();
        }

        /// <summary>
        /// 停止自动播放并隐藏粒子，窗口关闭时调用，避免关闭后计时器继续回调
        /// </summary>
        public void StopPreview()
        {
            StopPlaybackTimer();
            FireworkModel.BeginAnimation(TranslateTransform3D.OffsetYProperty, null);
            ResetRocketFocusPoint();
            ParticleContent = null;
            currentTimelineTime = 0;
            ParticleContainer.Children.Clear();
            mainMembers.Clear();
            trailMembers.Clear();
            mainColorBrushes.Clear();
            fadeColorBrushes.Clear();
            appliedMainOpacity = -1;
            appliedFadeOpacity = -1;
            FlashContent = null;
            flashScale.ScaleX = 0;
            flashScale.ScaleY = 0;
            flashScale.ScaleZ = 0;
            flashBrush.Opacity = 1;
            appliedFlashOpacity = -1;
        }

        private void StartPlaybackTimer()
        {
            StopPlaybackTimer();
            playbackClock = Stopwatch.StartNew();
            lastTickSeconds = 0;
            playbackTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(16)
            };
            playbackTimer.Tick += PlaybackTimer_Tick;
            playbackTimer.Start();
        }

        private void StopPlaybackTimer()
        {
            if (playbackTimer is not null)
            {
                playbackTimer.Stop();
                playbackTimer.Tick -= PlaybackTimer_Tick;
                playbackTimer = null;
            }
            playbackClock = null;
        }

        /// <summary>
        /// 从颜色面板里随机取一个颜色，面板为空时退回白色
        /// </summary>
        private static Color PickParticleColor(IList<Color> colors, Random random)
        {
            if (colors.Count == 0)
            {
                return Colors.White;
            }
            return colors[random.Next(colors.Count)];
        }
        #endregion

        #region Event
        private void PlaybackTimer_Tick(object sender, EventArgs e)
        {
            if (playbackClock is null)
            {
                return;
            }
            double now = playbackClock.Elapsed.TotalSeconds;
            double dt = now - lastTickSeconds;
            lastTickSeconds = now;
            if (dt < 0)
            {
                dt = 0;
            }
            playbackTime = Math.Min(ScrubMaxSeconds, playbackTime + dt);
            SetTimelineDisplay(playbackTime);
            ApplyTimeline(playbackTime);
            if (playbackTime >= ScrubMaxSeconds)
            {
                StopPlaybackTimer();
            }
        }

        /// <summary>
        /// 按统一时间轴更新火箭位置、粒子收束/展开、颜色淡出和相机垂直位置
        /// </summary>
        private void ApplyTimeline(double time)
        {
            currentTimelineTime = time;
            UpdateRocketFocusPoint(time);
            ApplyFlash(time);
            if (time < RocketAscentDuration)
            {
                FireworkContent = fireworkModel;
                ParticleContent = null;
                ApplyCameraAnchor();
                return;
            }

            FireworkContent = null;
            if (simulation is null)
            {
                ParticleContent = null;
                ApplyCameraAnchor();
                return;
            }

            double explosionElapsed = Math.Max(0, time - RocketAscentDuration);
            double expansionTime = Math.Clamp(explosionElapsed, 0, expansionDuration);
            double fallOffsetY = 0;
            if (context.Trail && HasFadeColors && time > FadeStartSeconds)
            {
                double fallTime = Math.Clamp(time - FadeStartSeconds, 0, fadeOutDuration);
                fallOffsetY = -0.5 * trailFallAcceleration * fallTime * fallTime;
            }
            SeekSimulation(expansionTime, fallOffsetY);
            ApplyParticleAppearance(time);
            UpdateMemberVisibility(time);
            ParticleContent = HasFadeColors && time >= FadeEndSeconds ? null : ParticleContainer;
            ApplyCameraAnchor();
        }

        /// <summary>
        /// 按时间轴更新爆炸闪光球：爆炸瞬间从火箭爆炸点出现，0.2 秒内半径线性扩大到 3 个方块且透明度从 1 线性降到 0
        /// </summary>
        private void ApplyFlash(double time)
        {
            if (flashModel is null)
            {
                return;
            }
            double elapsed = time - RocketAscentDuration;
            if (elapsed < 0 || elapsed >= flashDuration - 1e-9)
            {
                FlashContent = null;
                return;
            }
            double progress = Math.Clamp(elapsed / flashDuration, 0, 1);
            double radius = flashMaxRadius * progress;
            flashScale.ScaleX = radius;
            flashScale.ScaleY = radius;
            flashScale.ScaleZ = radius;
            double opacity = 1 - progress;
            if (Math.Abs(opacity - appliedFlashOpacity) > 1e-6)
            {
                flashBrush.Opacity = opacity;
                appliedFlashOpacity = opacity;
            }
            FlashContent = flashModel;
        }

        /// <summary>
        /// 从仿真初始场按固定步长重放到指定展开时间，支持任意反向收束且结果可复现
        /// </summary>
        private void SeekSimulation(double expansionTime, double fallOffsetY)
        {
            simulation.Reset();
            //Reset 会重建粒子数组，这里必须重新取最新引用，否则重放读到的仍是旧数组
            simulatedParticles = simulation.Particles;
            int fullSteps = (int)Math.Floor(expansionTime / simulationStep);
            for (int i = 0; i < fullSteps; i++)
                simulation.Update(simulationStep);
            double remainder = expansionTime - fullSteps * simulationStep;
            if (remainder > 1e-12)
            {
                simulation.Update(remainder);
            }
            UpdateParticleTransforms(fallOffsetY);
        }

        private void UpdateParticleTransforms(double fallOffsetY)
        {
            int count = Math.Min(mainMembers.Count, simulatedParticles.Count);
            for (int i = 0; i < count; i++)
            {
                Vector3D position = simulatedParticles[i].Position;
                TranslateTransform3D transform = mainMembers[i].Translate;
                transform.OffsetX = explosionOrigin.X + position.X;
                transform.OffsetY = explosionOrigin.Y + position.Y + fallOffsetY;
                transform.OffsetZ = explosionOrigin.Z + position.Z;
            }
        }

        /// <summary>
        /// 主色阶段保留纯主色；淡出阶段在整体淡出的同时，用主色层/淡出色层透明度此消彼长
        /// 让每颗粒子的颜色连续过渡到淡出色，而不是瞬间换贴图。
        /// </summary>
        private void ApplyParticleAppearance(double time)
        {
            if (mainColorBrushes.Count == 0)
            {
                return;
            }
            double mainOpacity = 1;
            double fadeOpacity = 0;
            if (HasFadeColors)
            {
                double progress = Math.Clamp((time - FadeStartSeconds) / fadeOutDuration, 0, 1);
                if (progress > 0)
                {
                    double smooth = progress * progress * (3 - 2 * progress);
                    mainOpacity = (1 - smooth) * (1 - progress);
                    fadeOpacity = (1 - smooth) * progress;
                }
            }
            if (Math.Abs(mainOpacity - appliedMainOpacity) > 1e-6)
            {
                foreach (ImageBrush brush in mainColorBrushes.Values)
                    brush.Opacity = mainOpacity;
                appliedMainOpacity = mainOpacity;
            }
            if (fadeColorBrushes.Count > 0 && Math.Abs(fadeOpacity - appliedFadeOpacity) > 1e-6)
            {
                foreach (ImageBrush brush in fadeColorBrushes.Values)
                    brush.Opacity = fadeOpacity;
                appliedFadeOpacity = fadeOpacity;
            }
        }

        /// <summary>
        /// 建立当前形状的仿真、粒子成员与共享颜色笔刷，整个预览会话只建一次
        /// </summary>
        private void PrepareParticles()
        {
            ParticleContainer.Children.Clear();
            mainMembers.Clear();
            trailMembers.Clear();
            mainColorBrushes.Clear();
            fadeColorBrushes.Clear();
            appliedMainOpacity = -1;
            appliedFadeOpacity = -1;
            appliedFlashOpacity = -1;
            flashBrush.Opacity = 1;
            flashScale.ScaleX = 0;
            flashScale.ScaleY = 0;
            flashScale.ScaleZ = 0;
            FlashContent = null;
            double flyHeight = GetFlyHeight();
            int particleCount = Math.Max(4, context.ParticleCount);
            explosionOrigin = new Point3D(1.5, 1 + flyHeight, 1.5);
            flashTranslate.OffsetX = explosionOrigin.X;
            flashTranslate.OffsetY = explosionOrigin.Y;
            flashTranslate.OffsetZ = explosionOrigin.Z;

            ParticleMotionSettings motion = new()
            {
                Drag = 2.0,
                Gravity = 0,
                GravityEnabled = false,
                Lifetime = 0
            };
            CreateSimulation(particleCount, motion);

            //勾选拖尾时先从仿真初始状态按固定步长重放，依次捕获各发射时刻的静态位置快照，
            //拖尾副本固定在该位置、存活 0.5 秒并在此期间线性缩小；捕获完再 Reset 回初始状态，把主粒子的重放起点交还给时间轴。
            List<(double EmitTime, Point3D[] Positions)> trailSnapshots = context.Trail ? CaptureTrailSnapshots() : [];

            //粒子光点使用朝向摄像机屏幕平面的单位公告板四边形，尺寸由共享的 particleScale 换算
            MeshGeometry3D meshGeometry3D = new()
            {
                Positions =
                [
                    new Point3D(-0.5, -0.5, 0),
                    new Point3D(0.5, -0.5, 0),
                    new Point3D(0.5, 0.5, 0),
                    new Point3D(-0.5, 0.5, 0)
                ],
                TextureCoordinates = new PointCollection([new(0, 1), new(1, 1), new(1, 0), new(0, 0)]),
                TriangleIndices = new Int32Collection([0, 1, 2, 0, 2, 3])
            };
            int count = simulatedParticles.Count;
            bool hasFadeColors = HasFadeColors;
            Color[] mainColors = new Color[count];
            Color[] fadeColors = new Color[count];
            Random mainRandom = new(previewSeed);
            Random fadeRandom = new(previewSeed + 1);
            for (int i = 0; i < count; i++)
            {
                mainColors[i] = PickParticleColor(context.MainColorList, mainRandom);
                fadeColors[i] = hasFadeColors
                    ? PickParticleColor(context.FadeColorList, fadeRandom)
                    : mainColors[i];
            }
            flashBrush.Color = FireworkPreviewSceneFactory.ComputeFlashColor(mainColors, count);

            int nextFlickerId = 1;
            for (int i = 0; i < count; i++)
            {
                Vector3D position = simulatedParticles[i].Position;
                TranslateTransform3D translateTransform3D = new()
                {
                    OffsetX = explosionOrigin.X + position.X,
                    OffsetY = explosionOrigin.Y + position.Y,
                    OffsetZ = explosionOrigin.Z + position.Z
                };
                ScaleTransform3D visibilityTransform3D = new(1, 1, 1);
                mainMembers.Add(new ParticleMember(translateTransform3D, visibilityTransform3D, nextFlickerId++, 0));
                ParticleContainer.Children.Add(CreateParticleModel(meshGeometry3D, mainColors[i], fadeColors[i], translateTransform3D, visibilityTransform3D, hasFadeColors));
            }

            foreach ((double emitTime, Point3D[] positions) in trailSnapshots)
            {
                for (int i = 0; i < count; i++)
                {
                    Point3D position = positions[i];
                    TranslateTransform3D translateTransform3D = new()
                    {
                        OffsetX = position.X,
                        OffsetY = position.Y,
                        OffsetZ = position.Z
                    };
                    ScaleTransform3D visibilityTransform3D = new(1, 1, 1);
                    trailMembers.Add(new ParticleMember(translateTransform3D, visibilityTransform3D, nextFlickerId++, emitTime));
                    ParticleContainer.Children.Add(CreateParticleModel(meshGeometry3D, mainColors[i], fadeColors[i], translateTransform3D, visibilityTransform3D, hasFadeColors));
                }
            }
            ParticleContent = null;
            FlashContent = null;
        }

        /// <summary>
        /// 创建一个粒子成员的模型组：显隐缩放 → 粒子尺寸 → 公告板朝向 → 成员平移；同色成员共享可调透明度的笔刷
        /// </summary>
        private Model3DGroup CreateParticleModel(MeshGeometry3D meshGeometry3D, Color mainColor, Color fadeColor, TranslateTransform3D translateTransform3D, ScaleTransform3D visibilityTransform3D, bool hasFadeColors)
        {
            Transform3DGroup transform3DGroup = new();
            transform3DGroup.Children.Add(visibilityTransform3D);
            transform3DGroup.Children.Add(particleScale);
            transform3DGroup.Children.Add(billboardTransform);
            transform3DGroup.Children.Add(translateTransform3D);
            //粒子是自发光体，用发光材质才留得住纹理的明暗层次，漫反射材质会被环境光和方向光叠加成白团。
            //淡出色独立成一层，靠 EmissiveMaterial 的加法混合与主色层叠出中间过渡色。
            Model3DGroup particleGroup = new() { Transform = transform3DGroup };
            particleGroup.Children.Add(new GeometryModel3D
            {
                Geometry = meshGeometry3D,
                Material = new EmissiveMaterial(GetParticleMainBrush(mainColor))
            });
            if (hasFadeColors)
            {
                particleGroup.Children.Add(new GeometryModel3D
                {
                    Geometry = meshGeometry3D,
                    Material = new EmissiveMaterial(GetParticleFadeBrush(fadeColor))
                });
            }
            return particleGroup;
        }

        private ImageBrush GetParticleMainBrush(Color color)
        {
            if (!mainColorBrushes.TryGetValue(color, out ImageBrush brush))
            {
                brush = ParticleTextureFactory.CreateBrush(color);
                mainColorBrushes.Add(color, brush);
            }
            return brush;
        }

        private ImageBrush GetParticleFadeBrush(Color color)
        {
            if (!fadeColorBrushes.TryGetValue(color, out ImageBrush brush))
            {
                brush = ParticleTextureFactory.CreateBrush(color, 0);
                fadeColorBrushes.Add(color, brush);
            }
            return brush;
        }

        /// <summary>
        /// 按时间轴时刻更新主粒子与拖尾副本的显隐与缩放：拖尾按发射时刻激活并在 0.5 秒内线性缩小，闪烁按时间槽确定性切换，只写入状态变化的成员
        /// </summary>
        private void UpdateMemberVisibility(double time)
        {
            if (time < RocketAscentDuration)
            {
                return;
            }
            double explosionElapsed = Math.Max(0, time - RocketAscentDuration);
            bool flicker = context.Flicker;
            int slot = (int)Math.Floor(explosionElapsed / flickerSlotDuration);
            for (int i = 0; i < mainMembers.Count; i++)
            {
                ParticleMember member = mainMembers[i];
                bool visible = !flicker || !IsFlickerHidden(member.FlickerId, slot);
                SetMemberScale(member, visible ? 1 : 0);
            }
            for (int i = 0; i < trailMembers.Count; i++)
            {
                ParticleMember member = trailMembers[i];
                double age = explosionElapsed - member.EmitTime;
                bool active = age >= -1e-9 && age <= trailLifetimeSeconds + 1e-9;
                double scale = 0;
                if (active && (!flicker || !IsFlickerHidden(member.FlickerId, slot)))
                {
                    scale = Math.Clamp(1 - age / trailLifetimeSeconds, 0, 1);
                }
                SetMemberScale(member, scale);
            }
        }

        private static void SetMemberScale(ParticleMember member, double scale)
        {
            if (Math.Abs(member.Scale - scale) <= 1e-6)
            {
                return;
            }
            member.Scale = scale;
            member.Visibility.ScaleX = scale;
            member.Visibility.ScaleY = scale;
        }

        private static bool IsFlickerHidden(int flickerId, int slot)
        {
            ulong value = ((ulong)(uint)flickerId << 32) ^ (ulong)(uint)slot;
            value += 0x9E3779B97F4A7C15UL;
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
            value ^= value >> 31;
            return value % 1000UL < (ulong)flickerHideThreshold;
        }

        /// <summary>
        /// 五种形状统一由径向速度场仿真生成粒子：星形、苦力怕走各自轮廓生成器；
        /// 小球、大球用零波动的全向爆裂得到均匀球壳；零散形用大波动的全向爆裂得到参差边缘。
        /// </summary>
        private void CreateSimulation(int particleCount, ParticleMotionSettings motion)
        {
            switch (context.Shape)
            {
                case FireworkExplosionShape.Star:
                    {
                        simulation = StarExplosionSimulation.CreateDefault(new StarExplosionSettings
                        {
                            Contour = new StarContourSettings
                            {
                                StarPoints = 5,
                                OuterRadius = 1.0,
                                InnerRadiusRatio = 0.3819660112501051, // 正五角星内外半径比 (3 - √5) / 2
                                ThreeDimensionalPetals = true
                            },
                            Velocity = new VelocityFieldSettings
                            {
                                ParticleCount = particleCount,
                                BaseSpeed = 7.0,
                                SpeedVariation = 0.05,
                                VelocityJitter = 0.02,
                                NormalThickness = 0.0,
                                CenterJitter = 0.02,
                                RandomizeOrientation = false
                            },
                            Motion = motion
                        }, previewSeed);
                        break;
                    }
                case FireworkExplosionShape.Creeper:
                    {
                        simulation = CreeperExplosionSimulation.CreateDefault(new CreeperExplosionSettings
                        {
                            Velocity = new VelocityFieldSettings
                            {
                                ParticleCount = particleCount,
                                BaseSpeed = 6.5,
                                SpeedVariation = 0.10,
                                VelocityJitter = 0.04,
                                NormalThickness = 0.05,
                                CenterJitter = 0.02,
                                RandomizeOrientation = false
                            },
                            Motion = motion
                        }, previewSeed);
                        break;
                    }
                case FireworkExplosionShape.SmallBall:
                    {
                        CreateBallSimulation(particleCount, 4.0, motion);
                        break;
                    }
                case FireworkExplosionShape.BigBall:
                    {
                        CreateBallSimulation(particleCount, 8.0, motion);
                        break;
                    }
                default:
                    {
                        simulation = BurstExplosionSimulation.CreateDefault(new BurstExplosionSettings
                        {
                            Velocity = new BurstVelocityFieldSettings
                            {
                                ParticleCount = particleCount,
                                BaseSpeed = 6.5,
                                SpeedVariation = 0.65,
                                CenterJitter = 0.02,
                                JetBias = 0.0
                            },
                            Motion = motion
                        }, previewSeed);
                        break;
                    }
            }
            simulatedParticles = simulation.Particles;
        }

        private void CreateBallSimulation(int particleCount, double baseSpeed, ParticleMotionSettings motion)
        {
            simulation = BurstExplosionSimulation.CreateDefault(new BurstExplosionSettings
            {
                Velocity = new BurstVelocityFieldSettings
                {
                    ParticleCount = particleCount,
                    BaseSpeed = baseSpeed,
                    SpeedVariation = 0.0,
                    CenterJitter = 0.02,
                    JetBias = 0.0
                },
                Motion = motion
            }, previewSeed);
        }

        /// <summary>按固定步长预演展开阶段，记下每个发射时刻的粒子位置，再把仿真归零。</summary>
        private List<(double EmitTime, Point3D[] Positions)> CaptureTrailSnapshots()
        {
            List<(double EmitTime, Point3D[] Positions)> snapshots = [];
            simulation.Reset();
            simulatedParticles = simulation.Particles;
            for (int emitIndex = 0; ; emitIndex++)
            {
                double emitTime = emitIndex * trailEmissionStepInterval * simulationStep;
                if (emitTime >= expansionDuration - 1e-9)
                {
                    break;
                }
                Point3D[] positions = new Point3D[simulatedParticles.Count];
                for (int i = 0; i < positions.Length; i++)
                {
                    Vector3D position = simulatedParticles[i].Position;
                    positions[i] = new Point3D(
                        explosionOrigin.X + position.X,
                        explosionOrigin.Y + position.Y,
                        explosionOrigin.Z + position.Z);
                }
                snapshots.Add((emitTime, positions));
                for (int step = 0; step < trailEmissionStepInterval; step++)
                    simulation.Update(simulationStep);
            }
            simulation.Reset();
            simulatedParticles = simulation.Particles;
            return snapshots;
        }
        #endregion
    }
}
