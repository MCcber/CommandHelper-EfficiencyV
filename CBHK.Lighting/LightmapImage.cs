namespace CBHK.Lighting
{
    /// <summary>BGRA32 像素（偏移 0=B、1=G、2=R、3=A）。每次烘焙返回新数组。</summary>
    public sealed class LightmapImage
    {
        internal LightmapImage(int width, int height, byte[] pixels)
        {
            Width = width;
            Height = height;
            Pixels = pixels;
        }

        public int Width { get; }

        public int Height { get; }

        public byte[] Pixels { get; }
    }

    public sealed class LightmapBakeResult
    {
        internal LightmapBakeResult(LightmapImage day, LightmapImage night)
        {
            Day = day;
            Night = night;
        }

        public LightmapImage Day { get; }

        public LightmapImage Night { get; }
    }
}
