using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CBHK.Model.Generator.ArmorStand;

namespace CBHK.Utility.Data
{
    /// <summary>
    /// 纹饰图标的贴图合成：把 <c>Trims\items\&lt;部位&gt;_trim.png</c> 这张灰度遮罩
    /// 按纹饰材质着色，叠到物品本体的图标上。
    /// <para>
    /// 遮罩是灰度 + 透明通道：灰度决定颜色深浅，alpha 决定哪里该画。所以合成只有两步——
    /// 材质色乘灰度、按 alpha 覆盖。纯像素那一半单独拿出去，探针不碰 WPF 也能验；
    /// 另一半只负责解码 PNG 与构造可显示的位图。
    /// </para>
    /// <para>
    /// 这里只做 2D 物品图标（16×16 的 <c>items</c> 遮罩）。视口里给盔甲层贴纹饰是另一条管线：
    /// 用 64×32 的 <c>entityhumanoid*</c> 遮罩，几何来自 <c>Resource\Common\ArmorStandEquipmentRenderer</c>，
    /// 由 <see cref="ArmorRenderer"/> 装配。
    /// </para>
    /// </summary>
    public static class TrimIconComposer
    {
        #region Field
        /// <summary>纹饰材质 → 着色。认不出的材质按铁色处理，至少不会画成一片黑。</summary>
        private static readonly Dictionary<string, Color> MaterialTints = new(StringComparer.OrdinalIgnoreCase)
        {
            ["amethyst"] = Color.FromRgb(0x9A, 0x5C, 0xC6),
            ["copper"] = Color.FromRgb(0xB4, 0x68, 0x4D),
            ["diamond"] = Color.FromRgb(0x6E, 0xEB, 0xD2),
            ["emerald"] = Color.FromRgb(0x11, 0xA0, 0x36),
            ["gold"] = Color.FromRgb(0xDE, 0xB1, 0x2D),
            ["iron"] = Color.FromRgb(0xEC, 0xEC, 0xEC),
            ["lapis"] = Color.FromRgb(0x41, 0x6E, 0x97),
            ["netherite"] = Color.FromRgb(0x62, 0x58, 0x59),
            ["quartz"] = Color.FromRgb(0xE3, 0xD4, 0xC4),
            ["redstone"] = Color.FromRgb(0x97, 0x16, 0x07),
            ["resin"] = Color.FromRgb(0xB0, 0x6C, 0x45),
        };

        private static readonly Color IronTint = Color.FromRgb(0xEC, 0xEC, 0xEC);
        #endregion

        #region 方法
        /// <summary>纹饰材质的颜色。</summary>
        public static Color TintOf(string material)
        {
            if (string.IsNullOrWhiteSpace(material))
            {
                return IronTint;
            }

            string name = StripNamespace(material.Trim());
            return MaterialTints.TryGetValue(name, out Color tint) ? tint : IronTint;
        }

        /// <summary>只有四件盔甲吃纹饰：头、胸、腿、脚。手不算。</summary>
        public static bool SupportsTrim(EquipmentSlot slot) => MaskFileNameOf(slot) is not null;

        /// <summary>槽位 → 遮罩文件名；非盔甲槽位返回 <c>null</c>。</summary>
        public static string MaskFileNameOf(EquipmentSlot slot)
        {
            return slot switch
            {
                EquipmentSlot.Head => "helmet_trim.png",
                EquipmentSlot.Chest => "chestplate_trim.png",
                EquipmentSlot.Legs => "leggings_trim.png",
                EquipmentSlot.Feet => "boots_trim.png",
                _ => null,
            };
        }

        /// <summary>
        /// 纯像素合成：把 <paramref name="maskPixels"/> 按 <paramref name="tint"/> 着色后
        /// 叠到 <paramref name="basePixels"/> 上。两者都是 BGRA32，遮罩按最近邻缩放到基础尺寸。
        /// 基础图标为空（<c>null</c>）时只画遮罩，背景保持透明。
        /// </summary>
        public static byte[] Compose(byte[] basePixels, int width, int height,
            byte[] maskPixels, int maskWidth, int maskHeight, Color tint)
        {
            if (width <= 0 || height <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(width), "图标尺寸必须为正");
            }

            byte[] result = new byte[width * height * 4];
            if (basePixels is not null)
            {
                Array.Copy(basePixels, result, Math.Min(basePixels.Length, result.Length));
            }

            if (maskPixels is null || maskWidth <= 0 || maskHeight <= 0 || maskPixels.Length < maskWidth * maskHeight * 4)
            {
                return result;
            }

