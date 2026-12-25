using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HelixToolkit.Maths;
using HelixToolkit.SharpDX;
using Color = System.Windows.Media.Color;
using HelixToolkit.SharpDX.Shaders;
using HelixToolkit.Wpf.SharpDX;
using SharpDX.DXGI;
using WpfMaterial = System.Windows.Media.Media3D.Material;
using WpfMesh = System.Windows.Media.Media3D.MeshGeometry3D;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 把现有的 WPF 网格与贴图转成 HelixToolkit.Wpf.SharpDX 的渲染对象。
    /// 所有纹理统一使用最近邻采样（<see cref="DefaultSamplers.PointSamplerWrap"/>），像素画不再被双线性糊化。
    /// </summary>
    public static class SharpDxPreviewFactory
    {
        public static HelixToolkit.Maths.Color4 ToColor4(Color color)
        {
            return new HelixToolkit.Maths.Color4(color.R / 255f, color.G / 255f, color.B / 255f, color.A / 255f);
        }

        /// <summary>WPF 网格 → SharpDX 网格（位置、UV、索引与已有的法线一起复制，并更新包围盒）。</summary>
        public static HelixToolkit.SharpDX.MeshGeometry3D ToSharpDx(WpfMesh source)
        {
            HelixToolkit.SharpDX.MeshGeometry3D mesh = new()
            {
                Positions = new HelixToolkit.Vector3Collection(),
                TextureCoordinates = new HelixToolkit.Vector2Collection(),
                TriangleIndices = new HelixToolkit.IntCollection(),
                Normals = new HelixToolkit.Vector3Collection(),
            };
            if (source is null)
            {
                return mesh;
            }
            int count = source.Positions.Count;
            for (int i = 0; i < count; i++)
            {
                System.Windows.Media.Media3D.Point3D p = source.Positions[i];
                mesh.Positions.Add(new System.Numerics.Vector3((float)p.X, (float)p.Y, (float)p.Z));
            }
            int uvCount = source.TextureCoordinates.Count;
            for (int i = 0; i < uvCount; i++)
            {
                System.Windows.Point uv = source.TextureCoordinates[i];
                mesh.TextureCoordinates.Add(new System.Numerics.Vector2((float)uv.X, (float)uv.Y));
            }
            int indexCount = source.TriangleIndices.Count;
            for (int i = 0; i < indexCount; i++)
            {
                mesh.TriangleIndices.Add(source.TriangleIndices[i]);
            }
            int normalCount = source.Normals.Count;
            for (int i = 0; i < normalCount; i++)
            {
                System.Windows.Media.Media3D.Vector3D n = source.Normals[i];
                mesh.Normals.Add(new System.Numerics.Vector3((float)n.X, (float)n.Y, (float)n.Z));
            }
            mesh.UpdateBounds();
            return mesh;
        }

        /// <summary>BitmapSource → BGRA8 字节数组（不预乘，保留 alpha 供需要时使用）。</summary>
        public static byte[] ToBgra32Bytes(BitmapSource image, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (image is null)
            {
                return Array.Empty<byte>();
            }
            BitmapSource source = image.Format == PixelFormats.Bgra32
                ? image
                : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            width = source.PixelWidth;
            height = source.PixelHeight;
            byte[] pixels = new byte[width * height * 4];
            source.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }

        public static TextureModel ToTexture(byte[] bgra, int width, int height)
        {
            return new TextureModel(bgra, Format.B8G8R8A8_UNorm, width, height);
        }

        public static TextureModel ToTexture(BitmapSource image)
        {
            byte[] pixels = ToBgra32Bytes(image, out int width, out int height);
            return ToTexture(pixels, width, height);
        }

        /// <summary>无光照漫反射材质（图集、精灵、场地等已含光照的纹理）：纯白底色 + 最近邻采样。</summary>
        public static HelixToolkit.Wpf.SharpDX.DiffuseMaterial CreateUnlitMaterial(TextureModel texture)
        {
            return CreateUnlitMaterial(texture, new Color4(1, 1, 1, 1));
        }

        public static HelixToolkit.Wpf.SharpDX.DiffuseMaterial CreateUnlitMaterial(TextureModel texture, Color4 diffuse)
        {
            HelixToolkit.Wpf.SharpDX.DiffuseMaterial material = new();
            material.DiffuseColor = diffuse;
            material.DiffuseMap = texture;
            material.DiffuseMapSampler = DefaultSamplers.PointSamplerWrap;
            material.EnableUnLit = true;
            material.Freeze();
            return material;
        }

        public static HelixToolkit.Wpf.SharpDX.DiffuseMaterial CreateUnlitMaterial(TextureModel texture, Color color)
        {
            return CreateUnlitMaterial(texture, ToColor4(color));
        }

        public static HelixToolkit.Wpf.SharpDX.DiffuseMaterial CreateUnlitSolidMaterial(Color color)
        {
            return CreateUnlitSolidMaterial(ToColor4(color));
        }

        public static HelixToolkit.Wpf.SharpDX.DiffuseMaterial CreateUnlitSolidMaterial(Color4 diffuse)
        {
            HelixToolkit.Wpf.SharpDX.DiffuseMaterial material = new();
            material.DiffuseColor = diffuse;
            material.EnableUnLit = true;
            material.Freeze();
            return material;
        }

        public static HelixToolkit.Wpf.SharpDX.Material CreateUnlitMaterial(BitmapSource image)
        {
            return CreateUnlitMaterial(ToTexture(image));
        }

        /// <summary>
        /// 受光照的盔甲/盔甲架贴图材质：Phong，保留纹理原始像素，最近邻采样。
        /// <para>
        /// 约束：AmbientColor 必须为黑。HelixToolkit 3.1.2 的 BlinnPhong 着色器把环境光直接加到最终颜色上
        /// （vLightAmbient * vMaterialAmbient，不乘漫反射贴图），非黑的环境光会给盔甲架/盔甲叠出一层与贴图无关的灰雾。
        /// 环境底光由 <see cref="CBHK.Model.Preview.ModelLighting"/> 的六向平行灯承担。
        /// </para>
        /// </summary>
        public static HelixToolkit.Wpf.SharpDX.PhongMaterial CreateLitMaterial(TextureModel texture)
        {
            HelixToolkit.Wpf.SharpDX.PhongMaterial material = new();
            material.AmbientColor = new Color4(0, 0, 0, 1);
            material.DiffuseColor = new Color4(1, 1, 1, 1);
            material.SpecularColor = new Color4(0, 0, 0, 0);
            material.EmissiveColor = new Color4(0, 0, 0, 0);
            material.DiffuseMap = texture;
            material.DiffuseMapSampler = DefaultSamplers.PointSamplerWrap;
            material.Freeze();
            return material;
        }

        public static HelixToolkit.Wpf.SharpDX.PhongMaterial CreateLitMaterial(BitmapSource image)
        {
            return CreateLitMaterial(ToTexture(image));
        }

        /// <summary>纯色受光材质（没有贴图时的兜底）；AmbientColor 同样必须为黑，理由见 <see cref="CreateLitMaterial(TextureModel)"/>。</summary>
        public static HelixToolkit.Wpf.SharpDX.PhongMaterial CreateSolidLitMaterial(Color color)
        {
            HelixToolkit.Wpf.SharpDX.PhongMaterial material = new();
            Color4 c = ToColor4(color);
            material.AmbientColor = new Color4(0, 0, 0, 1);
            material.DiffuseColor = c;
            material.SpecularColor = new Color4(0, 0, 0, 0);
            material.EmissiveColor = new Color4(0, 0, 0, 0);
            material.Freeze();
            return material;
        }

        public static HelixToolkit.Wpf.SharpDX.MeshGeometryModel3D CreateMeshModel(HelixToolkit.SharpDX.Geometry3D geometry, HelixToolkit.Wpf.SharpDX.Material material)
        {
            HelixToolkit.Wpf.SharpDX.MeshGeometryModel3D model = new();
            model.Geometry = geometry;
            model.Material = material;
            model.CullMode = SharpDX.Direct3D11.CullMode.None;
            return model;
        }
    }
}
