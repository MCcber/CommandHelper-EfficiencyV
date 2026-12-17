using System;
using System.Threading.Tasks;

namespace CBHK.Model.Preview
{
    /// <summary>
    /// 离线烘焙图集的运行时合光器：日/夜基底 + 火把/灯笼/蜡烛/篝火四张光照层。
    /// 各层都是 Cycles 按 sRGB 编码保存的 8 位图，合成时先解码到线性光，按权重相加后再编码回 sRGB；
    /// 因此滑块只改变光照权重，不会重复叠加材质底色。
    /// </summary>
    public static class StageBakeComposer
{
        #region Field
        private const int EncodeLevels = 65536;
        private static readonly float[] SrgbToLinear = CreateDecodeTable();
        private static readonly byte[] LinearToSrgb = CreateEncodeTable();
        #endregion

        #region 方法
        /// <summary>按加权和在 Bgr32 像素上合成；五个输入长度必须相同且为 4 的倍数，返回新的 Bgr32 像素。</summary>
        public static byte[] Compose(byte[] basePixels, byte[] torchPixels, byte[] lanternPixels, byte[] candlePixels, byte[] fireplacePixels,
            double torchGain, double lanternGain, double candleGain, double fireplaceGain)
        {
            if (basePixels is null)
            {
                throw new ArgumentNullException(nameof(basePixels));
            }
            if (torchPixels is null)
            {
                throw new ArgumentNullException(nameof(torchPixels));
            }
            if (lanternPixels is null)
            {
                throw new ArgumentNullException(nameof(lanternPixels));
            }
            if (candlePixels is null)
            {
                throw new ArgumentNullException(nameof(candlePixels));
            }
            if (fireplacePixels is null)
            {
                throw new ArgumentNullException(nameof(fireplacePixels));
            }
            int length = basePixels.Length;
            if (length % 4 != 0 || torchPixels.Length != length || lanternPixels.Length != length || candlePixels.Length != length
                || fireplacePixels.Length != length)
            {
                throw new ArgumentException("图集缓冲区必须长度相同且为 4 的倍数。");
            }
            float torch = (float)SanitizeGain(torchGain);
            float lantern = (float)SanitizeGain(lanternGain);
            float candle = (float)SanitizeGain(candleGain);
            float fireplace = (float)SanitizeGain(fireplaceGain);
            byte[] result = new byte[length];
            int pixels = length / 4;
            Parallel.For(0, pixels, pixel =>
            {
                int i = pixel * 4;
                for (int channel = 0; channel < 3; channel++)
                {
                    float value = SrgbToLinear[basePixels[i + channel]]
                        + torch * SrgbToLinear[torchPixels[i + channel]]
                        + lantern * SrgbToLinear[lanternPixels[i + channel]]
                        + candle * SrgbToLinear[candlePixels[i + channel]]
                        + fireplace * SrgbToLinear[fireplacePixels[i + channel]];
                    int level = (int)(value * (EncodeLevels - 1) + 0.5f);
                    result[i + channel] = LinearToSrgb[Math.Clamp(level, 0, EncodeLevels - 1)];
                }
                result[i + 3] = 255;
            });
            return result;
        }

