using System;
using System.Collections.Generic;

namespace CBHK.Lighting
{
    internal readonly record struct LightEmitterCell(int Channel, int X, int Y, int Z);

    internal sealed class VoxelGrid
    {
        private VoxelGrid(int minX, int minY, int minZ, int nx, int ny, int nz, bool[] opaque,
            IReadOnlyList<LightEmitterCell> emitters)
        {
            MinX = minX;
            MinY = minY;
            MinZ = minZ;
            Nx = nx;
            Ny = ny;
            Nz = nz;
            Opaque = opaque;
            Emitters = emitters;
        }

        public int MinX { get; }

        public int MinY { get; }

        public int MinZ { get; }

        public int Nx { get; }

        public int Ny { get; }

        public int Nz { get; }

        public bool[] Opaque { get; }

        public IReadOnlyList<LightEmitterCell> Emitters { get; }

        public int Index(int x, int y, int z) => (z * Ny + y) * Nx + x;

        public static VoxelGrid Build(LightPoint boundMin, LightPoint boundMax, IReadOnlyList<SolidBox> solids,
            IReadOnlyList<(int Channel, LightPoint Position)> emitters, int channelCount)
        {
            int minX = (int)Math.Floor(boundMin.X) - 1;
            int minY = (int)Math.Floor(boundMin.Y) - 1;
            int minZ = (int)Math.Floor(boundMin.Z) - 1;
            int maxX = (int)Math.Ceiling(boundMax.X) + 1;
            int maxY = (int)Math.Ceiling(boundMax.Y) + 1;
            int maxZ = (int)Math.Ceiling(boundMax.Z) + 1;
            int nx = Math.Max(1, maxX - minX);
            int ny = Math.Max(1, maxY - minY);
            int nz = Math.Max(1, maxZ - minZ);
            float[] occupancy = new float[nx * ny * nz];
            foreach (SolidBox box in solids)
            {
                int x0 = Math.Clamp((int)Math.Floor(box.Min.X), minX, maxX);
                int x1 = Math.Clamp((int)Math.Ceiling(box.Max.X), minX, maxX);
                int y0 = Math.Clamp((int)Math.Floor(box.Min.Y), minY, maxY);
                int y1 = Math.Clamp((int)Math.Ceiling(box.Max.Y), minY, maxY);
                int z0 = Math.Clamp((int)Math.Floor(box.Min.Z), minZ, maxZ);
                int z1 = Math.Clamp((int)Math.Ceiling(box.Max.Z), minZ, maxZ);
                for (int iz = z0; iz < z1; iz++)
                {
                    double oz = Math.Min(box.Max.Z, iz + 1) - Math.Max(box.Min.Z, iz);
                    if (oz <= 0)
                    {
                        continue;
                    }
                    for (int iy = y0; iy < y1; iy++)
                    {
                        double oy = Math.Min(box.Max.Y, iy + 1) - Math.Max(box.Min.Y, iy);
                        if (oy <= 0)
                        {
                            continue;
                        }
                        for (int ix = x0; ix < x1; ix++)
                        {
                            double ox = Math.Min(box.Max.X, ix + 1) - Math.Max(box.Min.X, ix);
                            if (ox <= 0)
                            {
                                continue;
                            }
                            occupancy[((iz - minZ) * ny + (iy - minY)) * nx + (ix - minX)] += (float)(ox * oy * oz);
                        }
                    }
                }
            }
            bool[] opaque = new bool[occupancy.Length];
            for (int index = 0; index < opaque.Length; index++)
            {
                opaque[index] = occupancy[index] >= 0.5f;
            }
            List<LightEmitterCell> cells = new(emitters.Count);
            foreach ((int channel, LightPoint position) in emitters)
            {
                if (channel < 0 || channel >= channelCount)
                {
                    throw new ArgumentOutOfRangeException(nameof(emitters), "发光体引用了未定义的灯种通道。");
                }
                int ix = Math.Clamp((int)Math.Floor(position.X) - minX, 0, nx - 1);
                int iy = Math.Clamp((int)Math.Floor(position.Y) - minY, 0, ny - 1);
                int iz = Math.Clamp((int)Math.Floor(position.Z) - minZ, 0, nz - 1);
                cells.Add(new LightEmitterCell(channel, ix, iy, iz));
            }
            return new VoxelGrid(minX, minY, minZ, nx, ny, nz, opaque, cells);
        }
    }
}
