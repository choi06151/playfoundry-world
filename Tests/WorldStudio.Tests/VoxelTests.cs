using System;
using System.Collections.Generic;
using System.Diagnostics;
using WorldStudio.Core;
using Xunit;

namespace WorldStudio.Tests
{
    public class VoxelTests
    {
        private static MapData Make(long seed, VoxelSpec v = null) { return new VoxelGenerator().Generate(new LevelSpec { MapType = MapTypes.Voxel, Voxel = v ?? new VoxelSpec() }, seed); }
        private static Vec3 Cross(Vec3 a, Vec3 b) { return new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); }
        private static double Dot(Vec3 a, Vec3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }

        [Fact]
        public void SameSeedSameHashOtherSeedDiffers()
        {
            string a = Make(11).ContentHash();
            Assert.Equal(a, Make(11).ContentHash());
            Assert.NotEqual(a, Make(12).ContentHash());
        }

        [Fact]
        public void ChunkAloneEqualsChunkOfWholeWorld()
        {
            for (long seed = 1; seed <= 3; seed++)
            {
                var whole = new VoxelWorldGenerator(new VoxelSpec(), seed).Generate();
                var alone = new VoxelWorldGenerator(new VoxelSpec(), seed);
                for (int i = whole.Chunks.Count - 1; i >= 0; i--) // different order than Generate uses
                {
                    VoxelChunk c = whole.Chunks[i];
                    Assert.Equal(c.Rle, alone.GenerateChunk(c.X, c.Y, c.Z).Rle);
                }
            }
        }

        [Fact]
        public void RleRoundTripAndOrder()
        {
            var raw = new byte[8 * 8 * 8];
            raw[1] = 3; raw[8] = 4; raw[64] = 5; // x = 1; z = 1; y = 1
            int[] rle = VoxelVolume.Encode(raw);
            Assert.Equal(new[] { 1, 0, 1, 3, 6, 0, 1, 4, 55, 0, 1, 5, 447, 0 }, rle);
            Assert.Equal(raw, VoxelVolume.Decode(rle, 8));
            Assert.Throws<FormatException>(() => VoxelVolume.Decode(new[] { 5, 1 }, 8));
            var v = new VoxelVolume(8, 1, 1, 1, 1, new Vec3(), VoxelPalette.Names);
            v.WriteChunk(0, 0, 0, raw);
            Assert.Equal(3, v.Get(1, 0, 0)); Assert.Equal(4, v.Get(0, 0, 1)); Assert.Equal(5, v.Get(0, 1, 0));
        }

        /// <summary>Unit faces covered by all chunk meshes; fails when a unit face is covered twice.</summary>
        private static HashSet<long> Covered(VoxelVolume v, bool greedy, VoxelLayer layer)
        {
            var set = new HashSet<long>();
            int s = v.ChunkSize;
            for (int cy = 0; cy < v.SizeY / s; cy++) for (int cz = 0; cz < v.SizeZ / s; cz++) for (int cx = 0; cx < v.SizeX / s; cx++)
            {
                MeshData m = greedy ? VoxelMesher.Greedy(v, cx, cy, cz, layer) : VoxelMesher.Naive(v, cx, cy, cz, layer);
                for (int q = 0; q < m.TriangleCount / 2; q++)
                {
                    Vec3 n = m.Normal(m.Triangles[q * 6]);
                    var lo = new Vec3(1e9, 1e9, 1e9); var hi = new Vec3(-1e9, -1e9, -1e9); double area = 0;
                    for (int t = 0; t < 2; t++)
                    {
                        Vec3 a = m.Vertex(m.Triangles[q * 6 + t * 3]), b = m.Vertex(m.Triangles[q * 6 + t * 3 + 1]), c = m.Vertex(m.Triangles[q * 6 + t * 3 + 2]), w = Cross(b - a, c - a);
                        area += w.Length() / 2;
                        Assert.True(Dot(w, n) > 0.999 * w.Length(), "winding disagrees with the normal");
                        foreach (Vec3 p in new[] { a, b, c })
                        { lo = new Vec3(Math.Min(lo.X, p.X), Math.Min(lo.Y, p.Y), Math.Min(lo.Z, p.Z)); hi = new Vec3(Math.Max(hi.X, p.X), Math.Max(hi.Y, p.Y), Math.Max(hi.Z, p.Z)); }
                    }
                    int count = 0, dir = n.X > 0 ? 0 : n.X < 0 ? 1 : n.Y > 0 ? 2 : n.Y < 0 ? 3 : n.Z > 0 ? 4 : 5;
                    // Owning voxel lies behind the face.
                    int ox = (int)lo.X - (dir == 0 ? 1 : 0), oy = (int)lo.Y - (dir == 2 ? 1 : 0), oz = (int)lo.Z - (dir == 4 ? 1 : 0);
                    for (int y = 0; y < Math.Max(1, (int)(hi.Y - lo.Y)); y++) for (int z = 0; z < Math.Max(1, (int)(hi.Z - lo.Z)); z++) for (int x = 0; x < Math.Max(1, (int)(hi.X - lo.X)); x++)
                    {
                        Assert.True(set.Add((long)v.Index(ox + x, oy + y, oz + z) * 6 + dir), "face covered twice");
                        Assert.Equal(m.TrianglePalette[q * 2], v.Get(ox + x, oy + y, oz + z));
                        count++;
                    }
                    Assert.Equal(count, area, 6);
                }
            }
            return set;
        }