        /// <summary>一次遍历同时合成日/夜两张图，四张光照层只解码一次；日间增益由调用方预乘日照系数。</summary>
        public static (byte[] Day, byte[] Night) ComposeDayNight(
            byte[] dayBasePixels, byte[] nightBasePixels,
            byte[] torchPixels, byte[] lanternPixels, byte[] candlePixels, byte[] fireplacePixels,
            double dayTorchGain, double dayLanternGain, double dayCandleGain, double dayFireplaceGain,
            double nightTorchGain, double nightLanternGain, double nightCandleGain, double nightFireplaceGain)
        {
            if (dayBasePixels is null)
            {
                throw new ArgumentNullException(nameof(dayBasePixels));
            }
            if (nightBasePixels is null)
            {
                throw new ArgumentNullException(nameof(nightBasePixels));
            }
            if (torchPixels is null)
            {
                throw new ArgumentNullException(nameof(torchPixels));
            }
            if (lanternPixels is null)
            {
                throw new ArgumentNullException(nameof(lanternPixels));
            }
            if (candlePixels is null)
            {
                throw new ArgumentNullException(nameof(candlePixels));
            }
            if (fireplacePixels is null)
            {
                throw new ArgumentNullException(nameof(fireplacePixels));
            }
            int length = dayBasePixels.Length;
            if (length % 4 != 0 || nightBasePixels.Length != length || torchPixels.Length != length || lanternPixels.Length != length
                || candlePixels.Length != length || fireplacePixels.Length != length)
            {
                throw new ArgumentException("图集缓冲区必须长度相同且为 4 的倍数。");
            }
            float dayTorch = (float)SanitizeGain(dayTorchGain);
            float dayLantern = (float)SanitizeGain(dayLanternGain);
            float dayCandle = (float)SanitizeGain(dayCandleGain);
            float dayFireplace = (float)SanitizeGain(dayFireplaceGain);
            float nightTorch = (float)SanitizeGain(nightTorchGain);
            float nightLantern = (float)SanitizeGain(nightLanternGain);
            float nightCandle = (float)SanitizeGain(nightCandleGain);
            float nightFireplace = (float)SanitizeGain(nightFireplaceGain);
            byte[] day = new byte[length];
            byte[] night = new byte[length];
            int pixels = length / 4;
            Parallel.For(0, pixels, pixel =>
            {
                int i = pixel * 4;
                for (int channel = 0; channel < 3; channel++)
                {
                    float torch = SrgbToLinear[torchPixels[i + channel]];
                    float lantern = SrgbToLinear[lanternPixels[i + channel]];
                    float candle = SrgbToLinear[candlePixels[i + channel]];
                    float fireplace = SrgbToLinear[fireplacePixels[i + channel]];
                    float dayValue = SrgbToLinear[dayBasePixels[i + channel]]
                        + dayTorch * torch + dayLantern * lantern + dayCandle * candle + dayFireplace * fireplace;
                    int dayLevel = (int)(dayValue * (EncodeLevels - 1) + 0.5f);
                    day[i + channel] = LinearToSrgb[Math.Clamp(dayLevel, 0, EncodeLevels - 1)];
                    float nightValue = SrgbToLinear[nightBasePixels[i + channel]]
                        + nightTorch * torch + nightLantern * lantern + nightCandle * candle + nightFireplace * fireplace;
                    int nightLevel = (int)(nightValue * (EncodeLevels - 1) + 0.5f);
                    night[i + channel] = LinearToSrgb[Math.Clamp(nightLevel, 0, EncodeLevels - 1)];
                }
                day[i + 3] = 255;
                night[i + 3] = 255;
            });
            return (day, night);
        }

        private static double SanitizeGain(double gain)
            => double.IsNaN(gain) || double.IsInfinity(gain) ? 0.0 : Math.Clamp(gain, 0.0, 8.0);

        private static float[] CreateDecodeTable()
        {
            float[] table = new float[256];
            for (int i = 0; i < 256; i++)
            {
                float s = i / 255f;
                table[i] = s <= 0.04045f ? s / 12.92f : MathF.Pow((s + 0.055f) / 1.055f, 2.4f);
            }
            return table;
        }

        private static byte[] CreateEncodeTable()
        {
            byte[] table = new byte[EncodeLevels];
            for (int i = 0; i < EncodeLevels; i++)
            {
                float linear = i / (float)(EncodeLevels - 1);
                float s = linear <= 0.0031308f ? linear * 12.92f : 1.055f * MathF.Pow(linear, 1f / 2.4f) - 0.055f;
                table[i] = (byte)Math.Clamp((int)MathF.Round(s * 255f), 0, 255);
            }
            return table;
        }
        #endregion
    }
}
