using System;
using System.Windows.Media.Media3D;

namespace CBHK.Model.Preview
{
    /// <summary>
    /// 视口里的模型朝向只在这里定一次。
    /// <para>
    /// geo.json 折出的网格里，贴图正面（人物护甲的脸面）朝 -Z；视口要求模型的正面水平方向
    /// 正对 +X 正轴，所以整个场景根节点统一绕 Y 轴转 -90°（右手定则：-Z → +X，+X → +Z）。
    /// 架体、盔甲、摆姿轴与旋转环都挂在这份变换下面，不在各处分别补偿；换回来的向量
    /// （例如旋转环的轴）也用 <see cref="ToWorld(Vector3D)"/>，保证拖环方向与滑块的 X/Y/Z 一致。
    /// </para>
    /// </summary>
    public static class ModelOrientation
    {
        #region Field
        /// <summary>原始网格里的正面方向（贴图正面贴在北面）。</summary>
        public static readonly Vector3D RawFront = new(0, 0, -1);

        /// <summary>视口里的正面方向：水平正对 +X。</summary>
        public static readonly Vector3D Front = new(1, 0, 0);

        /// <summary>世界上方向。</summary>
        public static readonly Vector3D Up = new(0, 1, 0);

        /// <summary>绕 Y 轴转 -90°：把原始正面 -Z 转到 +X。</summary>
        public const double YawDegrees = -90;

        private static readonly Transform3D rotation = CreateRotation();
        #endregion

        #region Property
        /// <summary>挂到场景根节点上的旋转（冻结共享）。</summary>
        public static Transform3D Rotation => rotation;

        public static Matrix3D Matrix => rotation.Value;
        #endregion

        #region 方法
        /// <summary>原始模型空间的向量 → 视口世界空间。旋转不含平移：x'=-z、y'=y、z'=x。</summary>
        public static Vector3D ToWorld(Vector3D local) => new(-local.Z, local.Y, local.X);

        /// <summary>原始模型空间的点 → 视口世界空间。</summary>
        public static Point3D ToWorld(Point3D local) => new(-local.Z, local.Y, local.X);

        /// <summary>把原始模型空间的轴对齐包围盒转成世界空间包围盒（-90°绕Y 只交换 X/Z 并取反一侧）。</summary>
        public static Rect3D ToWorld(Rect3D local)
        {
            if (local.IsEmpty || double.IsNaN(local.X) || local.SizeX < 0)
            {
                return Rect3D.Empty;
            }
            return new Rect3D(-(local.Z + local.SizeZ), local.Y, local.X, local.SizeZ, local.SizeY, local.SizeX);
        }

        private static Transform3D CreateRotation()
        {
            RotateTransform3D transform = new(new AxisAngleRotation3D(Up, YawDegrees));
            transform.Freeze();
            return transform;
        }
        #endregion
    }
}
