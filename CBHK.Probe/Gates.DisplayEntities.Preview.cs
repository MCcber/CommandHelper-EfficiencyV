using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using CBHK.Model.DisplayEntitiesAnimation;
using CBHK.Model.Preview;
using CBHK.Utility.Data.DisplayEntities;
using CBHK.ViewModel.Component.DisplayEntitiesAnimation;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        public static int DisplayPreviewScene()
        {
            Checks checks = new();
            DisplayEntitiesPresetCatalog catalog = DisplayEntitiesPresetGroupCatalog.LoadFromIds(
                ["stone", "dirt"], ["diamond_sword", "apple"], "probe");
            DisplayEntitiesPresetGroup blockGroup = catalog.Find(DisplayEntitiesPresetGroupCatalog.BlockGroupId);
            DisplayEntitiesPresetGroup itemGroup = catalog.Find(DisplayEntitiesPresetGroupCatalog.ItemGroupId);
            DisplayEntitiesPresetMember stone = blockGroup.Members.First(member => member.BareId == "stone");
            DisplayEntitiesPresetMember sword = itemGroup.Members.First(member => member.BareId == "diamond_sword");

            DisplayEntitiesNodeSnapshot blockNode = new()
            {
                Id = "block-node",
                Kind = stone.Kind,
                Name = stone.DisplayName,
                Transform = stone.DefaultTransform,
                Pivot = stone.Pivot,
                Display = stone.CreateDisplay(),
            };
            DisplayEntitiesNodeSnapshot itemNode = new()
            {
                Id = "item-node",
                Kind = sword.Kind,
                Name = sword.DisplayName,
                Transform = sword.DefaultTransform,
                Pivot = sword.Pivot,
                Display = sword.CreateDisplay(),
            };
            DisplayEntitiesPreviewModel blockModel = DisplayEntitiesPreviewModelFactory.ForNode(blockNode, null);
            DisplayEntitiesPreviewModel itemModel = DisplayEntitiesPreviewModelFactory.ForNode(itemNode, null);
            checks.That(blockModel is not null && blockModel.MeshSet is not null && !blockModel.MeshSet.Bones.IsDefaultOrEmpty
                && blockModel.MeshSet.Bones.Any(bone => bone.HasGeometry && bone.Geometry.Positions.Count > 0)
                && blockModel.Material is not null,
                "方块成员经 geo 解析生成带材质立方体模型",
                $"bones={blockModel?.MeshSet?.Bones.Length} diag={blockModel?.Diagnostic}");
            checks.That(itemModel is not null && itemModel.MeshSet is not null && !itemModel.MeshSet.Bones.IsDefaultOrEmpty
                && itemModel.MeshSet.Bones.Any(bone => bone.HasGeometry && bone.Geometry.Positions.Count > 0)
                && itemModel.Material is not null,
                "物品成员经 geo 解析生成带材质 sprite 模型",
                $"bones={itemModel?.MeshSet?.Bones.Length} diag={itemModel?.Diagnostic}");
            checks.That(blockModel?.MeshSet.Bounds.IsEmpty == false && itemModel?.MeshSet.Bounds.IsEmpty == false,
                "geo 模型包围盒非空",
                $"block={blockModel?.MeshSet?.Bounds} item={itemModel?.MeshSet?.Bounds}");

            // 层级世界矩阵：父节点平移 +5 后，子物品包围盒在世界坐标约 4.5..5.5
            DisplayEntitiesNodeSnapshot rootNode = new()
            {
                Id = "root-node",
                Kind = DisplayEntitiesAnimationNodeKind.Root,
                Name = "root",
                Transform = new DisplayEntitiesTransform(new Vector3D(5, 0, 0), new Quaternion(0, 0, 0, 1), new Vector3D(1, 1, 1), new Quaternion(0, 0, 0, 1)),
                Children =
                [
                    new DisplayEntitiesNodeSnapshot
                    {
                        Id = "child-item",
                        Kind = itemNode.Kind,
                        Name = itemNode.Name,
                        Transform = new DisplayEntitiesTransform(new Vector3D(0, 1, 0), new Quaternion(0, 0, 0, 1), new Vector3D(1, 1, 1), new Quaternion(0, 0, 0, 1)),
                        Display = itemNode.Display,
                    },
                ],
            };
            DisplayEntitiesSceneSnapshot snapshot = new(new DisplayEntitiesSceneSettings(), [rootNode]);
            DisplayEntitiesPreviewScene scene = new(snapshot, null);
            checks.That(scene.VisualNodeCount == 1 && scene.VisualMeshCount >= 1 && scene.Root.Children.Count >= 1,
                "预览场景为展示实体节点建立视觉节点",
                $"nodes={scene.VisualNodeCount} meshes={scene.VisualMeshCount}");
            checks.That(!scene.Bounds.IsEmpty && Math.Abs(scene.Bounds.X - 4.75) < 1e-6 && Math.Abs(scene.Bounds.Y - 0.875) < 1e-6,
                "预览场景应用父子世界变换计算包围盒",
                $"{scene.Bounds}");
            scene.UpdateNodeTransform("child-item", new DisplayEntitiesTransform(
                new Vector3D(0, 2, 0), new Quaternion(0, 0, 0, 1), new Vector3D(1, 1, 1), new Quaternion(0, 0, 0, 1)));
            Matrix3D updatedChildWorld = scene.GetNodeWorldMatrix("child-item");
            checks.That(Math.Abs(updatedChildWorld.OffsetX - 5) < 1e-6 && Math.Abs(updatedChildWorld.OffsetY - 2) < 1e-6
                && Math.Abs(scene.GetParentWorldMatrix("child-item").OffsetX - 5) < 1e-6
                && Math.Abs(scene.Bounds.Y - 1.875) < 1e-6,
                "拖拽中更新节点变换会刷新世界矩阵、子层级与包围盒",
                $"world={updatedChildWorld.OffsetX},{updatedChildWorld.OffsetY} bounds={scene.Bounds}");
            scene.RenderOnTop = true;
            checks.That(scene.BuildOutline(null, 100, 100) is null, "预览轮廓接口当前返回空（不抛异常）", "");

            DisplayEntitiesPreviewViewModel editorPreview = new();
            editorPreview.SetModeCommand.Execute("Rotate");
            bool rotateModeSet = editorPreview.Mode == DisplayEntitiesGizmoMode.Rotate && editorPreview.IsRotateMode;
            editorPreview.SetModeCommand.Execute("Rotate");
            checks.That(rotateModeSet && editorPreview.Mode == DisplayEntitiesGizmoMode.Rotate && editorPreview.IsRotateMode,
                "视口手柄模式可在平移/旋转/缩放等模式间切换且重复点击保持选中",
                $"mode={editorPreview.Mode}");
            editorPreview.ToggleSnapCommand.Execute(null);
            checks.That(!editorPreview.SnapEnabled, "吸附开关可切换", $"snap={editorPreview.SnapEnabled}");

            DisplayEntitiesTransform startTransform = new(
                new Vector3D(2, 0, 0), new Quaternion(0, 0, 0, 1), new Vector3D(1, 1, 1), new Quaternion(0, 0, 0, 1));
            Vector3D localPivot = new(1, 0, 0);
            Matrix3D startLocal = startTransform.Compose();
            Matrix3D neg = new(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -localPivot.X, -localPivot.Y, -localPivot.Z, 1);
            Matrix3D pos = new(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, localPivot.X, localPivot.Y, localPivot.Z, 1);
            Matrix3D rotateDelta = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 0, 1), 90)).Value;
            Matrix3D rotationCandidate = Matrix3D.Multiply(Matrix3D.Multiply(Matrix3D.Multiply(neg, rotateDelta), pos), startLocal);
            DisplayEntitiesTransform rotated = DisplayEntitiesTransform.FromMatrix(rotationCandidate);
            Point3D pivotBefore = startLocal.Transform(new Point3D(1, 0, 0));
            Point3D pivotAfter = rotated.Compose().Transform(new Point3D(1, 0, 0));
            Point3D pointBefore = startLocal.Transform(new Point3D(2, 0, 0));
            Point3D pointAfter = rotated.Compose().Transform(new Point3D(2, 0, 0));
            Vector3D armBefore = pointBefore - pivotBefore;
            Vector3D armAfter = pointAfter - pivotAfter;
            checks.That((pivotAfter - pivotBefore).Length < 1e-6
                && Math.Abs(armAfter.Length - armBefore.Length) < 1e-6
                && Math.Abs(Vector3D.DotProduct(armAfter, armBefore)) < 1e-6,
                "局部轴心旋转矩阵换算回结构化变换后轴心保持不动、几何绕轴心转 90°",
                $"pivotDelta={(pivotAfter - pivotBefore).Length:F4} arm={armBefore}->{armAfter}");

            DisplayEntitiesNodeSnapshot hiddenItem = new()
            {
                Id = "hidden-item",
                Kind = itemNode.Kind,
                Name = itemNode.Name,
                IsVisible = false,
                Transform = itemNode.Transform,
                Display = itemNode.Display,
            };
            DisplayEntitiesPreviewScene hiddenScene = new(new DisplayEntitiesSceneSnapshot(new DisplayEntitiesSceneSettings(), [hiddenItem]), null);
            checks.That(hiddenScene.VisualNodeCount == 1 && hiddenScene.Bounds.IsEmpty,
                "隐藏节点保留节点但不出现在可见包围盒", $"bounds={hiddenScene.Bounds}");

            DisplayEntitiesPresetPickerViewModel picker = new(catalog, DisplayEntitiesPresetGroupCatalog.BlockGroupId, "选择方块");
            checks.That(picker.Members.Count == 2 && picker.Members.Any(item => item.Id == "minecraft:stone")
                && picker.Members.All(item => item.Icon is not null),
                "预设选择弹窗 ViewModel 列出全部成员并带图标",
                $"count={picker.Members.Count}");
            picker.SearchText = "sto";
            checks.That(picker.Members.Count == 1 && picker.Members[0].Id == "minecraft:stone",
                "预设选择弹窗按 id 搜索过滤", $"count={picker.Members.Count}");
            bool closeRequested = false;
            picker.CloseRequested += result => closeRequested = result;
            picker.SelectMemberCommand.Execute(picker.Members[0]);
            checks.That(closeRequested && picker.SelectedMember?.Id == "minecraft:stone",
                "点击预设成员选中对应成员并请求关闭弹窗",
                picker.SelectedMember?.Id ?? "<null>");

            return checks.Finish("--case display-preview-scene");
        }
    }
}
