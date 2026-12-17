using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CBHK.Model.Generator.ArmorStand;
using HelixToolkit.Wpf;

namespace CBHK.Model.Preview
{
    /// <summary>旋转环对应的手性轴。</summary>
    public enum RotationRingAxis
    {
        X,
        Y,
        Z,
    }

    /// <summary>
    /// 选中部位后套在模型外面的三色旋转环：环的形状与拖动角度的算术都在这里，不碰控件。
    /// <para>
    /// 三个环各自躺在垂直于自己轴的平面上，角度从 U 轴量向 V 轴：
    /// X 环在 YZ 平面、Y 环在 ZX 平面、Z 环在 XY 平面。拖拽时用射线与该平面的交点算角度，
    /// 每帧只取相邻两帧的夹角增量再累加，拖过 ±180° 时数值不会跳一圈。
    /// </para>
    /// </summary>
    public static class RotationRingGizmo
    {
        #region Field
        /// <summary>三根轴固定按红、绿、蓝的顺序摆出来。</summary>
        public static readonly RotationRingAxis[] Axes = [RotationRingAxis.X, RotationRingAxis.Y, RotationRingAxis.Z];

        /// <summary>环半径在包围盒半对角线之外再放一点余量：穿上盔甲也整个圈在里面。</summary>
        public const double RadiusMargin = 0.08;

        /// <summary>环管半径占环半径的比例：有体积，又不至于粗到挡住模型。</summary>
        public const double TubeRatio = 0.045;

        /// <summary>没被指着的环用 30% 透明度，看得见又不盖住模型。</summary>
        public const double DefaultOpacity = 0.30;

        /// <summary>鼠标停在某个环上或正拖它时提到 80%，一眼看出这一下会转哪根轴。</summary>
        public const double ActiveOpacity = 0.80;

        /// <summary>整圈分成多少段。</summary>
        public const int Segments = 64;

        /// <summary>管截面的边数。</summary>
        public const int Sides = 8;
        #endregion

        /// <summary>空包围盒时的中心与半径，免得除零或画出看不见的环。</summary>
        public static Point3D EmptyCenter => new(0, 1, 0);

        public const double EmptyRadius = 1.2;

        #region 方法
        public static Point3D Center(Rect3D bounds)
        {
            if (bounds.IsEmpty || double.IsNaN(bounds.SizeX) || bounds.SizeX < 0)
            {
                return EmptyCenter;
            }
            return new Point3D(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2);
        }

        /// <summary>环半径：包围盒半对角线加余量，整个模型（含盔甲）都圈在环里。</summary>
        public static double Radius(Rect3D bounds)
        {
            if (bounds.IsEmpty || double.IsNaN(bounds.SizeX) || bounds.SizeX < 0)
            {
                return EmptyRadius;
            }
            double halfDiagonal = 0.5 * Math.Sqrt(
                bounds.SizeX * bounds.SizeX + bounds.SizeY * bounds.SizeY + bounds.SizeZ * bounds.SizeZ);
            return halfDiagonal + RadiusMargin;
        }

        public static double TubeRadius(double ringRadius) => ringRadius * TubeRatio;

        public static double OpacityFor(bool active) => active ? ActiveOpacity : DefaultOpacity;

        /// <summary>透明度换成画刷的 alpha 字节（30% → 77，80% → 204）。</summary>
        public static byte AlphaOf(double opacity) => (byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255, MidpointRounding.AwayFromZero);

        /// <summary>
        /// 右手基：U 叉 V = N。角度从 U 量到 V 为正。
        /// <para>
        /// 三个环要跟着模型朝向一起转：X/Y/Z 指的是部位摆姿的局部轴，模型整体绕 Y 转 -90° 后
        /// 局部 X 指向世界 +Z、局部 Z 指向世界 -X，基向量一起过 <see cref="ModelOrientation.ToWorld(Vector3D)"/>，
        /// 拖环方向才与姿态滑块的 X/Y/Z 仍对得上。
        /// </para>
        /// <para>
        /// NBT 的正角在网格局部空间里对 X、Y 是左手方向（见 <see cref="ArmorStandPoseTransform.RotationSign"/>）：
        /// 拖环累计的物理角度先乘那个符号再写进 NBT，模型才会跟着鼠标转。
        /// </para>
        /// </summary>
        public static (Vector3D U, Vector3D V, Vector3D Normal) Basis(RotationRingAxis axis)
        {
            (Vector3D u, Vector3D v, Vector3D normal) = axis switch
            {
                RotationRingAxis.X => (new Vector3D(0, 1, 0), new Vector3D(0, 0, 1), new Vector3D(1, 0, 0)),
                RotationRingAxis.Y => (new Vector3D(0, 0, 1), new Vector3D(1, 0, 0), new Vector3D(0, 1, 0)),
                _ => (new Vector3D(1, 0, 0), new Vector3D(0, 1, 0), new Vector3D(0, 0, 1)),
            };
            return (ModelOrientation.ToWorld(u), ModelOrientation.ToWorld(v), ModelOrientation.ToWorld(normal));
        }

