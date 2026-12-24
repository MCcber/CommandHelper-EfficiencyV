using System;
using System.Windows.Media.Media3D;
using PerspectiveCamera = HelixToolkit.Wpf.SharpDX.PerspectiveCamera;

namespace CBHK.Model.Preview
{
    /// <summary>视口的两种机位：注视（绕身体中心转）与自由视角（原地转头 + 移动）。</summary>
    public enum ModelCameraMode
    {
        Watch,
        Free,
    }

    /// <summary>一台机位：位置 + 视线 + 上方向。纯数据，不认识视口控件。</summary>
    public readonly record struct CameraFrame(Point3D Position, Vector3D LookDirection, Vector3D UpDirection)
    {
        public Point3D Target => Position + LookDirection;

        public void ApplyTo(PerspectiveCamera camera)
        {
            if (camera is null)
            {
                return;
            }

            camera.Position = Position;
            camera.LookDirection = LookDirection;
            camera.UpDirection = UpDirection;
        }
    }

    /// <summary>
    /// 参照 Blockbench 预览的透视相机与起始取景。
    /// <para>
    /// Blockbench 的坐标以 16 像素为一格；把 [0,16] 归一化到 [0,1] 后，默认机位 [-2.5, 2, -2.5]
    /// 对应本项目的方块单位（1 格 = 1）。Blockbench 里模型正面朝 -Z，本项目世界由
    /// <see cref="ModelOrientation"/> 把正面转到 +X，所以默认机位也经同一旋转变成 [2.5, 2, -2.5]：
    /// 正面朝向镜头，且 +X 在画面上指向左方。注视点（Target）固定为模型包围盒的中心（盔甲架身体中心），
    /// 右击拖拽只在这个固定点上转，不让鼠标落点改旋转中心。挂了室内小景时取景距离按小景包围盒算出
    /// 整个房间都收进画面，但注视点仍是模型包围盒中心（没有模型时才退回小景中心）。
    /// </para>
    /// <para>
    /// 透视投影：垂直 FOV 45°、近裁 1/16 格（0.0625）、远裁 30000/16 格（1875）；HelixToolkit.Wpf.SharpDX 的
    /// <see cref="PerspectiveCamera.FieldOfView"/> 会被 SharpDX 的透视矩阵当作垂直视场角，所以直接写 45°；
    /// 投影到屏幕时水平半角再由垂直半角按视口宽高比（Aspect）换算（见 <see cref="ModelOutline.TryProject"/>）。
    /// 俯仰角总范围锁死 180°（-90° 到 +90°），轨道与自由视角共用同一个
    /// <see cref="ClampPitch"/>；上方向随方位角/俯仰角一起算，到正上方/正下方也不会出现相机矩阵退化。
    /// </para>
    /// <para>
    /// 滚轮缩放区间固定为离注视点 <see cref="MinZoomDistance"/>..<see cref="MaxZoomDistance"/> 格，
    /// 每格滚轮改变固定的 <see cref="ZoomStepPerNotch"/> 格距离（恒定步长，不随当前距离衰减），
    /// 由视口自己接管，不走 Helix 无上下限且带惯性的缩放。
    /// 右下角视角立方体的面点击在注视模式下也用这里的 <see cref="OrbitAnglesFor"/> + <see cref="OrbitTransition"/>
    /// 绕身体中心把相机插值转到该面（保持距离，俯仰仍受限在 ±90°）。
    /// </para>
    /// </summary>
    public static class ModelCameraPresets
    {
        #region Field
        /// <summary>Blockbench 的默认机位（模型空间，1 格 = 1，正面朝 -Z）。</summary>
        public static readonly Point3D BlockbenchPosition = new(-2.5, 2, -2.5);

        /// <summary>世界空间的默认机位：Blockbench 默认机位经朝向旋转换算（正面 +X）。</summary>
        public static readonly Point3D DefaultPosition = ModelOrientation.ToWorld(BlockbenchPosition);

