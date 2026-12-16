namespace CBHK.Model.Geo
{
    /// <summary>
    /// 逐面 UV：一个面在贴图上的位置与大小。
    /// 面名沿用 geo.json 的 `north` / `south` / `east` / `west` / `up` / `down`，原样保留不翻译。
    /// </summary>
    public sealed record GeoFaceUv(string Face, GeoUv Position, GeoUvSize Size);
}