        public static Color ColorOf(RotationRingAxis axis)
        {
            return axis switch
            {
                RotationRingAxis.X => Color.FromRgb(0xE5, 0x3A, 0x35),
                RotationRingAxis.Y => Color.FromRgb(0x43, 0xA0, 0x47),
                _ => Color.FromRgb(0x2E, 0x86, 0xDE),
            };
        }

        /// <summary>
        /// 环的显示色：没被指着的环在自身红/绿/蓝里掺一半白（色彩浓淡减半），
        /// 鼠标指上来或正拖着时用回原色，一眼就能看出这个环有没有响应。
        /// </summary>
        public static Color ColorFor(RotationRingAxis axis, bool active)
        {
            Color color = ColorOf(axis);
            if (active)
            {
                return color;
            }
            return Color.FromRgb(
                (byte)Math.Round((color.R + 255) / 2.0, MidpointRounding.AwayFromZero),
                (byte)Math.Round((color.G + 255) / 2.0, MidpointRounding.AwayFromZero),
                (byte)Math.Round((color.B + 255) / 2.0, MidpointRounding.AwayFromZero));
        }

        /// <summary>平面上的角度（弧度），从 U 轴量向 V 轴。</summary>
        public static double AngleRadians(Point3D point, Point3D center, Vector3D u, Vector3D v)
        {
            Vector3D offset = point - center;
            return Math.Atan2(Vector3D.DotProduct(offset, v), Vector3D.DotProduct(offset, u));
        }

        /// <summary>角度归一到 (−180, 180]，与姿态滑块的取值范围一致。</summary>
        public static double WrapDegrees(double degrees)
        {
            double wrapped = degrees % 360;
            if (wrapped > 180)
            {
                wrapped -= 360;
            }
            else if (wrapped <= -180)
            {
                wrapped += 360;
            }
            return wrapped;
        }

        /// <summary>射线与平面求交。平行（分母近零）或交点在射线背后时返回 false。</summary>
        public static bool LinePlaneIntersection(Point3D origin, Vector3D direction, Point3D planePoint, Vector3D planeNormal,
            out Point3D hit)
        {
            hit = default;
            double denominator = Vector3D.DotProduct(direction, planeNormal);
            if (Math.Abs(denominator) < 1e-6)
            {
                return false;
            }

            double along = Vector3D.DotProduct(planePoint - origin, planeNormal) / denominator;
            if (along < 0)
            {
                return false;
            }

            hit = origin + along * direction;
            return true;
        }

        /// <summary>这一帧的角减去上一帧的角，归一到 (−π, π]：拖过 ±180° 时不会突然翻一圈。</summary>
        public static double FrameDeltaRadians(double previousRadians, double currentRadians)
        {
            double delta = (currentRadians - previousRadians) % (2 * Math.PI);
            if (delta > Math.PI)
            {
                delta -= 2 * Math.PI;
            }
            if (delta <= -Math.PI)
            {
                delta += 2 * Math.PI;
            }
            return delta;
        }

        /// <summary>起始角加上累计的拖拽角，归一到 (−180, 180]。</summary>
        public static double DraggedDegrees(double startDegrees, double accumulatedRadians)
            => WrapDegrees(startDegrees + accumulatedRadians * 180.0 / Math.PI);

        public static double ValueOf(EulerAngles angles, RotationRingAxis axis)
        {
            return axis switch
            {
                RotationRingAxis.X => angles.X,
                RotationRingAxis.Y => angles.Y,
                _ => angles.Z,
            };
        }

        public static EulerAngles With(EulerAngles angles, RotationRingAxis axis, double degrees)
        {
            return axis switch
            {
                RotationRingAxis.X => angles with { X = degrees },
                RotationRingAxis.Y => angles with { Y = degrees },
                _ => angles with { Z = degrees },
            };
        }

        /// <summary>
        /// 一个环：用 Helix Toolkit 自带的 <see cref="MeshBuilder.AddTube"/> 沿圆周路径扫出闭合圆管，
        /// 管截面八边形、整圈 64 个路径点；外表面与背面由视口材质一起画。
        /// </summary>
        public static MeshGeometry3D BuildTorus(Point3D center, RotationRingAxis axis, double radius, double tubeRadius)
        {
            (Vector3D u, Vector3D v, _) = Basis(axis);
            List<Point3D> spine = new(Segments);
            for (int i = 0; i < Segments; i++)
            {
                double theta = 2 * Math.PI * i / Segments;
                spine.Add(center + radius * (Math.Cos(theta) * u + Math.Sin(theta) * v));
            }

            MeshBuilder builder = new();
            builder.AddTube(spine, 2 * tubeRadius, Sides, isTubeClosed: true, frontCap: false, backCap: false);
            return builder.ToMesh(true);
        }
        #endregion
    }
}
