namespace CBHK.Model.Geo
{
    /// <summary>贴图上的一块尺寸，单位是像素。</summary>
    public readonly record struct GeoUvSize(double Width, double Height)
    {
        public bool IsEmpty => Width <= 0 || Height <= 0;
    }
}
