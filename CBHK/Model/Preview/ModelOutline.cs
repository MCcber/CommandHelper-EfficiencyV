using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CBHK.Model.Preview
{
    /// <summary>
    /// 把三维架体投到屏幕上做成整架统一的白色轮廓。
    /// <para>
    /// 每个可见骨骼的球（格）先按当前姿态与根缩放变换到世界，再逐顶点投到视口坐标、取凸包，
    /// 最后把所有凸包并成一个填充区域。白底垫在三维视口下面，模型挡住中间，露出来的就是整架一圈连续的白边；
    /// 各部位交界处的内部面不会单独成边，所以不会出现把架体切成一块一块的白色横缝。
    /// </para>
    /// GPU 着色器在 WPF 3D 里不可用，轮廓放在 2D 层用同一台相机投影，得到与模型对齐的描边。
    /// </summary>
    public static class ModelOutline
    {
        /// <summary>
        /// 按 WPF 的透视相机把一个世界坐标点投到视口像素坐标。
        /// 相机在点前面（深度不大于近裁面）或相机参数无效时返回 false。
        /// </summary>
        public static bool TryProject(Point3D world, PerspectiveCamera camera, double width, double height, out Point screen)
        {
            screen = default;
            if (camera is null || width <= 0 || height <= 0)
            {
                return false;
            }

            Vector3D forward = camera.LookDirection;
            if (forward.LengthSquared < 1e-18)
            {
                return false;
            }
            forward.Normalize();

            // 屏幕右方向 = 前 × 上；再把右方向与视线叉乘得到相机真正朝上的方向。
            Vector3D right = Vector3D.CrossProduct(forward, camera.UpDirection);
            if (right.LengthSquared < 1e-18)
            {
                return false;
            }
            right.Normalize();
            Vector3D up = Vector3D.CrossProduct(right, forward);

            Vector3D offset = world - camera.Position;
            double depth = Vector3D.DotProduct(offset, forward);
            if (depth <= camera.NearPlaneDistance)
            {
                return false;
            }

            // WPF 的 PerspectiveCamera.FieldOfView 是水平视角；垂直半角正切按宽高比换算。
            double tanX = Math.Tan(camera.FieldOfView * Math.PI / 360.0);
            if (double.IsNaN(tanX) || tanX <= 1e-12)
            {
                return false;
            }
            double tanY = tanX * height / width;

            screen = new Point(
                width / 2 * (1 + Vector3D.DotProduct(offset, right) / (depth * tanX)),
                height / 2 * (1 - Vector3D.DotProduct(offset, up) / (depth * tanY)));
            return true;
        }

        /// <summary>屏幕上这些点的凸包（逆时针、不含重复点；共线点只留端点）。少于 3 个点时原样去重返回。</summary>
        public static Point[] ConvexHull(IEnumerable<Point> points)
        {
            List<Point> sorted = [];
            if (points is not null)
            {
                foreach (Point point in points)
                {
                    if (double.IsNaN(point.X) || double.IsNaN(point.Y) || double.IsInfinity(point.X) || double.IsInfinity(point.Y))
                    {
                        continue;
                    }
                    sorted.Add(point);
                }
            }
            if (sorted.Count < 3)
            {
                return [.. sorted];
            }

            sorted.Sort((left, right) => left.X != right.X ? left.X.CompareTo(right.X) : left.Y.CompareTo(right.Y));
            List<Point> unique = [];
            foreach (Point point in sorted)
            {
                if (unique.Count == 0 || !Same(unique[^1], point))
                {
                    unique.Add(point);
                }
            }
            if (unique.Count < 3)
            {
                return [.. unique];
            }

            // Andrew 单调链：下凸壳从左往右扫，上凸壳从右往左扫，叉积不大于 0 的中间点弹掉。
            List<Point> hull = new(unique.Count * 2);
            foreach (Point point in unique)
            {
                while (hull.Count >= 2 && Cross(hull[^2], hull[^1], point) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(point);
            }
            int lowerCount = hull.Count + 1;
            for (int index = unique.Count - 2; index >= 0; index--)
            {
                Point point = unique[index];
                while (hull.Count >= lowerCount && Cross(hull[^2], hull[^1], point) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(point);
            }
            hull.RemoveAt(hull.Count - 1);
            return [.. hull];
        }

        /// <summary>把一圈轮廓点封成可填充的冻结几何；少于 3 个点返回 null。</summary>
        public static Geometry CreatePolygon(IReadOnlyList<Point> hull)
        {
            if (hull is null || hull.Count < 3)
            {
                return null;
            }

            Point[] rest = new Point[hull.Count - 1];
            for (int index = 1; index < hull.Count; index++) rest[index - 1] = hull[index];

            StreamGeometry geometry = new() { FillRule = FillRule.Nonzero };
            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(hull[0], isFilled: true, isClosed: true);
                context.PolyLineTo(rest, isStroked: true, isSmoothJoin: false);
            }
            geometry.Freeze();
            return geometry;
        }

        /// <summary>把若干块几何并成一块（重叠处只算一次），返回冻结的 PathGeometry；没有可用的块时返回 null。</summary>
        public static Geometry Union(IEnumerable<Geometry> pieces)
        {
            Geometry combined = null;
            if (pieces is not null)
            {
                foreach (Geometry piece in pieces)
                {
                    if (piece is null)
                    {
                        continue;
                    }
                    combined = combined is null ? piece : Geometry.Combine(combined, piece, GeometryCombineMode.Union, null);
                }
            }
            if (combined is null)
            {
                return null;
            }

            PathGeometry flattened = PathGeometry.CreateFromGeometry(combined);
            flattened.Freeze();
            return flattened;
        }

        private static bool Same(Point left, Point right) => left.X == right.X && left.Y == right.Y;

        private static double Cross(Point origin, Point left, Point right)
            => (left.X - origin.X) * (right.Y - origin.Y) - (left.Y - origin.Y) * (right.X - origin.X);
    }
}
