using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;

namespace CBHK.Utility.Visual.FireworkRocket.Configuration
{
    /// <summary>
    /// 苦力怕面部的一个特征轮廓（如左眼、右眼、鼻子或嘴巴），由按顺序排列的归一化多边形顶点组成。
    /// </summary>
    public sealed record CreeperFeatureContour
    {
        /// <param name="name">特征名称。</param>
        /// <param name="vertices">特征轮廓顶点，默认位于 XY 平面并以爆炸中心为原点。</param>
        public CreeperFeatureContour(string name, IReadOnlyList<Vector3D> vertices)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Vertices = vertices ?? throw new ArgumentNullException(nameof(vertices));
        }

        /// <summary>特征名称。</summary>
        public string Name { get; init; }

        /// <summary>按顺序排列的特征轮廓顶点（闭合时首尾自动相连）。</summary>
        public IReadOnlyList<Vector3D> Vertices { get; init; }
    }
}
