namespace CBHK.Model.Geo
{
    /// <summary>贴图上的一个坐标，单位是像素。`U` 向右，`V` 向下。</summary>
    public readonly record struct GeoUv(double U, double V)
    {
        public static GeoUv Zero => default;
    }
}
