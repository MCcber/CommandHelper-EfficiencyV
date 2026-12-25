using System;
using System.Linq;
using System.Windows.Media.Media3D;
using CBHK.Model.DisplayEntitiesAnimation;

namespace CBHK.Probe
{
    internal static partial class Gates
    {
        public static int DisplaySceneEvaluator()
        {
            Checks checks = new();
            Quaternion unit = new(0, 0, 0, 1);
            Vector3D ones = new(1, 1, 1);

            DisplayEntitiesTransform t0 = new(new Vector3D(0, 0, 0), unit, ones, unit);
            DisplayEntitiesTransform t10 = new(new Vector3D(10, 0, 0), new Quaternion(0, 0, Math.Sin(Math.PI / 8), Math.Cos(Math.PI / 8)), new Vector3D(2, 1, 1), unit);

            DisplayEntitiesNodeSnapshot linearChild = new()
            {
                Id = "linear",
                Kind = DisplayEntitiesAnimationNodeKind.ItemDisplayer,
                Name = "Linear",
                Transform = DisplayEntitiesTransform.Identity,
                Keyframes =
                [
                    new DisplayEntitiesKeyframe { Tick = 0, Transform = t0, Interpolation = DisplayEntitiesKeyframeInterpolation.Linear },
                    new DisplayEntitiesKeyframe { Tick = 10, Transform = t10, Interpolation = DisplayEntitiesKeyframeInterpolation.Linear },
                ],
            };
            DisplayEntitiesNodeSnapshot stepChild = new()
            {
                Id = "step",
                Kind = DisplayEntitiesAnimationNodeKind.BlockDisplayer,
                Name = "Step",
                Transform = DisplayEntitiesTransform.Identity,
                Keyframes =
                [
                    new DisplayEntitiesKeyframe { Tick = 0, Transform = t0, Interpolation = DisplayEntitiesKeyframeInterpolation.Linear },
                    new DisplayEntitiesKeyframe { Tick = 10, Transform = t10, Interpolation = DisplayEntitiesKeyframeInterpolation.Step },
                ],
            };
            DisplayEntitiesNodeSnapshot staticChild = new()
            {
                Id = "static",
                Kind = DisplayEntitiesAnimationNodeKind.TextDisplayer,
                Name = "Static",
                Transform = new DisplayEntitiesTransform(new Vector3D(0, 2, 0), unit, ones, unit),
            };
            DisplayEntitiesNodeSnapshot root = new()
            {
                Id = "root",
                Kind = DisplayEntitiesAnimationNodeKind.Root,
                Name = "Root",
                Transform = new DisplayEntitiesTransform(new Vector3D(1, 0, 0), unit, ones, unit),
                Children = [linearChild, stepChild, staticChild],
            };
            DisplayEntitiesSceneSettings settings = new();
            DisplayEntitiesSceneSnapshot snapshot = new(settings, [root]);

            DisplayEntitiesTransform mid = DisplayEntitiesSceneEvaluator.EvaluateNodeTransform(linearChild, 5);
            checks.That((mid.Translation - new Vector3D(5, 0, 0)).Length < 1e-9, "线性插值平移中点", $"{mid.Translation}");
            checks.That((mid.Scale - new Vector3D(1.5, 1, 1)).Length < 1e-9, "线性插值缩放中点", $"{mid.Scale}");
            double expectedZ = Math.Sin(Math.PI / 16);
            double expectedW = Math.Cos(Math.PI / 16);
            checks.That(Math.Abs(mid.LeftRotation.Z - expectedZ) < 1e-9 && Math.Abs(mid.LeftRotation.W - expectedW) < 1e-9,
                "四元数最短路径 slerp 中点", $"{mid.LeftRotation}");

            DisplayEntitiesTransform before = DisplayEntitiesSceneEvaluator.EvaluateNodeTransform(linearChild, -5);
            DisplayEntitiesTransform after = DisplayEntitiesSceneEvaluator.EvaluateNodeTransform(linearChild, 20);
            checks.That((before.Translation - t0.Translation).Length < 1e-9 && (after.Translation - t10.Translation).Length < 1e-9,
                "首帧前/末帧后越界取首尾", $"before={before.Translation} after={after.Translation}");

            DisplayEntitiesTransform stepAt9 = DisplayEntitiesSceneEvaluator.EvaluateNodeTransform(stepChild, 9);
            DisplayEntitiesTransform stepAt10 = DisplayEntitiesSceneEvaluator.EvaluateNodeTransform(stepChild, 10);
            checks.That((stepAt9.Translation - t0.Translation).Length < 1e-9 && (stepAt10.Translation - t10.Translation).Length < 1e-9,
                "step 插值在到点前保持、到点切换", $"t9={stepAt9.Translation} t10={stepAt10.Translation}");

            DisplayEntitiesTransform staticAt5 = DisplayEntitiesSceneEvaluator.EvaluateNodeTransform(staticChild, 5);
            checks.That((staticAt5.Translation - new Vector3D(0, 2, 0)).Length < 1e-9, "无关键帧节点用基础 transform", $"{staticAt5.Translation}");

            DisplayEntitiesEvaluationResult result = DisplayEntitiesSceneEvaluator.Evaluate(snapshot, 5);
            checks.That(result.Nodes.Count == 4 && result.Nodes[0].Id == "root" && result.Nodes[1].Id == "linear",
                "求值结果按节点树前序排列", string.Join(",", result.Nodes.Select(node => node.Id)));
            DisplayEntitiesEvaluatedNode evaluatedRoot = result.ById.TryGetValue("root", out DisplayEntitiesEvaluatedNode foundRoot) ? foundRoot : null;
            DisplayEntitiesEvaluatedNode evaluatedLinear = result.ById.TryGetValue("linear", out DisplayEntitiesEvaluatedNode foundLinear) ? foundLinear : null;
            DisplayEntitiesEvaluatedNode evaluatedStatic = result.ById.TryGetValue("static", out DisplayEntitiesEvaluatedNode foundStatic) ? foundStatic : null;
            Point3D staticWorld = evaluatedStatic.WorldMatrix.Transform(new Point3D(0, 0, 0));
            checks.That(Math.Abs(staticWorld.X - 1) < 1e-9 && Math.Abs(staticWorld.Y - 2) < 1e-9 && Math.Abs(staticWorld.Z) < 1e-9,
                "父子链世界矩阵沿父链累乘", $"{staticWorld}");
            Point3D linearWorld = evaluatedLinear.WorldMatrix.Transform(new Point3D(0, 0, 0));
            checks.That(Math.Abs(linearWorld.X - 6) < 1e-9 && Math.Abs(linearWorld.Y) < 1e-9,
                "子节点关键帧与父级平移叠加", $"{linearWorld}");
            checks.That(evaluatedRoot is not null && evaluatedRoot.WorldMatrix.Transform(new Point3D(0, 0, 0)) == new Point3D(1, 0, 0),
                "根节点世界矩阵等于自身局部矩阵", "");
            checks.That((snapshot.Nodes[0].Transform.Translation - new Vector3D(1, 0, 0)).Length < 1e-9,
                "求值不修改场景快照模型", "");

            return checks.Finish("--case display-scene-evaluator");
        }
    }
}
