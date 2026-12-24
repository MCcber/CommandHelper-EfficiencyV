using System;

namespace CBHK.Lighting
{
    /// <summary>与渲染框架无关的三维点，使用双精度以保持烘焙结果与原实现一致。</summary>
    public readonly record struct LightPoint(double X, double Y, double Z)
    {
        public static LightPoint operator +(LightPoint point, LightVector vector)
            => new(point.X + vector.X, point.Y + vector.Y, point.Z + vector.Z);

        public static LightVector operator -(LightPoint left, LightPoint right)
            => new(left.X - right.X, left.Y - right.Y, left.Z - right.Z);
    }

    /// <summary>与渲染框架无关的三维向量。</summary>
    public readonly record struct LightVector(double X, double Y, double Z)
    {
        public double LengthSquared => X * X + Y * Y + Z * Z;

        public double Length => Math.Sqrt(LengthSquared);

        public static LightVector operator *(LightVector vector, double scale)
            => new(vector.X * scale, vector.Y * scale, vector.Z * scale);

        public static LightVector operator -(LightVector vector)
            => new(-vector.X, -vector.Y, -vector.Z);

        public static LightVector Cross(LightVector left, LightVector right)
            => new(
                left.Y * right.Z - left.Z * right.Y,
                left.Z * right.X - left.X * right.Z,
                left.X * right.Y - left.Y * right.X);

        public LightVector Normalize()
        {
            double length = Length;
            return length > 0 ? new LightVector(X / length, Y / length, Z / length) : this;
        }
    }

    /// <summary>参与体素占据计算的轴对齐实体盒。</summary>
    public readonly record struct SolidBox(LightPoint Min, LightPoint Max);
}
