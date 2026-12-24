using System;
using System.Collections.Generic;

namespace CBHK.Lighting
{
    internal readonly record struct LinearColor(double R, double G, double B);

    internal readonly record struct SurfaceCornerLight(LinearColor Day, LinearColor Night);

    internal static class SmoothLightSampler
    {
        public static SurfaceCornerLight[] Sample(VoxelGrid grid, IReadOnlyList<LightChannel> channels,
            IReadOnlyList<LightSurface> surfaces, byte[][] fields)
        {
            SurfaceCornerLight[] result = new SurfaceCornerLight[surfaces.Count * 4];
            double[] sums = new double[channels.Count];
            for (int surfaceIndex = 0; surfaceIndex < surfaces.Count; surfaceIndex++)
            {
                LightSurface surface = surfaces[surfaceIndex];
                for (int corner = 0; corner < 4; corner++)
                {
                    result[surfaceIndex * 4 + corner] = SampleCorner(grid, channels, surface, corner, fields, sums);
                }
            }
            return result;
        }

        private static SurfaceCornerLight SampleCorner(VoxelGrid grid, IReadOnlyList<LightChannel> channels,
            LightSurface surface, int corner, byte[][] fields, double[] sums)
        {
            if (surface.Emissive)
            {
                return new SurfaceCornerLight(
                    new LinearColor(LightingProfile.Day.EmissiveScale, LightingProfile.Day.EmissiveScale,
                        LightingProfile.Day.EmissiveScale),
                    new LinearColor(LightingProfile.Night.EmissiveScale, LightingProfile.Night.EmissiveScale,
                        LightingProfile.Night.EmissiveScale));
            }
            LightPoint point = surface.Corner(corner);
            LightVector normal = surface.Normal;
            LightPoint sample = point + normal * 0.5;
            int baseX = (int)Math.Floor(sample.X) - grid.MinX;
            int baseY = (int)Math.Floor(sample.Y) - grid.MinY;
            int baseZ = (int)Math.Floor(sample.Z) - grid.MinZ;
            LightVector e1 = AxisDirection(surface.P1 - surface.P0);
            LightVector e2 = AxisDirection(surface.P3 - surface.P0);
            int s1 = corner is 0 or 3 ? 1 : -1;
            int s2 = corner is 0 or 1 ? 1 : -1;
            int e1x = s1 * (int)Math.Round(e1.X);
            int e1y = s1 * (int)Math.Round(e1.Y);
            int e1z = s1 * (int)Math.Round(e1.Z);
            int e2x = s2 * (int)Math.Round(e2.X);
            int e2y = s2 * (int)Math.Round(e2.Y);
            int e2z = s2 * (int)Math.Round(e2.Z);
            Array.Clear(sums, 0, sums.Length);
            int count = 0;
            for (int a = 0; a < 2; a++)
            {
                for (int b = 0; b < 2; b++)
                {
                    int cx = baseX + a * e1x + b * e2x;
                    int cy = baseY + a * e1y + b * e2y;
                    int cz = baseZ + a * e1z + b * e2z;
                    if (cx < 0 || cy < 0 || cz < 0 || cx >= grid.Nx || cy >= grid.Ny || cz >= grid.Nz)
                    {
                        continue;
                    }
                    int index = grid.Index(cx, cy, cz);
                    if (grid.Opaque[index])
                    {
                        continue;
                    }
                    count++;
                    for (int channel = 0; channel < channels.Count; channel++)
                    {
                        sums[channel] += fields[channel][index];
                    }
                }
            }
            double lightR = 0;
            double lightG = 0;
            double lightB = 0;
            if (count > 0)
            {
                double denominator = count * (double)LightingRules.MaxPropagationLevel;
                for (int channel = 0; channel < channels.Count; channel++)
                {
                    double weight = sums[channel] / denominator;
                    if (weight <= 0)
                    {
                        continue;
                    }
                    LightColor color = channels[channel].Color;
                    lightR += color.R / 255.0 * weight;
                    lightG += color.G / 255.0 * weight;
                    lightB += color.B / 255.0 * weight;
                }
            }
            bool o1 = IsOpaque(grid, baseX + e1x, baseY + e1y, baseZ + e1z);
            bool o2 = IsOpaque(grid, baseX + e2x, baseY + e2y, baseZ + e2z);
            bool oc = IsOpaque(grid, baseX + e1x + e2x, baseY + e1y + e2y, baseZ + e1z + e2z);
            double ao = o1 && o2 ? 0.4 : 1.0 - 0.2 * ((o1 ? 1 : 0) + (o2 ? 1 : 0) + (oc ? 1 : 0));
            return new SurfaceCornerLight(
                Response(LightingProfile.Day, normal, lightR, lightG, lightB, ao),
                Response(LightingProfile.Night, normal, lightR, lightG, lightB, ao));
        }

        private static LinearColor Response(LightingProfile profile, LightVector normal, double lightR,
            double lightG, double lightB, double ao)
        {
            double baseValue = profile.BaseFor(normal);
            return new LinearColor(
                (baseValue * profile.TintR + lightR * profile.ArtificialLightGain) * ao,
                (baseValue * profile.TintG + lightG * profile.ArtificialLightGain) * ao,
                (baseValue * profile.TintB + lightB * profile.ArtificialLightGain) * ao);
        }

        private static bool IsOpaque(VoxelGrid grid, int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0 || x >= grid.Nx || y >= grid.Ny || z >= grid.Nz)
            {
                return true;
            }
            return grid.Opaque[grid.Index(x, y, z)];
        }

        private static LightVector AxisDirection(LightVector vector)
        {
            double ax = Math.Abs(vector.X);
            double ay = Math.Abs(vector.Y);
            double az = Math.Abs(vector.Z);
            if (ax >= ay && ax >= az)
            {
                return new LightVector(Math.Sign(vector.X), 0, 0);
            }
            if (ay >= az)
            {
                return new LightVector(0, Math.Sign(vector.Y), 0);
            }
            return new LightVector(0, 0, Math.Sign(vector.Z));
        }
    }
}
