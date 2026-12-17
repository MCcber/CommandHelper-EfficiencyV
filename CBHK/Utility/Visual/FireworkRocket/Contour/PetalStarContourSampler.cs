using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;

namespace CBHK.Utility.Visual.FireworkRocket.Contour
{
    /// <summary>
    /// 立体三瓣五角星轮廓采样器：每一瓣都是竖直平面内的五角星外轮廓
    /// （外顶点与内凹顶点交替组成闭合轮廓，不含一笔画五角星的内部连线），
    /// 三片星形轮廓的中心重合于爆炸中心、所在平面与水平面垂直，
    /// 并绕竖直 Y 轴按 120° 平分方位；沿三片轮廓总周长等弧长采样。
    /// </summary>
    public sealed class PetalStarContourSampler : IStarContourSampler
    {
        #region Field
        // 首片星形平面的水平径向方位角 15°：默认预览机位下三片竖直星形错开，俯视呈 6 向均匀星芒。
        private const double FirstPetalAngleRadians = Math.PI / 12;
        private const int PetalCount = 3;
        #endregion

        #region 方法
        /// <inheritdoc />
        public IReadOnlyList<Vector3D> Sample(StarContourSettings settings, int sampleCount)
        {
            if (settings is null)
            {
                throw new ArgumentNullException(nameof(settings));
            }
            if (settings.StarPoints < 3)
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "StarPoints 至少为 3。");
            }
            if (!double.IsFinite(settings.OuterRadius) || settings.OuterRadius <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "OuterRadius 必须是大于 0 的有限数。");
            }
            if (!double.IsFinite(settings.InnerRadiusRatio) || settings.InnerRadiusRatio <= 0 || settings.InnerRadiusRatio >= 1)
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "InnerRadiusRatio 必须在 (0, 1) 之间。");
            }
            if (sampleCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sampleCount), "sampleCount 必须大于 0。");
            }

            (double U, double V)[] outline = BuildPetalOutline(settings);
            int outlineCount = outline.Length;
            double[] segmentLengths = new double[outlineCount];
            double petalPerimeter = 0;
            for (int i = 0; i < outlineCount; i++)
            {
                (double u0, double v0) = outline[i];
                (double u1, double v1) = outline[(i + 1) % outlineCount];
                double du = u1 - u0;
                double dv = v1 - v0;
                double length = Math.Sqrt(du * du + dv * dv);
                segmentLengths[i] = length;
                petalPerimeter += length;
            }

            double[] cumulative = new double[outlineCount + 1];
            for (int i = 0; i < outlineCount; i++)
                cumulative[i + 1] = cumulative[i] + segmentLengths[i];

            double totalPerimeter = petalPerimeter * PetalCount;
            double angleStep = 2 * Math.PI / PetalCount;
            Vector3D[] samples = new Vector3D[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                double distance = totalPerimeter * (i + 0.5) / sampleCount;
                int petal = Math.Min(PetalCount - 1, (int)Math.Floor(distance / petalPerimeter));
                double localDistance = distance - petal * petalPerimeter;
                int segment = 0;
                while (segment < outlineCount - 1 && cumulative[segment + 1] < localDistance)
                    segment++;
                double segmentLength = segmentLengths[segment];
                double t = segmentLength > 0 ? (localDistance - cumulative[segment]) / segmentLength : 0;
                (double u0, double v0) = outline[segment];
                (double u1, double v1) = outline[(segment + 1) % outlineCount];
                double u = u0 + (u1 - u0) * t;
                double v = v0 + (v1 - v0) * t;
                double angle = FirstPetalAngleRadians + petal * angleStep;
                samples[i] = new Vector3D(Math.Cos(angle) * u, v, Math.Sin(angle) * u);
            }

            return samples;
        }

        private static (double U, double V)[] BuildPetalOutline(StarContourSettings settings)
        {
            int points = settings.StarPoints;
            double outerRadius = settings.OuterRadius;
            double innerRadius = outerRadius * settings.InnerRadiusRatio;
            double step = 2 * Math.PI / points;
            (double U, double V)[] outline = new (double U, double V)[points * 2];
            for (int k = 0; k < points; k++)
            {
                double outerAngle = Math.PI / 2 + k * step;
                double innerAngle = outerAngle + step / 2;
                outline[k * 2] = (Math.Cos(outerAngle) * outerRadius, Math.Sin(outerAngle) * outerRadius);
                outline[k * 2 + 1] = (Math.Cos(innerAngle) * innerRadius, Math.Sin(innerAngle) * innerRadius);
            }

            return outline;
        }
        #endregion
    }
}
