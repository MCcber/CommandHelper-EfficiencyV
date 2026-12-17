using System.Collections.Immutable;
using Newtonsoft.Json.Linq;

namespace CBHK.Model.Geo
{
    /// <summary>
    /// 一份解析完的模型源。
    /// <para>
    /// <see cref="Source"/> 是原始 JSON：认不出的字段一律原样留在这里，不丢、不报错。
    /// 消费方只取骨骼、立方体与 UV，其余由解析报告点名。
    /// </para>
    /// </summary>
    public sealed record GeoModel(
        string FormatVersion,
        string Identifier,
        int TextureWidth,
        int TextureHeight,
        ImmutableArray<GeoBone> Bones,
        GeoParseReport Report,
        JObject Source)
    {
        public bool HasTextureSize => TextureWidth > 0 && TextureHeight > 0;

        public bool HasBones => !Bones.IsDefaultOrEmpty;

        /// <summary>按名字找骨骼，区分大小写——归一化是"部位 → 骨骼"映射表的事，不是解析器的事。</summary>
        public GeoBone FindBone(string name)
        {
            if (Bones.IsDefaultOrEmpty || string.IsNullOrEmpty(name))
            {
                return null;
            }

            foreach (GeoBone bone in Bones)
            {
                if (string.Equals(bone.Name, name, System.StringComparison.Ordinal))
                {
                    return bone;
                }
            }
            return null;
        }
    }
}
