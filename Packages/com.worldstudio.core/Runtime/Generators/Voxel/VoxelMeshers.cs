using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>
    /// Chunk meshers. Each voxel face belongs to the chunk of the voxel that owns it and is culled against the neighbouring
    /// chunk, so borders have neither missing nor double faces. The underside of the world (y = 0) is never emitted by the
    /// block meshers because nothing can look at it.
    /// </summary>
    public static class VoxelMesher
    {
        /// <summary>Uses the mesher named in the map data ("greedy" | "naive" | "marching_cubes"). Water is always meshed as blocks.</summary>
        public static MeshData Build(string mesher, VoxelVolume v, int cx, int cy, int cz, VoxelLayer layer = VoxelLayer.Solid)
        {
            if (mesher == "marching_cubes" && layer == VoxelLayer.Solid) return MarchingCubes.Build(v, cx, cy, cz);
            return Blocks(v, cx, cy, cz, layer, mesher != "naive");
        }

        public static MeshData Greedy(VoxelVolume v, int cx, int cy, int cz, VoxelLayer layer = VoxelLayer.Solid) { return Blocks(v, cx, cy, cz, layer, true); }
        public static MeshData Naive(VoxelVolume v, int cx, int cy, int cz, VoxelLayer layer = VoxelLayer.Solid) { return Blocks(v, cx, cy, cz, layer, false); }

        /// <summary>True when the face of voxel (x,y,z) towards (dx,dy,dz) must be drawn.</summary>
        public static bool FaceVisible(VoxelVolume v, int x, int y, int z, int dx, int dy, int dz, VoxelLayer layer)
        {
            if (y + dy < 0) return false;
            if (layer == VoxelLayer.Water) return v.Water(x, y, z) && v.Get(x + dx, y + dy, z + dz) == 0;
            return v.Solid(x, y, z) && !v.Solid(x + dx, y + dy, z + dz);
        }

        /// <summary>Visible faces in the whole world; a naive mesh has two triangles for each.</summary>
        public static int CountFaces(VoxelVolume v, VoxelLayer layer = VoxelLayer.Solid)
        {
            int n = 0;
            for (int y = 0; y < v.SizeY; y++) for (int z = 0; z < v.SizeZ; z++) for (int x = 0; x < v.SizeX; x++)
            {
                if (v.Data[v.Index(x, y, z)] == 0) continue;
                if (FaceVisible(v, x, y, z, 1, 0, 0, layer)) n++;
                if (FaceVisible(v, x, y, z, -1, 0, 0, layer)) n++;
                if (FaceVisible(v, x, y, z, 0, 1, 0, layer)) n++;
                if (FaceVisible(v, x, y, z, 0, -1, 0, layer)) n++;
                if (FaceVisible(v, x, y, z, 0, 0, 1, layer)) n++;
                if (FaceVisible(v, x, y, z, 0, 0, -1, layer)) n++;
            }
            return n;
        }

        private static MeshData Blocks(VoxelVolume v, int cx, int cy, int cz, VoxelLayer layer, bool merge)
        {
            int s = v.ChunkSize;
            var m = new MeshData.Builder();
            var mask = new int[s * s];
            int[] org = { cx * s, cy * s, cz * s }, p = new int[3], n = new int[3];
            for (int d = 0; d < 3; d++)
            {
                int u = (d + 1) % 3, w = (d + 2) % 3; // e_u x e_w = e_d
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    n[0] = n[1] = n[2] = 0; n[d] = sign;
                    for (int slice = 0; slice < s; slice++)
                    {
                        bool any = false;
                        for (int j = 0; j < s; j++)
                            for (int i = 0; i < s; i++)
                            {
                                p[d] = org[d] + slice; p[u] = org[u] + i; p[w] = org[w] + j;
                                int id = v.Get(p[0], p[1], p[2]);
                                bool on = id != 0 && FaceVisible(v, p[0], p[1], p[2], n[0], n[1], n[2], layer);
                                mask[j * s + i] = on ? id : 0;
                                any |= on;
                            }
                        if (!any) continue;
                        for (int j = 0; j < s; j++)
                            for (int i = 0; i < s;)
                            {
                                int id = mask[j * s + i];
                                if (id == 0) { i++; continue; }
                                int a = 1, b = 1;
                                if (merge)
                                {
                                    while (i + a < s && mask[j * s + i + a] == id) a++;
                                    for (; j + b < s; b++)
                                    {
                                        int k = 0;
                                        while (k < a && mask[(j + b) * s + i + k] == id) k++;
                                        if (k < a) break;
                                    }
                                }
                                for (int y = 0; y < b; y++) for (int x = 0; x < a; x++) mask[(j + y) * s + i + x] = 0;
                                Quad(m, v, d, u, w, sign, org[d] + slice + (sign > 0 ? 1 : 0), org[u] + i, org[w] + j, a, b, id);
                                i += a;
                            }
                    }
                }
            }
            return m.Build();
        }

        private static void Quad(MeshData.Builder m, VoxelVolume v, int d, int u, int w, int sign, int pd, int pu, int pw, int a, int b, int id)
        {
            var c = new double[3]; var n = new double[3];
            n[d] = sign;
            int first = 0;
            for (int k = 0; k < 4; k++) // (0,0) (a,0) (a,b) (0,b)
            {
                c[d] = pd; c[u] = pu + (k == 1 || k == 2 ? a : 0); c[w] = pw + (k >= 2 ? b : 0);
                int i = m.Add(v.Origin.X + c[0] * v.VoxelSize, v.Origin.Y + c[1] * v.VoxelSize, v.Origin.Z + c[2] * v.VoxelSize, n[0], n[1], n[2], id);
                if (k == 0) first = i;
            }
            if (sign > 0) { m.Tri(first, first + 1, first + 2, id); m.Tri(first, first + 2, first + 3, id); }
            else { m.Tri(first, first + 2, first + 1, id); m.Tri(first, first + 3, first + 2, id); }
        }
    }

    /// <summary>
    /// Marching cubes over an occupancy field softened with the six neighbours. The case table is derived by tracing contours on
    /// the cube faces with one fixed rule for ambiguous faces (diagonal solid corners stay separate), which both cubes sharing a
    /// face apply identically: the surface is closed by construction, also across chunks.
    /// </summary>
    public static class MarchingCubes
    {
        private static readonly int[][] Edge = MakeEdges(); // [a, b] corner ids; corner bits: 1 = x, 2 = y, 4 = z
        private static readonly int[][] Cases = MakeCases();

        private static int[][] MakeEdges()
        {
            var l = new List<int[]>();
            for (int bit = 1; bit <= 4; bit <<= 1) for (int c = 0; c < 8; c++) if ((c & bit) == 0) l.Add(new[] { c, c | bit });
            return l.ToArray();
        }

        private static int EdgeId(int a, int b)
        {
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            for (int i = 0; i < Edge.Length; i++) if (Edge[i][0] == lo && Edge[i][1] == hi) return i;
            throw new InvalidOperationException();
        }

        private static int[][] MakeCases()
        {
            var cases = new int[256][];
            for (int c = 0; c < 256; c++)
            {
                var next = new int[12];
                for (int i = 0; i < 12; i++) next[i] = -1;
                for (int axis = 0; axis < 3; axis++)
                    for (int side = 0; side < 2; side++)
                    {
                        int u = 1 << ((axis + 1) % 3), w = 1 << ((axis + 2) % 3), f = side == 0 ? 0 : 1 << axis;
                        int[] ring = side == 1 ? new[] { f, f | u, f | u | w, f | w } : new[] { f, f | w, f | u | w, f | u };
                        for (int k = 0; k < 4; k++)
                        {
                            // Start of a run of solid corners: contour from the edge entering the run to the edge leaving it.
                            if ((c >> ring[k] & 1) == 0 || (c >> ring[(k + 3) % 4] & 1) != 0) continue;
                            int e = k;
                            while ((c >> ring[(e + 1) % 4] & 1) != 0) e++;
                            next[EdgeId(ring[(k + 3) % 4], ring[k])] = EdgeId(ring[e % 4], ring[(e + 1) % 4]);
                        }
                    }
                var tris = new List<int>();
                var done = new bool[12];
                for (int s = 0; s < 12; s++)
                {
                    if (next[s] < 0 || done[s]) continue;
                    var loop = new List<int>();
                    for (int e = s; !done[e]; e = next[e]) { done[e] = true; loop.Add(e); }
                    for (int k = 1; k + 1 < loop.Count; k++) { tris.Add(loop[0]); tris.Add(loop[k]); tris.Add(loop[k + 1]); }
                }
                cases[c] = tris.ToArray();
            }
            // Orientation is uniform over all cases; fix it once using the single solid corner at the origin.
            Vec3 a = Mid(cases[1][0]), b = Mid(cases[1][1]), d = Mid(cases[1][2]);
            Vec3 n = Cross(b - a, d - a);
            if (n.X + n.Y + n.Z < 0)
                foreach (int[] t in cases) for (int i = 0; i < t.Length; i += 3) { int k = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = k; }
            return cases;
        }

        private static Vec3 Mid(int e)
        {
            int a = Edge[e][0], b = Edge[e][1];
            return new Vec3(((a & 1) + (b & 1)) / 2.0, ((a >> 1 & 1) + (b >> 1 & 1)) / 2.0, ((a >> 2 & 1) + (b >> 2 & 1)) / 2.0);
        }
        private static Vec3 Cross(Vec3 a, Vec3 b) { return new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); }

        /// <summary>
        /// Mesh of one chunk. Samples sit at voxel centres; a cell belongs to the chunk of its lowest corner (the outermost layer
        /// to the first chunk). The world border is closed.
        /// </summary>
        public static MeshData Build(VoxelVolume v, int cx, int cy, int cz)
        {
            int s = v.ChunkSize, pad = 2, w = s + 2 * pad + 2;
            int x0 = cx * s, y0 = cy * s, z0 = cz * s;
            // field[i] is the sample at world voxel (x0 - pad + i)
            var occ = new bool[w * w * w]; var f = new double[w * w * w];
            int any = 0;
            for (int y = 0; y < w; y++) for (int z = 0; z < w; z++) for (int x = 0; x < w; x++)
                if (v.Solid(x0 - pad + x, y0 - pad + y, z0 - pad + z)) { occ[x + w * (z + w * y)] = true; any++; }
            var m = new MeshData.Builder();
            if (any == 0 || any == occ.Length) return m.Build();
            int[] step = { 1, w * w, w }; // x, y, z
            for (int i = 0; i < f.Length; i++)
            {
                int c = 0;
                for (int a = 0; a < 3; a++) { if (i - step[a] >= 0 && occ[i - step[a]]) c++; if (i + step[a] < f.Length && occ[i + step[a]]) c++; }
                f[i] = (occ[i] ? 0.55 : 0) + 0.45 * c / 6; // solid always > 0.5 > air: smoothing never opens or closes a passage
            }
            var vertexOf = new Dictionary<int, int>(); // lookup only
            int fx = cx == 0 ? -1 : 0, fy = cy == 0 ? -1 : 0, fz = cz == 0 ? -1 : 0;
            var corner = new int[8]; var ev = new int[12];
            for (int y = fy; y < s; y++) for (int z = fz; z < s; z++) for (int x = fx; x < s; x++)
            {
                int o = (x + pad) + w * ((z + pad) + w * (y + pad)), mask = 0;
                for (int c = 0; c < 8; c++)
                {
                    corner[c] = o + ((c & 1) != 0 ? step[0] : 0) + ((c & 2) != 0 ? step[1] : 0) + ((c & 4) != 0 ? step[2] : 0);
                    if (occ[corner[c]]) mask |= 1 << c;
                }
                int[] tris = Cases[mask];
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int pal = 0;
                    for (int k = 0; k < 3; k++)
                    {
                        int e = tris[t + k], ca = Edge[e][0], cb = Edge[e][1], a = corner[ca], b = corner[cb], axis = e / 4, key = a * 3 + axis, id;
                        if (!vertexOf.TryGetValue(key, out id))
                        {
                            double r = (0.5 - f[a]) / (f[b] - f[a]);
                            var pos = new double[] { x0 + x + 0.5 + (ca & 1), y0 + y + 0.5 + (ca >> 1 & 1), z0 + z + 0.5 + (ca >> 2 & 1) };
                            pos[axis] += r;
                            var g = new double[3]; double len = 0;
                            for (int q = 0; q < 3; q++)
                            {
                                g[q] = -Num.Lerp(f[a + step[q]] - f[a - step[q]], f[b + step[q]] - f[b - step[q]], r);
                                len += g[q] * g[q];
                            }
                            len = Math.Sqrt(len);
                            if (len < 1e-9) { g[axis] = occ[a] ? 1 : -1; len = 1; }
                            int solid = occ[a] ? ca : cb;
                            int block = v.Get(x0 + x + (solid & 1), y0 + y + (solid >> 1 & 1), z0 + z + (solid >> 2 & 1));
                            id = m.Add(v.Origin.X + pos[0] * v.VoxelSize, v.Origin.Y + pos[1] * v.VoxelSize, v.Origin.Z + pos[2] * v.VoxelSize, g[0] / len, g[1] / len, g[2] / len, block);
                            vertexOf[key] = id;
                        }
                        ev[k] = id;
                        if (k == 0) pal = m.VP[id];
                    }
                    Emit(m, ev, pal);
                }
            }
            return m.Build();
        }

        /// <summary>Adds a triangle; where the smooth normal disagrees with the face (thin features) the corner gets the face normal.</summary>
        private static void Emit(MeshData.Builder m, int[] ev, int pal)
        {
            Vec3 a = At(m.V, ev[0]), b = At(m.V, ev[1]), c = At(m.V, ev[2]), n = Cross(b - a, c - a);
            double l = n.Length();
            if (l < 1e-12) { m.Tri(ev[0], ev[1], ev[2], pal); return; }
            n = n * (1 / l);
            var t = new int[3];
            for (int k = 0; k < 3; k++)
            {
                Vec3 q = At(m.N, ev[k]);
                t[k] = ev[k];
                if (q.X * n.X + q.Y * n.Y + q.Z * n.Z > 0.05) continue;
                Vec3 p = At(m.V, ev[k]);
                t[k] = m.Add(p.X, p.Y, p.Z, n.X, n.Y, n.Z, m.VP[ev[k]]);
            }
            m.Tri(t[0], t[1], t[2], pal);
        }
        private static Vec3 At(List<double> l, int i) { return new Vec3(l[3 * i], l[3 * i + 1], l[3 * i + 2]); }
    }
}
