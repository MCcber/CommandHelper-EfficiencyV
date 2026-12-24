using System;

namespace CBHK.Lighting
{
    /// <summary>
    /// 一个进入运行时图集的受光面：四个角点、法线、是否自发光、像素尺寸与已采好的 RGB 反照率。
    /// 由 <see cref="LightingSceneBuilder"/> 创建并持有一份反照率拷贝，烘焙时不再访问贴图。
    /// </summary>
    public sealed class LightSurface
    {
        internal LightSurface(int index, LightPoint p0, LightPoint p1, LightPoint p2, LightPoint p3,
            LightVector normal, bool emissive, int width, int height, byte[] albedo)
        {
            Index = index;
            P0 = p0;
            P1 = p1;
            P2 = p2;
            P3 = p3;
            Normal = normal;
            Emissive = emissive;
            Width = width;
            Height = height;
            this.albedo = albedo;
        }

        public int Index { get; }

        public LightPoint P0 { get; }

        public LightPoint P1 { get; }

        public LightPoint P2 { get; }

        public LightPoint P3 { get; }

        public LightVector Normal { get; }

        public bool Emissive { get; }

        public int Width { get; }

        public int Height { get; }

        private readonly byte[] albedo;

        /// <summary>RGB 每纹素 3 字节，内部数组不在构建后改动。</summary>
        public ReadOnlyMemory<byte> Albedo => albedo;

        internal byte[] AlbedoBytes => albedo;

        internal LightPoint Corner(int corner) => corner switch
        {
            0 => P0,
            1 => P1,
            2 => P2,
            _ => P3,
        };
    }
}
