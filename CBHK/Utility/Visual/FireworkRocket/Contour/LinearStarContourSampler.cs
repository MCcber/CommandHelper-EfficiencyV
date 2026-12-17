using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;

namespace CBHK.Utility.Visual.FireworkRocket.Contour
{
    /// <summary>
    /// 线性星形轮廓采样器：交替生成外顶点与内凹顶点组成闭合多边形，
    /// 再在相邻顶点之间按总周长做弧长均匀的线性插值采样。
    /// </summary>
    public sealed class LinearStarContourSampler : IStarContourSampler
    {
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
                throw new ArgumentOutOfRangeException(nameof(settings), "OuterRadius 必须为大于 0 的有限值。");
            }
            if (!double.IsFinite(settings.InnerRadiusRatio) || settings.InnerRadiusRatio <= 0 || settings.InnerRadiusRatio >= 1)
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "InnerRadiusRatio 必须在 (0, 1) 之间。");
            }
            if (sampleCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sampleCount), "sampleCount 必须大于 0。");
            }

            Vector3D[] vertices = BuildVertices(settings);
            double[] cumulative = new double[vertices.Length + 1];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3D start = vertices[i];
                Vector3D end = vertices[(i + 1) % vertices.Length];
                cumulative[i + 1] = cumulative[i] + (end - start).Length;
            }

            double perimeter = cumulative[vertices.Length];
            Vector3D[] samples = new Vector3D[sampleCount];
            int segment = 0;
            for (int i = 0; i < sampleCount; i++)
            {
                double distance = perimeter * i / sampleCount;
                while (segment < vertices.Length - 1 && cumulative[segment + 1] < distance)
                {
                    segment++;
                }

                double segmentStart = cumulative[segment];
                double segmentLength = cumulative[segment + 1] - segmentStart;
                double t = segmentLength > 0 ? (distance - segmentStart) / segmentLength : 0;
                Vector3D a = vertices[segment];
                Vector3D b = vertices[(segment + 1) % vertices.Length];
                samples[i] = a + (b - a) * t;
            }

            return samples;
        }

        private static Vector3D[] BuildVertices(StarContourSettings settings)
        {
            Vector3D[] vertices = new Vector3D[settings.StarPoints * 2];
            double innerRadius = settings.OuterRadius * settings.InnerRadiusRatio;
            double step = 2 * Math.PI / settings.StarPoints;
            for (int k = 0; k < settings.StarPoints; k++)
            {
                double outerAngle = -Math.PI / 2 + k * step;
                double innerAngle = outerAngle + step / 2;
                vertices[k * 2] = new Vector3D(
                    Math.Cos(outerAngle) * settings.OuterRadius,
                    Math.Sin(outerAngle) * settings.OuterRadius,
                    0);
                vertices[k * 2 + 1] = new Vector3D(
                    Math.Cos(innerAngle) * innerRadius,
                    Math.Sin(innerAngle) * innerRadius,
                    0);
            }

            return vertices;
        }
    }
}
