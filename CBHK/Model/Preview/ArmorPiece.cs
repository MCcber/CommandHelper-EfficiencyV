using System.Windows.Media;
using System.Windows.Media.Media3D;
using CBHK.Model.Generator.ArmorStand;
using CBHK.Model.Preview;
using CBHK.Utility.Data;

namespace CBHK.Model.Preview
{
    /// <summary>
    /// 一块要挂到某个部位上的盔甲网格：网格已经折好，材质已经选好（贴图或纯色）。
    /// <para>
    /// 它与 <see cref="GeoBoneMesh"/> 的区别只在归属：骨骼是模型的，部位是盔甲架的。
    /// 挂载时这块网格会成为部位节点的子节点，于是摆姿的旋转变换自动传到盔甲上，不需要第二套变换。
    /// </para>
    /// </summary>
    public sealed record ArmorPiece(ArmorStandPart Part, string BoneName, MeshGeometry3D Geometry, Material Material)
    {
        /// <summary>
        /// 只画正面：与 Minecraft 一样做背面剔除。镂空处能看进盔甲里面，但看到的是后面的架体/别的盔甲，
        /// 而不是盔甲自己的内壁（双面材质会在缺口后面多出一层内壁，挡掉本该看见的东西）。
        /// </summary>
        public ModelVisual3D CreateVisual()
        {
            GeometryModel3D model = new(Geometry, Material);
            return new ModelVisual3D { Content = model };
        }
    }

    /// <summary>盔甲几何里的骨骼名 → 盔甲架部位。认不出的骨骼不渲染。</summary>
    public static class ArmorPartMap
    {
        public static ArmorStandPart? PartOf(string boneName)
        {
            return ArmorStandPartBinding.Normalize(boneName) switch
            {
                "head" or "hat" => ArmorStandPart.Head,
                "body" or "waist" => ArmorStandPart.Body,
                "rightarm" => ArmorStandPart.RightArm,
                "leftarm" => ArmorStandPart.LeftArm,
                "rightleg" => ArmorStandPart.RightLeg,
                "leftleg" => ArmorStandPart.LeftLeg,
                _ => null,
            };
        }
    }
}
