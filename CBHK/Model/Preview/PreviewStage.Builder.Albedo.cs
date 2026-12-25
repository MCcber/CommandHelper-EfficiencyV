using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CBHK.Utility.Data;

namespace CBHK.Model.Preview
{
    public sealed partial class PreviewStage
    {
        private sealed partial class Builder
        {
            private PixelBuffer GetPixels(string texture)
            {
                if (pixelBuffers.TryGetValue(texture, out PixelBuffer cached))
                {
                    return cached;
                }
                BitmapSource bitmap = LoadSource(texture);
                PixelBuffer buffer = null;
                if (bitmap is not null)
                {
                    BitmapSource bgra = bitmap.Format == PixelFormats.Bgra32 || bitmap.Format == PixelFormats.Pbgra32
                        ? bitmap
                        : new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
                    int w = bgra.PixelWidth;
                    int h = bgra.PixelHeight;
                    byte[] data = new byte[w * h * 4];
                    bgra.CopyPixels(data, w * 4, 0);
                    buffer = new PixelBuffer(data, w, h);
                }
                pixelBuffers[texture] = buffer;
                return buffer;
            }

            /// <summary>原始分辨率贴图（不放大）：图集反照率采样与 sprite alpha 裁剪用它，省掉逐张 512 放大拷贝。</summary>
            private BitmapSource LoadSource(string texture)
            {
                if (rawBitmaps.TryGetValue(texture, out BitmapSource cached))
                {
                    return cached;
                }
                BitmapSource source = ArmorTextureLoader.TryLoad(Path.Combine(textureDirectory, texture));
                rawBitmaps[texture] = source;
                if (source is not null)
                {
                    textures.Add(texture);
                }
                else
                {
                    missing.Add(texture);
                }
                return source;
            }

            /// <summary>把一张面的反照率（源贴图像素或纯色）按纹素采成 R,G,B 字节：平铺按 1 取模、整图 clamp、裁剪映射到裁剪子区间。</summary>
            private byte[] FillAlbedo(StageSurface surface)
            {
                StagePaint paint = surface.Paint;
                int patchWidth = surface.Width;
                int patchHeight = surface.Height;
                byte[] albedo = new byte[patchWidth * patchHeight * 3];
                PixelBuffer buffer = paint.Mode == StagePaintMode.Solid ? null : GetPixels(paint.Texture);
                for (int iy = 0; iy < patchHeight; iy++)
                {
                    double b = (iy + 0.5) / patchHeight;
                    for (int ix = 0; ix < patchWidth; ix++)
                    {
                        double a = (ix + 0.5) / patchWidth;
                        int target = (iy * patchWidth + ix) * 3;
                        if (buffer is null)
                        {
                            albedo[target] = paint.Color.R;
                            albedo[target + 1] = paint.Color.G;
                            albedo[target + 2] = paint.Color.B;
                            continue;
                        }
                        Point uv = BilinearCoord(surface.T0, surface.T1, surface.T2, surface.T3, a, b);
                        double u = uv.X;
                        double v = uv.Y;
                        double su;
                        double sv;
                        switch (paint.Mode)
                        {
                            case StagePaintMode.Texture:
                                su = u - Math.Floor(u);
                                sv = v - Math.Floor(v);
                                break;
                            case StagePaintMode.Face:
                                su = Math.Clamp(u, 0.0, 1.0);
                                sv = Math.Clamp(v, 0.0, 1.0);
                                break;
                            case StagePaintMode.Crop:
                                su = paint.U0 + (paint.U1 - paint.U0) * Math.Clamp(u, 0.0, 1.0);
                                sv = paint.V0 + (paint.V1 - paint.V0) * Math.Clamp(v, 0.0, 1.0);
                                break;
                            default:
                                su = 0;
                                sv = 0;
                                break;
                        }
                        int px = Math.Clamp((int)(su * buffer.Width), 0, buffer.Width - 1);
                        int py = Math.Clamp((int)(sv * buffer.Height), 0, buffer.Height - 1);
                        int source = (py * buffer.Width + px) * 4;
                        albedo[target] = buffer.Pixels[source + 2];
                        albedo[target + 1] = buffer.Pixels[source + 1];
                        albedo[target + 2] = buffer.Pixels[source];
                    }
                }
                return albedo;
            }
        }
    }
}
