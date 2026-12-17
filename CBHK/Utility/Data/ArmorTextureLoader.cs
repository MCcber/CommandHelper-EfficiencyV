using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 读盔甲图集。<c>textures/models/armor/*.png</c> 之外，这套资源里皮革与部分新材质只有 TGA，
    /// 而 WPF 的 PNG 解码器不认 TGA——直接跳过会表现为"皮革盔甲是灰的"，所以这里自己解一份。
    /// <para>
    /// 只支持 TGA 的两种真彩色写法（未压缩 type 2、RLE type 10，24/32 位）。调色板与灰度的 TGA
    /// 这套资源里没有，遇到就返回 <c>null</c>，由上层退回纯色材质。
    /// </para>
    /// </summary>
    public static class ArmorTextureLoader
    {
        /// <summary>按"不带扩展名的路径"读一张图；转发给共享的 <see cref="ArmorTextureLibrary"/>（有上限、可清空）。</summary>
        public static BitmapSource TryLoad(string pathWithoutExtension)
        {
            return ArmorTextureLibrary.Shared.TryLoad(pathWithoutExtension);
        }

        /// <summary>
        /// 把图集 RGB 逐通道乘上材质色（四舍五入到最近整数），alpha 原样保留。
        /// 皮革图集是灰度漫反射图，乘上染色色才是游戏里的颜色；输入输出都是 BGRA32。
        /// </summary>
        public static BitmapSource Tint(BitmapSource source, Color color)
        {
            if (source is null)
            {
                return null;
            }
            BitmapSource input = source.Format == PixelFormats.Bgra32
                ? source
                : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

            int width = input.PixelWidth;
            int height = input.PixelHeight;
            int stride = width * 4;
            byte[] pixels = new byte[stride * height];
            input.CopyPixels(pixels, stride, 0);

            for (int offset = 0; offset < pixels.Length; offset += 4)
            {
                pixels[offset] = (byte)((pixels[offset] * color.B + 127) / 255);
                pixels[offset + 1] = (byte)((pixels[offset + 1] * color.G + 127) / 255);
                pixels[offset + 2] = (byte)((pixels[offset + 2] * color.R + 127) / 255);
            }

            BitmapSource result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            result.Freeze();
            return result;
        }

        /// <summary>
        /// 把 alpha 归成 0 与 255 两档：非零纹素算实体并抬到 255，为 0 的保持透明。
        /// 皮革图集的缝线与搭扣纹素 alpha 只有 1（RGB 是实打实的棕色）：不抬到 255，WPF 的 alpha 混合
        /// 会把它们画成看不见，按 128 裁切也会把这些纹素切掉，盔甲上就少了几条。
        /// alpha 本来就是 0/255 的图集原样返回。
        /// </summary>
        public static BitmapSource NormalizeAlpha(BitmapSource source)
        {
            if (source is null)
            {
                return null;
            }
            BitmapSource input = source.Format == PixelFormats.Bgra32
                ? source
                : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

            int width = input.PixelWidth;
            int height = input.PixelHeight;
            int stride = width * 4;
            byte[] pixels = new byte[stride * height];
            input.CopyPixels(pixels, stride, 0);

            bool changed = false;
            for (int offset = 3; offset < pixels.Length; offset += 4)
            {
                byte alpha = pixels[offset];
                if (alpha == 0 || alpha == 255)
                {
                    continue;
                }
                pixels[offset] = 255;
                changed = true;
            }
            if (!changed)
            {
                return source;
            }

            BitmapSource result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            result.Freeze();
            return result;
        }

        /// <summary>解 24/32 位真彩色 TGA（含 RLE）。输出统一成自上而下的 BGRA32。</summary>
        public static bool TryDecodeTga(byte[] data, out byte[] pixels, out int width, out int height)
        {
            pixels = null;
            width = 0;
            height = 0;
            if (data is null || data.Length < 18)
            {
                return false;
            }

            int colorMapType = data[1];
            int imageType = data[2];
            int bytesPerPixel = data[16] / 8;
            width = data[12] | (data[13] << 8);
            height = data[14] | (data[15] << 8);
            bool topDown = (data[17] & 0x20) != 0;

            if (colorMapType != 0 || (imageType != 2 && imageType != 10))
            {
                return false;
            }
            if (bytesPerPixel is not (3 or 4) || width <= 0 || height <= 0)
            {
                return false;
            }

            int offset = 18 + data[0];
            int pixelCount = width * height;
            byte[] source = new byte[pixelCount * bytesPerPixel];

            if (imageType == 2)
            {
                if (data.Length < offset + source.Length)
                {
                    return false;
                }
                Array.Copy(data, offset, source, 0, source.Length);
            }
            else
            {
                int written = 0;
                while (written < pixelCount)
                {
                    if (offset >= data.Length)
                    {
                        return false;
                    }

                    int packet = data[offset++];
                    int count = (packet & 0x7F) + 1;
                    if (written + count > pixelCount)
                    {
                        return false;
                    }

                    if ((packet & 0x80) != 0)
                    {
                        if (offset + bytesPerPixel > data.Length)
                        {
                            return false;
                        }
                        for (int index = 0; index < count; index++)
                        {
                            Array.Copy(data, offset, source, written * bytesPerPixel, bytesPerPixel);
                            written++;
                        }
                        offset += bytesPerPixel;
                    }
                    else
                    {
                        int bytes = count * bytesPerPixel;
                        if (offset + bytes > data.Length)
                        {
                            return false;
                        }
                        Array.Copy(data, offset, source, written * bytesPerPixel, bytes);
                        offset += bytes;
                        written += count;
                    }
                }
            }

            pixels = new byte[pixelCount * 4];
            for (int y = 0; y < height; y++)
            {
                int sourceRow = topDown ? y : height - 1 - y;
                for (int x = 0; x < width; x++)
                {
                    int from = (sourceRow * width + x) * bytesPerPixel;
                    int to = (y * width + x) * 4;
                    pixels[to] = source[from];
                    pixels[to + 1] = source[from + 1];
                    pixels[to + 2] = source[from + 2];
                    pixels[to + 3] = bytesPerPixel == 4 ? source[from + 3] : (byte)255;
                }
            }

            return true;
        }
    }
}
