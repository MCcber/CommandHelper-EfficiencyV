using System;
using System.Collections.Generic;

namespace CBHK.Lighting
{
    internal static class LightFieldSolver
    {
        public static byte[][] Solve(VoxelGrid grid, IReadOnlyList<LightChannel> channels, LightLevels levels)
        {
            byte[][] fields = new byte[channels.Count][];
            int cellCount = grid.Nx * grid.Ny * grid.Nz;
            for (int channel = 0; channel < channels.Count; channel++)
            {
                fields[channel] = SolveChannel(grid, channel, levels.EffectiveLevel(channel, channels[channel].MaxLevel), cellCount);
            }
            return fields;
        }

        private static byte[] SolveChannel(VoxelGrid grid, int channel, int level, int cellCount)
        {
            byte[] field = new byte[cellCount];
            if (level <= 0)
            {
                return field;
            }
            Queue<int> queue = new();
            foreach (LightEmitterCell source in grid.Emitters)
            {
                if (source.Channel != channel)
                {
                    continue;
                }
                int index = grid.Index(source.X, source.Y, source.Z);
                if (field[index] >= level)
                {
                    continue;
                }
                field[index] = (byte)level;
                queue.Enqueue(index);
            }
            int plane = grid.Nx * grid.Ny;
            while (queue.Count > 0)
            {
                int index = queue.Dequeue();
                int current = field[index];
                if (current <= 1)
                {
                    continue;
                }
                int next = current - 1;
                int z = index / plane;
                int rest = index - z * plane;
                int y = rest / grid.Nx;
                int x = rest - y * grid.Nx;
                if (x > 0)
                {
                    Relax(grid, field, queue, index - 1, next);
                }
                if (x + 1 < grid.Nx)
                {
                    Relax(grid, field, queue, index + 1, next);
                }
                if (y > 0)
                {
                    Relax(grid, field, queue, index - grid.Nx, next);
                }
                if (y + 1 < grid.Ny)
                {
                    Relax(grid, field, queue, index + grid.Nx, next);
                }
                if (z > 0)
                {
                    Relax(grid, field, queue, index - plane, next);
                }
                if (z + 1 < grid.Nz)
                {
                    Relax(grid, field, queue, index + plane, next);
                }
            }
            return field;
        }

        private static void Relax(VoxelGrid grid, byte[] field, Queue<int> queue, int index, int level)
        {
            if (grid.Opaque[index] || field[index] >= level)
            {
                return;
            }
            field[index] = (byte)level;
            queue.Enqueue(index);
        }
    }
}
