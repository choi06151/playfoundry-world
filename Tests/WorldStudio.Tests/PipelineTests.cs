using System;
using System.Collections.Generic;
using System.Linq;
using WorldStudio.Core;
using Xunit;
using Xunit.Abstractions;

namespace WorldStudio.Tests
{
    using Json = WorldStudio.Core.Json;

    public class PipelineTests
    {
        private readonly ITestOutputHelper _out; public PipelineTests(ITestOutputHelper o) { _out = o; }

        [Theory]
        [InlineData("tilemap_dungeon")] [InlineData("tilemap_wfc")] [InlineData("platformer_2d")] [InlineData("dungeon")] [InlineData("cave")] [InlineData("boss_arena")]
        [InlineData("combat_arena")] [InlineData("voxel_world")] [InlineData("natural_terrain")] [InlineData("parkour")] [InlineData("cube_world")]
        public void SameSpecGivesTheSameMapWhateverTheParallelism(string t)
        {
            var a = T.Spec(t, 4242); a.Generation.CandidateCount = 3; a.Generation.TopK = 1; a.Generation.Parallelism = 1; var b = T.Spec(t, 4242); b.Generation.CandidateCount = 3; b.Generation.TopK = 1; b.Generation.Parallelism = 3;
            var ra = StudioPipeline.Run(a); var rb = StudioPipeline.Run(b); Assert.NotNull(ra.Map);
            // spec_hash covers the parallelism setting, everything else must match
            ra.Map.Generator.SpecHash = rb.Map.Generator.SpecHash = null; Assert.Equal(ra.Map.ContentHash(), rb.Map.ContentHash());
            var c = T.Spec(t, 4243); c.Generation = a.Generation; var rc = StudioPipeline.Run(c); rc.Map.Generator.SpecHash = null; Assert.NotEqual(ra.Map.ContentHash(), rc.Map.ContentHash());
        }

        [Fact]
        public void MapDataSurvivesJson()
        {
            foreach (var t in new[] { "dungeon", "parkour", "cube_world", "platformer_2d" }) { var m = T.Decorated(T.Spec(t, 5)); var n = Json.Read<MapData>(Json.Write(m)); Assert.Equal(m.ContentHash(), n.ContentHash()); }
        }

        [Fact]
        public void DungeonsHoldOverManySeeds()
        {
            int bad = 0, n = 60; var why = new List<string>();
            for (int seed = 1; seed <= n; seed++)
            {
                var spec = T.Spec("dungeon", seed); MapData m;
                try { m = T.Decorated(spec); } catch (GenerationException e) { bad++; why.Add(seed + ": " + e.Message); continue; }
                // independent checks
                var f = T.FloodWithKeys(m); Assert.Contains(T.CellIndex(m, m.Goal), f);
                foreach (var p in m.Placements.Where(p => !Kinds.IsDecoration(p.Kind))) Assert.True(f.Contains(T.CellIndex(m, p.Position)), "seed " + seed + ": " + p.Id + " unreachable");
                for (int i = 0; i < m.Grid.Cells.Length; i++) if (CellType.IsOpen(m.Grid.Cells[i])) Assert.True(f.Contains(i), "seed " + seed + ": isolated floor");
                Assert.DoesNotContain(T.CellIndex(m, m.Goal), T.Flood(m, new HashSet<string>())); // the lock really gates the goal
                Assert.Equal(15, m.Graph.Nodes.Count); foreach (var role in new[] { Roles.Boss, Roles.Shop, Roles.Secret, Roles.Treasure }) Assert.Single(m.Graph.Nodes, k => k.Role == role);
                var q = MapValidator.Run(m, spec, false); if (!q.Passed) { bad++; why.Add(seed + ": " + string.Join("; ", q.Checks.Where(c => c.Hard && c.Status != "pass").Select(c => c.Id))); }
            }
            _out.WriteLine(string.Join("\n", why)); Assert.True(bad <= n / 10, bad + " of " + n + " single candidates rejected:\n" + string.Join("\n", why));
        }