            for (int y = 0; y < height; y++)
            {
                int maskY = y * maskHeight / height;
                for (int x = 0; x < width; x++)
                {
                    int maskX = x * maskWidth / width;
                    int maskIndex = (maskY * maskWidth + maskX) * 4;
                    double coverage = maskPixels[maskIndex + 3] / 255.0;
                    if (coverage <= 0)
                    {
                        continue;
                    }

                    // 灰度图 R=G=B，取一个通道就够；再乘材质色得到这一像素的颜色。
                    int gray = maskPixels[maskIndex + 2];
                    byte sourceB = (byte)(tint.B * gray / 255);
                    byte sourceG = (byte)(tint.G * gray / 255);
                    byte sourceR = (byte)(tint.R * gray / 255);

                    BlendOver(result, (y * width + x) * 4, sourceB, sourceG, sourceR, coverage);
                }
            }

            return result;
        }

        /// <summary>
        /// 读两张 PNG 做合成，返回可显示的位图。基础图标缺失时只用遮罩，
        /// 遮罩也缺失时返回 <c>null</c>——界面据此显示占位，而不是画一块空白。
        /// </summary>
        /// <param name="baseIconPath">物品本体图标（ImageSet 里的 16×16 图），可为空。</param>
        /// <param name="maskPath">纹饰遮罩（<c>Trims\items</c> 下那张）。</param>
        /// <param name="tint">材质色。</param>
        /// <param name="scale">放大倍数，最近邻，界面放大显示用。</param>
        public static BitmapSource Render(string baseIconPath, string maskPath, Color tint, int scale = 1)
        {
            if (string.IsNullOrEmpty(maskPath) || !File.Exists(maskPath))
            {
                return null;
            }

            int maskWidth = 0;
            int maskHeight = 0;
            byte[] mask = ReadPixels(maskPath, out maskWidth, out maskHeight);
            if (mask is null)
            {
                return null;
            }

            int width = maskWidth;
            int height = maskHeight;
            byte[] basePixels = null;
            if (!string.IsNullOrEmpty(baseIconPath) && File.Exists(baseIconPath))
            {
                basePixels = ReadPixels(baseIconPath, out width, out height);
                if (basePixels is null)
                {
                    width = maskWidth;
                    height = maskHeight;
                }
            }

            byte[] composed = Compose(basePixels, width, height, mask, maskWidth, maskHeight, tint);
            BitmapSource image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null,
                composed, width * 4);

            if (scale > 1)
            {
                image = new TransformedBitmap(image, new ScaleTransform(scale, scale));
            }

            image.Freeze();
            return image;
        }

        private static byte[] ReadPixels(string path, out int width, out int height)
        {
            width = 0;
            height = 0;

            try
            {
                using FileStream stream = File.OpenRead(path);
                BitmapDecoder decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad);
                BitmapSource frame = decoder.Frames[0];
                BitmapSource source = frame.Format == PixelFormats.Bgra32
                    ? frame
                    : new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);

                width = source.PixelWidth;
                height = source.PixelHeight;
                if (width <= 0 || height <= 0)
                {
                    return null;
                }

                int stride = width * 4;
                byte[] pixels = new byte[stride * height];
                source.CopyPixels(pixels, stride, 0);
                return pixels;
            }
            catch (Exception)
            {
                // 图坏掉不该让界面崩：返回 null，上层显示占位。
                return null;
            }
        }

        private static void BlendOver(byte[] pixels, int index, byte sourceB, byte sourceG, byte sourceR,
            double coverage)
        {
            double destinationAlpha = pixels[index + 3] / 255.0;
            double outAlpha = coverage + destinationAlpha * (1 - coverage);
            if (outAlpha <= 0)
            {
                pixels[index] = 0;
                pixels[index + 1] = 0;
                pixels[index + 2] = 0;
                pixels[index + 3] = 0;
                return;
            }

            pixels[index] = Mix(sourceB, pixels[index], coverage, destinationAlpha, outAlpha);
            pixels[index + 1] = Mix(sourceG, pixels[index + 1], coverage, destinationAlpha, outAlpha);
            pixels[index + 2] = Mix(sourceR, pixels[index + 2], coverage, destinationAlpha, outAlpha);
            pixels[index + 3] = (byte)Math.Round(outAlpha * 255);
        }

        private static byte Mix(byte source, byte destination, double sourceAlpha, double destinationAlpha,
            double outAlpha)
        {
            double value = (source * sourceAlpha + destination * destinationAlpha * (1 - sourceAlpha)) / outAlpha;
            return value >= 255 ? (byte)255 : (byte)Math.Round(value);
        }

        private static string StripNamespace(string id)
        {
            return MinecraftId.StripNamespace(id);
        }
        #endregion
    }
}