        [Theory]
        [InlineData(VoxelLayer.Solid)]
        [InlineData(VoxelLayer.Water)]
        public void GreedyNaiveAndBruteForceCoverTheSameFaces(VoxelLayer layer)
        {
            for (long seed = 1; seed <= 3; seed++)
            {
                VoxelVolume v;
                new VoxelWorldGenerator(new VoxelSpec { ChunksX = 4, ChunksZ = 4 }, seed).Generate(out v);
                var brute = new HashSet<long>();
                int[] dx = { 1, -1, 0, 0, 0, 0 }, dy = { 0, 0, 1, -1, 0, 0 }, dz = { 0, 0, 0, 0, 1, -1 };
                for (int y = 0; y < v.SizeY; y++) for (int z = 0; z < v.SizeZ; z++) for (int x = 0; x < v.SizeX; x++)
                {
                    int id = v.Get(x, y, z);
                    if (id == 0 || (id == VoxelPalette.Water) != (layer == VoxelLayer.Water)) continue;
                    for (int d = 0; d < 6; d++)
                    {
                        if (y + dy[d] < 0) continue; // underside of the world is not drawn
                        int o = v.Get(x + dx[d], y + dy[d], z + dz[d]);
                        if (o == 0 || (layer == VoxelLayer.Solid && o == VoxelPalette.Water)) brute.Add((long)v.Index(x, y, z) * 6 + d);
                    }
                }
                Assert.NotEmpty(brute);
                Assert.True(brute.SetEquals(Covered(v, true, layer)), "greedy, seed " + seed);
                Assert.True(brute.SetEquals(Covered(v, false, layer)), "naive, seed " + seed);
                Assert.Equal(brute.Count, VoxelMesher.CountFaces(v, layer));
            }
        }

        private static void CheckClosed(VoxelVolume v, int nx, int ny, int nz, double expectedVolume, double tolerance)
        {
            // Weld by position: every directed edge must be matched by its opposite exactly once.
            var edges = new Dictionary<(long, long), int>();
            Func<Vec3, long> key = p => ((long)Math.Round((p.X + 2) * 4096) << 42) ^ ((long)Math.Round((p.Y + 2) * 4096) << 21) ^ (long)Math.Round((p.Z + 2) * 4096);
            double volume = 0; int tris = 0;
            for (int cy = 0; cy < ny; cy++) for (int cz = 0; cz < nz; cz++) for (int cx = 0; cx < nx; cx++)
            {
                MeshData m = MarchingCubes.Build(v, cx, cy, cz);
                for (int t = 0; t < m.TriangleCount; t++, tris++)
                {
                    int i = m.Triangles[3 * t], j = m.Triangles[3 * t + 1], k = m.Triangles[3 * t + 2];
                    Vec3 a = m.Vertex(i), b = m.Vertex(j), c = m.Vertex(k), n = Cross(b - a, c - a);
                    volume += Dot(a, Cross(b, c)) / 6;
                    foreach (int q in new[] { i, j, k }) { Assert.True(Dot(m.Normal(q), n) > 0, "normal against winding"); Assert.InRange(m.Normal(q).Length(), 0.999, 1.001); }
                    long[] p = { key(a), key(b), key(c) };
                    for (int e = 0; e < 3; e++)
                    {
                        int r;
                        var f = (p[e], p[(e + 1) % 3]); var g = (p[(e + 1) % 3], p[e]);
                        if (edges.TryGetValue(g, out r)) { if (r == 1) edges.Remove(g); else edges[g] = r - 1; }
                        else { edges.TryGetValue(f, out r); edges[f] = r + 1; }
                    }
                }
            }
            Assert.True(tris > 0);
            Assert.Empty(edges);
            Assert.InRange(volume, expectedVolume * (1 - tolerance), expectedVolume * (1 + tolerance)); // positive: faces point outward
        }

