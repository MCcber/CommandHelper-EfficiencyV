using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using CBHK.CustomControl.ThreeD;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Preview;
using CBHK.Utility.Data;
using HelixToolkit.Wpf;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        /// <summary>
        /// 视角立方体的面点击要能真的把注视模式的相机转过去。
        /// <para>
        /// 只扫源码里的 .Clicked 接线会误报通过：Helix 的模板把立方体的 IsEnabled 绑在视口的
        /// IsRotationEnabled 上，而视口为了自己接管旋转把它关了，面点击在 FaceMouseLeftButtonDown
        /// 第一行就被 return 掉。这里在离屏窗口里把预览阶段的 MouseDown 和 3D 面元素的 MouseDown
        /// 依次真正抛给 WPF 路由，按面验证相机落点。
        /// </para>
        /// </summary>
        private static void ViewCubeFaceClickChecks(Checks checks)
        {
            WindowPerf.EnsureApplication();
            GeoMeshSet meshes = GeoMeshBuilder.Build(GeoModelParser.Parse(ArmorStandFixtures.ArmorStand));
            ArmorStandPartBinding binding = ArmorStandPartBinding.Bind(meshes);
            ModelScene scene = new(meshes, binding, new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4))));
            ModelViewport viewport = new()
            {
                Scene = scene,
                ViewMode = ModelCameraMode.Watch,
            };
            Window window = new()
            {
                Content = viewport,
                Width = 520,
                Height = 620,
                Left = -4000,
                Top = -4000,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
                Background = new SolidColorBrush(Color.FromRgb(0x2F, 0x33, 0x30)),
            };
            window.Show();
            PumpGate();
            viewport.ResetCamera();
            PumpGate();

            HelixViewport3D helix = FindHelix(viewport);
            Viewport3D host = helix?.Template?.FindName("PART_ViewCubeViewport", helix) as Viewport3D;
            ViewCubeVisual3D cube = host?.Children.OfType<ViewCubeVisual3D>().FirstOrDefault();
            checks.That(helix is not null && host is not null && cube is not null,
                "视口模板里有视角立方体（PART_ViewCubeViewport → ViewCubeVisual3D）");
            if (cube is null)
            {
                window.Close();
                PumpGate();
                return;
            }

            checks.That(cube.IsEnabled,
                "视角立方体的面可以点：不被视口的 IsRotationEnabled=false 连带禁掉",
                "IsEnabled=" + cube.IsEnabled);
            checks.That(host.Visibility == Visibility.Visible,
                "注视模式下右下角视角立方体（Gizmo）可见",
                "Visibility=" + host.Visibility);

            PerspectiveCamera camera = helix.Viewport.Camera as PerspectiveCamera;
            Point3D anchor = ModelCameraPresets.Target(scene.Bounds);
            (string Face, Vector3D Normal, bool Side)[] clicks =
            [
                ("Front", new Vector3D(0, 0, 1), true),
                ("Back", new Vector3D(0, 0, -1), true),
                ("Left", new Vector3D(1, 0, 0), true),
                ("Right", new Vector3D(-1, 0, 0), true),
                ("Top", new Vector3D(0, 1, 0), false),
                ("Bottom", new Vector3D(0, -1, 0), false),
            ];
            List<string> badFaces = [];
            bool allTurnStarted = true;
            bool allStayedBeforeFirstTick = true;
            foreach ((string faceName, Vector3D normal, bool side) in clicks)
            {
                ModelUIElement3D face = FaceModel(cube, faceName);
                if (face is null)
                {
                    badFaces.Add(faceName + " 找不到面元素");
                    allTurnStarted = false;
                    continue;
                }

                Point3D beforePosition = camera.Position;
                double beforeDistance = (beforePosition - anchor).Length;
                bool swallowed = ClickViewCubeFace(host, face);
                bool turnStarted = CameraTurnInProgress(viewport);
                bool stayed = Near(camera.Position.X, beforePosition.X)
                    && Near(camera.Position.Y, beforePosition.Y)
                    && Near(camera.Position.Z, beforePosition.Z);
                bool settled = turnStarted && WaitUntilCameraTurnSettles(viewport, 1500);
                allTurnStarted &= turnStarted;
                allStayedBeforeFirstTick &= stayed;

                Vector3D offset = camera.Position - anchor;
                Vector3D direction = offset;
                if (direction.LengthSquared > 1e-12)
                {
                    direction.Normalize();
                }
                Vector3D look = camera.LookDirection;
                Vector3D up = camera.UpDirection;
                bool ok = !swallowed && turnStarted && settled
                    && SameDirection(direction, normal)
                    && Near(offset.Length, beforeDistance)
                    && Near(look.Length, beforeDistance)
                    && SameDirection(look, -offset)
                    && Near(up.Length, 1)
                    && Math.Abs(Vector3D.DotProduct(up, look)) < 1e-6;
                if (side)
                {
                    ok = ok && SameDirection(up, new Vector3D(0, 1, 0));
                }
                if (!ok)
                {
                    badFaces.Add(faceName + " offset=" + FormatVector(direction) + " up=" + FormatVector(up)
                        + " dist=" + offset.Length.ToString("F3") + "/" + beforeDistance.ToString("F3")
                        + " turn=" + turnStarted + " settled=" + settled + " swallowed=" + swallowed);
                }
            }

            checks.That(badFaces.Count == 0 && allTurnStarted,
                "六个面逐一点击：注视模式相机绕身体中心插值转到对应面（距离不变、看向中心、上方向与面一致）",
                badFaces.Count == 0 ? "6 面全部对齐" : string.Join("; ", badFaces));
            checks.That(allTurnStarted && allStayedBeforeFirstTick,
                "点击后相机不瞬移：先留在点击前的机位，再由 280ms 插值接管",
                "turns=" + allTurnStarted + " stayed=" + allStayedBeforeFirstTick);

            viewport.ViewMode = ModelCameraMode.Free;
            PumpGate();
            Visibility freeCubeVisibility = host.Visibility;
            checks.That(freeCubeVisibility != Visibility.Visible,
                "切到自由视角后右下角视角立方体（Gizmo）隐藏",
                "Visibility=" + freeCubeVisibility);
            Point3D freePosition = camera.Position;
            Vector3D freeLook = camera.LookDirection;
            Vector3D freeUp = camera.UpDirection;
            ModelUIElement3D freeFace = FaceModel(cube, "Front");
            bool freeSwallowed = freeFace is not null && ClickViewCubeFace(host, freeFace);
            bool freeTurn = CameraTurnInProgress(viewport);
            WaitMilliseconds(600);
            bool freeUnchanged = Near(camera.Position.X, freePosition.X)
                && Near(camera.Position.Y, freePosition.Y)
                && Near(camera.Position.Z, freePosition.Z)
                && Near(camera.LookDirection.X, freeLook.X)
                && Near(camera.LookDirection.Y, freeLook.Y)
                && Near(camera.LookDirection.Z, freeLook.Z)
                && Near(camera.UpDirection.X, freeUp.X)
                && Near(camera.UpDirection.Y, freeUp.Y)
                && Near(camera.UpDirection.Z, freeUp.Z);
            checks.That(freeSwallowed && !freeTurn && freeUnchanged,
                "自由视角不响应视角立方体面点击：预览阶段吞掉点击，相机原地不动",
                "swallowed=" + freeSwallowed + " turn=" + freeTurn + " unchanged=" + freeUnchanged);

            viewport.ViewMode = ModelCameraMode.Watch;
            PumpGate();
            checks.That(host.Visibility == Visibility.Visible,
                "切回注视模式后右下角视角立方体（Gizmo）重新显示",
                "Visibility=" + host.Visibility);
            window.Close();
            PumpGate();
        }

        /// <summary>
        /// 走真实 WPF 路由模拟一次面点击：先抛 2D 的预览 MouseDown（预览处理挂在这），
        /// 没被吞掉再把 3D 的 MouseDown 抛到面元素上（UIElement3D 会把它提升成 MouseLeftButtonDown）。
        /// 返回预览阶段是否吞掉了这次点击。
        /// </summary>
        private static bool ClickViewCubeFace(Viewport3D host, ModelUIElement3D face)
        {
            MouseButtonEventArgs preview = new(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = Mouse.PreviewMouseDownEvent,
                Source = host,
            };
            host.RaiseEvent(preview);
            if (preview.Handled)
            {
                return true;
            }

            MouseButtonEventArgs down = new(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = Mouse.MouseDownEvent,
                Source = face,
            };
            face.RaiseEvent(down);
            return false;
        }

        private static ModelUIElement3D FaceModel(ViewCubeVisual3D cube, string faceName)
        {
            FieldInfo faceField = typeof(ViewCubeVisual3D).GetField("cubeFaceModels", BindingFlags.NonPublic | BindingFlags.Instance);
            if (faceField?.GetValue(cube) is not IDictionary faces)
            {
                return null;
            }
            foreach (DictionaryEntry entry in faces)
            {
                if (entry.Key?.ToString() == faceName)
                {
                    return entry.Value as ModelUIElement3D;
                }
            }
            return null;
        }

        private static bool CameraTurnInProgress(ModelViewport viewport)
        {
            FieldInfo turnField = typeof(ModelViewport).GetField("cameraTurn", BindingFlags.NonPublic | BindingFlags.Instance);
            return turnField?.GetValue(viewport) is not null;
        }

        private static bool WaitUntilCameraTurnSettles(ModelViewport viewport, int timeoutMilliseconds)
        {
            FieldInfo turnField = typeof(ModelViewport).GetField("cameraTurn", BindingFlags.NonPublic | BindingFlags.Instance);
            Stopwatch watch = Stopwatch.StartNew();
            while (turnField?.GetValue(viewport) is not null && watch.ElapsedMilliseconds < timeoutMilliseconds)
            {
                PumpGate();
                Thread.Sleep(5);
            }
            PumpGate();
            return turnField?.GetValue(viewport) is null;
        }

        private static void WaitMilliseconds(int milliseconds)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < milliseconds)
            {
                PumpGate();
                Thread.Sleep(5);
            }
            PumpGate();
        }

        private static void PumpGate()
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        private static HelixViewport3D FindHelix(DependencyObject node)
        {
            if (node is HelixViewport3D found)
            {
                return found;
            }
            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int index = 0; index < count; index++)
            {
                HelixViewport3D child = FindHelix(VisualTreeHelper.GetChild(node, index));
                if (child is not null)
                {
                    return child;
                }
            }
            return null;
        }

        private static string FormatVector(Vector3D value)
        {
            return "(" + value.X.ToString("F3") + "," + value.Y.ToString("F3") + "," + value.Z.ToString("F3") + ")";
        }
    }
}
