using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CBHK.Utility.Visual
{
    /// <summary>
    /// 烟花粒子纹理：一枚带实心核心的圆形光点贴图，按颜色缓存笔刷。
    /// 粒子本就没有细节可画，用程序生成的光点掩码替代外部素材，省掉逐粒子编解码。
    /// </summary>
    public static class ParticleTextureFactory
    {
        #region Field
        private const int MaskSize = 32;
        private const int CacheLimit = 256;
        private static readonly BitmapSource Mask = CreateMask(MaskSize);
        private static readonly Dictionary<Color, ImageBrush> BrushCache = [];
        private static readonly Dictionary<Color, BitmapSource> TintCache = [];
        private static readonly object CacheLock = new();
        #endregion

        #region 方法
        /// <summary>
        /// 取指定颜色的粒子笔刷，同一颜色只构造一次
        /// </summary>
        public static ImageBrush GetBrush(Color color)
        {
            lock (CacheLock)
            {
                if (BrushCache.TryGetValue(color, out ImageBrush cachedBrush))
                {
                    return cachedBrush;
                }
                if (BrushCache.Count >= CacheLimit)
                {
                    BrushCache.Clear();
                }

                ImageBrush brush = new()
                {
                    ImageSource = GetTintedSource(color),
                    Stretch = Stretch.Fill
                };
                brush.Freeze();
                BrushCache[color] = brush;
                return brush;
            }
        }

        /// <summary>
        /// 取指定颜色的共享染色位图（已冻结），供需要自行调节透明度的粒子笔刷复用
        /// </summary>
        public static BitmapSource GetTintedSource(Color color)
        {
            lock (CacheLock)
            {
                if (TintCache.TryGetValue(color, out BitmapSource cachedSource))
                {
                    return cachedSource;
                }
                if (TintCache.Count >= CacheLimit)
                {
                    TintCache.Clear();
                }

                BitmapSource tinted = Tint(color);
                TintCache[color] = tinted;
                return tinted;
            }
        }

        /// <summary>
        /// 创建未冻结的粒子笔刷，可由调用方逐帧调节 Opacity 来淡出粒子
        /// </summary>
        public static ImageBrush CreateBrush(Color color, double opacity = 1)
        {
            return new ImageBrush
            {
                ImageSource = GetTintedSource(color),
                Stretch = Stretch.Fill,
                Opacity = Math.Clamp(opacity, 0, 1)
            };
        }

        /// <summary>
        /// 白色按 alpha 预乘的圆形掩码，中心实心、边缘短促平滑过渡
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
                    //实心核心 + 短促边缘过渡：小尺寸光点仍有清楚的轮廓，不会整枚都糊成半透明光晕
                    double edge = distance >= 1 ? 0 : Math.Clamp((1 - distance) / 0.3, 0, 1);
                    double alpha = edge * edge * (3 - 2 * edge);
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
        /// 用颜色乘上掩码的 alpha，保住实心核心与边缘过渡的亮度层次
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
        #endregion
    }
}
