using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using CBHK.Interface.Visual.FireworkRocket;
using CBHK.Utility.Visual.FireworkRocket.Configuration;

namespace CBHK.Utility.Visual.FireworkRocket.Contour
{
    /// <summary>
    /// 线性苦力怕轮廓采样器：把每个特征当作独立闭合多边形，按周长比例分配采样点，
    /// 再沿各边按弧长做线性插值；特征之间不会连线，避免五官之间出现多余线条。
    /// </summary>
    public sealed class LinearCreeperContourSampler : ICreeperContourSampler
    {
        /// <inheritdoc />
        public IReadOnlyList<Vector3D> Sample(CreeperContourSettings settings, int sampleCount)
        {
            if (settings is null)
            {
                throw new ArgumentNullException(nameof(settings));
            }
            if (sampleCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sampleCount), "sampleCount 必须大于 0。");
            }
            IReadOnlyList<CreeperFeatureContour> features = settings.Features
                ?? throw new ArgumentNullException(nameof(settings), "Features 不能为空。");
            if (features.Count == 0)
            {
                throw new ArgumentException("Features 不能为空。", nameof(settings));
            }
            if (sampleCount < features.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(sampleCount), "sampleCount 不能小于特征数量，否则无法覆盖全部特征。");
            }
            double scale = settings.Scale;
            if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(settings), "Scale 必须为大于 0 的有限数。");
            }

            Vector3D[][] polygons = new Vector3D[features.Count][];
            double[] perimeters = new double[features.Count];
            double totalPerimeter = 0;
            for (int i = 0; i < features.Count; i++)
            {
                CreeperFeatureContour feature = features[i]
                    ?? throw new ArgumentException("Features 中不能包含 null 特征。", nameof(settings));
                IReadOnlyList<Vector3D> source = feature.Vertices
                    ?? throw new ArgumentException($"特征 {feature.Name} 的 Vertices 不能为空。", nameof(settings));
                if (source.Count < 3)
                {
                    throw new ArgumentException($"特征 {feature.Name} 至少需要 3 个顶点。", nameof(settings));
                }

                Vector3D[] polygon = new Vector3D[source.Count];
                for (int j = 0; j < polygon.Length; j++)
                {
                    Vector3D point = source[j];
                    if (double.IsNaN(point.X) || double.IsInfinity(point.X)
                        || double.IsNaN(point.Y) || double.IsInfinity(point.Y)
                        || double.IsNaN(point.Z) || double.IsInfinity(point.Z))
                    {
                        throw new ArgumentException($"特征 {feature.Name} 的顶点必须是有限坐标。", nameof(settings));
                    }
                    if (Math.Abs(point.Z) > 1e-12)
                    {
                        throw new ArgumentException($"特征 {feature.Name} 的顶点必须位于 XY 平面（Z=0）。", nameof(settings));
                    }
                    polygon[j] = new Vector3D(point.X * scale, point.Y * scale, 0);
                }

                double perimeter = 0;
                for (int j = 0; j < polygon.Length; j++)
                {
                    perimeter += (polygon[(j + 1) % polygon.Length] - polygon[j]).Length;
                }
                if (double.IsNaN(perimeter) || double.IsInfinity(perimeter) || perimeter <= 1e-12)
                {
                    throw new ArgumentException($"特征 {feature.Name} 的周长必须大于 0。", nameof(settings));
                }

                polygons[i] = polygon;
                perimeters[i] = perimeter;
                totalPerimeter += perimeter;
            }

            int[] counts = Allocate(sampleCount, perimeters, totalPerimeter);
            List<Vector3D> samples = new(sampleCount);
            for (int i = 0; i < polygons.Length; i++)
            {
                Vector3D[] polygon = polygons[i];
                double perimeter = perimeters[i];
                int count = counts[i];
                for (int k = 0; k < count; k++)
                {
                    samples.Add(PointAtArc(polygon, perimeter * k / count));
                }
            }
            return samples;
        }

        private static int[] Allocate(int sampleCount, double[] perimeters, double totalPerimeter)
        {
            int count = perimeters.Length;
            int[] result = new int[count];
            double[] exact = new double[count];
            int remaining = sampleCount - count;
            int assigned = 0;
            for (int i = 0; i < count; i++)
            {
                // 先保证每个特征至少有 1 个采样点，剩余点再按周长比例分配。
                result[i] = 1;
                exact[i] = remaining * perimeters[i] / totalPerimeter;
                int extra = (int)Math.Floor(exact[i]);
                result[i] += extra;
                assigned += extra;
            }

            int leftover = remaining - assigned;
            bool[] used = new bool[count];
            for (int step = 0; step < leftover; step++)
            {
                int bestIndex = -1;
                double bestFraction = -1;
                for (int i = 0; i < count; i++)
                {
                    if (used[i])
                    {
                        continue;
                    }
                    double fraction = exact[i] - Math.Floor(exact[i]);
                    if (fraction > bestFraction)
                    {
                        bestFraction = fraction;
                        bestIndex = i;
                    }
                }
                if (bestIndex < 0)
                {
                    break;
                }
                result[bestIndex]++;
                used[bestIndex] = true;
            }
            return result;
        }

        private static Vector3D PointAtArc(Vector3D[] polygon, double distance)
        {
            double remaining = distance;
            for (int i = 0; i < polygon.Length; i++)
            {
                Vector3D start = polygon[i];
                Vector3D edge = polygon[(i + 1) % polygon.Length] - start;
                double edgeLength = edge.Length;
                if (edgeLength <= 1e-15)
                {
                    continue;
                }
                if (remaining <= edgeLength)
                {
                    return start + edge * (remaining / edgeLength);
                }
                remaining -= edgeLength;
            }
            return polygon[0];
        }
    }
}