        [Fact]
        public void DirectedLayoutIsFollowed()
        {
            var s = T.Spec("dungeon", 3); s.GenerationMode = "ai_directed"; s.Layout.RoomCount = 5; s.Layout.CriticalPathLength = 0;
            s.Directed = new DirectedLayout { Rooms = { new DirectedRoom { Id = "gate", Role = "start", Critical = true }, new DirectedRoom { Id = "hall", Role = "combat", Critical = true }, new DirectedRoom { Id = "crypt", Role = "key" }, new DirectedRoom { Id = "throne", Role = "boss", Critical = true }, new DirectedRoom { Id = "vault", Role = "secret" } },
                Links = { new DirectedLink { From = "gate", To = "hall" }, new DirectedLink { From = "hall", To = "crypt" }, new DirectedLink { From = "hall", To = "throne", Kind = "locked", KeyRoom = "crypt" }, new DirectedLink { From = "crypt", To = "vault", Kind = "secret" } } };
            var r = StudioPipeline.Run(s); Assert.True(r.Success, r.Message); Assert.Equal(new[] { "crypt", "gate", "hall", "throne", "vault" }, r.Map.Graph.Nodes.Select(n => n.Id).OrderBy(x => x, StringComparer.Ordinal)); Assert.Equal("locked", r.Map.Graph.Edges.Single(e => e.To == "throne" || e.From == "throne").Kind);
        }

        [Theory] [InlineData("bsp")] [InlineData("random_walk")] [InlineData("mission_graph")]
        public void EveryDungeonAlgorithmWorks(string a) { var s = T.Spec("dungeon", 8); s.Layout.Algorithm = a; s.Generation.CandidateCount = 4; var r = StudioPipeline.Run(s); Assert.Equal(a, r.Map.Generator.Id); Assert.True(r.Success, r.Message); }

        [Fact]
        public void WeakPlayerGetsShorterJumps()
        {
            var strong = T.Spec("parkour", 9); var weak = T.Spec("parkour", 9); weak.PlayerProfile = new PlayerProfile { MovementSpeed = 4, JumpHeight = 1.2 };
            Func<MapData, double> gap = m => Enumerable.Range(1, m.Platforms.Count - 1).Average(i => PlatformNav.Gap(m.Platforms[i - 1], m.Platforms[i])); var ms = T.Decorated(strong); var mw = T.Decorated(weak); Assert.True(gap(mw) < gap(ms) * 0.7);
            // the strong course must be rejected for the weak player
            ms.Player = weak.PlayerProfile; Assert.False(MapValidator.Run(ms, weak, true).Passed);
        }

        [Fact] public void ImpossibleSpecsAreRefused()
        {
            var s = T.Spec("dungeon"); s.MapType = "city"; Assert.Throws<SpecException>(() => StudioPipeline.Run(s)); s = T.Spec("dungeon"); s.Layout.RoomCount = 4; Assert.ThrowsAny<Exception>(() => { var r = StudioPipeline.Run(s); if (r.Map == null || !r.Success) throw new SpecException(r.Message); });
            s = T.Spec("dungeon"); s.PlayerProfile.MovementSpeed = 0; Assert.Throws<SpecException>(() => StudioPipeline.Run(s));
        }

        [Fact] public void TimeBudgetAndCancelStopWork()
        {
            var s = T.Spec("dungeon"); s.Generation.CandidateCount = 200; s.Generation.TimeBudgetSeconds = 0.3; var r = StudioPipeline.Run(s); Assert.True(r.TimeBudgetHit); Assert.NotNull(r.Map);
            using (var c = new System.Threading.CancellationTokenSource(150)) { s = T.Spec("dungeon"); s.Generation.CandidateCount = 500; Assert.ThrowsAny<OperationCanceledException>(() => StudioPipeline.Run(s, null, c.Token)); }
        }
    }

    public class SeedSweepTests
    {
        private readonly ITestOutputHelper _out; public SeedSweepTests(ITestOutputHelper o) { _out = o; }