        /// <summary>
        /// 垂直视场角（度）。HelixToolkit.Wpf.SharpDX 的相机把 FieldOfView 直接交给 SharpDX 的
        /// PerspectiveFovRH/LH 作为垂直视场角（见 <see cref="ModelOutline.TryProject"/>），所以直接写入即可。
        /// </summary>
        public const double FieldOfViewDegrees = 45;

        /// <summary>近裁面：1/16 格。</summary>
        public const double NearPlaneDistance = 1.0 / 16.0;

        /// <summary>远裁面：30000/16 格。</summary>
        public const double FarPlaneDistance = 30000.0 / 16.0;

        /// <summary>滚轮缩放的最近距离（距注视点，单位方块）。</summary>
        public const double MinZoomDistance = 0.5;

        /// <summary>滚轮缩放的最远距离（距注视点，单位方块）。</summary>
        public const double MaxZoomDistance = 12.0;

        /// <summary>
        /// 滚轮每滚一格改变的距离（单位方块）。恒定步长：区间内每格改变同样多距离，
        /// 不随当前距离衰减（缩放不会越滚越慢）。
        /// </summary>
        public const double ZoomStepPerNotch = 0.25;

        /// <summary>视角立方体点击后，注视模式相机转到对应面的插值时长（毫秒）。</summary>
        public const double ViewCubeTurnMilliseconds = 280;

        /// <summary>垂直方向的单边极限：俯仰角锁在 [-90°, +90°]。</summary>
        public const double PitchLimitDegrees = 90;

        /// <summary>垂直方向总范围：从正上方到正下方正好 180°。</summary>
        public const double PitchRangeDegrees = PitchLimitDegrees * 2;

        /// <summary>右击拖拽轨道：每像素转多少度。</summary>
        public const double OrbitDegreesPerPixel = 0.4;

        /// <summary>右击拖拽自由视角：每像素转多少度。</summary>
        public const double LookDegreesPerPixel = 0.4;
        #endregion

        /// <summary>两种机位的起始取景：位置固定在 <see cref="DefaultPosition"/>，注视点是包围盒中心。</summary>
        public static CameraFrame For(ModelCameraMode mode, Rect3D bounds)
        {
            Point3D target = Target(bounds);
            Vector3D offset = DefaultPosition - target;
            double distance = offset.Length;
            if (distance < 1e-9)
            {
                return new CameraFrame(DefaultPosition, new Vector3D(-1, 0, 0), UpOf(0, 0));
            }
            return Orbit(target, YawOf(offset), PitchOf(offset), distance);
        }

        #region Field
        /// <summary>小景取景：从默认机位的水平方位俯视 26°，把整个小景包围盒装进画面。</summary>
        public const double StagePitchDegrees = 26;

        /// <summary>小景取景时四周留出的边距系数（1.12 表示画面边缘再留 12% 空余）。</summary>
        public const double StageFrameMargin = 1.12;

        /// <summary>小景取景的最近机位距离（到注视点，单位方块）。</summary>
        public const double StageMinDistance = 5.0;

        /// <summary>带小景时的最远机位距离（到注视点，单位方块）；扩大后的房间需要比模型的 12 格更远的取景。</summary>
        public const double StageMaxZoomDistance = 48.0;
        #endregion

        #region 方法
        /// <summary>
        /// 室内小景的起始机位（仅小景）：注视点是小景包围盒中心；
        /// 需要同时对准盔甲架身体中心时用带 <c>focusBounds</c> 的重载。
        /// </summary>
        public static CameraFrame ForStage(Rect3D bounds, double width, double height)
            => ForStage(bounds, bounds, width, height);

