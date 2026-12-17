using System;
using System.Collections;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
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
        /// 自由视角的移动与拖拽（m04875 / m04981）：E 要像 Helix 的 Q 那样给相机一个向下的力；右击拖拽转头时
        /// 每帧读相机的当前位置，不能把键盘移动抹回拖拽起点；视口的左右键都被本控件接管，鼠标按下得把键盘焦点
        /// 收进 Helix 的 CameraController，否则 W/A/S/D/Q 根本到不了它。
        /// </summary>
        private static void FreeViewCameraChecks(Checks checks)
        {
            WindowPerf.EnsureApplication();
            GeoMeshSet meshes = GeoMeshBuilder.Build(GeoModelParser.Parse(ArmorStandFixtures.ArmorStand));
            ArmorStandPartBinding binding = ArmorStandPartBinding.Bind(meshes);
            ModelScene scene = new(meshes, binding, new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4))));
            ModelViewport viewport = new()
            {
                Scene = scene,
                ViewMode = ModelCameraMode.Free,
            };
            Button elsewhere = new()
            {
                Content = "focus",
                Width = 40,
                Height = 20,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
            };
            Grid root = new();
            root.Children.Add(viewport);
            root.Children.Add(elsewhere);
            Window window = new()
            {
                Content = root,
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
            CameraController controller = helix?.CameraController;
            PerspectiveCamera camera = helix?.Viewport.Camera as PerspectiveCamera;
            checks.That(helix is not null && controller is not null && camera is not null,
                "自由视角的离屏视口找得到 Helix 的相机控制器与相机");
            if (helix is null || controller is null || camera is null)
            {
                window.Close();
                PumpGate();
                return;
            }

            const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
            FieldInfo moveSpeedField = typeof(CameraController).GetField("moveSpeed", PrivateInstance);
            MethodInfo onTimeStepMethod = typeof(CameraController).GetMethod("OnTimeStep", PrivateInstance);
            MethodInfo beginDrag = typeof(ModelViewport).GetMethod("BeginCameraDrag", PrivateInstance);
            MethodInfo applyDrag = typeof(ModelViewport).GetMethod("ApplyCameraDrag", PrivateInstance);
            MethodInfo endDrag = typeof(ModelViewport).GetMethod("EndCameraDrag", PrivateInstance);
            checks.That(moveSpeedField is not null && onTimeStepMethod is not null && beginDrag is not null
                && applyDrag is not null && endDrag is not null,
                "门禁能反射到 Helix 的 moveSpeed/OnTimeStep 与视口的拖拽方法");

            bool freeMode = controller.CameraMode == CameraMode.WalkAround;

            // ---- ① E 键下降 ----
            double lift = 0.1 * controller.LeftRightPanSensitivity * 40;
            SetMoveSpeed(moveSpeedField, controller, default);
            RaiseKeyDown(controller, Key.Q);
            Vector3D qSpeed = GetMoveSpeed(moveSpeedField, controller);
            bool qOk = Near(qSpeed.Y, lift) && Near(qSpeed.X, 0) && Near(qSpeed.Z, 0);

            SetMoveSpeed(moveSpeedField, controller, default);
            KeyEventArgs eArgs = new(Keyboard.PrimaryDevice, PresentationSource.FromVisual(helix), 0, Key.E)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
                Source = helix,
            };
            helix.RaiseEvent(eArgs);
            Vector3D eSpeed = GetMoveSpeed(moveSpeedField, controller);
            bool eOk = eArgs.Handled && Near(eSpeed.Y, -lift) && Near(eSpeed.X, 0) && Near(eSpeed.Z, 0);
            checks.That(freeMode && qOk && eOk,
                "自由视角 E 键下降：和 Helix 自己的 Q 键等大反向（同一灵敏度、Ctrl 减速走同一条力通道）",
                "mode=" + controller.CameraMode + " Q=" + FormatVector(qSpeed) + " E=" + FormatVector(eSpeed)
                + " handled=" + eArgs.Handled + " 期望±" + lift.ToString("F2"));

            double beforeDropY = camera.Position.Y;
            onTimeStepMethod?.Invoke(controller, [0.016]);
            double afterDropY = camera.Position.Y;
            checks.That(eOk && afterDropY < beforeDropY - 1e-6,
                "自由视角按 E 之后相机真的往下走（力交给 Helix 的 OnTimeStep 结算，不另起一套移动）",
                beforeDropY.ToString("F4") + " → " + afterDropY.ToString("F4"));

            viewport.ViewMode = ModelCameraMode.Watch;
            PumpGate();
            SetMoveSpeed(moveSpeedField, controller, default);
            KeyEventArgs watchE = new(Keyboard.PrimaryDevice, PresentationSource.FromVisual(helix), 0, Key.E)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
                Source = helix,
            };
            helix.RaiseEvent(watchE);
            Vector3D watchSpeed = GetMoveSpeed(moveSpeedField, controller);
            checks.That(!watchE.Handled && watchSpeed.LengthSquared < 1e-12,
                "注视模式的 E 不响应：E 只属于自由视角，注视模式仍只靠右击/立方体/滚轮",
                "handled=" + watchE.Handled + " speed=" + FormatVector(watchSpeed));

            // ---- ② 自由视角：右击拖拽转头时不抹掉键盘移动 ----
            viewport.ViewMode = ModelCameraMode.Free;
            PumpGate();
            viewport.ResetCamera();
            PumpGate();
            double dragLookLength = camera.LookDirection.Length;
            double dragYaw = ModelCameraPresets.YawOf(camera.LookDirection);
            double dragPitch = ModelCameraPresets.PitchOf(camera.LookDirection);
            beginDrag?.Invoke(viewport, [new Point(10, 10)]);
            bool dragActive = CameraDragActive(viewport);

            SetMoveSpeed(moveSpeedField, controller, default);
            controller.AddMoveForce(new Vector3D(0, 0, 0.1 * controller.MoveSensitivity));
            Point3D beforeMove = camera.Position;
            onTimeStepMethod?.Invoke(controller, [0.016]);
            Point3D moved = camera.Position;
            double movedBy = (moved - beforeMove).Length;

            applyDrag?.Invoke(viewport, [12.5, 0.0]);
            Point3D afterDrag = camera.Position;
            bool positionKept = Near(afterDrag.X, moved.X) && Near(afterDrag.Y, moved.Y) && Near(afterDrag.Z, moved.Z);
            Vector3D expectedLook = ModelCameraPresets.DirectionOf(
                dragYaw + 12.5 * ModelCameraPresets.LookDegreesPerPixel,
                ModelCameraPresets.ClampPitch(dragPitch)) * dragLookLength;
            bool lookTurned = CloseTo(camera.LookDirection.X, expectedLook.X, 1e-6)
                && CloseTo(camera.LookDirection.Y, expectedLook.Y, 1e-6)
                && CloseTo(camera.LookDirection.Z, expectedLook.Z, 1e-6);
            bool lengthKept = CloseTo(camera.LookDirection.Length, dragLookLength, 1e-6);
            bool upKept = CloseTo(camera.UpDirection.Length, 1, 1e-6)
                && Math.Abs(Vector3D.DotProduct(camera.UpDirection, camera.LookDirection)) < 1e-6;
            checks.That(dragActive && movedBy > 1e-4 && positionKept && lookTurned && lengthKept && upKept,
                "自由视角右击拖拽与键盘移动同时进行：拖拽只改方向，相机留在键盘挪到的位置（不会被拖回拖拽起点）",
                "drag=" + dragActive + " 键盘挪了=" + movedBy.ToString("F4") + " 位置保持=" + positionKept
                + " 方向=" + FormatVector(camera.LookDirection) + " 期望=" + FormatVector(expectedLook)
                + " 视线长=" + camera.LookDirection.Length.ToString("F4") + "/" + dragLookLength.ToString("F4"));

            endDrag?.Invoke(viewport, []);
            checks.That(!CameraDragActive(viewport), "拖拽收尾把 cameraDrag 清空（后续右键按下能重新开始）");

            // 注视模式的拖拽行为不变：绕身体中心转，距离不变、始终看向中心
            viewport.ViewMode = ModelCameraMode.Watch;
            PumpGate();
            viewport.ResetCamera();
            PumpGate();
            Point3D anchor = ModelCameraPresets.Target(scene.Bounds);
            double watchDistance = (camera.Position - anchor).Length;
            double watchYaw = ModelCameraPresets.YawOf(camera.Position - anchor);
            double watchPitch = ModelCameraPresets.PitchOf(camera.Position - anchor);
            beginDrag?.Invoke(viewport, [new Point(10, 10)]);
            applyDrag?.Invoke(viewport, [12.5, 0.0]);
            Vector3D expectedOffset = ModelCameraPresets.DirectionOf(
                watchYaw + 12.5 * ModelCameraPresets.OrbitDegreesPerPixel,
                ModelCameraPresets.ClampPitch(watchPitch)) * watchDistance;
            Vector3D watchOffset = camera.Position - anchor;
            bool watchOk = CloseTo(watchOffset.X, expectedOffset.X, 1e-6)
                && CloseTo(watchOffset.Y, expectedOffset.Y, 1e-6)
                && CloseTo(watchOffset.Z, expectedOffset.Z, 1e-6)
                && SameDirection(camera.LookDirection, -watchOffset);
            checks.That(watchOk,
                "注视模式右击拖拽仍是绕身体中心转（固定锚点、距离不变、始终看向中心）",
                "offset=" + FormatVector(watchOffset) + " 期望=" + FormatVector(expectedOffset));
            endDrag?.Invoke(viewport, []);

            // ---- ③ 鼠标按下把键盘焦点收进视口 ----
            viewport.ViewMode = ModelCameraMode.Free;
            PumpGate();
            elsewhere.Focus();
            PumpGate();
            bool buttonFocused = Keyboard.FocusedElement == elsewhere;

            MouseButtonEventArgs rightDown = new(Mouse.PrimaryDevice, 0, MouseButton.Right)
            {
                RoutedEvent = Mouse.PreviewMouseDownEvent,
                Source = helix,
            };
            helix.RaiseEvent(rightDown);
            PumpGate();
            bool rightFocused = Keyboard.FocusedElement == controller;
            checks.That(buttonFocused && rightDown.Handled && rightFocused,
                "视口里按下右键拖拽视角时把键盘焦点收进 Helix 的相机控制器（否则 W/A/S/D/Q/E 到不了它）",
                "按下前焦点=" + (buttonFocused ? "按钮" : Keyboard.FocusedElement?.GetType().Name ?? "<null>")
                + " handled=" + rightDown.Handled + " 按下后焦点=" + (Keyboard.FocusedElement?.GetType().Name ?? "<null>"));
            endDrag?.Invoke(viewport, []);

            elsewhere.Focus();
            PumpGate();
            bool buttonFocusedAgain = Keyboard.FocusedElement == elsewhere;
            MouseButtonEventArgs leftPreview = new(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = Mouse.PreviewMouseDownEvent,
                Source = helix,
            };
            helix.RaiseEvent(leftPreview);
            MouseButtonEventArgs leftDown = new(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = Mouse.MouseDownEvent,
                Source = helix,
            };
            helix.RaiseEvent(leftDown);
            PumpGate();
            bool leftFocused = Keyboard.FocusedElement == controller;
            checks.That(buttonFocusedAgain && leftFocused,
                "视口里按下左键（点选部位/拖环）同样把键盘焦点收进相机控制器",
                "按下前焦点=" + (buttonFocusedAgain ? "按钮" : "<其他>") + " 按下后焦点=" + (Keyboard.FocusedElement?.GetType().Name ?? "<null>"));

            // ---- ④ 换场景/卸载清理：环拖拽、相机拖拽、LayoutChanged 订阅（m06887 7d/7f） ----
            viewport.ViewMode = ModelCameraMode.Watch;
            PumpGate();
            viewport.ResetCamera();
            PumpGate();
            viewport.Select(ArmorStandPart.Head);
            PumpGate();

            MethodInfo beginRingDrag = typeof(ModelViewport).GetMethod("BeginRingDrag", PrivateInstance);
            MethodInfo endRingDrag = typeof(ModelViewport).GetMethod("EndDrag", PrivateInstance);
            MethodInfo startCameraTurn = typeof(ModelViewport).GetMethod("StartCameraTurn", PrivateInstance);
            FieldInfo ringDragField = typeof(ModelViewport).GetField("ringDrag", PrivateInstance);
            FieldInfo ringModelsField = typeof(ModelViewport).GetField("ringModels", PrivateInstance);
            FieldInfo ringRootField = typeof(ModelViewport).GetField("ringRoot", PrivateInstance);
            FieldInfo hoverRingField = typeof(ModelViewport).GetField("hoverRing", PrivateInstance);
            FieldInfo selectedField = typeof(ModelViewport).GetField("selected", PrivateInstance);
            FieldInfo attachedSceneField = typeof(ModelViewport).GetField("attachedScene", PrivateInstance);
            FieldInfo attachedRootField = typeof(ModelViewport).GetField("attachedRoot", PrivateInstance);
            FieldInfo cameraDragField = typeof(ModelViewport).GetField("cameraDrag", PrivateInstance);
            FieldInfo cameraTurnField = typeof(ModelViewport).GetField("cameraTurn", PrivateInstance);
            checks.That(beginRingDrag is not null && endRingDrag is not null && startCameraTurn is not null
                && ringDragField is not null && ringModelsField is not null && ringRootField is not null
                && hoverRingField is not null && selectedField is not null && attachedSceneField is not null
                && attachedRootField is not null && cameraDragField is not null && cameraTurnField is not null,
                "门禁能反射到视口的环拖拽/相机拖拽/场景订阅字段与方法");

            checks.That(SceneLayoutSubscriberCount(scene) == 1,
                "加载后的场景恰好挂着一个 LayoutChanged 订阅（Loaded 订阅一次，不重复）",
                "subscribers=" + SceneLayoutSubscriberCount(scene));
            RotationRingAxis? dragAxis = TryBeginRingDrag(viewport, helix, ArmorStandPart.Head);
            bool ringDragStarted = dragAxis is not null && ringDragField?.GetValue(viewport) is not null;
            bool capturedDuringRingDrag = helix.IsMouseCaptured;
            int dragCompletedCount = 0;
            viewport.DragCompleted += () => dragCompletedCount++;
            checks.That(ringDragStarted,
                "离屏视口里能开始一次环拖拽（射线与环平面相交并拿到鼠标捕获）",
                "axis=" + dragAxis + " captured=" + capturedDuringRingDrag);

            DiffuseMaterial nextMaterial = new(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4)));
            ModelScene nextScene = new(meshes, binding, nextMaterial);
            viewport.Scene = nextScene;

            bool ringDragCleared = ringDragField?.GetValue(viewport) is null;
            bool captureReleased = !helix.IsMouseCaptured;
            bool ringsCleared = ringModelsField?.GetValue(viewport) is IDictionary ringModels && ringModels.Count == 0
                && ringRootField?.GetValue(viewport) is null;
            bool selectionCleared = selectedField?.GetValue(viewport) is null && hoverRingField?.GetValue(viewport) is null;
            checks.That(dragCompletedCount == 1 && ringDragCleared,
                "换场景时正在进行的环拖拽被完整收尾：环拖拽状态清空，DragCompleted 只抛一次",
                "completed=" + dragCompletedCount + " ringDrag=" + (ringDragField?.GetValue(viewport) ?? "<null>"));
            checks.That(capturedDuringRingDrag && captureReleased,
                "换场景收尾环拖拽时真的释放了鼠标捕获（旧拖拽不把捕获留在视口上）",
                "拖拽中捕获=" + capturedDuringRingDrag + " 换场景后捕获=" + helix.IsMouseCaptured);
            checks.That(ringsCleared && selectionCleared,
                "换场景后旧场景的圆环/选中/悬停状态全部清空",
                "selected=" + (selectedField?.GetValue(viewport) ?? "<null>")
                + " hoverRing=" + (hoverRingField?.GetValue(viewport) ?? "<null>"));
            checks.That(ReferenceEquals(attachedSceneField?.GetValue(viewport), nextScene)
                && ReferenceEquals(attachedRootField?.GetValue(viewport), nextScene.Root)
                && helix.Children.Contains(nextScene.Root) && !helix.Children.Contains(scene.Root),
                "换场景：旧根节点摘掉、新根节点挂上，attachedScene/attachedRoot 指向新场景");
            checks.That(SceneLayoutSubscriberCount(scene) == 0 && SceneLayoutSubscriberCount(nextScene) == 1,
                "换场景：旧场景的 LayoutChanged 退订、新场景恰好订阅一次（不残留、不重复）",
                "旧订阅=" + SceneLayoutSubscriberCount(scene) + " 新订阅=" + SceneLayoutSubscriberCount(nextScene));

            viewport.Select(ArmorStandPart.Head);
            PumpGate();
            object layoutRingRootBefore = ringRootField?.GetValue(viewport);
            double extentBefore = RingRootExtent(viewport);
            nextScene.SetAppearance(StandAppearance.Default with { Small = true });
            object layoutRingRootAfter = ringRootField?.GetValue(viewport);
            double extentAfter = RingRootExtent(viewport);
            checks.That(layoutRingRootBefore is not null && !ReferenceEquals(layoutRingRootBefore, layoutRingRootAfter)
                && extentBefore > 0 && extentAfter < extentBefore * 0.8 && SceneLayoutSubscriberCount(nextScene) == 1,
                "换场景后新场景的 LayoutChanged 仍正常：尺寸变化重建一次圆环并缩小到新包围盒，订阅数保持 1",
                "重建=" + !ReferenceEquals(layoutRingRootBefore, layoutRingRootAfter)
                + " 半径范围=" + extentBefore.ToString("F3") + "→" + extentAfter.ToString("F3")
                + " 订阅=" + SceneLayoutSubscriberCount(nextScene));
            nextScene.SetAppearance(StandAppearance.Default);
            PumpGate();

            int completedBeforeNextDrag = dragCompletedCount;
            RotationRingAxis? nextAxis = TryBeginRingDrag(viewport, helix, ArmorStandPart.Head);
            bool nextDragStarted = nextAxis is not null && ringDragField?.GetValue(viewport) is not null;
            endRingDrag?.Invoke(viewport, []);
            checks.That(nextDragStarted && dragCompletedCount == completedBeforeNextDrag + 1
                && ringDragField?.GetValue(viewport) is null && !helix.IsMouseCaptured,
                "换场景后新场景上仍能正常开始并结束一次环拖拽（DragCompleted 再抛一次、状态清空）",
                "开始=" + nextDragStarted + " DragCompleted=" + completedBeforeNextDrag + "→" + dragCompletedCount);

            viewport.Select(null);
            PumpGate();
            beginDrag?.Invoke(viewport, [new Point(20, 20)]);
            bool cameraDragBeforeSwap = cameraDragField?.GetValue(viewport) is not null;
            ModelScene thirdScene = new(meshes, binding, new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4))));
            viewport.Scene = thirdScene;
            checks.That(cameraDragBeforeSwap && cameraDragField?.GetValue(viewport) is null && !helix.IsMouseCaptured,
                "换场景时也收尾正在进行的相机拖拽（cameraDrag 清空、鼠标捕获释放）",
                "换前=" + cameraDragBeforeSwap + " 换后 cameraDrag=" + (cameraDragField?.GetValue(viewport) ?? "<null>")
                + " 捕获=" + helix.IsMouseCaptured);
            checks.That(SceneLayoutSubscriberCount(nextScene) == 0 && SceneLayoutSubscriberCount(thirdScene) == 1,
                "再换场景：上一个场景退订，新场景只订阅一次",
                "旧=" + SceneLayoutSubscriberCount(nextScene) + " 新=" + SceneLayoutSubscriberCount(thirdScene));

            int completedBeforeIdleSwap = dragCompletedCount;
            ModelScene idleScene = new(meshes, binding, new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4))));
            bool idleSwapThrew = false;
            try
            {
                viewport.Scene = idleScene;
            }
            catch (Exception)
            {
                idleSwapThrew = true;
            }
            checks.That(!idleSwapThrew && dragCompletedCount == completedBeforeIdleSwap
                && ringDragField?.GetValue(viewport) is null && cameraDragField?.GetValue(viewport) is null
                && SceneLayoutSubscriberCount(thirdScene) == 0 && SceneLayoutSubscriberCount(idleScene) == 1,
                "没有拖拽时换场景同样安全：不抛异常、不补抛 DragCompleted，订阅仍然 0/1",
                "抛出=" + idleSwapThrew + " DragCompleted=" + dragCompletedCount
                + " 旧订阅=" + SceneLayoutSubscriberCount(thirdScene) + " 新订阅=" + SceneLayoutSubscriberCount(idleScene));

            // ---- ⑤ BeginRingDrag 先中断视角立方体的相机插值 ----
            viewport.Select(ArmorStandPart.Head);
            PumpGate();
            Type cameraTurnType = typeof(ModelViewport).GetNestedType("CameraTurn", BindingFlags.NonPublic);
            object turn = cameraTurnType?.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null)?.Invoke(null);
            Point3D turnAnchor = ModelCameraPresets.Target(idleScene.Bounds);
            Vector3D turnOffset = camera.Position - turnAnchor;
            if (turn is not null)
            {
                cameraTurnType.GetField("Anchor").SetValue(turn, turnAnchor);
                cameraTurnType.GetField("FromYaw").SetValue(turn, ModelCameraPresets.YawOf(turnOffset));
                cameraTurnType.GetField("FromPitch").SetValue(turn, ModelCameraPresets.PitchOf(turnOffset));
                cameraTurnType.GetField("ToYaw").SetValue(turn, ModelCameraPresets.YawOf(turnOffset) + 90);
                cameraTurnType.GetField("ToPitch").SetValue(turn, ModelCameraPresets.PitchOf(turnOffset));
                cameraTurnType.GetField("Distance").SetValue(turn, turnOffset.Length);
                startCameraTurn?.Invoke(viewport, [turn]);
            }
            bool turnStarted = cameraTurnField?.GetValue(viewport) is not null;
            RotationRingAxis? turnDragAxis = TryBeginRingDrag(viewport, helix, ArmorStandPart.Head);
            bool turnStoppedByRingDrag = cameraTurnField?.GetValue(viewport) is null;
            bool turnDragStarted = turnDragAxis is not null;
            endRingDrag?.Invoke(viewport, []);
            checks.That(turn is not null && turnStarted && turnDragStarted && turnStoppedByRingDrag,
                "开始拖环前先中断视角立方体的相机插值（BeginRingDrag 调 StopCameraTurn）",
                "插值已开始=" + turnStarted + " 拖环已开始=" + turnDragStarted + " 拖环后插值已停=" + turnStoppedByRingDrag);
            viewport.ResetCamera();
            PumpGate();

            // ---- ⑥ Unloaded 退订、Loaded 重订（保留 attachedScene，不重复、不泄漏） ----
            viewport.Select(ArmorStandPart.Head);
            PumpGate();
            checks.That(viewport.IsLoaded && SceneLayoutSubscriberCount(idleScene) == 1,
                "卸载前：控件已加载，场景的 LayoutChanged 订阅数为 1",
                "loaded=" + viewport.IsLoaded + " subscribers=" + SceneLayoutSubscriberCount(idleScene));

            object rootBeforeUnload = attachedRootField?.GetValue(viewport);
            root.Children.Remove(viewport);
            PumpGate();
            object sceneAfterUnload = attachedSceneField?.GetValue(viewport);
            object rootAfterUnload = attachedRootField?.GetValue(viewport);
            object ringRootAfterUnload = ringRootField?.GetValue(viewport);
            int subscribersAfterUnload = SceneLayoutSubscriberCount(idleScene);
            checks.That(!viewport.IsLoaded && subscribersAfterUnload == 0
                && ReferenceEquals(sceneAfterUnload, idleScene) && ReferenceEquals(rootAfterUnload, rootBeforeUnload)
                && ringRootAfterUnload is not null,
                "Unloaded：退订 LayoutChanged，但保留 attachedScene/attachedRoot 与圆环（重新加载能恢复）",
                "loaded=" + viewport.IsLoaded + " subscribers=" + subscribersAfterUnload
                + " attachedScene保留=" + ReferenceEquals(sceneAfterUnload, idleScene)
                + " attachedRoot保留=" + ReferenceEquals(rootAfterUnload, rootBeforeUnload));

            double extentUnloadedBefore = RingRootExtent(viewport);
            idleScene.SetAppearance(StandAppearance.Default with { Small = true });
            object ringRootAfterUnloadedChange = ringRootField?.GetValue(viewport);
            checks.That(subscribersAfterUnload == 0 && ReferenceEquals(ringRootAfterUnload, ringRootAfterUnloadedChange),
                "卸载后场景尺寸变化不再触发视口重建圆环（订阅确实摘掉了）",
                "圆环被重建=" + !ReferenceEquals(ringRootAfterUnload, ringRootAfterUnloadedChange)
                + " 半径范围=" + extentUnloadedBefore.ToString("F3") + "→" + RingRootExtent(viewport).ToString("F3"));

            root.Children.Add(viewport);
            PumpGate();
            object ringRootBeforeReloadChange = ringRootField?.GetValue(viewport);
            idleScene.SetAppearance(StandAppearance.Default);
            PumpGate();
            object ringRootAfterReloadChange = ringRootField?.GetValue(viewport);
            checks.That(viewport.IsLoaded && SceneLayoutSubscriberCount(idleScene) == 1
                && !ReferenceEquals(ringRootBeforeReloadChange, ringRootAfterReloadChange),
                "Loaded：重新订阅 LayoutChanged 恰好一次，场景尺寸变化重新驱动圆环重建",
                "loaded=" + viewport.IsLoaded + " subscribers=" + SceneLayoutSubscriberCount(idleScene)
                + " 重建=" + !ReferenceEquals(ringRootBeforeReloadChange, ringRootAfterReloadChange));

            root.Children.Remove(viewport);
            PumpGate();
            ModelScene unloadedScene = new(meshes, binding, new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4))));
            viewport.Scene = unloadedScene;
            checks.That(!viewport.IsLoaded && SceneLayoutSubscriberCount(idleScene) == 0
                && SceneLayoutSubscriberCount(unloadedScene) == 0,
                "卸载期间换场景：旧场景已退订，卸载中不订阅新场景",
                "idle=" + SceneLayoutSubscriberCount(idleScene) + " 新=" + SceneLayoutSubscriberCount(unloadedScene));
            root.Children.Add(viewport);
            PumpGate();
            checks.That(viewport.IsLoaded && SceneLayoutSubscriberCount(unloadedScene) == 1
                && SceneLayoutSubscriberCount(idleScene) == 0,
                "重新 Loaded 后为卸载期间换上的场景补订一次 LayoutChanged（旧场景仍为 0）",
                "loaded=" + viewport.IsLoaded + " 新订阅=" + SceneLayoutSubscriberCount(unloadedScene)
                + " 旧订阅=" + SceneLayoutSubscriberCount(idleScene));

            // ---- ⑦ 注释与实际行为对齐（7f） ----
            string repositoryRoot = null;
            for (System.IO.DirectoryInfo directory = new(AppDomain.CurrentDomain.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "CBHK.sln")))
                {
                    repositoryRoot = directory.FullName;
                    break;
                }
            }
            string viewportSource = repositoryRoot is null ? string.Empty
                : System.IO.File.ReadAllText(System.IO.Path.Combine(repositoryRoot, "CBHK", "CustomControl", "ThreeD", "ModelViewport.xaml.cs"));
            checks.That(viewportSource.Contains("所有滚轮事件", StringComparison.Ordinal)
                && !viewportSource.Contains("带修饰键的手势保留", StringComparison.Ordinal)
                && !viewportSource.Contains("带修饰键的 Helix 手势保留", StringComparison.Ordinal),
                "滚轮缩放注释与代码一致：滚轮事件在 Preview 阶段一律接管并标记 Handled，不声称保留修饰键 Helix 手势");
            checks.That(viewportSource.Contains("点空白处只取消选中并收起圆环，不标记 Handled", StringComparison.Ordinal),
                "点空白处注释与代码一致：只清选中、不标记 Handled，让 Helix 自己的点击/聚焦处理继续");

            ModelScene lastScene = viewport.Scene;
            window.Close();
            PumpGate();
            checks.That(SceneLayoutSubscriberCount(lastScene) == 0,
                "窗口关闭（控件卸载）后最后一个场景不再挂着视口的 LayoutChanged 处理器（无泄漏）",
                "subscribers=" + SceneLayoutSubscriberCount(lastScene));
        }

        private static RotationRingAxis? TryBeginRingDrag(ModelViewport viewport, HelixViewport3D helix, ArmorStandPart part)
        {
            const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
            MethodInfo begin = typeof(ModelViewport).GetMethod("BeginRingDrag", PrivateInstance);
            FieldInfo ringDragField = typeof(ModelViewport).GetField("ringDrag", PrivateInstance);
            if (begin is null || ringDragField is null)
            {
                return null;
            }
            // 离屏探针没有真实按下的左键：先让视口持有捕获，免得 BeginRingDrag 里 CaptureMouse 的同步 MouseMove 把刚开的拖拽当成松手结束。
            if (!helix.IsMouseCaptured)
            {
                helix.CaptureMouse();
            }
            PumpGate();

            Point[] probes =
            [
                new(helix.ActualWidth / 2, helix.ActualHeight / 2),
                new(helix.ActualWidth / 2 + 32, helix.ActualHeight / 2 + 24),
                new(helix.ActualWidth / 2 - 32, helix.ActualHeight / 2 - 24),
            ];
            foreach (Point probe in probes)
            {
                foreach (RotationRingAxis axis in new[] { RotationRingAxis.Y, RotationRingAxis.Z, RotationRingAxis.X })
                {
                    begin.Invoke(viewport, [part, axis, probe]);
                    if (ringDragField.GetValue(viewport) is not null)
                    {
                        return axis;
                    }
                }
            }
            return null;
        }

        private static int SceneLayoutSubscriberCount(ModelScene scene)
        {
            if (scene is null)
            {
                return 0;
            }
            FieldInfo field = typeof(ModelScene).GetField("LayoutChanged", BindingFlags.NonPublic | BindingFlags.Instance);
            return (field?.GetValue(scene) as Delegate)?.GetInvocationList().Length ?? 0;
        }

        private static double RingRootExtent(ModelViewport viewport)
        {
            FieldInfo field = typeof(ModelViewport).GetField("ringRoot", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field?.GetValue(viewport) is not ModelVisual3D root)
            {
                return 0;
            }
            double extent = 0;
            foreach (Visual3D child in root.Children)
            {
                if (child is not ModelVisual3D visual || visual.Content is not GeometryModel3D model)
                {
                    continue;
                }
                Rect3D bounds = model.Geometry.Bounds;
                extent = Math.Max(extent, Math.Max(bounds.SizeX, Math.Max(bounds.SizeY, bounds.SizeZ)));
            }
            return extent;
        }

        private static Vector3D GetMoveSpeed(FieldInfo field, CameraController controller)
        {
            return field?.GetValue(controller) is Vector3D speed ? speed : default;
        }

        private static void SetMoveSpeed(FieldInfo field, CameraController controller, Vector3D value)
        {
            field?.SetValue(controller, value);
        }

        /// <summary>在控制器上抛一次按键（Helix 自己也只订阅了 KeyDown/预览事件，不需要真实键盘焦点）。</summary>
        private static void RaiseKeyDown(CameraController controller, Key key)
        {
            KeyEventArgs args = new(Keyboard.PrimaryDevice, PresentationSource.FromVisual(controller), 0, key)
            {
                RoutedEvent = Keyboard.KeyDownEvent,
                Source = controller,
            };
            controller.RaiseEvent(args);
        }

        private static bool CameraDragActive(ModelViewport viewport)
        {
            FieldInfo field = typeof(ModelViewport).GetField("cameraDrag", BindingFlags.NonPublic | BindingFlags.Instance);
            return field?.GetValue(viewport) is not null;
        }

        private static bool CloseTo(double left, double right, double tolerance)
        {
            return Math.Abs(left - right) < tolerance;
        }
    }
}
