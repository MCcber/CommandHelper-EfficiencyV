using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using PerspectiveCamera = HelixToolkit.Wpf.SharpDX.PerspectiveCamera;

namespace CBHK.Model.Preview
{
    /// <summary>
    /// 把三维架体投到屏幕上做成整架统一的白色轮廓。
    /// <para>
    /// 每个可见部件（头、身、臂、腿、底盘等）的原始网格先按当前姿态与根缩放变换到世界，再逐顶点投到视口坐标、取凸包，
    /// 最后把所有凸包并成一个填充区域（整份模型的真实剪影）。白边叠在三维视口上面：沿剪影边界向内收一圈细带，
    /// 只留整架一圈连续的白边；各部位交界处的内部面不会单独成边，所以不会出现把架体切成一块一块的白色横缝，
    /// 白边整体落在模型轮廓上，不向外撑大体积。
    /// </para>
    /// 不依赖 GPU 着色器：轮廓放在 2D 层，用同一台相机投影（SharpDX 相机的 FieldOfView 是垂直视场角），得到与真实模型对齐的描边。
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

            // HelixToolkit.Wpf.SharpDX 的相机把 FieldOfView 直接当作垂直视场角交给 SharpDX 的
            // PerspectiveFovRH/LH（不是 WPF 原生相机的水平角），投影矩阵里它就是垂直半角正切；
            // 水平半角正切再按视口宽高比放大。若误按水平角处理，白边会比实际渲染的模型大一圈。
            double tanY = Math.Tan(camera.FieldOfView * Math.PI / 360.0);
            if (double.IsNaN(tanY) || tanY <= 1e-12)
            {
                return false;
            }
            double tanX = tanY * width / height;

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

        /// <summary>从外轮廓里挖掉内轮廓（例如模型自身的投影），返回冻结的环带几何；挖完为空时返回 null。</summary>
        public static Geometry Exclude(Geometry outer, Geometry inner)
        {
            if (outer is null)
            {
                return null;
            }
            if (inner is null)
            {
                return outer;
            }
            // 白边只有零点几个屏幕像素宽，用绝对容差避免默认容差把薄环带抹平。
            Geometry combined = Geometry.Combine(outer, inner, GeometryCombineMode.Exclude, null, 0.01, ToleranceType.Absolute);
            if (combined is null || combined.Bounds.IsEmpty)
            {
                return null;
            }
            PathGeometry flattened = PathGeometry.CreateFromGeometry(combined);
            if (flattened.Figures.Count == 0)
            {
                return null;
            }
            flattened.Freeze();
            return flattened;
        }

        /// <summary>
        /// 沿剪影的边界向内收一条宽度为 <paramref name="thickness"/>（与剪影同一屏幕坐标系）的连续环带。
        /// 先取剪影的边界中心线，按两倍线宽向两侧加宽，再把加宽结果与剪影求交：只保留完全落在剪影内侧的部分，
        /// 整圈沿外轮廓走、没有按部件切出的内部白缝。剪影为空或线宽无效时返回 null。
        /// </summary>
        public static Geometry InsetBand(Geometry silhouette, double thickness)
        {
            if (silhouette is null || thickness <= 0 || double.IsNaN(thickness) || double.IsInfinity(thickness))
            {
                return null;
            }

            PathGeometry outline = silhouette.GetOutlinedPathGeometry(0.01, ToleranceType.Absolute);
            if (outline is null || outline.Bounds.IsEmpty)
            {
                return null;
            }
            Pen pen = new(Brushes.White, thickness * 2)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            PathGeometry widened = outline.GetWidenedPathGeometry(pen, 0.01, ToleranceType.Absolute);
            if (widened is null || widened.Bounds.IsEmpty)
            {
                return null;
            }
            Geometry clipped = Geometry.Combine(silhouette, widened, GeometryCombineMode.Intersect, null, 0.01, ToleranceType.Absolute);
            if (clipped is null || clipped.Bounds.IsEmpty)
            {
                return null;
            }
            PathGeometry flattened = PathGeometry.CreateFromGeometry(clipped);
            if (flattened.Figures.Count == 0)
            {
                return null;
            }
            flattened.Freeze();
            return flattened;
        }

        private static bool Same(Point left, Point right) => left.X == right.X && left.Y == right.Y;

        private static double Cross(Point origin, Point left, Point right)
            => (left.X - origin.X) * (right.Y - origin.Y) - (left.Y - origin.Y) * (right.X - origin.X);
    }
}
