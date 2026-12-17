using System.Collections.Generic;
using System.Collections.Immutable;
using System.Windows.Media.Media3D;
using CBHK.Model.Generator.ArmorStand;

namespace CBHK.Model.Preview
{
    /// <summary>一个部位的摆姿变换。<see cref="HasBone"/> 为假时 <see cref="Transform"/> 是单位变换。</summary>
    public sealed record PartPose(ArmorStandPart Part, Transform3D Transform, bool HasBone);

    /// <summary>
    /// 把 <see cref="PoseState"/> 翻成每个部位绕自己轴心的旋转。
    /// <para>
    /// 轴序固定 X→Y→Z（与 <see cref="EulerAngles"/> 的声明一致），与 Java 版的
    /// rotationZYX(zRot, yRot, xRot) 同序；中心是骨骼轴心。这里只给变换，不动网格：
    /// 网格是冻结的，摆姿改的是节点上的 Transform。某个轴为 0 就不加那一层，
    /// 变换链越短，WPF 每次重算的矩阵越少。
    /// </para>
    /// <para>
    /// 网格局部坐标（+X 模型右、+Y 上、正面 −Z）与 Java 的 model 空间（+X 实体左、+Y 下、正面 −Z）
    /// 差绕 Z 转 180°：同一坐标 (x, y, z) 在两边是 (−x, −y, z)。所以 NBT 角度要在这里把 X、Y 取反、
    /// Z 不变，预览才和游戏里摆出来的方向一致（悬垂的肢体 X=+90 朝后、头 Y=+90 转向站位自己的右边）。
    /// </para>
    /// </summary>
    public static class ArmorStandPoseTransform
    {
        public static ImmutableArray<PartPose> Build(ArmorStandPartBinding binding, PoseState pose)
        {
            if (binding is null || binding.Parts.IsDefaultOrEmpty)
            {
                return ImmutableArray<PartPose>.Empty;
            }

            List<PartPose> poses = [];
            foreach (PartBinding part in binding.Parts)
            {
                poses.Add(new PartPose(part.Part, BuildOne(part, pose[part.Part]), part.HasBone));
            }
            return [.. poses];
        }

        private static Transform3D BuildOne(PartBinding part, EulerAngles angles)
        {
            Transform3DGroup group = new();
            // 没有骨骼就没有可旋转的东西：留着角度只会让上层以为这个部位存在。
            if (!part.HasBone)
            {
                return group;
            }

            if (angles.X != 0)
            {
                group.Children.Add(Rotate(new Vector3D(1, 0, 0), RotationSign(RotationRingAxis.X) * angles.X, part.Pivot));
            }
            if (angles.Y != 0)
            {
                group.Children.Add(Rotate(new Vector3D(0, 1, 0), RotationSign(RotationRingAxis.Y) * angles.Y, part.Pivot));
            }
            if (angles.Z != 0)
            {
                group.Children.Add(Rotate(new Vector3D(0, 0, 1), RotationSign(RotationRingAxis.Z) * angles.Z, part.Pivot));
            }
            return group;
        }

        /// <summary>NBT 角度到网格局部空间的符号：X、Y 取反，Z 不变。</summary>
        public static double RotationSign(RotationRingAxis axis)
        {
            switch (axis)
            {
                case RotationRingAxis.X:
                case RotationRingAxis.Y:
                    return -1;
                default:
                    return 1;
            }
        }

        private static Transform3D Rotate(Vector3D axis, double degrees, Point3D center)
            => new RotateTransform3D(new AxisAngleRotation3D(axis, degrees), center);
    }
}
