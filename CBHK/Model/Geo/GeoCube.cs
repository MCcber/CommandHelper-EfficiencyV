using System.Collections.Immutable;

namespace CBHK.Model.Geo
{
    /// <summary>
    /// 一个立方体。geo.json 有两种 UV 写法，两种都要能读：
    /// <list type="bullet">
    /// <item>盒式：`uv` 是 `[u, v]`，尺寸由立方体自身尺寸推出来（1.16 起可另给 `uv_size`）。</item>
    /// <item>逐面：`uv` 是面名到 <c>{uv, uv_size}</c> 的映射。</item>
    /// </list>
    /// `origin` 是立方体的最小角，不是中心。
    /// </summary>
    public sealed record GeoCube(
        GeoVector Origin,
        GeoVector Size,
        GeoVector Pivot,
        GeoVector Rotation,
        double Inflate,
        bool Mirror,
        GeoUv BoxUv,
        GeoUvSize BoxUvSize,
        ImmutableArray<GeoFaceUv> FaceUvs)
    {
        public bool UsesPerFaceUv => !FaceUvs.IsDefaultOrEmpty;

        public bool HasRotation => !Rotation.IsZero;

        public bool HasInflate => Inflate != 0;
    }
}
