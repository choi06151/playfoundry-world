using System;
using System.Collections.Generic;
using UnityEngine;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    /// <summary>Decoded voxel world. 0 is air. Coordinates are in voxels.</summary>
    public sealed class VoxelWorld
    {
        public readonly VoxelData Data;
        public readonly int SX, SY, SZ;
        /// <summary>Palette index, stored as [((y * SZ) + z) * SX + x].</summary>
        public readonly ushort[] Cells;
        /// <summary>Per palette entry: does not collide and is drawn with the water material.</summary>
        public readonly bool[] Liquid;

        public VoxelWorld(VoxelData d)
        {
            Data = d; SX = d.SizeX(); SY = d.SizeY(); SZ = d.SizeZ();
            Cells = new ushort[SX * SY * SZ];
            Liquid = new bool[d.Palette.Count];
            for (int i = 0; i < Liquid.Length; i++) Liquid[i] = d.Palette[i].IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0;
            int s = d.ChunkSize, total = s * s * s;
            foreach (var c in d.Chunks)
            {
                if (c.Rle == null) continue;
                int k = 0;
                for (int r = 0; r + 1 < c.Rle.Length; r += 2)
                {
                    int n = c.Rle[r]; ushort v = (ushort)c.Rle[r + 1];
                    if (v == 0) { k += n; continue; }
                    for (int e = Mathf.Min(k + n, total); k < e; k++)
                    {
                        int x = c.X * s + k % s, z = c.Z * s + k / s % s, y = c.Y * s + k / (s * s);
                        Cells[(y * SZ + z) * SX + x] = v;
                    }
                }
                if (k != total) throw new InvalidOperationException("Voxel chunk " + c.X + "," + c.Y + "," + c.Z + ": run lengths add up to " + k + ", expected " + total + ".");
            }
        }

        public int Get(int x, int y, int z) { return x < 0 || y < 0 || z < 0 || x >= SX || y >= SY || z >= SZ ? 0 : Cells[(y * SZ + z) * SX + x]; }
        public bool Solid(int x, int y, int z) { int v = Get(x, y, z); return v != 0 && !Liquid[v]; }
    }

    /// <summary>
    /// Output of a mesher. Positions are metres relative to the chunk's lower corner, triangles wind clockwise seen from outside,
    /// Palette holds one palette index per vertex; the three vertices of a triangle must share it (duplicate vertices at borders).
    /// </summary>
    public sealed class VoxelMesh
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<int> Palette = new List<int>();
        public readonly List<int> Triangles = new List<int>();
    }

    public interface IVoxelChunkMesher
    {
        string Id { get; }
        /// <summary>Appends the surface of chunk (cx,cy,cz). liquid = true asks for the water surface only, false for solid voxels only. Must be thread-agnostic.</summary>
        void Build(VoxelWorld world, int cx, int cy, int cz, bool liquid, VoxelMesh output);
    }

    /// <summary>Registry, so that the greedy / marching cubes meshers of the core can be plugged in by id.</summary>
    public static class VoxelMeshers
    {
        private static readonly Dictionary<string, IVoxelChunkMesher> Map = new Dictionary<string, IVoxelChunkMesher>();
        private static readonly IVoxelChunkMesher Fallback = new CulledFaceMesher();
        public static void Register(IVoxelChunkMesher m) { Map[m.Id] = m; }
        /// <summary>The mesher registered under this id, otherwise the built-in culled-face mesher.</summary>
        public static IVoxelChunkMesher Get(string id) { IVoxelChunkMesher m; return id != null && Map.TryGetValue(id, out m) ? m : Fallback; }
    }

    /// <summary>One quad per visible voxel face, merged along one axis. Simple and always correct.</summary>
    public sealed class CulledFaceMesher : IVoxelChunkMesher
    {
        public string Id { get { return "naive"; } }
        private static readonly Vector3Int[] N = { Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down, new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1) };

        public void Build(VoxelWorld w, int cx, int cy, int cz, bool liquid, VoxelMesh o)
        {
            int s = w.Data.ChunkSize; float vs = (float)w.Data.VoxelSize;
            for (int f = 0; f < 6; f++)
            {
                Vector3Int n = N[f];
                // runs go along x, except for the +x/-x faces where they go along z
                bool alongZ = f < 2;
                for (int y = 0; y < s; y++)
                    for (int a = 0; a < s; a++)
                    {
                        int run = 0, start = 0, id = 0;
                        for (int b = 0; b <= s; b++)
                        {
                            int v = b < s ? Face(w, cx * s + (alongZ ? a : b), cy * s + y, cz * s + (alongZ ? b : a), n, liquid) : 0;
                            if (v == id && v != 0) { run++; continue; }
                            if (id != 0) Emit(o, alongZ ? a : start, y, alongZ ? start : a, alongZ ? 1 : run, alongZ ? run : 1, n, id, vs);
                            id = v; run = 1; start = b;
                        }
                    }
            }
        }

        private static int Face(VoxelWorld w, int x, int y, int z, Vector3Int n, bool liquid)
        {
            int v = w.Get(x, y, z);
            if (v == 0 || w.Liquid[v] != liquid) return 0;
            int o = w.Get(x + n.x, y + n.y, z + n.z);
            if (liquid) return o == 0 && n.y > 0 ? v : 0;
            // the underside and the outer border of the world are never seen
            if (y + n.y < 0) return 0;
            return o == 0 || w.Liquid[o] ? v : 0;
        }

        private static void Emit(VoxelMesh o, int x, int y, int z, int lx, int lz, Vector3Int n, int id, float vs)
        {
            Vector3 lo = new Vector3(x, y, z), hi = new Vector3(x + lx, y + 1, z + lz), a, b, c, d;
            if (n.x != 0) { float X = n.x > 0 ? hi.x : lo.x; a = new Vector3(X, lo.y, lo.z); b = new Vector3(X, hi.y, lo.z); c = new Vector3(X, hi.y, hi.z); d = new Vector3(X, lo.y, hi.z); }
            else if (n.y != 0) { float Y = n.y > 0 ? hi.y : lo.y; a = new Vector3(lo.x, Y, lo.z); b = new Vector3(lo.x, Y, hi.z); c = new Vector3(hi.x, Y, hi.z); d = new Vector3(hi.x, Y, lo.z); }
            else { float Z = n.z > 0 ? hi.z : lo.z; a = new Vector3(lo.x, lo.y, Z); b = new Vector3(hi.x, lo.y, Z); c = new Vector3(hi.x, hi.y, Z); d = new Vector3(lo.x, hi.y, Z); }
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0) { var t = b; b = d; d = t; }
            int i = o.Vertices.Count;
            o.Vertices.Add(a * vs); o.Vertices.Add(b * vs); o.Vertices.Add(c * vs); o.Vertices.Add(d * vs);
            for (int k = 0; k < 4; k++) { o.Normals.Add(n); o.Palette.Add(id); }
            o.Triangles.Add(i); o.Triangles.Add(i + 1); o.Triangles.Add(i + 2); o.Triangles.Add(i); o.Triangles.Add(i + 2); o.Triangles.Add(i + 3);
        }
    }
}
