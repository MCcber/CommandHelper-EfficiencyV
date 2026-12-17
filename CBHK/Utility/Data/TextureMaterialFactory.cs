using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 把像素风贴图做成三维材质：贴图坐标按整张图解释，并把像素块按整数倍放大，
    /// 避开 WPF 3D 固定双线性采样造成的糊边。
    /// </summary>
    public static class TextureMaterialFactory
    {
        #region Field
        /// <summary>交给材质前把像素块先放大到不超过这个边长；再大只是白占显存。</summary>
        private const int MaxSamplingEdge = 512;

        /// <summary>最多放大这么多倍；像素图一般 16~64 像素宽，8 倍足够盖住双线性过渡带。</summary>
        private const int MaxCrispScale = 8;
        #endregion

        #region 方法
        /// <summary>把一张贴图做成单面贴图材质（盔甲、架体、场景草方块与烟花火箭共用）。</summary>
        public static Material Create(BitmapSource image)
        {
            if (image is null)
            {
                throw new ArgumentNullException(nameof(image));
            }
            ImageBrush brush = new(CrispSamplingImage(image))
            {
                Stretch = Stretch.Fill,
                TileMode = TileMode.None,
                // WPF 的默认值 RelativeToBoundingBox 会把整张图缩放到“这块网格的贴图坐标包围盒”里：
                // 每个立方体只用到图集的一小块，结果每块都贴成整张图的缩略版（脸、花纹全错位）。
                // 贴图坐标是图集上的像素比例，必须按绝对值解释，0..1 才对得上整张图。
                ViewportUnits = BrushMappingMode.Absolute,
            };
            brush.Freeze();

            DiffuseMaterial material = new(brush);
            material.Freeze();
            return material;
        }

        /// <summary>
        /// WPF 3D 的贴图采样固定走双线性过滤，<c>RenderOptions.BitmapScalingMode</c> 对三维材质无效：
        /// 64 像素宽的图集放到屏幕上，相邻像素之间被插值成一片糊。
        /// 这里把原图按整块复制放大再交给材质：双线性只在放大的块之间过渡，原图的像素边界就重新清楚了。
        /// </summary>
        private static BitmapSource CrispSamplingImage(BitmapSource image)
        {
            int width = image.PixelWidth;
            int height = image.PixelHeight;
            if (width <= 0 || height <= 0)
            {
                return image;
            }

            int scale = Math.Min(MaxCrispScale, Math.Max(1, MaxSamplingEdge / Math.Max(width, height)));
            if (scale <= 1)
            {
                return image;
            }

            BitmapSource source = image.Format == PixelFormats.Bgra32
                ? image
                : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);

            int stride = width * 4;
            byte[] pixels = new byte[stride * height];
            source.CopyPixels(pixels, stride, 0);

            int scaledStride = width * scale * 4;
            byte[] scaled = new byte[scaledStride * height * scale];
            for (int y = 0; y < height; y++)
            {
                int row = y * stride;
                for (int x = 0; x < width; x++)
                {
                    int offset = row + x * 4;
                    for (int dy = 0; dy < scale; dy++)
                    {
                        int target = (y * scale + dy) * scaledStride + x * scale * 4;
                        for (int dx = 0; dx < scale; dx++)
                        {
                            scaled[target] = pixels[offset];
                            scaled[target + 1] = pixels[offset + 1];
                            scaled[target + 2] = pixels[offset + 2];
                            scaled[target + 3] = pixels[offset + 3];
                            target += 4;
                        }
                    }
                }
            }

            BitmapSource result = BitmapSource.Create(width * scale, height * scale, 96, 96,
                PixelFormats.Bgra32, null, scaled, scaledStride);
            result.Freeze();
            return result;
        }
        #endregion
    }
}