        [Fact]
        public void MarchingCubesIsClosedAcrossChunksForAnyOccupancy()
        {
            var rng = new Rng(3);
            for (int run = 0; run < 6; run++) // random noise hits all 256 cases including the ambiguous ones
            {
                var v = new VoxelVolume(8, 2, 2, 2, 1, new Vec3(), VoxelPalette.Names);
                int solid = 0; double p = 0.15 + 0.14 * run;
                for (int i = 0; i < v.Data.Length; i++) if (rng.Chance(p)) { v.Data[i] = 1; solid++; }
                CheckClosed(v, 2, 2, 2, solid * 0.6, 0.99); // lone voxels shrink to small octahedra, lone gaps close
            }
        }

        [Fact]
        public void MarchingCubesClosesARealWorld()
        {
            VoxelVolume v;
            new VoxelWorldGenerator(new VoxelSpec { ChunksX = 3, ChunksZ = 3 }, 4).Generate(out v);
            int solid = 0;
            foreach (byte b in v.Data) if (v.IsSolidId(b)) solid++;
            CheckClosed(v, 3, 4, 3, solid, 0.05);
        }

        [Fact]
        public void GoalAndPlacesReachableAndBiomesPresent()
        {
            for (long seed = 1; seed <= 12; seed++)
            {
                MapData m = Make(seed);
                var nav = new VoxelNav(m);
                int start = nav.Nearest(m.Spawn);
                Assert.True(Vec3.Distance(nav.Position(start), m.Spawn) < 0.01);
                int caves = 0;
                foreach (GraphNode g in m.Graph.Nodes)
                {
                    int n = nav.Nearest(g.Center);
                    PathResult there = Pathfinder.AStar(nav, start, n);
                    Assert.True(there.Found, "seed " + seed + ": " + g.Id);
                    Assert.True(Pathfinder.AStar(nav, n, start).Found, "seed " + seed + ": no way back from " + g.Id);
                    if (g.Role == Roles.Explore) { caves++; Assert.True(m.Placements.Exists(p => p.Type == "cave_entrance" && p.Room == g.Id)); }
                }
                Assert.True(caves >= 1, "seed " + seed);
                Assert.Equal("goal", m.Graph.CriticalPath[m.Graph.CriticalPath.Count - 1]);
                foreach (string b in new[] { "forest", "plains", "snow" }) Assert.True(m.Stats["biome_share." + b] > 0.08, "seed " + seed + " " + b);
            }
        }

        [Fact]
        public void ManyRequestedBiomesAllAppear()
        {
            for (long seed = 1; seed <= 6; seed++)
            {
                var names = new List<string> { "desert", "swamp", "mountains", "forest", "snow", "crystal_meadow" };
                MapData m = Make(seed, new VoxelSpec { Biomes = names });
                foreach (string b in names) Assert.True(m.Stats["biome_share." + b] > 0.02, "seed " + seed + " " + b);
            }
        }