        [Theory]
        [InlineData("tilemap_dungeon", 60)] [InlineData("cave", 40)] [InlineData("boss_arena", 60)] [InlineData("combat_arena", 40)] [InlineData("parkour", 60)] [InlineData("cube_world", 40)] [InlineData("platformer_2d", 20)] [InlineData("tilemap_wfc", 20)] [InlineData("voxel_world", 12)] [InlineData("natural_terrain", 8)]
        public void MostSingleCandidatesPass(string t, int n)
        {
            var why = new System.Collections.Concurrent.ConcurrentBag<string>();
            System.Threading.Tasks.Parallel.For(1, n + 1, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, seed =>
            {
                var spec = T.Spec(t, seed); MapData m; try { m = T.Decorated(spec); } catch (GenerationException e) { why.Add(seed + ": " + e.Message); return; }
                if (m.Grid != null && m.Grid.Plane == "xz") Assert.Contains(T.CellIndex(m, m.Goal), T.FloodWithKeys(m));
                var q = MapValidator.Run(m, spec, false); if (!q.Passed) why.Add(seed + ": " + string.Join("; ", q.Checks.Where(c => c.Hard && c.Status != "pass").Select(c => c.Id + "=" + c.Value)));
            });
            _out.WriteLine(t + ": " + (n - why.Count) + "/" + n + "\n" + string.Join("\n", why)); Assert.True(why.Count <= n * 0.2, string.Join("\n", why));
        }
    }

    /// <summary>Damage a good map in one specific way; the matching check has to notice.</summary>
    public class ValidatorNegativeTests
    {
        private static readonly LevelSpec Spec = T.Spec("dungeon", 21);
        private static readonly string Good = Json.WriteCompact(T.Decorated(Spec));
        private static MapData M() { return Json.Read<MapData>(Good); }
        private static void Fails(MapData m, params string[] ids) { var q = MapValidator.Run(m, Spec, false); Assert.False(q.Passed); Assert.Contains(q.Checks, c => c.Hard && c.Status == "fail" && ids.Contains(c.Id)); }

