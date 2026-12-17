using System;
using System.Collections.Immutable;
using System.Windows.Media.Media3D;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 一个骨骼折出来的网格。坐标已在模型空间（单位是方块），轴心也已换算成方块。
    /// <para>
    /// 网格是按绑定姿态折好的静态几何：摆姿的旋转不烤进顶点，而是给这份网格套一个绕 <see cref="Pivot"/> 的变换。
    /// 这样同一份模型可以被多个状态共用，撤销栈换状态时也不需要重建几何。
    /// </para>
    /// </summary>
    public sealed record GeoBoneMesh(string Name, Point3D Pivot, MeshGeometry3D Geometry)
    {
        public bool HasGeometry => Geometry is not null && !Geometry.Bounds.IsEmpty;

        public Rect3D Bounds => Geometry is null ? Rect3D.Empty : Geometry.Bounds;

        /// <summary>
        /// 变成可以直接挂进 <c>HelixViewport3D.Children</c> 的节点：一个 <see cref="GeometryModel3D"/> 包住整块骨骼，
        /// 正反面共用同一份材质（模型被切开看内壁时不会漏成黑面）。
        /// 变换由调用方给——摆姿是运行期的事，网格本身冻结不动。
        /// </summary>
        public ModelVisual3D CreateVisual(Material material, Transform3D transform = null)
        {
            GeometryModel3D model = new(Geometry, material)
            {
                BackMaterial = material,
            };

            ModelVisual3D visual = new()
            {
                Content = model,
            };
            if (transform is not null)
            {
                visual.Transform = transform;
            }
            return visual;
        }
    }

    /// <summary>
    /// 一份模型源折出来的全部网格，顺序与文件里的骨骼声明顺序一致。
    /// 它只认几何与 UV，不认盔甲架：部位与骨骼的对应关系是 <see cref="CBHK.Model.Preview.ArmorStandPartBinding"/> 的事。
    /// </summary>
    public sealed record GeoMeshSet(
        int TextureWidth,
        int TextureHeight,
        ImmutableArray<GeoBoneMesh> Bones,
        ImmutableArray<string> Diagnostics)
    {
        #region Property
        public static GeoMeshSet Empty { get; } = new(0, 0, ImmutableArray<GeoBoneMesh>.Empty, ImmutableArray<string>.Empty);

        public bool HasTextureSize => TextureWidth > 0 && TextureHeight > 0;

        /// <summary>整份模型的包围盒，用来给相机取景。</summary>
        public Rect3D Bounds
        {
            get
            {
                if (Bones.IsDefaultOrEmpty)
                {
                    return Rect3D.Empty;
                }

                double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
                double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
                bool any = false;

                foreach (GeoBoneMesh bone in Bones)
                {
                    Rect3D bounds = bone.Bounds;
                    if (bounds.IsEmpty)
                    {
                        continue;
                    }

                    any = true;
                    minX = Math.Min(minX, bounds.X);
                    minY = Math.Min(minY, bounds.Y);
                    minZ = Math.Min(minZ, bounds.Z);
                    maxX = Math.Max(maxX, bounds.X + bounds.SizeX);
                    maxY = Math.Max(maxY, bounds.Y + bounds.SizeY);
                    maxZ = Math.Max(maxZ, bounds.Z + bounds.SizeZ);
                }

                return any ? new Rect3D(minX, minY, minZ, maxX - minX, maxY - minY, maxZ - minZ) : Rect3D.Empty;
            }
        }
        #endregion

        /// <summary>按名字找骨骼，区分大小写——归一化是映射表的事，这里不替它做。</summary>
        public GeoBoneMesh Find(string name)
        {
            if (Bones.IsDefaultOrEmpty || string.IsNullOrEmpty(name))
            {
                return null;
            }

            foreach (GeoBoneMesh bone in Bones)
            {
                if (string.Equals(bone.Name, name, StringComparison.Ordinal))
                {
                    return bone;
                }
            }
            return null;
        }
    }
}