        /// <summary>
        /// 室内小景的起始机位：注视并环绕 <paramref name="focusBounds"/> 的中心（挂了盔甲架时传身体包围盒，
        /// 为空或无效时退回 <paramref name="bounds"/> 中心）。水平方位沿用 <see cref="DefaultPosition"/>
        /// 相对注视点的朝向，俯角固定 <see cref="StagePitchDegrees"/>；距离按 <paramref name="bounds"/> 的
        /// 8 个角点在相机基上的投影求出，保证整个小景都落在画面内（四周留 12% 边距），
        /// 结果限制在 [<see cref="StageMinDistance"/>, <see cref="StageMaxZoomDistance"/>]。
        /// 传入宽/高用于换算水平视场；无效宽高按 0.86 宽高比处理，空包围盒也能得到合法机位。
        /// </summary>
        public static CameraFrame ForStage(Rect3D bounds, Rect3D focusBounds, double width, double height)
        {
            Point3D target = HasBounds(focusBounds) ? Target(focusBounds) : Target(bounds);
            Vector3D horizontal = new(DefaultPosition.X - target.X, 0, DefaultPosition.Z - target.Z);
            double yaw = horizontal.LengthSquared < 1e-12 ? -45 : YawOf(horizontal);

            CameraFrame unit = Orbit(target, yaw, StagePitchDegrees, 1);
            Vector3D forward = unit.LookDirection;
            forward.Normalize();
            Vector3D right = Vector3D.CrossProduct(forward, unit.UpDirection);
            right.Normalize();
            Vector3D up = Vector3D.CrossProduct(right, forward);

            double aspect = width > 0 && height > 0 && !double.IsInfinity(width) && !double.IsInfinity(height)
                ? width / height
                : 0.86;
            double tanHalfV = Math.Tan(FieldOfViewDegrees * Math.PI / 360.0);
            double tanHalfH = tanHalfV * aspect;

            double distance = StageMinDistance;
            if (HasBounds(bounds))
            {
                double x0 = bounds.X, x1 = bounds.X + bounds.SizeX;
                double y0 = bounds.Y, y1 = bounds.Y + bounds.SizeY;
                double z0 = bounds.Z, z1 = bounds.Z + bounds.SizeZ;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3D relative = new(
                        ((corner & 1) == 0 ? x0 : x1) - target.X,
                        ((corner & 2) == 0 ? y0 : y1) - target.Y,
                        ((corner & 4) == 0 ? z0 : z1) - target.Z);
                    double x = Vector3D.DotProduct(relative, right);
                    double y = Vector3D.DotProduct(relative, up);
                    double z = Vector3D.DotProduct(relative, forward);
                    double needed = StageFrameMargin * Math.Max(Math.Abs(x) / tanHalfH, Math.Abs(y) / tanHalfV) - z;
                    if (needed > distance)
                    {
                        distance = needed;
                    }
                }
            }
            return Orbit(target, yaw, StagePitchDegrees, Math.Clamp(distance, StageMinDistance, StageMaxZoomDistance));
        }

        /// <summary>
        /// 注视点：模型包围盒的中心（盔甲架身体中心），空包围盒落在原点。
        /// 右击拖拽（注视模式）也绕着这个固定点转，不接受鼠标落点。
        /// </summary>
        public static Point3D Target(Rect3D bounds)
        {
            if (!HasBounds(bounds))
            {
                return new Point3D(0, 0, 0);
            }
            return new Point3D(
                bounds.X + bounds.SizeX / 2,
                bounds.Y + bounds.SizeY / 2,
                bounds.Z + bounds.SizeZ / 2);
        }

        private static bool HasBounds(Rect3D bounds)
            => !bounds.IsEmpty && !double.IsNaN(bounds.X) && !double.IsNaN(bounds.Y) && !double.IsNaN(bounds.Z)
                && bounds.SizeX >= 0 && bounds.SizeY >= 0 && bounds.SizeZ >= 0;

