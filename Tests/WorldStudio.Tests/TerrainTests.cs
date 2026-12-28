using System;
using System.Collections.Generic;
using System.Diagnostics;
using WorldStudio.Core;
using Xunit;

namespace WorldStudio.Tests
{
    public class TerrainTests
    {
        private static LevelSpec Spec(string preset, int rivers = 1, int resolution = 257, double size = 256)
        {
            return new LevelSpec
            {
                MapType = MapTypes.Terrain,
                Terrain = new TerrainSpec { Preset = preset, RiverCount = rivers, Resolution = resolution, SizeMeters = size, ErosionDroplets = resolution == 257 ? 60000 : 15000 }
            };
        }
        private static MapData Make(string preset, long seed, int rivers = 1) { return new TerrainGenerator().Generate(Spec(preset, rivers), seed); }

        [Fact]
        public void SameSeedSameHashOtherSeedDiffers()
        {
            string a = Make("mountain_river", 7).ContentHash();
            Assert.Equal(a, Make("mountain_river", 7).ContentHash());
            Assert.NotEqual(a, Make("mountain_river", 8).ContentHash());
        }

        [Fact]
        public void SurvivesJsonRoundTrip()
        {
            MapData m = Make("island", 3);
            Assert.Equal(m.ContentHash(), m.Clone().ContentHash());
        }

        [Theory]
        [InlineData("mountain_river")]
        [InlineData("island")]
        [InlineData("plains")]
        [InlineData("forest_hills")]
        public void StopsReachableTrailGentleVegetationClearRiverContinuous(string preset)
        {
            for (long seed = 1; seed <= 10; seed++)
            {
                MapData m = Make(preset, seed, 1 + (int)(seed % 2));
                string at = preset + " seed " + seed;
                HeightField f = m.Terrain; int n = f.Resolution;

                var nav = new TerrainNav(m);
                int start = nav.Nearest(m.Spawn);
                foreach (GraphNode g in m.Graph.Nodes)
                {
                    PathResult r = Pathfinder.AStar(nav, start, nav.Nearest(g.Center));
                    Assert.True(r.Found, at + ": " + g.Id);
                    Assert.True(Vec3.DistanceXZ(nav.Position(nav.Nearest(g.Center)), g.Center) < 1.5, at);
                }
                Assert.Equal(1 + 1 + 3, m.Graph.Nodes.Count);
                Assert.Equal("start", m.Graph.CriticalPath[0]);
                Assert.Equal("goal", m.Graph.CriticalPath[m.Graph.CriticalPath.Count - 1]);

                // Slope along every trail, by its stored centre line and between trail samples.
                double limit = Math.Tan(m.Player.MaxSlopeDegrees * Math.PI / 180);
                foreach (GraphEdge e in m.Graph.Edges)
                    for (int i = 1; i < e.Path.Count; i++)
                        Assert.True(Math.Abs(e.Path[i].Y - e.Path[i - 1].Y) <= 0.8 * limit * Vec3.DistanceXZ(e.Path[i], e.Path[i - 1]) + 0.01, at + " " + e.Id + " point " + i);
                for (int z = 0; z < n; z++) for (int x = 0; x + 1 < n; x++)
                {
                    int i = z * n + x;
                    if (f.Trail[i] != 0) Assert.True(f.River[i] == 0 && f.Heights[i] > f.WaterLevel, at + " wet trail");
                    if (f.Trail[i] != 0 && f.Trail[i + 1] != 0) Assert.True(Math.Abs(f.Heights[i] - f.Heights[i + 1]) <= 0.8 * limit * f.Spacing, at + " trail step");
                }

                foreach (Placement p in m.Placements)
                {
                    if (p.Kind == Kinds.Landmark) continue;
                    int i = (int)(p.Position.Z / f.Spacing + 0.5) * n + (int)(p.Position.X / f.Spacing + 0.5);
                    Assert.True(f.Trail[i] == 0 && f.River[i] == 0 && f.Biomes[i] != BiomeGenerator.Sea, at + " " + p.Id);
                    Assert.True(Vec3.DistanceXZ(p.Position, m.Spawn) > 4, at);
                }
                RiversReachWater(f, at);
            }
        }

        /// <summary>Every river sample can follow its bed, never climbing more than 2 cm, to the sea or the map edge.</summary>
        private static void RiversReachWater(HeightField f, string at)
        {
            int n = f.Resolution, wet = 0, ok = 0;
            var seen = new bool[n * n]; var q = new Queue<int>();
            for (int i = 0; i < n * n; i++)
            {
                if (f.River[i] == 0) continue;
                wet++;
                int x = i % n, z = i / n;
                bool mouth = x == 0 || z == 0 || x == n - 1 || z == n - 1;
                for (int d = 0; d < 8 && !mouth; d++) { int k = (z + Dirs.Y8[d]) * n + x + Dirs.X8[d]; mouth = f.River[k] == 0 && f.Heights[k] < f.WaterLevel - 0.3; }
                if (mouth) { seen[i] = true; q.Enqueue(i); }
            }
            while (q.Count > 0)
            {
                int c = q.Dequeue(); ok++;
                for (int d = 0; d < 8; d++)
                {
                    int x = c % n + Dirs.X8[d], z = c / n + Dirs.Y8[d];
                    if (x < 0 || z < 0 || x >= n || z >= n) continue;
                    int k = z * n + x;
                    if (f.River[k] == 0 || seen[k] || f.Heights[k] < f.Heights[c] - 0.02) continue;
                    seen[k] = true; q.Enqueue(k);
                }
            }
            Assert.True(wet > 50, at + ": no river");
            Assert.True(ok >= wet * 0.97, at + ": only " + ok + " of " + wet + " river samples drain");
        }

