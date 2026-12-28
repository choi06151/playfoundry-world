using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>Block names. Ids are positions in <see cref="Names"/> and are written to VoxelData.palette in this order.</summary>
    public static class VoxelPalette
    {
        public const byte Air = 0, Stone = 1, Dirt = 2, Grass = 3, ForestGrass = 4, Sand = 5, Snow = 6, Water = 7, Ice = 8, Gravel = 9, Bedrock = 10,
            Log = 11, Leaves = 12, PineLeaves = 13, Cactus = 14, CoalOre = 15, IronOre = 16, GoldOre = 17, Mud = 18, Sandstone = 19;
        public static readonly string[] Names =
        {
            "air", "stone", "dirt", "grass", "forest_grass", "sand", "snow", "water", "ice", "gravel", "bedrock",
            "log", "leaves", "pine_leaves", "cactus", "coal_ore", "iron_ore", "gold_ore", "mud", "sandstone"
        };
        private static readonly double[][] Colors =
        {
            new[] { 0, 0, 0.0 }, new[] { 0.50, 0.50, 0.52 }, new[] { 0.45, 0.32, 0.20 }, new[] { 0.45, 0.66, 0.27 }, new[] { 0.27, 0.48, 0.20 }, new[] { 0.86, 0.79, 0.56 },
            new[] { 0.94, 0.96, 0.99 }, new[] { 0.20, 0.45, 0.72 }, new[] { 0.68, 0.84, 0.95 }, new[] { 0.55, 0.52, 0.49 }, new[] { 0.15, 0.15, 0.17 },
            new[] { 0.36, 0.25, 0.15 }, new[] { 0.24, 0.50, 0.17 }, new[] { 0.13, 0.36, 0.22 }, new[] { 0.30, 0.55, 0.25 }, new[] { 0.22, 0.22, 0.24 },
            new[] { 0.72, 0.56, 0.46 }, new[] { 0.92, 0.76, 0.26 }, new[] { 0.32, 0.28, 0.20 }, new[] { 0.78, 0.68, 0.46 }
        };
        /// <summary>Suggested RGB 0..1; magenta for unknown names.</summary>
        public static double[] Color(string name)
        {
            int i = Array.IndexOf(Names, name);
            return i < 0 ? new[] { 1.0, 0, 1 } : (double[])Colors[i].Clone();
        }
        public static bool IsSolid(string name) { return name != "air" && name != "water"; }
    }

    /// <summary>
    /// Random access to a voxel world. Everything outside is air. Memory order x, then z, then y (index = x + sx * (z + sz * y)),
    /// the same order as the run-length pairs of <see cref="VoxelChunk"/>.
    /// </summary>
    public sealed class VoxelVolume
    {
        public readonly int SizeX, SizeY, SizeZ, ChunkSize;
        public readonly double VoxelSize;
        public readonly Vec3 Origin;
        public readonly byte[] Data;
        private readonly bool[] _solid;
        private readonly int _water;

        public VoxelVolume(int chunkSize, int chunksX, int chunksY, int chunksZ, double voxelSize, Vec3 origin, IList<string> palette)
        {
            ChunkSize = chunkSize; SizeX = chunkSize * chunksX; SizeY = chunkSize * chunksY; SizeZ = chunkSize * chunksZ;
            VoxelSize = voxelSize; Origin = origin;
            Data = new byte[SizeX * SizeY * SizeZ];
            _solid = new bool[256];
            _water = -1;
            for (int i = 0; i < palette.Count; i++) { _solid[i] = VoxelPalette.IsSolid(palette[i]); if (palette[i] == "water") _water = i; }
        }

        public static VoxelVolume From(VoxelData d)
        {
            var v = new VoxelVolume(d.ChunkSize, d.ChunksX, d.ChunksY, d.ChunksZ, d.VoxelSize, d.Origin, d.Palette);
            foreach (VoxelChunk c in d.Chunks) v.WriteChunk(c.X, c.Y, c.Z, Decode(c.Rle, d.ChunkSize));
            return v;
        }

        public bool In(int x, int y, int z) { return x >= 0 && y >= 0 && z >= 0 && x < SizeX && y < SizeY && z < SizeZ; }
        public int Index(int x, int y, int z) { return x + SizeX * (z + SizeZ * y); }
        public int Get(int x, int y, int z) { return In(x, y, z) ? Data[Index(x, y, z)] : 0; }
        public void Set(int x, int y, int z, int id) { if (In(x, y, z)) Data[Index(x, y, z)] = (byte)id; }
        public bool IsSolidId(int id) { return _solid[id]; }
        public bool Solid(int x, int y, int z) { return In(x, y, z) && _solid[Data[Index(x, y, z)]]; }
        public bool Water(int x, int y, int z) { return In(x, y, z) && Data[Index(x, y, z)] == _water; }

        /// <summary>Copies raw chunk voxels (x, z, y order) into place.</summary>
        public void WriteChunk(int cx, int cy, int cz, byte[] voxels)
        {
            int s = ChunkSize;
            for (int y = 0; y < s; y++) for (int z = 0; z < s; z++)
                Array.Copy(voxels, s * (z + s * y), Data, Index(cx * s, cy * s + y, cz * s + z), s);
        }

        public byte[] ReadChunk(int cx, int cy, int cz)
        {
            int s = ChunkSize; var o = new byte[s * s * s];
            for (int y = 0; y < s; y++) for (int z = 0; z < s; z++)
                Array.Copy(Data, Index(cx * s, cy * s + y, cz * s + z), o, s * (z + s * y), s);
            return o;
        }

        public static int[] Encode(byte[] voxels)
        {
            var r = new List<int>();
            for (int i = 0; i < voxels.Length;)
            {
                int j = i + 1;
                while (j < voxels.Length && voxels[j] == voxels[i]) j++;
                r.Add(j - i); r.Add(voxels[i]);
                i = j;
            }
            return r.ToArray();
        }

        public static byte[] Decode(int[] rle, int chunkSize)
        {
            var o = new byte[chunkSize * chunkSize * chunkSize];
            int p = 0;
            for (int i = 0; i + 1 < rle.Length; i += 2)
            {
                if (rle[i] < 0 || p + rle[i] > o.Length || rle[i + 1] < 0 || rle[i + 1] > 255) throw new FormatException("Corrupt voxel chunk data");
                for (int k = 0; k < rle[i]; k++) o[p++] = (byte)rle[i + 1];
            }
            if (p != o.Length) throw new FormatException("Voxel chunk has " + p + " voxels, expected " + o.Length);
            return o;
        }
    }
}