        [Fact]
        public void WaterIsContained()
        {
            for (long seed = 1; seed <= 6; seed++)
            {
                VoxelVolume v;
                new VoxelWorldGenerator(new VoxelSpec { CaveDensity = 1 }, seed).Generate(out v);
                for (int y = 1; y < v.SizeY; y++) for (int z = 1; z < v.SizeZ - 1; z++) for (int x = 1; x < v.SizeX - 1; x++)
                {
                    if (!v.Water(x, y, z)) continue;
                    for (int d = 0; d < 4; d++) Assert.True(v.Get(x + Dirs.X4[d], y, z + Dirs.Y4[d]) != 0, "seed " + seed + ": water wall at " + x + "," + y + "," + z);
                    Assert.True(v.Get(x, y - 1, z) != 0, "seed " + seed + ": hanging water");
                }
            }
        }

        [Fact]
        public void NavigationRules()
        {
            var v = new VoxelVolume(8, 2, 2, 1, 1, new Vec3(), VoxelPalette.Names);
            // Floor at y=0; x 4..5 one higher; x 6..7 five higher; x 9 roofed too low; x 11 water
            for (int z = 0; z < 8; z++) for (int x = 0; x < 16; x++)
            {
                int h = x == 4 || x == 5 ? 1 : x == 6 || x == 7 ? 5 : 0;
                for (int y = 0; y <= h; y++) v.Set(x, y, z, VoxelPalette.Stone);
                if (x == 9) v.Set(x, 2, z, VoxelPalette.Stone);
                if (x == 11) v.Set(x, 0, z, VoxelPalette.Water);
            }
            var m = new MapData { Player = new PlayerProfile { StepHeight = 0.35, JumpHeight = 1.3 } };
            var nav = new VoxelNav(m, v, 5);
            var l = new List<NavLink>();
            nav.Links(nav.NodeAt(3, 1, 3), l);
            Assert.Contains(l, k => k.To == nav.NodeAt(4, 2, 3) && k.Move == "jump");
            nav.Links(nav.NodeAt(4, 2, 3), l);
            Assert.Contains(l, k => k.To == nav.NodeAt(3, 1, 3) && k.Move == "drop");
            nav.Links(nav.NodeAt(5, 2, 3), l);
            Assert.DoesNotContain(l, k => k.To == nav.NodeAt(6, 6, 3));
            nav.Links(nav.NodeAt(7, 6, 3), l);
            Assert.Contains(l, k => k.To == nav.NodeAt(8, 1, 3) && k.Move == "drop");
            Assert.Equal(-1, nav.NodeAt(9, 1, 3));
            nav.Links(nav.NodeAt(10, 1, 3), l);
            Assert.Contains(l, k => k.To == nav.NodeAt(11, 0, 3) && k.Move == "swim" && k.Cost > 2);
            nav = new VoxelNav(new MapData { Player = new PlayerProfile { StepHeight = 1.0 } }, v);
            nav.Links(nav.NodeAt(3, 1, 3), l);
            Assert.Contains(l, k => k.To == nav.NodeAt(4, 2, 3) && k.Move == "walk");
        }

        [Fact]
        public void OtherShapesWorkAndBadSpecsAreRejected()
        {
            Assert.NotNull(Make(2, new VoxelSpec { ChunkSize = 32, ChunksX = 3, ChunksY = 2, ChunksZ = 3, Mesher = "marching_cubes" }).Voxels);
            Assert.NotNull(Make(2, new VoxelSpec { VoxelSize = 0.5 }).Voxels);
            Assert.NotNull(Make(2, new VoxelSpec { CaveDensity = 0 }).Voxels);
            Assert.Throws<SpecException>(() => Make(1, new VoxelSpec { SeaLevel = 60 }));
            Assert.Throws<SpecException>(() => Make(1, new VoxelSpec { VoxelSize = 4 }));
        }

        [Fact]
        public void GenerationAndGreedyMeshingAreFast()
        {
            Make(1);
            var sw = Stopwatch.StartNew();
            VoxelVolume v;
            new VoxelWorldGenerator(new VoxelSpec(), 5).Generate(out v);
            for (int cy = 0; cy < 4; cy++) for (int cz = 0; cz < 6; cz++) for (int cx = 0; cx < 6; cx++) VoxelMesher.Greedy(v, cx, cy, cz);
            Assert.True(sw.ElapsedMilliseconds < 3000, sw.ElapsedMilliseconds + " ms");
        }
    }
}
