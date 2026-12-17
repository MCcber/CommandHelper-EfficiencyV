using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Utility.Data;

namespace CBHK.Model.Preview
{
    /// <summary>一个部位落在哪个骨骼上。<see cref="Mesh"/> 为空表示这个部位这次没有几何可用。</summary>
    public sealed record PartBinding(ArmorStandPart Part, GeoBoneMesh Mesh, bool IsExact)
    {
        public bool HasBone => Mesh is not null;

        public string BoneName => Mesh is null ? "" : Mesh.Name;

        public System.Windows.Media.Media3D.Point3D Pivot
            => Mesh is null ? default : Mesh.Pivot;
    }

    /// <summary>
    /// "部位 → 骨骼"的映射。盔甲架的部位名是固定的六个，模型源的骨骼名是别人写的，
    /// 所以这里必须容错：先按归一化名字匹配，匹配不上再按声明顺序顶替，并把顶替的事说出来。
    /// <para>
    /// 名字归一化只做三件事：转小写、去掉下划线/连字符/空格、去掉点号。
    /// 不猜语义（不会把 "chest" 猜成 body 之外的第三只手），认不出就是认不出，交给顺序顶替。
    /// </para>
    /// </summary>
    public sealed record ArmorStandPartBinding(ImmutableArray<PartBinding> Parts, ImmutableArray<string> Notes)
    {
        #region Field
        /// <summary>六个部位，顺序就是 <see cref="ArmorStandPart"/> 的声明顺序，顶替也按它走。</summary>
        private static readonly ArmorStandPart[] PartOrder =
        [
            ArmorStandPart.Head,
            ArmorStandPart.Body,
            ArmorStandPart.LeftArm,
            ArmorStandPart.RightArm,
            ArmorStandPart.LeftLeg,
            ArmorStandPart.RightLeg,
        ];

        /// <summary>每个部位可接受的骨骼名，写的是归一化之后的形态（小写、无下划线）。</summary>
        private static readonly (ArmorStandPart Part, string[] Names)[] AcceptedNames =
        [
            (ArmorStandPart.Head, ["head", "skull", "helmet"]),
            (ArmorStandPart.Body, ["body", "torso", "chest"]),
            (ArmorStandPart.LeftArm, ["leftarm", "armleft", "larm"]),
            (ArmorStandPart.RightArm, ["rightarm", "armright", "rarm"]),
            (ArmorStandPart.LeftLeg, ["leftleg", "legleft", "lleg"]),
            (ArmorStandPart.RightLeg, ["rightleg", "legright", "rleg"]),
        ];
        #endregion

        #region Property
        public static ArmorStandPartBinding Empty { get; } = new(ImmutableArray<PartBinding>.Empty, ImmutableArray<string>.Empty);

        public PartBinding this[ArmorStandPart part]
        {
            get
            {
                if (!Parts.IsDefaultOrEmpty)
                {
                    foreach (PartBinding binding in Parts)
                    {
                        if (binding.Part == part)
                        {
                            return binding;
                        }
                    }
                }
                return new PartBinding(part, null, false);
            }
        }

        /// <summary>六个部位全都拿到了骨骼，才算这份模型能摆满。</summary>
        public bool IsComplete
        {
            get
            {
                if (Parts.IsDefaultOrEmpty || Parts.Length != PartOrder.Length)
                {
                    return false;
                }

                foreach (PartBinding binding in Parts)
                {
                    if (!binding.HasBone)
                    {
                        return false;
                    }
                }
                return true;
            }
        }
        #endregion

        #region 方法
        public static ArmorStandPartBinding Bind(GeoMeshSet meshes)
        {
            if (meshes is null)
            {
                throw new ArgumentNullException(nameof(meshes));
            }

            List<string> notes = [];
            List<GeoBoneMesh> remaining = meshes.Bones.IsDefaultOrEmpty ? [] : [.. meshes.Bones];
            Dictionary<ArmorStandPart, GeoBoneMesh> matched = [];
            HashSet<ArmorStandPart> exact = [];

            foreach ((ArmorStandPart part, string[] names) in AcceptedNames)
            {
                GeoBoneMesh found = null;
                foreach (string name in names)
                {
                    found = FindNormalized(remaining, name);
                    if (found is not null)
                    {
                        break;
                    }
                }

                if (found is null)
                {
                    continue;
                }

                matched[part] = found;
                exact.Add(part);
                remaining.Remove(found);
            }

            foreach (ArmorStandPart part in PartOrder)
            {
                if (matched.ContainsKey(part) || remaining.Count == 0)
                {
                    continue;
                }

                GeoBoneMesh substitute = remaining[0];
                remaining.RemoveAt(0);
                matched[part] = substitute;
                notes.Add("部位「" + Label(part) + "」在模型里找不到同名骨骼，按声明顺序改用「" + substitute.Name + "」");
            }

            List<PartBinding> parts = [];
            foreach (ArmorStandPart part in PartOrder)
            {
                GeoBoneMesh mesh = matched.TryGetValue(part, out GeoBoneMesh bound) ? bound : null;
                if (mesh is null)
                {
                    notes.Add("部位「" + Label(part) + "」没有可用骨骼，这个部位不会显示");
                }
                parts.Add(new PartBinding(part, mesh, exact.Contains(part)));
            }

            foreach (GeoBoneMesh left in remaining)
            {
                // 没有几何的空骨骼（锚点）画不出也动不了，不值得让用户看到一条提示。
                if (!left.HasGeometry)
                {
                    continue;
                }
                // 名字是部位别名的剩骨（如 hat）是给盔甲挂载用的锚点，不画也不摆，同样不提示。
                if (ArmorPartMap.PartOf(left.Name) is not null)
                {
                    continue;
                }
                // 底盘本来就固定不动，不是"没绑上部位"，不用提示。
                if (Normalize(left.Name) == "baseplate")
                {
                    continue;
                }
                notes.Add("骨骼「" + left.Name + "」没有对应部位，摆姿时不会动");
            }

            return new ArmorStandPartBinding([.. parts], [.. notes]);
        }

        private static GeoBoneMesh FindNormalized(List<GeoBoneMesh> bones, string normalizedName)
        {
            foreach (GeoBoneMesh bone in bones)
            {
                if (Normalize(bone.Name) == normalizedName)
                {
                    return bone;
                }
            }
            return null;
        }

        /// <summary>转小写、去掉下划线/连字符/空格/点号。只此三步，不猜语义。</summary>
        public static string Normalize(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "";
            }

            Span<char> buffer = stackalloc char[name.Length];
            int length = 0;
            foreach (char character in name)
            {
                if (character is '_' or '-' or ' ' or '.')
                {
                    continue;
                }
                buffer[length++] = char.ToLowerInvariant(character);
            }
            return new string(buffer[..length]);
        }

        /// <summary>提示里用中文，用户看的是提示不是枚举名。</summary>
        private static string Label(ArmorStandPart part)
        {
            return part switch
            {
                ArmorStandPart.Head => "头",
                ArmorStandPart.Body => "身",
                ArmorStandPart.LeftArm => "左臂",
                ArmorStandPart.RightArm => "右臂",
                ArmorStandPart.LeftLeg => "左腿",
                _ => "右腿",
            };
        }
        #endregion
    }
}
