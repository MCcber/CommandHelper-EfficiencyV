using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;
using CBHK.Utility.Visual.FireworkRocket.Configuration;

namespace CBHK.Utility.Visual.FireworkRocket.Contour
{
    /// <summary>
    /// 经典 8x8 苦力怕脸部的特征轮廓预设：左右眼、鼻子与带两条下伸方齿的嘴巴。
    /// 基准坐标取自 8x8 像素网格并以面中心为原点，再按最远嘴角半径归一化到单位圆（最大半径 = 1）。
    /// </summary>
    public static class CreeperFacePreset
    {
        /// <summary>
        /// 创建一套新的只读默认特征轮廓（每次调用返回独立实例）。
        /// </summary>
        public static IReadOnlyList<CreeperFeatureContour> CreateDefault()
        {
            // 8x8 像素网格：x=(列-4)/4，y=(4-行)/4，像素边坐标落在 [-1, 1]。
            // 眼睛：第 2~3 行、第 1~2 与 5~6 列；鼻子：第 4 行、第 3~4 列；
            // 嘴巴：第 5~6 行第 2~5 列，加第 7 行第 2 与第 5 列两条方齿。
            CreeperFeatureContour[] raw =
            [
                new("LeftEye",
                [
                    new Vector3D(-0.75, 0, 0), new Vector3D(-0.25, 0, 0),
                    new Vector3D(-0.25, 0.5, 0), new Vector3D(-0.75, 0.5, 0),
                ]),
                new("RightEye",
                [
                    new Vector3D(0.25, 0, 0), new Vector3D(0.75, 0, 0),
                    new Vector3D(0.75, 0.5, 0), new Vector3D(0.25, 0.5, 0),
                ]),
                new("Nose",
                [
                    new Vector3D(-0.25, 0, 0), new Vector3D(0.25, 0, 0),
                    new Vector3D(0.25, -0.25, 0), new Vector3D(-0.25, -0.25, 0),
                ]),
                new("Mouth",
                [
                    new Vector3D(-0.5, -0.25, 0), new Vector3D(0.5, -0.25, 0),
                    new Vector3D(0.5, -1, 0), new Vector3D(0.25, -1, 0),
                    new Vector3D(0.25, -0.75, 0), new Vector3D(-0.25, -0.75, 0),
                    new Vector3D(-0.25, -1, 0), new Vector3D(-0.5, -1, 0),
                ]),
            ];

            double maxRadius = 0;
            foreach (CreeperFeatureContour feature in raw)
            {
                foreach (Vector3D vertex in feature.Vertices)
                {
                    maxRadius = Math.Max(maxRadius, Math.Sqrt(vertex.X * vertex.X + vertex.Y * vertex.Y));
                }
            }

            CreeperFeatureContour[] normalized = new CreeperFeatureContour[raw.Length];
            for (int i = 0; i < raw.Length; i++)
            {
                CreeperFeatureContour feature = raw[i];
                Vector3D[] vertices = new Vector3D[feature.Vertices.Count];
                for (int j = 0; j < vertices.Length; j++)
                {
                    Vector3D vertex = feature.Vertices[j];
                    vertices[j] = new Vector3D(vertex.X / maxRadius, vertex.Y / maxRadius, 0);
                }
                normalized[i] = new CreeperFeatureContour(feature.Name, Array.AsReadOnly(vertices));
            }

            return Array.AsReadOnly(normalized);
        }
    }
}
