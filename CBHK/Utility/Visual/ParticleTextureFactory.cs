using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CBHK.Utility.Visual
{
    /// <summary>
    /// 烟花粒子纹理：一枚圆形径向衰减的发光贴图，按颜色缓存笔刷。
    /// 粒子本就没有细节可画，用程序生成的衰减掩码替代 8x8 的外部素材，省掉逐粒子编解码。
    /// </summary>
    public static class ParticleTextureFactory
    {
        private const int MaskSize = 64;
        private static readonly BitmapSource Mask = CreateMask(MaskSize);
        private static readonly Dictionary<Color, ImageBrush> BrushCache = [];
        private static readonly object CacheLock = new();

        /// <summary>
        /// 取指定颜色的粒子笔刷，同一颜色只构造一次
        /// </summary>
        public static ImageBrush GetBrush(Color color)
        {
            lock (CacheLock)
            {
                if (BrushCache.TryGetValue(color, out ImageBrush cachedBrush))
                    return cachedBrush;

                ImageBrush brush = new()
                {
                    ImageSource = Tint(color),
                    Stretch = Stretch.Fill
                };
                brush.Freeze();
                BrushCache[color] = brush;
                return brush;
            }
        }

        /// <summary>
        /// 白色按 alpha 预乘的圆形掩码，半径方向二次衰减
        /// </summary>
        private static BitmapSource CreateMask(int size)
        {
            int stride = size * 4;
            byte[] pixels = new byte[stride * size];
            double center = (size - 1) / 2.0;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    double offsetX = x - center;
                    double offsetY = y - center;
                    double distance = Math.Sqrt(offsetX * offsetX + offsetY * offsetY) / center;
                    double alpha = distance >= 1 ? 0 : (1 - distance) * (1 - distance);
                    byte value = (byte)Math.Round(alpha * 255);
                    int index = y * stride + x * 4;
                    //Pbgra32 预乘：白色乘上 alpha 之后每个通道都等于 alpha 本身
                    pixels[index] = value;
                    pixels[index + 1] = value;
                    pixels[index + 2] = value;
                    pixels[index + 3] = value;
                }
            }
            BitmapSource mask = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            mask.Freeze();
            return mask;
        }

        /// <summary>
        /// 用颜色乘上掩码的 alpha，保住径向衰减的亮度层次
        /// </summary>
        private static BitmapSource Tint(Color color)
        {
            int stride = Mask.PixelWidth * 4;
            byte[] pixels = new byte[stride * Mask.PixelHeight];
            Mask.CopyPixels(pixels, stride, 0);
            for (int index = 0; index < pixels.Length; index += 4)
            {
                double alpha = pixels[index + 3] / 255.0;
                pixels[index] = (byte)Math.Round(color.B * alpha);
                pixels[index + 1] = (byte)Math.Round(color.G * alpha);
                pixels[index + 2] = (byte)Math.Round(color.R * alpha);
            }
            BitmapSource tinted = BitmapSource.Create(Mask.PixelWidth, Mask.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            tinted.Freeze();
            return tinted;
        }
    }
}