        /// <summary>
        /// 垂直视场角 + 视口宽高比（宽/高）→ 水平视场角。
        /// 垂直半角正切为 tan(v/2)，水平半角正切为宽高比 × tan(v/2)。宽高比无效时按 1:1 处理。
        /// 供需要水平视场角的调用方换算；Helix SharpDX 相机本身用垂直视场角，见 <see cref="ApplyLens"/>。
        /// </summary>
        public static double HorizontalFieldOfView(double verticalFovDegrees, double aspect)
        {
            if (double.IsNaN(aspect) || double.IsInfinity(aspect) || aspect <= 0)
            {
                aspect = 1;
            }
            double halfVertical = verticalFovDegrees * Math.PI / 360.0;
            double halfHorizontal = Math.Atan(Math.Tan(halfVertical) * aspect);
            return Math.Clamp(halfHorizontal * 360.0 / Math.PI, 1, 179);
        }

        /// <summary>
        /// 把透视投影参数写进相机：HelixToolkit.Wpf.SharpDX 的 <see cref="PerspectiveCamera"/> 会把
        /// FieldOfView 原样交给 SharpDX 的 PerspectiveFovRH/LH 当作垂直视场角，所以这里直接写垂直 45°，
        /// 不能按 WPF 原生相机的惯例先换算成水平角（否则渲染视场会随宽高比变大，白边投影也对不上）。
        /// 近裁/远裁固定。
        /// </summary>
        public static void ApplyLens(PerspectiveCamera camera, double width, double height)
        {
            if (camera is null)
            {
                return;
            }
            camera.FieldOfView = FieldOfViewDegrees;
            camera.NearPlaneDistance = NearPlaneDistance;
            camera.FarPlaneDistance = FarPlaneDistance;
        }

        /// <summary>
        /// 注视模式下滚轮缩放一格后的距离：离注视点越近数值越小（滚轮向上 = 正 notch = 拉近）。
        /// 恒定步长、在 [MinZoomDistance, MaxZoomDistance] 内直接夹紧；无效数值按最远距离处理。
        /// </summary>
        public static double ZoomedDistance(double distance, double notches, double maxDistance = MaxZoomDistance)
        {
            double max = SanitizeMaxDistance(maxDistance);
            if (double.IsNaN(distance) || double.IsInfinity(distance))
            {
                distance = max;
            }
            double current = Math.Clamp(distance, MinZoomDistance, max);
            if (double.IsNaN(notches) || double.IsInfinity(notches))
            {
                return current;
            }
            return Math.Clamp(current - notches * ZoomStepPerNotch, MinZoomDistance, max);
        }

        /// <summary>
        /// 自由视角的滚轮缩放：沿当前视线前进/后退恒定步长（滚轮向上 = 正 notch = 前进），
        /// 同样把离注视点的距离限制在 [MinZoomDistance, MaxZoomDistance] 内；越界时贴着边界停住。
        /// </summary>
        public static Point3D ZoomedPosition(Point3D position, Vector3D forward, Point3D target, double notches, double maxDistance = MaxZoomDistance)
        {
            double max = SanitizeMaxDistance(maxDistance);
            Vector3D look = forward;
            if (look.LengthSquared < 1e-12)
            {
                return position;
            }
            if (double.IsNaN(notches) || double.IsInfinity(notches))
            {
                return position;
            }

            look.Normalize();
            double step = notches * ZoomStepPerNotch;
            if (Math.Abs(step) < 1e-12)
            {
                return position;
            }

            Point3D candidate = position + look * step;
            double before = (position - target).Length;
            double after = (candidate - target).Length;
            if (InZoomRange(after, max))
            {
                return candidate;
            }

            if (!InZoomRange(before, max))
            {
                // 已经在区间外（自由视角走过）：只接受让距离误差变小的移动。
                return DistanceToZoomRange(after, max) < DistanceToZoomRange(before, max) - 1e-9 ? candidate : position;
            }

            // 在区间内但这一步跨过边界：在 position → candidate 的线段上找到边界点，贴边停住。
            double low = 0;
            double high = 1;
            bool tooFar = after > max;
            for (int i = 0; i < 32; i++)
            {
                double mid = (low + high) / 2;
                Point3D sample = position + look * (step * mid);
                double sampleDistance = (sample - target).Length;
                bool inside = tooFar ? sampleDistance <= max : sampleDistance >= MinZoomDistance;
                if (inside)
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }
            return position + look * (step * low);
        }

