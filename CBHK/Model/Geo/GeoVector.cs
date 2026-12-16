namespace CBHK.Model.Geo
{
    /// <summary>模型源里的点或向量，单位是像素（1 像素 = 1/16 格），Y 轴朝上，脚底为 0。</summary>
    public readonly record struct GeoVector(double X, double Y, double Z)
    {
        public static GeoVector Zero => default;

        public bool IsZero => X == 0 && Y == 0 && Z == 0;
    }
}
