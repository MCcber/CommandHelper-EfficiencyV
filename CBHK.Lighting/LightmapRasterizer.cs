using System;

namespace CBHK.Lighting
{
    internal static class LightmapRasterizer
    {
        public static LightmapBakeResult Rasterize(LightingScene scene, SurfaceCornerLight[] samples)
        {
            int width = scene.Layout.Width;
            int height = scene.Layout.Height;
            byte[] dayPixels = new byte[width * height * 4];
            byte[] nightPixels = new byte[width * height * 4];
            for (int surfaceIndex = 0; surfaceIndex < scene.Surfaces.Count; surfaceIndex++)
            {
                LightSurface surface = scene.Surfaces[surfaceIndex];
                LightmapPlacement placement = scene.Layout.Placements[surface.Index];
                double[] dayColors = new double[12];
                double[] nightColors = new double[12];
                for (int corner = 0; corner < 4; corner++)
                {
                    SurfaceCornerLight light = samples[surfaceIndex * 4 + corner];
                    dayColors[corner * 3] = light.Day.R;
                    dayColors[corner * 3 + 1] = light.Day.G;
                    dayColors[corner * 3 + 2] = light.Day.B;
                    nightColors[corner * 3] = light.Night.R;
                    nightColors[corner * 3 + 1] = light.Night.G;
                    nightColors[corner * 3 + 2] = light.Night.B;
                }
                int patchWidth = surface.Width;
                int patchHeight = surface.Height;
                byte[] albedo = surface.AlbedoBytes;
                int innerX = placement.InnerX;
                int innerY = placement.InnerY;
                for (int iy = 0; iy < patchHeight; iy++)
                {
                    double b = (iy + 0.5) / patchHeight;
                    double ib = 1.0 - b;
                    for (int ix = 0; ix < patchWidth; ix++)
                    {
                        double a = (ix + 0.5) / patchWidth;
                        double ia = 1.0 - a;
                        double w0 = ia * ib;
                        double w1 = a * ib;
                        double w2 = a * b;
                        double w3 = ia * b;
                        int albedoIndex = (iy * patchWidth + ix) * 3;
                        double ar = albedo[albedoIndex] / 255.0;
                        double ag = albedo[albedoIndex + 1] / 255.0;
                        double ab = albedo[albedoIndex + 2] / 255.0;
                        int offset = ((innerY + iy) * width + innerX + ix) * 4;
                        for (int channel = 0; channel < 3; channel++)
                        {
                            double dayChannel = dayColors[channel] * w0 + dayColors[3 + channel] * w1
                                + dayColors[6 + channel] * w2 + dayColors[9 + channel] * w3;
                            double nightChannel = nightColors[channel] * w0 + nightColors[3 + channel] * w1
                                + nightColors[6 + channel] * w2 + nightColors[9 + channel] * w3;
                            double albedoChannel = channel == 0 ? ar : channel == 1 ? ag : ab;
                            int target = offset + (2 - channel);
                            dayPixels[target] = ToByte(albedoChannel * dayChannel);
                            nightPixels[target] = ToByte(albedoChannel * nightChannel);
                        }
                        dayPixels[offset + 3] = 255;
                        nightPixels[offset + 3] = 255;
                    }
                }
                FillPadding(dayPixels, width, innerX, innerY, patchWidth, patchHeight, scene.Layout.Padding);
                FillPadding(nightPixels, width, innerX, innerY, patchWidth, patchHeight, scene.Layout.Padding);
            }
            return new LightmapBakeResult(new LightmapImage(width, height, dayPixels),
                new LightmapImage(width, height, nightPixels));
        }

        private static void FillPadding(byte[] pixels, int atlasWidth, int innerX, int innerY, int patchWidth,
            int patchHeight, int padding)
        {
            for (int y = -padding; y < patchHeight + padding; y++)
            {
                int sy = Math.Clamp(y, 0, patchHeight - 1);
                for (int x = -padding; x < patchWidth + padding; x++)
                {
                    if (x >= 0 && x < patchWidth && y >= 0 && y < patchHeight)
                    {
                        continue;
                    }
                    int sx = Math.Clamp(x, 0, patchWidth - 1);
                    int source = ((innerY + sy) * atlasWidth + innerX + sx) * 4;
                    int target = ((innerY + y) * atlasWidth + innerX + x) * 4;
                    pixels[target] = pixels[source];
                    pixels[target + 1] = pixels[source + 1];
                    pixels[target + 2] = pixels[source + 2];
                    pixels[target + 3] = pixels[source + 3];
                }
            }
        }

        private static byte ToByte(double value) => (byte)Math.Round(Math.Clamp(value, 0.0, 1.0) * 255.0);
    }
}