        [Fact] public void BaselinePasses() { var q = MapValidator.Run(M(), Spec, false); Assert.True(q.Passed, string.Join(";", q.Checks.Where(c => c.Status == "fail").Select(c => c.Id))); }
        [Fact] public void BlockedDoor() { var m = M(); var e = m.Graph.EdgesOf(m.Graph.CriticalPath[0]).Select(k => k.Id).ToList(); foreach (var d in m.Grid.Doors.Where(d => e.Contains(d.Edge))) m.Grid.Cells[d.Y * m.Grid.Width + d.X] = CellType.Wall; Fails(m, "goal.reachable"); }
        [Fact] public void KeyBehindItsOwnLock() { var m = M(); var k = m.Placements.First(p => p.Kind == Kinds.Key); k.Position = m.Graph.First(Roles.Boss).Center; Fails(m, "goal.reachable"); }
        [Fact] public void MissingKey() { var m = M(); m.Placements.RemoveAll(p => p.Kind == Kinds.Key); Fails(m, "goal.reachable"); }
        [Fact] public void RewardInWall() { var m = M(); m.Placements.First(p => p.Kind == Kinds.Treasure).Position = m.BoundsMin; Fails(m, "content.reachable"); }
        [Fact] public void DuplicateIds() { var m = M(); m.Placements[1].Id = m.Placements[0].Id; Fails(m, "ids.unique"); }
        [Fact] public void PitWithoutExit() { var m = M(); var n = m.Graph.First(Roles.Treasure); var c = m.Grid.CellAt(n.Center); if (m.Grid.Level == null) m.Grid.Level = new int[m.Grid.Cells.Length]; m.Grid.Level[c.Y * m.Grid.Width + c.X] -= 40; var q = MapValidator.Run(m, Spec, false); Assert.False(q.Passed); }
        [Fact] public void HoleInOuterWall() { var m = M(); for (int i = 0; i < m.Grid.Cells.Length; i++) if (m.Grid.Cells[i] == CellType.Wall) { m.Grid.Cells[i] = CellType.Void; } Fails(m, "grid.enclosed"); }
        [Fact] public void EnemyAtSpawn() { var m = M(); var e = m.Placements.First(p => p.Kind == Kinds.Enemy); e.Position = m.Spawn; var q = MapValidator.Run(m, Spec, false); Assert.Contains(q.Checks, c => c.Status == "fail" && c.Id.StartsWith("encounter.") ); }
        [Fact] public void HardFailureOverridesTheScore() { var m = M(); m.Placements.RemoveAll(p => p.Kind == Kinds.Key); var s = MapScorer.Score(m, Spec, MapValidator.Run(m, Spec, false)); Assert.False(s.Accepted); Assert.Equal(0, s.Total); Assert.True(s.WeightedBeforeGate > 0); }
        [Fact] public void PlaytestBotAlsoFailsWithoutKey() { var m = M(); m.Placements.RemoveAll(p => p.Kind == Kinds.Key); Assert.False(PlaytestRunner.Run(m, Spec, 1).Passed); }
        [Fact] public void ImpossibleJump() { var s = T.Spec("parkour", 2); var m = T.Decorated(s); Assert.True(MapValidator.Run(m, s, false).Passed); foreach (var p in m.Platforms.Skip(8)) p.Top = new Vec3(p.Top.X + 30, p.Top.Y, p.Top.Z); Assert.False(MapValidator.Run(m, s, false).Passed); Assert.False(PlaytestRunner.Run(m, s, 1).Passed); }
        [Fact] public void UndodgeableBossAttackIsRepaired()
        {
            var s = T.Spec("boss_arena", 4); s.Arena.Attacks = new List<BossAttack> { new BossAttack { Id = "wipe", Shape = "circle", Range = 9, TelegraphSeconds = 0.4 } }; var m = T.Decorated(s); var q = MapValidator.Run(m, s, false); Assert.Contains(q.Checks, c => c.Id.Contains("wipe") && c.Status != "pass");
            var r = StudioPipeline.Run(s); Assert.Contains(r.Repairs, x => x.Contains("slow_boss")); Assert.True(r.Success, r.Message);
        }
    }

    public class CubeTests
    {
        [Fact] public void NeighboursAreMutualAndEveryFaceBorders4Others()
        {
            var m = T.Gray("cube_world", 6); var c = m.CubeWorld; Assert.Equal(54, c.Slots.Count); var by = c.Slots.ToDictionary(s => s.Id);
            foreach (var s in c.Slots) { Assert.Equal(4, s.Neighbors.Distinct().Count()); foreach (var n in s.Neighbors) Assert.Contains(s.Id, by[n].Neighbors); }
            foreach (var f in c.Slots.GroupBy(s => s.Face)) Assert.Equal(4, f.SelectMany(s => s.Neighbors).Select(n => by[n].Face).Where(x => x != f.Key).Distinct().Count());
            foreach (var s in c.Slots) for (int k = 0; k < 4; k++) { var n = by[s.Neighbors[k]]; int back = Array.IndexOf(n.Neighbors, s.Id); Assert.Equal(s.Linked[k], n.Linked[back]); Assert.Equal(s.Linked[k], s.Sockets[k] & n.Sockets[back]); }
        }
        [Fact] public void ScrambleChangesLinksAndStability()
        {
            var a = T.Spec("cube_world", 6); a.CubeWorld.ScrambleMoves = 0; var b = T.Spec("cube_world", 6); b.CubeWorld.ScrambleMoves = 12; var ma = StudioPipeline.GenerateGraybox(a, 6, 0); MapData mb; try { mb = StudioPipeline.GenerateGraybox(b, 6, 0); } catch (GenerationException) { return; }
            Assert.Equal(1, ma.CubeWorld.Stability, 6); Assert.True(ma.CubeWorld.CoreOpen); Assert.True(mb.CubeWorld.Stability < 1); Assert.NotEqual(ma.CubeWorld.EnvironmentState + ma.CubeWorld.Stability, mb.CubeWorld.EnvironmentState + mb.CubeWorld.Stability);
        }
    }
}