        private static double SanitizeMaxDistance(double maxDistance)
            => double.IsNaN(maxDistance) || double.IsInfinity(maxDistance) || maxDistance < MinZoomDistance
                ? MaxZoomDistance
                : maxDistance;

        private static bool InZoomRange(double distance, double maxDistance)
            => distance >= MinZoomDistance && distance <= maxDistance;

        private static double DistanceToZoomRange(double distance, double maxDistance)
            => distance < MinZoomDistance ? MinZoomDistance - distance : distance > maxDistance ? distance - maxDistance : 0;

        /// <summary>
        /// 视角立方体点击给出的视线方向 / 上方向 → 注视模式下绕身体中心转的方位角与俯仰角。
        /// 相机站在 <c>-lookDirection</c> 一侧看回注视点；正上方/正下方（俯仰 ±90°）的方位角
        /// 由给出的上方向决定，让 <see cref="Orbit"/> 在极点也能与立方体面的上方向对齐。
        /// </summary>
        public static (double Yaw, double Pitch) OrbitAnglesFor(Vector3D lookDirection, Vector3D upDirection)
        {
            if (lookDirection.LengthSquared < 1e-12)
            {
                return (0, 0);
            }

            Vector3D offset = -lookDirection;
            offset.Normalize();
            double pitch = ClampPitch(PitchOf(offset));

            if (Math.Abs(Math.Abs(pitch) - PitchLimitDegrees) > 1e-6)
            {
                return (YawOf(offset), pitch);
            }

            Vector3D up = upDirection;
            if (up.LengthSquared < 1e-12)
            {
                return (0, pitch);
            }
            up.Normalize();
            if (Math.Sqrt(up.X * up.X + up.Z * up.Z) < 1e-9)
            {
                return (0, pitch);
            }

            // UpOf(yaw, +90°) = (-cos yaw, 0, -sin yaw)，UpOf(yaw, -90°) = (cos yaw, 0, sin yaw)
            double sign = pitch > 0 ? 1 : -1;
            double yaw = Math.Atan2(-sign * up.Z, -sign * up.X) * 180.0 / Math.PI;
            return (yaw, pitch);
        }

        /// <summary>最短转角的方位差，落在 (-180°, 180°]。</summary>
        public static double ShortestYawDelta(double fromYaw, double toYaw)
        {
            double delta = (toYaw - fromYaw) % 360.0;
            if (delta > 180.0)
            {
                delta -= 360.0;
            }
            if (delta <= -180.0)
            {
                delta += 360.0;
            }
            return delta;
        }

        /// <summary>
        /// 注视模式下从当前方位/俯仰插值到目标方位/俯仰（绕固定锚点、距离不变）。
        /// progress 夹在 [0,1] 并做 smoothstep 缓动；方位角走最短路径（跨 ±180° 不会绕远路）。
        /// </summary>
        public static CameraFrame OrbitTransition(Point3D anchor, double fromYaw, double fromPitch,
            double toYaw, double toPitch, double distance, double progress)
        {
            double t = double.IsNaN(progress) ? 0 : Math.Clamp(progress, 0, 1);
            t = t * t * (3 - 2 * t);
            double yaw = fromYaw + ShortestYawDelta(fromYaw, toYaw) * t;
            double pitch = fromPitch + (toPitch - fromPitch) * t;
            return Orbit(anchor, yaw, pitch, distance);
        }

        /// <summary>方位角（度）：从 +X 量向 +Z。</summary>
        public static double YawOf(Vector3D direction)
        {
            if (direction.LengthSquared < 1e-18)
            {
                return 0;
            }
            return Math.Atan2(direction.Z, direction.X) * 180.0 / Math.PI;
        }