        [Fact]
        public void ErosionStaysFiniteAndInRange()
        {
            var f = new TerrainField(257, 1, 60, 8);
            HeightmapGenerator.Fill(f, "mountain_river", 5, new Rng(5));
            var before = (double[])f.H.Clone();
            var sw = Stopwatch.StartNew();
            double moved = HydraulicErosion.Run(f, 60000, new Rng(6));
            Assert.True(sw.ElapsedMilliseconds < 2000, "erosion took " + sw.ElapsedMilliseconds + " ms");
            Assert.True(moved > 1000);
            double diff = 0;
            for (int i = 0; i < before.Length; i++)
            {
                Assert.False(double.IsNaN(f.H[i]) || double.IsInfinity(f.H[i]));
                Assert.InRange(f.H[i], 0, 60);
                diff = Math.Max(diff, Math.Abs(f.H[i] - before[i]));
            }
            Assert.InRange(diff, 0.5, 30);
        }

        [Fact]
        public void PoissonKeepsMinimumDistanceAndCoversTheArea()
        {
            List<Vec3> p = PoissonDisk.Sample(100, 60, 2.5, new Rng(4));
            Assert.InRange(p.Count, (int)(0.6 * 6000 / 6.25), (int)(0.9 * 6000 / 6.25));
            for (int i = 0; i < p.Count; i++)
            {
                Assert.True(p[i].X >= 0 && p[i].X < 100 && p[i].Z >= 0 && p[i].Z < 60);
                for (int j = 0; j < i; j++) Assert.True(Vec3.DistanceXZ(p[i], p[j]) >= 2.5);
            }
            List<Vec3> half = PoissonDisk.Sample(100, 60, 2.5, new Rng(4), (x, y) => x < 50 ? 0 : 0.25);
            foreach (Vec3 a in half) Assert.True(a.X >= 50);
            Assert.InRange(half.Count, 60, 140); // a quarter of the density on half the area
            Assert.Equal(100, PoissonDisk.Sample(100, 60, 2.5, new Rng(4), null, 100).Count);
        }

        [Fact]
        public void VariableRadiusRespectsTheLargerDemand()
        {
            List<Vec3> p = PoissonDisk.SampleVariable(60, 60, 1, 5, new Rng(9), (x, y) => 1 + 4 * x / 60);
            for (int i = 0; i < p.Count; i++) for (int j = 0; j < i; j++) Assert.True(Vec3.DistanceXZ(p[i], p[j]) >= Math.Max(p[i].Y, p[j].Y));
        }

        [Fact]
        public void PlayerWithWeakLegsGetsGentlerTrails()
        {
            LevelSpec s = Spec("mountain_river");
            s.PlayerProfile = new PlayerProfile { MaxSlopeDegrees = 25 };
            MapData m = new TerrainGenerator().Generate(s, 2);
            Assert.True(m.Stats["trail_max_slope_deg"] < 25, m.Stats["trail_max_slope_deg"].ToString());
        }

        [Fact]
        public void OtherSizesWorkAndBadSpecsAreRejected()
        {
            Assert.NotNull(new TerrainGenerator().Generate(Spec("island", 1, 129, 256), 1).Terrain);
            Assert.NotNull(new TerrainGenerator().Generate(Spec("mountain_river", 1, 129, 128), 1).Terrain);
            Assert.NotNull(new TerrainGenerator().Generate(Spec("plains", 0, 129, 512), 1).Terrain);
            Assert.Throws<SpecException>(() => new TerrainGenerator().Generate(Spec("island", 1, 200), 1));
            Assert.Throws<SpecException>(() => new TerrainGenerator().Generate(Spec("moon"), 1));
        }

        [Fact]
        public void VegetationScalesWithDensityAndTime()
        {
            LevelSpec s = Spec("forest_hills");
            var sw = Stopwatch.StartNew();
            MapData a = new TerrainGenerator().Generate(s, 1);
            Assert.True(sw.ElapsedMilliseconds < 6000, sw.ElapsedMilliseconds + " ms");
            Assert.InRange(a.Placements.Count, 1500, 5000);
            s.Terrain.VegetationDensity = 0.3;
            Assert.True(new TerrainGenerator().Generate(s, 1).Placements.Count < a.Placements.Count * 0.5);
        }
    }
}
