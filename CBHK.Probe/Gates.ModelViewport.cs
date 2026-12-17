using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CBHK.Interface.Data;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Preview;
using CBHK.Utility.Data;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 05：视口。分三层钉住——机位表的相对构图、场景装配与命中回查、三色旋转环的几何与"一次拖拽一步"的接线契约、
        /// 以及视口角落那几行提示的分槽位（评审 3）。
        /// 目录见 .scratch/armor-stand-rework/issues/05-model-viewport.md。
        /// </summary>
        public static int ModelViewportGate()
        {
            Checks checks = new();

            GeoMeshSet meshes = GeoMeshBuilder.Build(GeoModelParser.Parse(ArmorStandFixtures.ArmorStand));
            ArmorStandPartBinding binding = ArmorStandPartBinding.Bind(meshes);
            Rect3D rawBounds = meshes.Bounds;
            Rect3D bounds = ModelOrientation.ToWorld(rawBounds);
            Point3D center = new(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2);
            Point3D target = ModelCameraPresets.Target(bounds);

            #region 机位表：Blockbench 归一化透视投影、正面朝镜头且指向画面左方

            checks.That(Enum.GetNames(typeof(ModelCameraMode)).SequenceEqual(new[] { "Watch", "Free" }),
                "只剩注视（Watch）与自由视角（Free）两种机位，第三人称与过肩都删了",
                string.Join(",", Enum.GetNames(typeof(ModelCameraMode))));

            checks.That(Near(ModelCameraPresets.FieldOfViewDegrees, 45)
                && Near(ModelCameraPresets.NearPlaneDistance, 1.0 / 16)
                && Near(ModelCameraPresets.FarPlaneDistance, 30000.0 / 16),
                "透视投影取 Blockbench 归一化参数：FOV 45°、近裁 1/16=0.0625、远裁 30000/16=1875",
                ModelCameraPresets.FieldOfViewDegrees + " / " + ModelCameraPresets.NearPlaneDistance + " / " + ModelCameraPresets.FarPlaneDistance);

            checks.That(Near(ModelCameraPresets.BlockbenchPosition.X, -2.5) && Near(ModelCameraPresets.BlockbenchPosition.Y, 2)
                && Near(ModelCameraPresets.BlockbenchPosition.Z, -2.5)
                && Near(ModelCameraPresets.DefaultPosition.X, 2.5) && Near(ModelCameraPresets.DefaultPosition.Y, 2)
                && Near(ModelCameraPresets.DefaultPosition.Z, -2.5),
                "默认机位是 Blockbench 的 [-2.5, 2, -2.5]，经朝向旋转（正面 -Z → +X）换算到世界 [2.5, 2, -2.5]",
                ModelCameraPresets.BlockbenchPosition + " → " + ModelCameraPresets.DefaultPosition);

            double tanVertical = Math.Tan(ModelCameraPresets.FieldOfViewDegrees * Math.PI / 360);
            checks.That(Near(ModelCameraPresets.HorizontalFieldOfView(45, 1), 45)
                && Near(Math.Tan(ModelCameraPresets.HorizontalFieldOfView(45, 2) * Math.PI / 360), 2 * tanVertical)
                && Near(Math.Tan(ModelCameraPresets.HorizontalFieldOfView(45, 0.5) * Math.PI / 360), 0.5 * tanVertical)
                && Near(ModelCameraPresets.HorizontalFieldOfView(45, double.NaN), 45),
                "垂直 FOV 45° 按视口比例换算成 WPF 的水平视场角（Aspect=宽/高）",
                ModelCameraPresets.HorizontalFieldOfView(45, 2).ToString("F2") + "° @2:1");

            PerspectiveCamera lens = new();
            ModelCameraPresets.ApplyLens(lens, 800, 400);
            checks.That(Near(lens.FieldOfView, ModelCameraPresets.HorizontalFieldOfView(45, 2))
                && Near(lens.NearPlaneDistance, 1.0 / 16)
                && Near(lens.FarPlaneDistance, 30000.0 / 16),
                "相机镜头由预设统一设水平 FOV、近裁与远裁（Aspect 取视口宽高）",
                lens.FieldOfView.ToString("F2") + "° / near=" + lens.NearPlaneDistance + " / far=" + lens.FarPlaneDistance);

            CameraFrame watch = ModelCameraPresets.For(ModelCameraMode.Watch, bounds);
            checks.That(Near(target.X, center.X) && Near(target.Y, center.Y) && Near(target.Z, center.Z),
                "注视点（Target）是包围盒的中心（盔甲架身体中心）", target.ToString());
            checks.That(Near(watch.Position.X, ModelCameraPresets.DefaultPosition.X)
                && Near(watch.Position.Y, ModelCameraPresets.DefaultPosition.Y)
                && Near(watch.Position.Z, ModelCameraPresets.DefaultPosition.Z),
                "Watch 起始机位固定在归一化后的默认位置 [2.5, 2, -2.5]", watch.Position.ToString());
            checks.That(watch.Position.X > target.X && watch.Position.Y > target.Y && watch.Position.Z < target.Z,
                "默认机位在 +X 上方偏 -Z（正面朝镜头且指向画面左方）", watch.Position.ToString());
            checks.That(LooksAt(watch, target), "Watch 看着固定注视点（身体中心）");
            checks.That(Near(watch.Target.X, target.X) && Near(watch.Target.Y, target.Y) && Near(watch.Target.Z, target.Z)
                && Near(watch.LookDirection.Length, (watch.Position - target).Length),
                "Watch 的 LookDirection 长度等于离注视点的距离：Helix 的 CameraTarget（Position + LookDirection）落在身体中心",
                watch.Target.ToString());

            Vector3D toCamera = watch.Position - target;
            toCamera.Normalize();
            checks.That(Vector3D.DotProduct(toCamera, ModelOrientation.Front) > 0.5,
                "模型正面（+X）朝向镜头，默认机位看得到正面",
                Vector3D.DotProduct(toCamera, ModelOrientation.Front).ToString("F3"));
            Vector3D lookNormalized = watch.LookDirection;
            lookNormalized.Normalize();
            Vector3D screenRight = Vector3D.CrossProduct(lookNormalized, watch.UpDirection);
            screenRight.Normalize();
            checks.That(Vector3D.DotProduct(screenRight, ModelOrientation.Front) < -0.2,
                "模型正面 +X 在默认画面里指向左方（投影在屏幕右方向的反侧）",
                Vector3D.DotProduct(screenRight, ModelOrientation.Front).ToString("F3"));

            CameraFrame free = ModelCameraPresets.For(ModelCameraMode.Free, bounds);
            checks.That(Near(free.Position.X, watch.Position.X) && Near(free.Position.Y, watch.Position.Y)
                && Near(free.Position.Z, watch.Position.Z) && LooksAt(free, target),
                "Free 与 Watch 共用同一个起始机位", free.Position.ToString());

            CameraFrame empty = ModelCameraPresets.For(ModelCameraMode.Watch, Rect3D.Empty);
            checks.That(ModelCameraPresets.Target(Rect3D.Empty) == new Point3D(0, 0, 0)
                && Near(empty.Position.X, ModelCameraPresets.DefaultPosition.X)
                && Near(empty.Position.Y, ModelCameraPresets.DefaultPosition.Y)
                && Near(empty.Position.Z, ModelCameraPresets.DefaultPosition.Z)
                && LooksAt(empty, new Point3D(0, 0, 0)),
                "空包围盒的注视点落在原点，默认机位仍是归一化预设位置", empty.Position.ToString());

            Rect3D tall = new(-0.5, 0, -0.5, 1, bounds.SizeY * 2, 1);
            CameraFrame tallFrame = ModelCameraPresets.For(ModelCameraMode.Watch, tall);
            Point3D tallTarget = ModelCameraPresets.Target(tall);
            checks.That(Near(tallFrame.Position.X, ModelCameraPresets.DefaultPosition.X)
                && Near(tallFrame.Position.Y, ModelCameraPresets.DefaultPosition.Y)
                && Near(tallFrame.Position.Z, ModelCameraPresets.DefaultPosition.Z)
                && Near(tallTarget.Y, tall.Y + tall.SizeY / 2) && LooksAt(tallFrame, tallTarget),
                "默认机位不随模型高度缩放，注视点跟着模型中心走（Blockbench 固定归一化预设）",
                tallFrame.Position + " → " + tallTarget);

            #endregion

            #region 垂直限位：总范围 180°

            checks.That(Near(ModelCameraPresets.PitchRangeDegrees, 180)
                && Near(ModelCameraPresets.PitchLimitDegrees, 90)
                && Near(ModelCameraPresets.ClampPitch(120), 90)
                && Near(ModelCameraPresets.ClampPitch(-120), -90)
                && Near(ModelCameraPresets.ClampPitch(35), 35),
                "垂直方向锁 180°：俯仰角夹在 ±90° 内，越界停在极限",
                ModelCameraPresets.ClampPitch(120) + " / " + ModelCameraPresets.ClampPitch(-120));

            CameraFrame top = ModelCameraPresets.Orbit(target, 0, 120, 4);
            CameraFrame bottom = ModelCameraPresets.Orbit(target, 0, -120, 4);
            checks.That(Near(top.Position.Y, target.Y + 4) && Near(top.LookDirection.Y, -4)
                && Near(top.UpDirection.Length, 1) && Near(top.Target.Y, target.Y),
                "仰角越界时停在正上方，上方向不退化，视线长度仍是距离（=4）",
                top.Position + " look=" + top.LookDirection + " up=" + top.UpDirection);
            checks.That(Near(bottom.Position.Y, target.Y - 4) && Near(bottom.LookDirection.Y, 4)
                && Near(bottom.UpDirection.Length, 1) && Near(bottom.Target.Y, target.Y),
                "俯角越界时停在正下方，上方向不退化，视线长度仍是距离（=4）",
                bottom.Position + " look=" + bottom.LookDirection + " up=" + bottom.UpDirection);

            CameraFrame freeTop = ModelCameraPresets.LookFrom(new Point3D(0, 1, 0), 0, 120);
            CameraFrame freeDown = ModelCameraPresets.LookFrom(new Point3D(0, 1, 0), 0, -120);
            checks.That(Near(freeTop.LookDirection.Y, 1) && Near(freeDown.LookDirection.Y, -1)
                && freeTop.Position == new Point3D(0, 1, 0),
                "自由视角原地转头同样夹在 ±90° 内，位置不动");

            #endregion

            #region 滚轮缩放：区间 [0.5, 12] 格、每格恒定 0.25 格

            checks.That(Near(ModelCameraPresets.MinZoomDistance, 0.5)
                && Near(ModelCameraPresets.MaxZoomDistance, 12.0)
                && Near(ModelCameraPresets.ZoomStepPerNotch, 0.25)
                && ModelCameraPresets.MinZoomDistance < ModelCameraPresets.MaxZoomDistance,
                "滚轮缩放区间固定 0.5..12 格，每格固定步长 0.25 格",
                ModelCameraPresets.MinZoomDistance + ".." + ModelCameraPresets.MaxZoomDistance
                + " / 步长 " + ModelCameraPresets.ZoomStepPerNotch);

            checks.That(Near(ModelCameraPresets.ZoomedDistance(4, 1), 3.75)
                && Near(ModelCameraPresets.ZoomedDistance(4, -1), 4.25),
                "滚轮向上（正 notch）拉近 0.25 格，向下拉远 0.25 格",
                ModelCameraPresets.ZoomedDistance(4, 1) + " / " + ModelCameraPresets.ZoomedDistance(4, -1));

            bool constantInward = true;
            bool constantOutward = true;
            double worstStepError = 0;
            for (int i = 0; i <= 46; i++)
            {
                double probeDistance = 0.5 + i * 0.25;
                double inward = ModelCameraPresets.ZoomedDistance(probeDistance, 1);
                double outward = ModelCameraPresets.ZoomedDistance(probeDistance, -1);
                double expectedInward = Math.Max(ModelCameraPresets.MinZoomDistance, probeDistance - ModelCameraPresets.ZoomStepPerNotch);
                double expectedOutward = Math.Min(ModelCameraPresets.MaxZoomDistance, probeDistance + ModelCameraPresets.ZoomStepPerNotch);
                double errorIn = Math.Abs(inward - expectedInward);
                double errorOut = Math.Abs(outward - expectedOutward);
                worstStepError = Math.Max(worstStepError, Math.Max(errorIn, errorOut));
                if (errorIn > 1e-9)
                {
                    constantInward = false;
                }
                if (errorOut > 1e-9)
                {
                    constantOutward = false;
                }
            }
            checks.That(constantInward && constantOutward && worstStepError < 1e-9,
                "区间内任一点每格都恰好移动 0.25 格（离注视点越近也不会变慢，不呈递减趋势）",
                "最大误差 " + worstStepError.ToString("E2"));

            double scrollIn = 6.0;
            List<double> scrollSteps = [];
            for (int i = 0; i < 8; i++)
            {
                double next = ModelCameraPresets.ZoomedDistance(scrollIn, 1);
                scrollSteps.Add(next - scrollIn);
                scrollIn = next;
            }
            double scrollOut = 6.0;
            for (int i = 0; i < 8; i++) scrollOut = ModelCameraPresets.ZoomedDistance(scrollOut, -1);
            checks.That(scrollSteps.All(step => Math.Abs(step + 0.25) < 1e-9) && Near(scrollIn, 4.0) && Near(scrollOut, 8.0),
                "连续滚 8 格：距离 6 → 4 或 6 → 8，每格步长都是 0.25（单调、等步长）",
                string.Join(",", scrollSteps.Select(step => step.ToString("F2"))) + " → " + scrollIn.ToString("F2"));

            checks.That(Near(ModelCameraPresets.ZoomedDistance(0.5, 1), 0.5)
                && Near(ModelCameraPresets.ZoomedDistance(0.6, 4), 0.5)
                && Near(ModelCameraPresets.ZoomedDistance(12, -1), 12)
                && Near(ModelCameraPresets.ZoomedDistance(11.9, -4), 12),
                "到最近 0.5 格 / 最远 12 格就停在边界，继续滚不会穿出去",
                ModelCameraPresets.ZoomedDistance(0.6, 4) + " / " + ModelCameraPresets.ZoomedDistance(11.9, -4));

            checks.That(Near(ModelCameraPresets.ZoomedDistance(50, 0), 12)
                && Near(ModelCameraPresets.ZoomedDistance(0.01, 0), 0.5)
                && Near(ModelCameraPresets.ZoomedDistance(double.NaN, 0), 12)
                && Near(ModelCameraPresets.ZoomedDistance(4, double.NaN), 4),
                "区间外的起始距离先夹回区间；无效输入不抛出也不乱跑");

            Point3D freeTarget = new(0, 0, 0);
            Point3D freeBehind = new(4, 0, 0);
            Point3D freeForward = ModelCameraPresets.ZoomedPosition(freeBehind, new Vector3D(-1, 0, 0), freeTarget, 1);
            Point3D freeBack = ModelCameraPresets.ZoomedPosition(freeBehind, new Vector3D(-1, 0, 0), freeTarget, -1);
            checks.That(Near(freeForward.X, 3.75) && Near(freeForward.Y, 0) && Near(freeForward.Z, 0)
                && Near(freeBack.X, 4.25) && Near(freeBack.Y, 0) && Near(freeBack.Z, 0),
                "自由视角滚轮沿当前视线前进/后退 0.25 格（不是直接改到注视点的距离）",
                freeForward + " / " + freeBack);

            Point3D freeScaled = ModelCameraPresets.ZoomedPosition(freeBehind, new Vector3D(-5, 0, 0), freeTarget, 1);
            checks.That(Near(freeScaled.X, freeForward.X) && Near(freeScaled.Y, freeForward.Y) && Near(freeScaled.Z, freeForward.Z),
                "视线方向先归一化再用（长度不影响步长）", freeScaled.ToString());

            Point3D freeSideways = ModelCameraPresets.ZoomedPosition(freeBehind, new Vector3D(0, 0, -1), freeTarget, 1);
            checks.That(Near(freeSideways.X, 4) && Near(freeSideways.Y, 0) && Near(freeSideways.Z, -0.25),
                "自由视角的前进方向是当前视线本身（侧着看时沿侧向移动）", freeSideways.ToString());

            Point3D freeOuterLimit = ModelCameraPresets.ZoomedPosition(new Point3D(0, 0, 11.9), new Vector3D(0, 0, -1), freeTarget, -1);
            Point3D freeInnerLimit = ModelCameraPresets.ZoomedPosition(new Point3D(0, 0, 0.6), new Vector3D(0, 0, -1), freeTarget, 1);
            checks.That(Near((freeOuterLimit - freeTarget).Length, 12.0) && Near(freeOuterLimit.Z, 12.0)
                && Near((freeInnerLimit - freeTarget).Length, 0.5) && Near(freeInnerLimit.Z, 0.5),
                "自由视角同样夹在 0.5..12 格：跨过边界时贴着边界停住（不越界也不整步作废）",
                freeOuterLimit + " / " + freeInnerLimit);

            Point3D freeAway = new(20, 0, 0);
            Point3D freeCloser = ModelCameraPresets.ZoomedPosition(freeAway, new Vector3D(-1, 0, 0), freeTarget, 1);
            Point3D freeFurther = ModelCameraPresets.ZoomedPosition(freeAway, new Vector3D(-1, 0, 0), freeTarget, -1);
            checks.That(Near(freeCloser.X, 19.75) && Near(freeFurther.X, 20),
                "自由视角已经飞出区间时：只接受往区间里靠的移动，继续往外被拒绝",
                freeCloser.X.ToString("F2") + " / " + freeFurther.X.ToString("F2"));

            checks.That(ModelCameraPresets.ZoomedPosition(freeBehind, new Vector3D(0, 0, 0), freeTarget, 1) == freeBehind
                && ModelCameraPresets.ZoomedPosition(freeBehind, new Vector3D(-1, 0, 0), freeTarget, double.NaN) == freeBehind,
                "自由视角无效视线或无效滚轮量时位置不动");

            #endregion

            #region 视角立方体面点击：注视模式绕身体中心插值

            checks.That(Near(ModelCameraPresets.ViewCubeTurnMilliseconds, 280),
                "视角立方体点击后注视模式插值时长固定 280ms",
                ModelCameraPresets.ViewCubeTurnMilliseconds.ToString("F0"));

            (string Label, Vector3D Look, Vector3D Up)[] viewFaces =
            [
                ("前（+X 面）", new Vector3D(-1, 0, 0), new Vector3D(0, 1, 0)),
                ("后（-X 面）", new Vector3D(1, 0, 0), new Vector3D(0, 1, 0)),
                ("右（+Z 面）", new Vector3D(0, 0, -1), new Vector3D(0, 1, 0)),
                ("左（-Z 面）", new Vector3D(0, 0, 1), new Vector3D(0, 1, 0)),
                ("上（+Y 面）", new Vector3D(0, -1, 0), new Vector3D(1, 0, 0)),
                ("下（-Y 面）", new Vector3D(0, 1, 0), new Vector3D(-1, 0, 0)),
            ];
            Point3D cubeAnchor = new(0, 1, 0);
            const double cubeDistance = 6.0;
            List<string> badFaces = [];
            foreach ((string label, Vector3D look, Vector3D up) in viewFaces)
            {
                (double yaw, double pitch) = ModelCameraPresets.OrbitAnglesFor(look, up);
                CameraFrame frame = ModelCameraPresets.Orbit(cubeAnchor, yaw, pitch, cubeDistance);
                if (!SameDirection(frame.LookDirection, look) || !SameDirection(frame.UpDirection, up)
                    || !Near((frame.Position - cubeAnchor).Length, cubeDistance))
                {
                    badFaces.Add(label + " yaw=" + yaw.ToString("F1") + " pitch=" + pitch.ToString("F1"));
                }
            }
            checks.That(badFaces.Count == 0,
                "立方体六个面：点击后相机站在对应面、看向身体中心，视线与上方向跟面一致、距离不变",
                badFaces.Count == 0 ? "6 面全部对齐" : string.Join("; ", badFaces));

            checks.That(Near(ModelCameraPresets.ShortestYawDelta(170, -170), 20)
                && Near(ModelCameraPresets.ShortestYawDelta(-170, 170), -20)
                && Near(ModelCameraPresets.ShortestYawDelta(0, 180), 180),
                "方位角走最短路径：170° → -170° 只转 +20° 而不是 -340°",
                ModelCameraPresets.ShortestYawDelta(170, -170).ToString("F1"));

            CameraFrame turnStart = ModelCameraPresets.OrbitTransition(cubeAnchor, 170, 10, -170, -20, cubeDistance, 0);
            CameraFrame turnEnd = ModelCameraPresets.OrbitTransition(cubeAnchor, 170, 10, -170, -20, cubeDistance, 1);
            CameraFrame turnMid = ModelCameraPresets.OrbitTransition(cubeAnchor, 170, 10, -170, -20, cubeDistance, 0.5);
            CameraFrame turnFromExpected = ModelCameraPresets.Orbit(cubeAnchor, 170, 10, cubeDistance);
            CameraFrame turnEndExpected = ModelCameraPresets.Orbit(cubeAnchor, -170, -20, cubeDistance);
            CameraFrame turnMidExpected = ModelCameraPresets.Orbit(cubeAnchor, 180, -5, cubeDistance);
            checks.That(SameDirection(turnStart.LookDirection, turnFromExpected.LookDirection)
                && SameDirection(turnStart.UpDirection, turnFromExpected.UpDirection)
                && Near((turnStart.Position - cubeAnchor).Length, cubeDistance),
                "插值进度 0 等于起点机位（距离、朝向不变）");
            checks.That(SameDirection(turnEnd.LookDirection, turnEndExpected.LookDirection)
                && SameDirection(turnEnd.UpDirection, turnEndExpected.UpDirection)
                && Near((turnEnd.Position - cubeAnchor).Length, cubeDistance),
                "插值进度 1 等于目标面机位");
            checks.That(SameDirection(turnMid.LookDirection, turnMidExpected.LookDirection)
                && SameDirection(turnMid.UpDirection, turnMidExpected.UpDirection)
                && Near((turnMid.Position - cubeAnchor).Length, cubeDistance),
                "插值到一半：方位走最短路径到 180°、俯仰到 -5°（跨 ±180° 不绕远路）",
                turnMid.Position.ToString());

            double[] progressSamples = [-0.5, 0.0, 0.25, 0.5, 0.75, 1.0, 1.5];
            bool distanceFixed = progressSamples.All(progress =>
                Near((ModelCameraPresets.OrbitTransition(cubeAnchor, 170, 10, -170, -20, cubeDistance, progress).Position - cubeAnchor).Length, cubeDistance));
            CameraFrame turnBelow = ModelCameraPresets.OrbitTransition(cubeAnchor, 170, 10, -170, -20, cubeDistance, -0.5);
            CameraFrame turnAbove = ModelCameraPresets.OrbitTransition(cubeAnchor, 170, 10, -170, -20, cubeDistance, 1.5);
            checks.That(distanceFixed
                && Near(turnBelow.Position.X, turnFromExpected.Position.X) && Near(turnBelow.Position.Y, turnFromExpected.Position.Y)
                && Near(turnBelow.Position.Z, turnFromExpected.Position.Z)
                && Near(turnAbove.Position.X, turnEndExpected.Position.X) && Near(turnAbove.Position.Y, turnEndExpected.Position.Y)
                && Near(turnAbove.Position.Z, turnEndExpected.Position.Z),
                "插值全程距离不变，进度越界（<0 或 >1）夹在起终点");

            #endregion

            #region 预览光照：环境光 + 六方向平行光

            Model3DGroup lights = ModelLighting.Create();
            List<AmbientLight> ambientLights = lights.Children.OfType<AmbientLight>().ToList();
            List<DirectionalLight> directionalLights = lights.Children.OfType<DirectionalLight>().ToList();
            checks.That(lights.Children.Count == 7 && ambientLights.Count == 1 && directionalLights.Count == 6,
                "预览光照 = 1 盏环境光 + 6 盏平行光",
                lights.Children.Count + "（环境 " + ambientLights.Count + " / 平行 " + directionalLights.Count + "）");

            Vector3D[] expectedDirections =
            [
                new Vector3D(-1, 0, 0), new Vector3D(1, 0, 0),
                new Vector3D(0, -1, 0), new Vector3D(0, 1, 0),
                new Vector3D(0, 0, -1), new Vector3D(0, 0, 1),
            ];
            checks.That(expectedDirections.All(direction => directionalLights.Any(light => SameDirection(light.Direction, direction))),
                "六盏平行光覆盖 ±X、±Y、±Z 六个方向各一次",
                string.Join(" ", directionalLights.Select(light => light.Direction.ToString())));

            Color ambientColor = ambientLights.Count > 0 ? ambientLights[0].Color : Colors.Black;
            double Lit(Vector3D normal)
            {
                double total = ambientColor.R / 255.0;
                foreach (DirectionalLight light in directionalLights)
                {
                    Vector3D direction = light.Direction;
                    direction.Normalize();
                    double facing = Vector3D.DotProduct(normal, -direction);
                    if (facing > 0)
                    {
                        total += facing * light.Color.R / 255.0;
                    }
                }
                return total;
            }
            double topLight = Lit(new Vector3D(0, 1, 0));
            double bottomLight = Lit(new Vector3D(0, -1, 0));
            double frontLight = Lit(new Vector3D(1, 0, 0));
            double backLight = Lit(new Vector3D(-1, 0, 0));
            double rightLight = Lit(new Vector3D(0, 0, 1));
            double leftLight = Lit(new Vector3D(0, 0, -1));
            checks.That(Math.Abs(topLight - 1.0) < 0.01 && Math.Abs(bottomLight - 0.5) < 0.01
                && Math.Abs(frontLight - 0.8) < 0.01 && Math.Abs(backLight - 0.8) < 0.01
                && Math.Abs(rightLight - 0.6) < 0.01 && Math.Abs(leftLight - 0.6) < 0.01,
                "六方向明暗：顶 1.0、底 0.5、正面/背面 0.8、左/右面 0.6（接近方块预览的面明暗）",
                "顶" + topLight.ToString("F2") + " 底" + bottomLight.ToString("F2")
                + " ±X=" + frontLight.ToString("F2") + "/" + backLight.ToString("F2")
                + " ±Z=" + rightLight.ToString("F2") + "/" + leftLight.ToString("F2"));

            Model3DGroup reusedLights = ModelLighting.Create();
            reusedLights.Children.Clear();
            reusedLights.Children.Add(new DirectionalLight());
            ModelLighting.Apply(reusedLights);
            checks.That(reusedLights.Children.Count == 7
                && reusedLights.Children.OfType<AmbientLight>().Count() == 1
                && reusedLights.Children.OfType<DirectionalLight>().Count() == 6,
                "Apply 先清掉旧灯再挂完整的一套（重复调用不会越叠越多）",
                reusedLights.Children.Count + " 盏");

            #endregion

            #region 场景装配与命中回查

            Material baseMaterial = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4)));
            ModelScene scene = new(meshes, binding, baseMaterial);
            checks.That(scene.Parts.Length == 6 && scene.Root.Children.Count == 7,
                "六个部位各一个节点，不参与摆姿的底盘也挂到根上",
                scene.Parts.Length + " / " + scene.Root.Children.Count);
            Rect3D staticBounds = scene.Root.Children[6] is ModelVisual3D staticVisual
                && staticVisual.Content is Model3D staticModel
                ? staticModel.Bounds
                : Rect3D.Empty;
            checks.That(!staticBounds.IsEmpty && staticBounds.SizeY < 0.1 && staticBounds.SizeX > 0.5,
                "没对应部位的几何照样画出来（底盘是扁的那块）", staticBounds.ToString());

            checks.That(ModelOrientation.ToWorld(ModelOrientation.RawFront) == ModelOrientation.Front
                && ModelOrientation.Front == new Vector3D(1, 0, 0)
                && ModelOrientation.ToWorld(new Vector3D(1, 0, 0)) == new Vector3D(0, 0, 1),
                "模型朝向统一绕 Y 转 -90°：正面 -Z → +X，原 +X 侧 → +Z");
            checks.That(scene.Root.Transform is not null && !scene.Root.Transform.Value.IsIdentity,
                "场景根节点挂着这次朝向旋转（架体、盔甲、摆姿轴与旋转环一起转）");
            Point3D transferredFront = scene.Root.Transform is null
                ? new Point3D(0, 0, -1)
                : scene.Root.Transform.Value.Transform(new Point3D(0, 0, -1));
            checks.That(Near(transferredFront.X, 1) && Near(transferredFront.Y, 0) && Near(transferredFront.Z, 0),
                "根节点变换把原始正面 -Z 转到 +X", transferredFront.ToString());
            checks.That(MatchesBounds(scene.Bounds, bounds),
                "场景包围盒也按旋转后的世界空间算（盔甲一起并入）", scene.Bounds.ToString());

            PartVisual head = scene.Find(ArmorStandPart.Head);
            checks.That(head is not null && head.BoneName == "head" && head.Model.Geometry is not null,
                "头找到自己的骨骼与网格");
            checks.That(scene.Locate(head.Model) is PartVisual located && located.Part == ArmorStandPart.Head,
                "命中头部的 Model3D 能回查到部位");
            checks.That(scene.Locate(null) is null && scene.Locate(new GeometryModel3D()) is null,
                "认不出的 Model3D 返回 null，不乱猜");
            checks.That(scene.Notes.Length == 0, "底盘不参与摆姿这件事不再报成构建提示",
                Join(scene.Notes));

            scene.ApplyPose(PoseState.Default);
            checks.That(head.Visual.Transform.Value.IsIdentity, "零姿态是单位变换");
            scene.ApplyPose(PoseState.Default.With(ArmorStandPart.Head, new EulerAngles(0, 0, 90)));
            checks.That(!head.Visual.Transform.Value.IsIdentity, "套姿态时头自己转");
            checks.That(scene.Find(ArmorStandPart.Body).Visual.Transform.Value.IsIdentity,
                "只转头，身子的变换还是单位");

            #endregion

            #region 提示分槽位（评审 3）

            PreviewNotes notes = new();
            checks.That(!notes.HasResourceText && !notes.HasArmorText, "新建的提示两个槽位都空");

            notes.SetScene("缺少预览模型：a.geo.json");
            checks.That(notes.ResourceText == "缺少预览模型：a.geo.json" && notes.HasResourceText,
                "场景提示落在第一行", notes.ResourceText);
            checks.That(!notes.HasArmorText, "场景提示不会跑到装备那行");

            notes.SetCatalog("attachables 里有两份没读成");
            checks.That(notes.ResourceText == "缺少预览模型：a.geo.json；attachables 里有两份没读成",
                "场景与目录合成第一行，两段都在", notes.ResourceText);

            notes.SetArmor("头盔的几何不在资源包里");
            checks.That(notes.ArmorText == "头盔的几何不在资源包里", "装备提示落在第二行");
            checks.That(notes.ResourceText == "缺少预览模型：a.geo.json；attachables 里有两份没读成",
                "写装备提示不许动第一行——此前被顶掉的就是这一条", notes.ResourceText);

            // 反过来也要成立：先有装备提示，再写目录提示，两条都得留着。
            PreviewNotes later = new();
            later.SetArmor("头盔的几何不在资源包里");
            later.SetCatalog("attachables 里有两份没读成");
            checks.That(later.ArmorText == "头盔的几何不在资源包里", "写目录提示不许动装备那行");
            checks.That(later.ResourceText == "attachables 里有两份没读成", "目录提示自己占第一行", later.ResourceText);

            notes.SetArmor("");
            checks.That(!notes.HasArmorText && notes.HasResourceText, "清掉一条不影响另一条");

            notes.SetScene(null);
            checks.That(notes.ResourceText == "attachables 里有两份没读成", "传 null 当清空，调用方不用先判空",
                notes.ResourceText);

            notes.SetCatalog("");
            checks.That(!notes.HasResourceText && !notes.HasArmorText, "两条都清掉时都不显示");

            #endregion

            #region 三色旋转环（m02574 6）

            Point3D ringCenter = RotationRingGizmo.Center(bounds);
            checks.That(Near(ringCenter.X, center.X) && Near(ringCenter.Y, center.Y) && Near(ringCenter.Z, center.Z),
                "旋转环的圆心取模型包围盒中心", ringCenter.ToString());

            double halfDiagonal = 0.5 * Math.Sqrt(bounds.SizeX * bounds.SizeX + bounds.SizeY * bounds.SizeY + bounds.SizeZ * bounds.SizeZ);
            double ringRadius = RotationRingGizmo.Radius(bounds);
            checks.That(ringRadius > halfDiagonal && Near(ringRadius, halfDiagonal + RotationRingGizmo.RadiusMargin),
                "环半径＝半对角线＋余量，整个盔甲架圈在环里", ringRadius.ToString("F3"));
            checks.That(Near(RotationRingGizmo.Radius(Rect3D.Empty), RotationRingGizmo.EmptyRadius)
                && RotationRingGizmo.Center(Rect3D.Empty) == RotationRingGizmo.EmptyCenter,
                "没有包围盒时也给得出环心与半径（不除零）");
            double tubeRadius = RotationRingGizmo.TubeRadius(ringRadius);
            checks.That(Near(tubeRadius, ringRadius * RotationRingGizmo.TubeRatio) && tubeRadius > 0.02,
                "环管有体积：管半径是环半径的固定比例", tubeRadius.ToString("F3"));
            checks.That(RotationRingGizmo.Axes.Length == 3 && RotationRingGizmo.Axes.Distinct().Count() == 3,
                "红绿蓝三个环各对应一根轴");

            foreach (RotationRingAxis axis in RotationRingGizmo.Axes)
            {
                (Vector3D u, Vector3D v, Vector3D normal) = RotationRingGizmo.Basis(axis);
                Vector3D cross = Vector3D.CrossProduct(u, v);
                checks.That(Near(u.Length, 1) && Near(v.Length, 1) && Near(normal.Length, 1)
                    && Near(Vector3D.DotProduct(u, v), 0) && Near(Vector3D.DotProduct(u, normal), 0)
                    && Near(cross.X, normal.X) && Near(cross.Y, normal.Y) && Near(cross.Z, normal.Z),
                    "环基是右手正交基：U 叉 V = 法向（" + axis + "）", cross.ToString());
            }
            checks.That(Near(RotationRingGizmo.Basis(RotationRingAxis.X).Normal.Z, 1)
                && Near(RotationRingGizmo.Basis(RotationRingAxis.Y).Normal.Y, 1)
                && Near(RotationRingGizmo.Basis(RotationRingAxis.Z).Normal.X, -1),
                "旋转环跟着模型朝向转：X 环法向 +Z、Y 环法向 +Y、Z 环法向 -X",
                RotationRingGizmo.Basis(RotationRingAxis.X).Normal + " / "
                + RotationRingGizmo.Basis(RotationRingAxis.Y).Normal + " / "
                + RotationRingGizmo.Basis(RotationRingAxis.Z).Normal);
            checks.That(RotationRingGizmo.Basis(RotationRingAxis.X).Normal == ModelOrientation.ToWorld(new Vector3D(1, 0, 0))
                && RotationRingGizmo.Basis(RotationRingAxis.Y).Normal == ModelOrientation.ToWorld(new Vector3D(0, 1, 0))
                && RotationRingGizmo.Basis(RotationRingAxis.Z).Normal == ModelOrientation.ToWorld(new Vector3D(0, 0, 1)),
                "环基就是把部位局部轴经 ModelOrientation 转到世界空间");

            Color xColor = RotationRingGizmo.ColorOf(RotationRingAxis.X);
            Color yColor = RotationRingGizmo.ColorOf(RotationRingAxis.Y);
            Color zColor = RotationRingGizmo.ColorOf(RotationRingAxis.Z);
            checks.That(xColor.R > xColor.G && xColor.R > xColor.B
                && yColor.G > yColor.R && yColor.G > yColor.B
                && zColor.B > zColor.R && zColor.B > zColor.G,
                "三个环按红（X）/绿（Y）/蓝（Z）区分", xColor + " / " + yColor + " / " + zColor);
            checks.That(RotationRingGizmo.ColorFor(RotationRingAxis.X, false) == Color.FromRgb(242, 157, 154)
                && RotationRingGizmo.ColorFor(RotationRingAxis.Y, false) == Color.FromRgb(161, 208, 163)
                && RotationRingGizmo.ColorFor(RotationRingAxis.Z, false) == Color.FromRgb(151, 195, 239),
                "没被指着的环颜色往白色掺一半（色彩浓淡减半）",
                RotationRingGizmo.ColorFor(RotationRingAxis.X, false) + " / " + RotationRingGizmo.ColorFor(RotationRingAxis.Y, false) + " / " + RotationRingGizmo.ColorFor(RotationRingAxis.Z, false));
            checks.That(RotationRingGizmo.ColorFor(RotationRingAxis.X, true) == RotationRingGizmo.ColorOf(RotationRingAxis.X)
                && RotationRingGizmo.ColorFor(RotationRingAxis.Y, true) == RotationRingGizmo.ColorOf(RotationRingAxis.Y)
                && RotationRingGizmo.ColorFor(RotationRingAxis.Z, true) == RotationRingGizmo.ColorOf(RotationRingAxis.Z),
                "指上来或正拖的环用回原色（和淡色拉出对比）");

            checks.That(Near(RotationRingGizmo.DefaultOpacity, 0.30) && Near(RotationRingGizmo.ActiveOpacity, 0.80),
                "圆环默认 30% 透明度，指到/拖拽的环提到 80%",
                RotationRingGizmo.DefaultOpacity + " / " + RotationRingGizmo.ActiveOpacity);
            checks.That(Near(RotationRingGizmo.OpacityFor(false), 0.30) && Near(RotationRingGizmo.OpacityFor(true), 0.80),
                "透明度按是否高亮取默认值或高亮值");
            checks.That(RotationRingGizmo.AlphaOf(0.30) == 77 && RotationRingGizmo.AlphaOf(0.80) == 204
                && RotationRingGizmo.AlphaOf(0) == 0 && RotationRingGizmo.AlphaOf(1) == 255,
                "透明度换算成画刷 alpha 字节（30%→77，80%→204）",
                RotationRingGizmo.AlphaOf(0.30) + " / " + RotationRingGizmo.AlphaOf(0.80));

            MeshGeometry3D ringX = RotationRingGizmo.BuildTorus(ringCenter, RotationRingAxis.X, ringRadius, tubeRadius);
            MeshGeometry3D ringY = RotationRingGizmo.BuildTorus(ringCenter, RotationRingAxis.Y, ringRadius, tubeRadius);
            MeshGeometry3D ringZ = RotationRingGizmo.BuildTorus(ringCenter, RotationRingAxis.Z, ringRadius, tubeRadius);
            checks.That(ringX.Positions.Count >= RotationRingGizmo.Segments * RotationRingGizmo.Sides
                && ringX.TriangleIndices.Count >= RotationRingGizmo.Segments * RotationRingGizmo.Sides * 2
                && ringY.Positions.Count == ringX.Positions.Count && ringZ.Positions.Count == ringX.Positions.Count,
                "圆环是闭合管体（Helix MeshBuilder.AddTube 沿圆周扫出），不是一根细线",
                ringX.Positions.Count + " 点 / " + ringX.TriangleIndices.Count + " 索引");

            double wide = 2 * (ringRadius + tubeRadius);
            double thin = 2 * tubeRadius;
            Rect3D bx = ringX.Bounds;
            Rect3D by = ringY.Bounds;
            Rect3D bz = ringZ.Bounds;
            checks.That(Math.Abs(bx.SizeX - wide) < 1e-3 && Math.Abs(bx.SizeY - wide) < 1e-3 && Math.Abs(bx.SizeZ - thin) < 1e-3,
                "X 环法向 +Z，只在 Z 方向有厚度（躺在 XY 平面）", bx.SizeX.ToString("F3") + "/" + bx.SizeY.ToString("F3") + "/" + bx.SizeZ.ToString("F3"));
            checks.That(Math.Abs(by.SizeX - wide) < 1e-3 && Math.Abs(by.SizeY - thin) < 1e-3 && Math.Abs(by.SizeZ - wide) < 1e-3,
                "Y 环法向 +Y，只在 Y 方向有厚度（躺在 XZ 平面）", by.SizeX.ToString("F3") + "/" + by.SizeY.ToString("F3") + "/" + by.SizeZ.ToString("F3"));
            checks.That(Math.Abs(bz.SizeX - thin) < 1e-3 && Math.Abs(bz.SizeY - wide) < 1e-3 && Math.Abs(bz.SizeZ - wide) < 1e-3,
                "Z 环法向 -X，只在 X 方向有厚度（躺在 YZ 平面）", bz.SizeX.ToString("F3") + "/" + bz.SizeY.ToString("F3") + "/" + bz.SizeZ.ToString("F3"));
            checks.That(bx.X <= bounds.X + 1e-9 && bx.X + bx.SizeX >= bounds.X + bounds.SizeX - 1e-9
                && bx.Y <= bounds.Y + 1e-9 && bx.Y + bx.SizeY >= bounds.Y + bounds.SizeY - 1e-9
                && by.X <= bounds.X + 1e-9 && by.X + by.SizeX >= bounds.X + bounds.SizeX - 1e-9
                && by.Z <= bounds.Z + 1e-9 && by.Z + by.SizeZ >= bounds.Z + bounds.SizeZ - 1e-9
                && bz.Y <= bounds.Y + 1e-9 && bz.Y + bz.SizeY >= bounds.Y + bounds.SizeY - 1e-9
                && bz.Z <= bounds.Z + 1e-9 && bz.Z + bz.SizeZ >= bounds.Z + bounds.SizeZ - 1e-9,
                "环把盔甲架整个囊括其中（三个环都比模型大）");

            #endregion

            #region 拖环的角度算术

            (Vector3D zu, Vector3D zv, Vector3D zn) = RotationRingGizmo.Basis(RotationRingAxis.Z);
            checks.That(Near(RotationRingGizmo.AngleRadians(ringCenter + zu, ringCenter, zu, zv), 0)
                && Near(RotationRingGizmo.AngleRadians(ringCenter + zv, ringCenter, zu, zv), Math.PI / 2)
                && Near(Math.Abs(RotationRingGizmo.AngleRadians(ringCenter - zu, ringCenter, zu, zv)), Math.PI)
                && Near(RotationRingGizmo.AngleRadians(ringCenter - zv, ringCenter, zu, zv), -Math.PI / 2),
                "环上的点按 U→V 量角：+U=0°、+V=90°、−V=−90°");
            checks.That(Near(zn.X, -1), "Z 环法向就是 -X（跟着模型转到 +X 朝向后）", zn.ToString());

            (Vector3D xu, Vector3D xv, _) = RotationRingGizmo.Basis(RotationRingAxis.X);
            checks.That(Near(RotationRingGizmo.AngleRadians(ringCenter + xv, ringCenter, xu, xv), Math.PI / 2),
                "X 环从 +Y 量向 -X（右手定则：绕局部 +X 正转）");

            double seamForward = RotationRingGizmo.FrameDeltaRadians(3.0, -3.0);
            double seamBack = RotationRingGizmo.FrameDeltaRadians(-3.0, 3.0);
            checks.That(Math.Abs(seamForward - (2 * Math.PI - 6.0)) < 1e-9 && Math.Abs(seamBack + (2 * Math.PI - 6.0)) < 1e-9,
                "跨 ±180° 的相邻两帧只取最短夹角增量，不会跳一圈",
                seamForward.ToString("F4") + " / " + seamBack.ToString("F4"));
            checks.That(Near(RotationRingGizmo.FrameDeltaRadians(0.2, 1.2), 1.0), "没跨缝时增量就是两帧之差");

            checks.That(Near(RotationRingGizmo.WrapDegrees(190), -170)
                && Near(RotationRingGizmo.WrapDegrees(-190), 170)
                && Near(RotationRingGizmo.WrapDegrees(180), 180)
                && Near(RotationRingGizmo.WrapDegrees(-180), 180),
                "角度归一到 (−180,180]");
            checks.That(Near(RotationRingGizmo.DraggedDegrees(170, 20 * Math.PI / 180), -170),
                "起始 170° 再拖 +20° 得到 -170°（起始角＋累计增量）");

            EulerAngles only = RotationRingGizmo.With(new EulerAngles(10, 20, 30), RotationRingAxis.Y, 45);
            checks.That(Near(only.X, 10) && Near(only.Y, 45) && Near(only.Z, 30)
                && Near(RotationRingGizmo.ValueOf(only, RotationRingAxis.Y), 45),
                "拖 Y 环只动 Y 角，X/Z 原样保留", only.ToString());

            checks.That(RotationRingGizmo.LinePlaneIntersection(new Point3D(0, 0, -5), new Vector3D(0, 0, 1),
                new Point3D(0, 0, 0), new Vector3D(0, 0, 1), out Point3D hit)
                && Near(hit.X, 0) && Near(hit.Y, 0) && Near(hit.Z, 0),
                "射线与环平面求交得到拖拽落点");
            checks.That(!RotationRingGizmo.LinePlaneIntersection(new Point3D(0, 0, -5), new Vector3D(1, 0, 0),
                new Point3D(0, 0, 0), new Vector3D(0, 0, 1), out _),
                "射线与环平面平行时不启动拖拽");
            checks.That(!RotationRingGizmo.LinePlaneIntersection(new Point3D(0, 0, 5), new Vector3D(0, 0, 1),
                new Point3D(0, 0, 0), new Vector3D(0, 0, 1), out _),
                "交点在射线背后时不启动拖拽");
            checks.That(RotationRingGizmo.LinePlaneIntersection(new Point3D(0, 0, -5), new Vector3D(0, 0, 1),
                new Point3D(0, 0, 0), new Vector3D(0, 0, 2), out Point3D scaled) && Near(scaled.Z, 0),
                "平面法向不要求是单位长度");

            #endregion

            #region 拖环一次拖拽一步

            static Point3D OnRing(Point3D origin, Vector3D u, Vector3D v, double radius, double degrees)
            {
                double theta = degrees * Math.PI / 180.0;
                return origin + radius * (Math.Cos(theta) * u + Math.Sin(theta) * v);
            }

            // 上层按控件的事件接线：按下 Begin、拖动 Apply（不入栈）、抬起 Commit。
            IUndoStack<ArmorStandState> stack = new UndoStack<ArmorStandState>();
            ArmorStandState start = ArmorStandState.Empty;
            stack.Reset(start);

            (Vector3D dragU, Vector3D dragV, Vector3D dragNormal) = RotationRingGizmo.Basis(RotationRingAxis.Y);
            checks.That(Near(dragNormal.Y, 1), "模拟拖拽绕 Y 轴");
            const double startDegrees = 170;
            double lastAngle = RotationRingGizmo.AngleRadians(OnRing(ringCenter, dragU, dragV, ringRadius, startDegrees), ringCenter, dragU, dragV);
            double accumulated = 0;
            stack.Begin();
            for (int step = 1; step <= 20; step++)
            {
                Point3D sample = OnRing(ringCenter, dragU, dragV, ringRadius, startDegrees + step);
                double angle = RotationRingGizmo.AngleRadians(sample, ringCenter, dragU, dragV);
                accumulated += ArmorStandPoseTransform.RotationSign(RotationRingAxis.Y) * RotationRingGizmo.FrameDeltaRadians(lastAngle, angle);
                lastAngle = angle;
                double degrees = RotationRingGizmo.DraggedDegrees(startDegrees, accumulated);
                EulerAngles angles = RotationRingGizmo.With(start.Pose.Head, RotationRingAxis.Y, degrees);
                stack.Apply(start with { Pose = start.Pose.With(ArmorStandPart.Head, angles) });
            }
            checks.That(Near(accumulated * 180 / Math.PI, -20) && Near(stack.Current.Pose.Head.Y, 150),
                "沿环物理拖 20°：模型仍跟着鼠标转，Y 角停在 150°（NBT 与 Java 同号，跨过 ±180° 不跳）",
                (accumulated * 180 / Math.PI).ToString("F3") + "° → " + stack.Current.Pose.Head.Y.ToString("F3"));
            checks.That(ArmorStandPoseTransform.RotationSign(RotationRingAxis.X) == -1
                && ArmorStandPoseTransform.RotationSign(RotationRingAxis.Y) == -1
                && ArmorStandPoseTransform.RotationSign(RotationRingAxis.Z) == 1,
                "摆姿符号表：局部网格里 X/Y 取反、Z 不变（与 Java 版同号的唯一换算处）",
                ArmorStandPoseTransform.RotationSign(RotationRingAxis.X) + " / "
                + ArmorStandPoseTransform.RotationSign(RotationRingAxis.Y) + " / "
                + ArmorStandPoseTransform.RotationSign(RotationRingAxis.Z));
            checks.That(Near(stack.Current.Pose.Head.X, 0) && Near(stack.Current.Pose.Head.Z, 0),
                "拖 Y 环不会碰到 X/Z 角");
            checks.That(stack.UndoCount == 0, "拖动过程中的二十个中间值都不入栈", "count=" + stack.UndoCount);
            checks.That(stack.Commit() && stack.UndoCount == 1,
                "松手时合成一步", "count=" + stack.UndoCount);
            checks.That(stack.Undo() && stack.Current.Pose.Head == start.Pose.Head,
                "撤销一步回到拖拽前的角度", stack.Current.Pose.Head.ToString());

            #endregion

            #region 圆环接线与布局（源码扫描）

            string repositoryRoot = null;
            for (DirectoryInfo directory = new(AppDomain.CurrentDomain.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln")))
                {
                    repositoryRoot = directory.FullName;
                    break;
                }
            }
            checks.That(repositoryRoot is not null, "找得到仓库根（源码扫描需要）", repositoryRoot ?? "<未找到>");
            if (repositoryRoot is not null)
            {
                string viewportPath = System.IO.Path.Combine(repositoryRoot, "CBHK", "CustomControl", "ThreeD", "ModelViewport.xaml.cs");
                string oldGesturePath = System.IO.Path.Combine(repositoryRoot, "CBHK", "Model", "Preview", "PartDragGesture.cs");
                checks.That(System.IO.File.Exists(viewportPath), "找得到 ModelViewport.xaml.cs 源文件", viewportPath);
                checks.That(!System.IO.File.Exists(oldGesturePath), "旧的「按下部位直接拖」手势类 PartDragGesture.cs 已删除");
                if (System.IO.File.Exists(viewportPath))
                {
                    string source = System.IO.File.ReadAllText(viewportPath);
                    checks.That(source.Contains("RotationRingGizmo.BuildTorus", StringComparison.Ordinal)
                        && source.Contains("RotationRingGizmo.Basis", StringComparison.Ordinal)
                        && source.Contains("RotationRingGizmo.FrameDeltaRadians", StringComparison.Ordinal)
                        && source.Contains("RotationRingGizmo.DraggedDegrees", StringComparison.Ordinal),
                        "视口用圆环组件算形状与角度（不另写一套）");
                    checks.That(source.Contains("ArmorStandPoseTransform.RotationSign(ringDrag.Axis)", StringComparison.Ordinal),
                        "拖环的累计角乘轴的摆姿符号：模型跟着鼠标转，NBT 读数与 Java 版同号");
                    checks.That(source.Contains("CaptureMouse()", StringComparison.Ordinal)
                        && source.Contains("IsRotationEnabled = false", StringComparison.Ordinal)
                        && source.Contains("DragStarted?.Invoke()", StringComparison.Ordinal)
                        && source.Contains("DragDelta?.Invoke(", StringComparison.Ordinal)
                        && source.Contains("DragCompleted?.Invoke()", StringComparison.Ordinal),
                        "拖环期间锁住相机，并按 Begin/Apply/Commit 三个事件报给上层");
                    checks.That(!source.Contains("PartDragGesture", StringComparison.Ordinal),
                        "视口里不再有按下部位即拖的旧手势");
                    checks.That(source.Contains("RotationRingGizmo.OpacityFor", StringComparison.Ordinal)
                        && source.Contains("RotationRingGizmo.AlphaOf", StringComparison.Ordinal)
                        && source.Contains("RotationRingGizmo.ColorFor(axis, active)", StringComparison.Ordinal)
                        && source.Contains("RingMaterial(pair.Value, pair.Value == active)", StringComparison.Ordinal)
                        && source.Contains("ApplyRingOpacity()", StringComparison.Ordinal)
                        && source.Contains("MouseLeave += (_, _) => SetHoverRing(null)", StringComparison.Ordinal)
                        && source.Contains("UpdateHover(e.GetPosition(Viewport))", StringComparison.Ordinal),
                        "视口里：鼠标指到哪个环哪个环用回原色并变 80%，离开后回到淡色 30%，拖拽中保持高亮");
                    checks.That(source.Contains("Color.FromArgb(alpha, color.R, color.G, color.B)", StringComparison.Ordinal),
                        "环材质真的带 alpha（不是不透明纯色）");
                    checks.That(source.Contains("ModelCameraPresets.Target", StringComparison.Ordinal)
                        && source.Contains("ModelCameraPresets.Orbit(", StringComparison.Ordinal)
                        && source.Contains("ModelCameraPresets.TurnInPlace(", StringComparison.Ordinal)
                        && source.Contains("ModelCameraPresets.ClampPitch(", StringComparison.Ordinal)
                        && source.Contains("PreviewMouseDown += OnPreviewMouseDown", StringComparison.Ordinal)
                        && source.Contains("Viewport.CaptureMouse()", StringComparison.Ordinal),
                        "右击拖拽自己算：注视绕固定身体中心，自由视角原地转头（TurnInPlace 读相机当前位置，不再把键盘移动抹回拖拽起点），两边都过 ClampPitch");
                    checks.That(source.Contains("ModelCameraPresets.ApplyLens(camera", StringComparison.Ordinal)
                        && source.Contains("Viewport.SizeChanged +=", StringComparison.Ordinal),
                        "视口按自身宽高比把垂直 FOV 45° 换算成水平 FOV，窗口缩放时同步更新");
                    checks.That(!source.Contains("FieldOfView = 60", StringComparison.Ordinal)
                        && !source.Contains("NearPlaneDistance = 0.01", StringComparison.Ordinal)
                        && !source.Contains("FarPlaneDistance = 100", StringComparison.Ordinal),
                        "旧的 60° / 0.01 / 100 相机参数已移除");
                    checks.That(source.Contains("ModelLighting.ApplyForModel(Viewport.Lights, NaturalLightEnabled, Stage)", StringComparison.Ordinal),
                        "视口挂上环境光 + 六方向平行光（不用 Helix 头灯）");
                    checks.That(source.Contains("PART_ViewCubeViewport", StringComparison.Ordinal)
                        && source.Contains("ViewCubeVisual3D", StringComparison.Ordinal)
                        && source.Contains(".Clicked += OnViewCubeClicked", StringComparison.Ordinal)
                        && source.Contains("PreviewMouseLeftButtonDown += OnViewCubePreviewMouseLeftButtonDown", StringComparison.Ordinal),
                        "视口从模板取到视角立方体，接上点击前快照与 Clicked 事件");
                    checks.That(source.Contains("BeginAnimation(PerspectiveCamera.PositionProperty, null)", StringComparison.Ordinal)
                        && source.Contains("BeginAnimation(PerspectiveCamera.LookDirectionProperty, null)", StringComparison.Ordinal)
                        && source.Contains("BeginAnimation(PerspectiveCamera.UpDirectionProperty, null)", StringComparison.Ordinal)
                        && source.Contains("ModelCameraPresets.OrbitAnglesFor(", StringComparison.Ordinal)
                        && source.Contains("ModelCameraPresets.OrbitTransition(", StringComparison.Ordinal)
                        && source.Contains("ViewCubeTurnMilliseconds", StringComparison.Ordinal),
                        "点击面后停掉 Helix 自带动画，恢复点击前机位并按预设绕身体中心插值");
                    checks.That(Regex.IsMatch(source, @"if\s*\(ViewMode != ModelCameraMode\.Watch\)\s*\{\s*e\.Handled = true;\s*\}")
                        && source.Contains("private void StopCameraTurn()", StringComparison.Ordinal)
                        && source.Contains("camera.BeginAnimation(PerspectiveCamera.PositionProperty, null)", StringComparison.Ordinal),
                        "自由视角不响应面点击（Preview 阶段吞掉事件）；插值可被拖拽/滚轮/重置/切场景中断");
                    checks.That(source.Contains("PreviewMouseWheel += OnPreviewMouseWheel", StringComparison.Ordinal)
                        && source.Contains("ModelCameraPresets.ZoomedDistance(", StringComparison.Ordinal)
                        && source.Contains("ModelCameraPresets.ZoomedPosition(", StringComparison.Ordinal)
                        && source.Contains("e.Handled = true", StringComparison.Ordinal),
                        "滚轮缩放由视口自己接管：PreviewMouseWheel 先处理并标记 Handled，走区间/步长预设");
                    checks.That(!source.Contains("IsZoomEnabled = false", StringComparison.Ordinal)
                        && !source.Contains("IsZoomEnabled=\"False\"", StringComparison.Ordinal),
                        "不关闭 Helix 的 IsZoomEnabled，带修饰键的缩放/平移手势保留");
                    checks.That(!source.Contains("ThirdPerson", StringComparison.Ordinal)
                        && !source.Contains("OverTheShoulder", StringComparison.Ordinal)
                        && !source.Contains("IsLeftShoulder", StringComparison.Ordinal),
                        "视口源码里没有第三人称/过肩机位的残留");
                }

                string viewportXamlPath = System.IO.Path.Combine(repositoryRoot, "CBHK", "CustomControl", "ThreeD", "ModelViewport.xaml");
                checks.That(System.IO.File.Exists(viewportXamlPath), "找得到 ModelViewport.xaml 源文件", viewportXamlPath);
                if (System.IO.File.Exists(viewportXamlPath))
                {
                    string viewportXaml = System.IO.File.ReadAllText(viewportXamlPath);
                    checks.That(viewportXaml.Contains("ModelUpDirection=\"0,1,0\"", StringComparison.Ordinal)
                        && viewportXaml.Contains("RotateAroundMouseDownPoint=\"False\"", StringComparison.Ordinal),
                        "视口立方体按 Y 向上对齐（灰色圆环水平在立方体下面），并禁止鼠标落点自选旋转点");
                    checks.That(viewportXaml.Contains("IsHeadLightEnabled=\"False\"", StringComparison.Ordinal)
                        && !viewportXaml.Contains("IsHeadLightEnabled=\"True\"", StringComparison.Ordinal),
                        "视口关掉 Helix 头灯，光照由 ModelLighting 的六方向平行光 + 环境光提供");
                    checks.That(viewportXaml.Contains("CoordinateSystemHorizontalPosition=\"Right\"", StringComparison.Ordinal)
                        && viewportXaml.Contains("CoordinateSystemVerticalPosition=\"Top\"", StringComparison.Ordinal),
                        "坐标轴（XYZ 罗盘）移到视口右上角");
                    checks.That(viewportXaml.Contains("ViewCubeLeftText=\"前\"", StringComparison.Ordinal)
                        && viewportXaml.Contains("ViewCubeRightText=\"后\"", StringComparison.Ordinal)
                        && viewportXaml.Contains("ViewCubeFrontText=\"右\"", StringComparison.Ordinal)
                        && viewportXaml.Contains("ViewCubeBackText=\"左\"", StringComparison.Ordinal)
                        && viewportXaml.Contains("ViewCubeTopText=\"上\"", StringComparison.Ordinal)
                        && viewportXaml.Contains("ViewCubeBottomText=\"下\"", StringComparison.Ordinal),
                        "四侧标签按模型正面 +X 重排：前=+X、后=-X、左=-Z、右=+Z");
                }

                
                string iconXamlPath = System.IO.Path.Combine(repositoryRoot, "CBHK", "ControlDictionary", "Icon.xaml");
                if (System.IO.File.Exists(iconXamlPath))
                {
                    string iconXaml = System.IO.File.ReadAllText(iconXamlPath);
                    checks.That(!iconXaml.Contains("IconShouder", StringComparison.Ordinal)
                        && !iconXaml.Contains("IconThirdPerson", StringComparison.Ordinal),
                        "图标字典里删掉了第三人称/过肩图标");
                }
                string projectPath = System.IO.Path.Combine(repositoryRoot, "CBHK", "CBHK.csproj");
                if (System.IO.File.Exists(projectPath))
                {
                    string project = System.IO.File.ReadAllText(projectPath);
                    checks.That(!project.Contains("IconShouder.png", StringComparison.Ordinal)
                        && !project.Contains("IconThirdPerson.png", StringComparison.Ordinal),
                        "项目资源清单里也删掉了这两个图标");
                }
                checks.That(!System.IO.File.Exists(System.IO.Path.Combine(repositoryRoot, "CBHK", "Resource", "Common", "Image", "IconShouder.png"))
                    && !System.IO.File.Exists(System.IO.Path.Combine(repositoryRoot, "CBHK", "Resource", "Common", "Image", "IconThirdPerson.png")),
                    "两个废弃机位的图标文件已删除");

                string viewCodePath = System.IO.Path.Combine(repositoryRoot, "CBHK", "View", "Generator", "ArmorStandView.xaml.cs");
                if (System.IO.File.Exists(viewCodePath))
                {
                    string code = System.IO.File.ReadAllText(viewCodePath);
                    checks.That(code.Contains("DragStarted +=", StringComparison.Ordinal)
                        && code.Contains("DragCompleted +=", StringComparison.Ordinal)
                        && code.Contains("BeginPoseDrag()", StringComparison.Ordinal)
                        && code.Contains("EndPoseDrag()", StringComparison.Ordinal),
                        "窗口仍把 DragStarted/DragCompleted 接到撤销的 Begin/Commit");
                }

                string viewXamlPath = System.IO.Path.Combine(repositoryRoot, "CBHK", "View", "Generator", "ArmorStandView.xaml");
                checks.That(System.IO.File.Exists(viewXamlPath), "找得到 ArmorStandView.xaml 源文件", viewXamlPath);
                if (System.IO.File.Exists(viewXamlPath))
                {
                    string xaml = System.IO.File.ReadAllText(viewXamlPath);
                    System.Xml.Linq.XDocument view = System.Xml.Linq.XDocument.Parse(xaml);

                    System.Xml.Linq.XElement mainGrid = view.Descendants()
                        .Where(element => element.Name.LocalName == "Grid" && element.Elements().Any(child => child.Name.LocalName == "Grid.ColumnDefinitions"
                            && child.Elements().Any(definition => definition.Name.LocalName == "ColumnDefinition" && (string)definition.Attribute("Width") == "7*")))
                        .FirstOrDefault();
                    checks.That(mainGrid is not null, "预览列改成比例列（7*），不再是写死的 * 加 550");
                    if (mainGrid is not null)
                    {
                        System.Xml.Linq.XElement columns = mainGrid.Elements().First(child => child.Name.LocalName == "Grid.ColumnDefinitions");
                        List<string> widths = columns.Elements().Select(definition => (string)definition.Attribute("Width") ?? "").ToList();
                        checks.That(widths.Count == 3 && widths[0] == "7*" && widths[1] == "Auto" && widths[2] == "3*",
                            "预览列 : 分隔列 : 数据列 = 7* : Auto : 3*（约 7:3）", string.Join(",", widths));
                    }

                    System.Xml.Linq.XElement viewMenu = view.Descendants().FirstOrDefault(element => element.Name.LocalName == "StackPanel"
                        && element.Elements().Any(child => (((string)child.Attribute("Command")) ?? "").Contains("TogglePreviewMenuCommand", StringComparison.Ordinal)));
                    string viewMenuMargin = viewMenu is null ? "" : ((string)viewMenu.Attribute("Margin")) ?? "";
                    double[] viewMenuEdges = viewMenuMargin.Split(',')
                        .Select(part => double.TryParse(part, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value) ? value : double.NaN)
                        .ToArray();
                    checks.That(viewMenu is not null
                        && (string)viewMenu.Attribute("HorizontalAlignment") == "Right"
                        && (string)viewMenu.Attribute("VerticalAlignment") == "Top"
                        && viewMenuEdges.Length == 4 && viewMenuEdges[1] >= 100 && viewMenuEdges[2] > 0,
                        "机位按钮面板移到右上角坐标轴下方并留右边距（靠右、靠上，上边距 ≥ 100）",
                        viewMenu is null ? "<未找到>" : "H=" + (string)viewMenu.Attribute("HorizontalAlignment")
                            + " V=" + (string)viewMenu.Attribute("VerticalAlignment") + " Margin=" + viewMenuMargin);

                    List<System.Xml.Linq.XElement> splitters = view.Descendants().Where(element => element.Name.LocalName == "GridSplitter").ToList();
                    checks.That(splitters.Count == 1, "预览列与数据列之间有一个 GridSplitter", splitters.Count + " 个");
                    if (splitters.Count == 1)
                    {
                        checks.That((string)splitters[0].Attribute("Grid.Column") == "1"
                            && (string)splitters[0].Attribute("ResizeDirection") == "Columns"
                            && (string)splitters[0].Attribute("ResizeBehavior") == "PreviousAndNext",
                            "GridSplitter 落在两列之间，只横向拖、同时改左右两列");
                        checks.That((string)splitters[0].Attribute("Width") is string splitterWidth
                            && double.TryParse(splitterWidth, out double widthValue) && widthValue >= 3 && widthValue <= 10,
                            "分隔条有可抓的宽度", (string)splitters[0].Attribute("Width") ?? "<无>");
                    }

                    List<System.Xml.Linq.XElement> tabControls = view.Descendants().Where(element => element.Name.LocalName == "VectorTabControl").ToList();
                    checks.That(tabControls.Count == 1 && (string)tabControls[0].Attribute("Grid.Column") == "2",
                        "右侧分页搬到第 3 列（Grid.Column=2），整个窗口只剩这一个 TabControl",
                        tabControls.Count + " 个 / column=" + (tabControls.Count > 0 ? (string)tabControls[0].Attribute("Grid.Column") : "<无>"));

                    checks.That(!view.Descendants().Any(element => element.Name.LocalName == "VectorTextTabItem"),
                        "姿态页不再套内层 TabControl：六个部位从页签里释放出来平铺");
                    checks.That(!xaml.Contains("三轴合一", StringComparison.Ordinal) && !xaml.Contains("ThreeAxis", StringComparison.Ordinal),
                        "所有「三轴合一」按钮与鼠标手势都删了");
                    checks.That(!xaml.Contains("VectorSolidIconButton", StringComparison.Ordinal),
                        "姿态页的「?」帮助按钮也删了");

                    checks.That(!xaml.Contains("ThirdPerson", StringComparison.Ordinal)
                        && !xaml.Contains("OverTheShoulder", StringComparison.Ordinal)
                        && !xaml.Contains("IconThirdPerson", StringComparison.Ordinal)
                        && !xaml.Contains("IconShouder", StringComparison.Ordinal),
                        "窗口里只留注视与自由视角两个机位按钮，第三人称/过肩按钮与图标都删了");
                    checks.That(xaml.Contains("ModelCameraMode.Watch", StringComparison.Ordinal)
                        && xaml.Contains("ModelCameraMode.Free", StringComparison.Ordinal),
                        "注视与自由视角两个按钮仍在");

                    string[] posePrefixes = ["Head", "Body", "LArm", "RArm", "LLeg", "RLeg"];
                    List<string> missingAxes = [];
                    foreach (string prefix in posePrefixes)
                    {
                        foreach (string axis in new[] { "X", "Y", "Z" })
                        {
                            string key = "Path=PoseEditor." + prefix + axis + ",";
                            int uses = System.Text.RegularExpressions.Regex.Matches(xaml, System.Text.RegularExpressions.Regex.Escape(key)).Count;
                            if (uses < 2)
                            {
                                missingAxes.Add(prefix + axis + "×" + uses);
                            }
                        }
                    }
                    checks.That(missingAxes.Count == 0, "六个部位共十八根轴的滑块与数值框都还在（每根轴两条绑定）", string.Join(",", missingAxes));

                    string[] partNames = ["Head", "Body", "LeftArm", "RightArm", "LeftLeg", "RightLeg"];
                    List<string> missingParts = [];
                    foreach (string part in partNames)
                    {
                        if (!xaml.Contains("CanReset" + part + "Pose,", StringComparison.Ordinal)
                            || !xaml.Contains("Reset" + part + "PoseCommand", StringComparison.Ordinal)
                            || !xaml.Contains("Reset" + part + "PoseButtonForeground", StringComparison.Ordinal))
                        {
                            missingParts.Add(part);
                        }
                    }
                    checks.That(missingParts.Count == 0, "六个部位的「重置」开关与按钮都保留", string.Join(",", missingParts));

                    string[] permissionNames =
                    [
                        "CannotPlaceOrReplaceHead", "CannotTakeOrReplaceHead", "CannotPlaceHead",
                        "CannotPlaceOrReplaceBody", "CannotTakeOrReplaceBody", "CannotPlaceBody",
                        "CannotPlaceOrReplaceOffHand", "CannotTakeOrReplaceOffHand", "CannotPlaceOffHand",
                        "CannotPlaceOrReplaceMainHand", "CannotTakeOrReplaceMainHand", "CannotPlaceMainHand",
                        "CannotPlaceOrReplaceLegs", "CannotTakeOrReplaceLegs", "CannotPlaceLegs",
                        "CannotPlaceOrReplaceBoots", "CannotTakeOrReplaceBoots", "CannotPlaceBoots",
                    ];
                    List<string> missingPermissions = permissionNames
                        .Where(name => !xaml.Contains("IsChecked=\"{Binding " + name + ",", StringComparison.Ordinal)).ToList();
                    checks.That(missingPermissions.Count == 0, "十八个权限开关都还在（绑定名与原来一致）", string.Join(",", missingPermissions));

                    int flatBlocks = view.Descendants().Count(element => element.Name.LocalName == "Border"
                        && (string)element.Attribute("Background") == "#515B59");
                    checks.That(flatBlocks == 7, "六个部位块加一个双脚权限块，平铺成 7 块", flatBlocks + " 块");

                    System.Xml.Linq.XElement poseScroll = view.Descendants().FirstOrDefault(element => element.Name.LocalName == "VectorScrollViewer"
                        && element.Descendants().Count(child => child.Name.LocalName == "Border" && (string)child.Attribute("Background") == "#515B59") == 7);
                    checks.That(poseScroll is not null, "七个平铺块都放在姿态页的滚动容器里（窗口不够高时可滚）");

                    checks.That(!xaml.Contains("MainHandItemImage", StringComparison.Ordinal) && !xaml.Contains("OffHandItemImage", StringComparison.Ordinal)
                        && !xaml.Contains("Slot.png", StringComparison.Ordinal),
                        "左下角两个手部槽位框与它们的 Slot.png 资源都从窗口里删掉了");

                    List<System.Xml.Linq.XElement> shortcutKeys = view.Descendants().Where(element => element.Name.LocalName == "KeyBinding").ToList();
                    bool hasUndoShortcut = shortcutKeys.Any(element => (string)element.Attribute("Key") == "Z"
                        && (string)element.Attribute("Modifiers") == "Control"
                        && ((string)element.Attribute("Command") ?? "").Contains("{Binding UndoShortcutCommand}", StringComparison.Ordinal));
                    bool hasRedoShortcut = shortcutKeys.Any(element => (string)element.Attribute("Key") == "Y"
                        && (string)element.Attribute("Modifiers") == "Control"
                        && ((string)element.Attribute("Command") ?? "").Contains("{Binding RedoShortcutCommand}", StringComparison.Ordinal));
                    bool shortcutPointsAtEdit = shortcutKeys.Any(element => ((string)element.Attribute("Command") ?? "").Contains("UndoEditCommand", StringComparison.Ordinal)
                        || ((string)element.Attribute("Command") ?? "").Contains("RedoEditCommand", StringComparison.Ordinal));
                    checks.That(hasUndoShortcut && hasRedoShortcut && !shortcutPointsAtEdit,
                        "Ctrl+Z 与 Ctrl+Y 绑到位（Key + Control + 带焦点守卫的 UndoShortcutCommand / RedoShortcutCommand，按钮仍绑 UndoEditCommand / RedoEditCommand）",
                        string.Join(" | ", shortcutKeys.Select(element => (string)element.Attribute("Key") + "+" + (string)element.Attribute("Modifiers") + "→" + (string)element.Attribute("Command"))));

                    List<System.Xml.Linq.XElement> editButtons = view.Descendants()
                        .Where(element => element.Name.LocalName == "VectorFlatIconTextButton"
                            && (((string)element.Attribute("Command") ?? "").Contains("UndoEditCommand", StringComparison.Ordinal)
                                || ((string)element.Attribute("Command") ?? "").Contains("RedoEditCommand", StringComparison.Ordinal)))
                        .ToList();
                    checks.That(editButtons.Count == 2
                        && editButtons.All(element => (string)element.Attribute("HorizontalAlignment") == "Left"),
                        "顶栏撤销与重做都靠左对齐（重做是 DockPanel 最后一个子元素，不设 Left 会被拉满剩余宽度）",
                        string.Join(",", editButtons.Select(element => (string)element.Attribute("Text") + ":" + (string)element.Attribute("HorizontalAlignment"))));

                    int narrowNumbers = System.Text.RegularExpressions.Regex.Matches(xaml, "Width=\"110\"").Count;
                    checks.That(narrowNumbers == 18, "十八个姿态数值框都拉宽到 110（和重置按钮的图标左端对齐）", narrowNumbers + " 个");
                    List<System.Xml.Linq.XElement> tallResetButtons = view.Descendants()
                        .Where(element => element.Name.LocalName == "VectorFlatIconTextButton"
                            && (string)element.Attribute("Width") == "120"
                            && (string)element.Attribute("Height") == "36"
                            && (((string)element.Attribute("Command")) ?? "").Contains("Reset", StringComparison.Ordinal))
                        .ToList();
                    checks.That(tallResetButtons.Count == 6,
                        "六个部位重置按钮 Width=120、Height=36（比原来的 80×扁条更高）", tallResetButtons.Count + " 个");

                    System.Xml.Linq.XElement allReset = view.Descendants().FirstOrDefault(element => element.Name.LocalName == "VectorFlatIconTextButton"
                        && ((string)element.Attribute("Command") ?? "").Contains("ResetAllPoseCommand", StringComparison.Ordinal));
                    checks.That(allReset is not null && (string)allReset.Attribute("HorizontalAlignment") == "Left"
                        && (string)allReset.Attribute("Width") == "80",
                        "总重置按钮水平靠左对齐", allReset is null ? "<未找到>" : (string)allReset.Attribute("HorizontalAlignment"));

                    checks.That(view.Descendants().Any(element => element.Name.LocalName == "StackPanel"
                        && (string)element.Attribute("Margin") == "4,2,20,4"),
                        "姿态页滚动内容右侧留 20：VectorScrollViewer 的滚动条盖在内容上，不留边数字框和重置按钮会被裁");
                }
            }

            #endregion

            ViewCubeFaceClickChecks(checks);
            FreeViewCameraChecks(checks);
            PreviewFlagsChecks(checks);
            PreviewStageChecks(checks);

            return checks.Finish("model-viewport");
        }

        private static bool LooksAt(CameraFrame frame, Point3D target)
        {
            Vector3D expected = target - frame.Position;
            if (expected.LengthSquared < 1e-12)
            {
                return false;
            }

            expected.Normalize();
            Vector3D actual = frame.LookDirection;
            actual.Normalize();
            return Vector3D.DotProduct(expected, actual) > 0.999;
        }

        private static bool MatchesBounds(Rect3D left, Rect3D right)
        {
            return Near(left.X, right.X) && Near(left.Y, right.Y) && Near(left.Z, right.Z)
                && Near(left.SizeX, right.SizeX) && Near(left.SizeY, right.SizeY) && Near(left.SizeZ, right.SizeZ);
        }

        private static bool SameDirection(Vector3D left, Vector3D right)
        {
            if (left.LengthSquared < 1e-12 || right.LengthSquared < 1e-12)
            {
                return false;
            }
            Vector3D a = left;
            Vector3D b = right;
            a.Normalize();
            b.Normalize();
            return Vector3D.DotProduct(a, b) > 0.999;
        }
    }
}