        /// <summary>俯仰角（度）：水平为 0，+Y 为正。</summary>
        public static double PitchOf(Vector3D direction)
        {
            double length = direction.Length;
            if (length < 1e-9)
            {
                return 0;
            }
            double sine = Math.Clamp(direction.Y / length, -1, 1);
            return Math.Asin(sine) * 180.0 / Math.PI;
        }

        /// <summary>垂直方向统一限位：锁在 [-90°, +90°]，总范围 180°。</summary>
        public static double ClampPitch(double pitchDegrees) => Math.Clamp(pitchDegrees, -PitchLimitDegrees, PitchLimitDegrees);

        /// <summary>方位角/俯仰角换成单位方向：yaw 从 +X 量向 +Z。</summary>
        public static Vector3D DirectionOf(double yawDegrees, double pitchDegrees)
        {
            double yaw = yawDegrees * Math.PI / 180.0;
            double pitch = pitchDegrees * Math.PI / 180.0;
            double horizontal = Math.Cos(pitch);
            return new Vector3D(horizontal * Math.Cos(yaw), Math.Sin(pitch), horizontal * Math.Sin(yaw));
        }

        /// <summary>
        /// 以 <paramref name="anchor"/> 为固定旋转点、沿方位角/俯仰角摆相机；相机始终看向锚点。
        /// 俯仰角先由 <see cref="ClampPitch"/> 夹到 ±90°。
        /// 返回的 <see cref="CameraFrame.LookDirection"/> 指向锚点且长度等于距离：Helix 的
        /// <c>CameraTarget = Position + LookDirection</c>，长度写成单位向量会让缩放/手势目标
        /// 落在相机前 1 单位而不是模型中心。
        /// </summary>
        public static CameraFrame Orbit(Point3D anchor, double yawDegrees, double pitchDegrees, double distance)
        {
            double pitch = ClampPitch(pitchDegrees);
            Vector3D direction = DirectionOf(yawDegrees, pitch);
            Point3D position = anchor + direction * distance;
            return new CameraFrame(position, anchor - position, UpOf(yawDegrees, pitch));
        }

        /// <summary>自由视角：以 <paramref name="position"/> 为原地转头，方向由方位角/俯仰角定。</summary>
        public static CameraFrame LookFrom(Point3D position, double yawDegrees, double pitchDegrees)
        {
            double pitch = ClampPitch(pitchDegrees);
            return new CameraFrame(position, DirectionOf(yawDegrees, pitch), UpOf(yawDegrees, pitch));
        }

        /// <summary>
        /// 自由视角右击拖拽的原地转头：位置用调用方给的 <paramref name="position"/>（拖拽期间键盘移动随时在改它，
        /// 每帧都该读相机的当前值），只换方向与上方向；视线长度沿用 <paramref name="lookDirection"/> 的旧长度 ——
        /// <see cref="Orbit"/> 注释里那条 Helix <c>CameraTarget</c> 的理由同样适用。
        /// </summary>
        public static CameraFrame TurnInPlace(Point3D position, Vector3D lookDirection, double yawDegrees, double pitchDegrees)
        {
            CameraFrame turned = LookFrom(position, yawDegrees, pitchDegrees);
            double length = lookDirection.Length;
            if (double.IsNaN(length) || double.IsInfinity(length) || length < 1e-9)
            {
                return turned;
            }

            return new CameraFrame(position, turned.LookDirection * length, turned.UpDirection);
        }

        /// <summary>
        /// 与上下方向垂直的相机上方向；在 ±90° 极点也连续（不会与视线平行而退化）。
        /// </summary>
        private static Vector3D UpOf(double yawDegrees, double pitchDegrees)
        {
            double yaw = yawDegrees * Math.PI / 180.0;
            double pitch = pitchDegrees * Math.PI / 180.0;
            double sinPitch = Math.Sin(pitch);
            return new Vector3D(
                -Math.Cos(yaw) * sinPitch,
                Math.Cos(pitch),
                -Math.Sin(yaw) * sinPitch);
        }
        #endregion
    }
}
