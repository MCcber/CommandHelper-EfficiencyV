using System.Collections.Immutable;

namespace CBHK.Model.Geo
{
    /// <summary>
    /// 模型源里的一个节点。骨头是模型的，部位是盔甲架的，两者由映射表关联。
    /// `Parent` 为空表示根骨骼。
    /// <para>
    /// `Inflate` 与 `Hidden` 是 geo.json 的"骨骼级"写法：盔甲层用同一份骨架派生出一串变体，
    /// 靠逐骨骼放大（inflate）与外层显示（hat）区分头盔、胸甲、护腿；被 `reset` 掉的骨骼标成
    /// <see cref="Hidden"/>，折网格时直接跳过。两者默认 0 / false，普通模型完全不受影响。
    /// </para>
    /// </summary>
    public sealed record GeoBone(
        string Name,
        string Parent,
        GeoVector Pivot,
        GeoVector Rotation,
        ImmutableArray<GeoCube> Cubes,
        double Inflate = 0,
        bool Hidden = false)
    {
        public bool IsRoot => string.IsNullOrEmpty(Parent);

        public bool HasCubes => !Cubes.IsDefaultOrEmpty;

        public bool HasInflate => Inflate != 0;
    }
}
