using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace WorldStudio.Core
{
    public static class Generators
    {
        private static readonly List<IMapGenerator> All = new List<IMapGenerator>
        {
            new MissionDungeonGenerator(), new SpaceFirstDungeonGenerator("bsp"), new SpaceFirstDungeonGenerator("random_walk"), new CaveGenerator(), new ArenaGenerator(),
            new ParkourGenerator(), new CubeWorldGenerator(), new TerrainGenerator(), new VoxelGenerator(), new WfcTilemapGenerator(), new Platformer2DGenerator()
        };
        /// <summary>Plugins: a game can add or replace generators.</summary>
        public static void Register(IMapGenerator g) { lock (All) { All.RemoveAll(k => k.Id == g.Id); All.Add(g); } }
        public static IReadOnlyList<IMapGenerator> List() { lock (All) return All.ToList(); }
        public static IMapGenerator For(LevelSpec spec)
        {
            lock (All)
            {
                string a = spec.Layout.Algorithm;
                if (!string.IsNullOrEmpty(a)) { var g = All.Find(k => k.Id == a && k.MapTypes.Contains(spec.MapType)); if (g != null) return g; throw new SpecException("layout.algorithm '" + a + "' does not support map_type '" + spec.MapType + "'. Options: " + string.Join(", ", All.Where(k => k.MapTypes.Contains(spec.MapType)).Select(k => k.Id))); }
                var d = All.Find(k => k.MapTypes.Contains(spec.MapType)); if (d != null) return d; throw new SpecException("Unknown map_type '" + spec.MapType + "'. Supported: " + string.Join(", ", All.SelectMany(k => k.MapTypes).Distinct()));
            }
        }
    }

    public sealed class CandidateSummary
    {
        public int Index { get; set; }
        public long Seed { get; set; }
        public string Hash { get; set; }
        public string Generator { get; set; }
        public ScoreCard Score { get; set; }
        public string Error { get; set; }
        public double Milliseconds { get; set; }
        public int HardFailures { get; set; }
        [Newtonsoft.Json.JsonIgnore] public MapData Map;
        [Newtonsoft.Json.JsonIgnore] public QaReport Qa;
    }

    public sealed class PipelineResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public List<CandidateSummary> Candidates { get; set; } = new List<CandidateSummary>();
        public int ChosenIndex { get; set; } = -1;
        public List<string> Repairs { get; set; } = new List<string>();
        public int RepairRounds { get; set; }
        /// <summary>True when the time budget stopped work early; the result may then differ between runs.</summary>
        public bool TimeBudgetHit { get; set; }
        public SortedDictionary<string, double> StageMilliseconds { get; set; } = new SortedDictionary<string, double>(StringComparer.Ordinal);
        [Newtonsoft.Json.JsonIgnore] public MapData Graybox;
        [Newtonsoft.Json.JsonIgnore] public MapData Map;
        public ScoreCard Score { get; set; }
        [Newtonsoft.Json.JsonIgnore] public QaReport Qa;
        [Newtonsoft.Json.JsonIgnore] public PlaytestReport Playtest;
    }

    /// <summary>Generate - evaluate - select - decorate - repair - revalidate. Same resolved spec and versions give the same map.</summary>
    public static class StudioPipeline
    {
        public const string Version = "0.1.0";

        public static void CheckSpec(LevelSpec s)
        {
            if (s.PlayerProfile == null) s.PlayerProfile = new PlayerProfile(); var p = s.PlayerProfile; var bad = new List<string>(); if (!string.IsNullOrEmpty(s.Environment.Look) && s.Environment.Look != Looks.Plain) Looks.Preset(s.Environment.Look);
            if (!(p.MovementSpeed > 0)) bad.Add("player_profile.movement_speed must be > 0"); if (!(p.Gravity > 0)) bad.Add("player_profile.gravity must be > 0"); if (!(p.CharacterRadius > 0) || p.CharacterRadius > 3) bad.Add("player_profile.character_radius must be in (0, 3]"); if (p.JumpHeight < 0) bad.Add("player_profile.jump_height must be >= 0"); if (p.DashDistance < 0) bad.Add("player_profile.dash_distance must be >= 0"); if (p.DashDistance > 0 && !(p.DashDuration > 0)) bad.Add("player_profile.dash_duration must be > 0 when dash_distance is set"); if (!(p.StepHeight > 0)) bad.Add("player_profile.step_height must be > 0"); if (!(p.ReachSafety > 0 && p.ReachSafety <= 1)) bad.Add("player_profile.reach_safety must be in (0, 1]");
            if (!(s.Layout.CellSize > 0)) bad.Add("layout.cell_size must be > 0"); if (s.Layout.RoomCount < 1 || s.Layout.RoomCount > 200) bad.Add("layout.room_count must be 1..200"); if (s.Generation.CandidateCount < 1 || s.Generation.CandidateCount > 512) bad.Add("generation.candidate_count must be 1..512"); if (s.Generation.MaxRepairIterations < 0 || s.Generation.MaxRepairIterations > 20) bad.Add("generation.max_repair_iterations must be 0..20"); if (s.Gameplay.Difficulty < 0 || s.Gameplay.Difficulty > 1) bad.Add("gameplay.difficulty must be 0..1"); if (s.Camera == null) s.Camera = new CameraProfile(); if (bad.Count > 0) throw new SpecException("Invalid spec: " + string.Join("; ", bad)); MapScorer.Weights(s); Generators.For(s); Styles.Resolve(s);
        }

        /// <summary>Hash of everything that influences the output, engine and output switches excluded.</summary>
        public static string SpecHash(LevelSpec s) { var c = Json.Read<LevelSpec>(Json.WriteCompact(s)); c.Output = null; c.TargetEngine = null; c.TargetPlatform = null; return Hash.Sha256(Json.WriteCompact(c)).Substring(0, 16); }

        /// <summary>One structural map with gameplay content, not decorated (the graybox).</summary>
        public static MapData GenerateGraybox(LevelSpec spec, long seed, int index)
        {
            var m = Generators.For(spec).Generate(spec, seed); m.Generator.CandidateIndex = index; GameplayStage.Apply(m, spec, seed);
            if (m.Grid != null && m.Grid.Tiles == null) AutoTiler.Apply(m.Grid, "blob"); return m;
        }

        public static List<CandidateSummary> GenerateCandidates(LevelSpec spec, PipelineResult res, Action<string, double> progress, CancellationToken cancel, IReadOnlyList<CandidateSummary> prior = null, Action<CandidateSummary> onCandidate = null)
        {
            int n = spec.GenerationMode == "ai_directed" && spec.Directed == null ? Math.Max(1, spec.Generation.CandidateCount) : spec.Generation.CandidateCount; var list = new CandidateSummary[n]; var sw = Stopwatch.StartNew(); int done = 0; int par = spec.Generation.Parallelism > 0 ? spec.Generation.Parallelism : Math.Min(8, Math.Max(1, Environment.ProcessorCount)); bool hit = false; if (spec.MapType == MapTypes.Voxel || spec.MapType == MapTypes.Terrain) par = Math.Min(par, 4);
            Parallel.For(0, n, new ParallelOptions { MaxDegreeOfParallelism = par, CancellationToken = cancel }, i =>
            {
                var c = new CandidateSummary { Index = i, Seed = Hash.CandidateSeed(spec.Seed, i) }; list[i] = c; var old = prior == null ? null : prior.FirstOrDefault(k => k.Index == i && k.Seed == c.Seed && (k.Score != null || (k.Error != null && !k.Error.StartsWith("skipped")))); if (old != null) { list[i] = old; if (progress != null) progress("candidates", Interlocked.Increment(ref done) / (double)n); return; } if (i > 0 && sw.Elapsed.TotalSeconds > spec.Generation.TimeBudgetSeconds) { c.Error = "skipped: time budget"; hit = true; return; } var t = Stopwatch.StartNew();
                try { c.Map = GenerateGraybox(spec, c.Seed, i); c.Generator = c.Map.Generator.Id + "@" + c.Map.Generator.Version; c.Qa = MapValidator.Run(c.Map, spec, true); c.Score = MapScorer.Score(c.Map, spec, c.Qa); c.Hash = c.Qa.MapHash; c.HardFailures = c.Qa.HardFailures; }
                catch (SpecException) { throw; } catch (GenerationException e) { c.Error = e.Message; }
                c.Milliseconds = Num.R(t.Elapsed.TotalMilliseconds, 1); if (onCandidate != null) lock (list) onCandidate(c); if (progress != null) progress("candidates", Interlocked.Increment(ref done) / (double)n);
            });
            if (res != null) res.TimeBudgetHit |= hit; return list.ToList();
        }

        /// <param name="prior">Candidate results of an interrupted run; they are not computed again.</param>
        public static PipelineResult Run(LevelSpec spec, Action<string, double> progress = null, CancellationToken cancel = default(CancellationToken), IReadOnlyList<CandidateSummary> prior = null, Action<CandidateSummary> onCandidate = null)
        {
            CheckSpec(spec); string hash = SpecHash(spec); var r = new PipelineResult(); var sw = Stopwatch.StartNew(); Action<string> mark = s => { r.StageMilliseconds[s] = Num.R(sw.Elapsed.TotalMilliseconds, 1); sw.Restart(); };
            try { r.Candidates = GenerateCandidates(spec, r, progress, cancel, prior, onCandidate); } catch (AggregateException e) { var s = e.Flatten().InnerExceptions.OfType<SpecException>().FirstOrDefault(); if (s != null) throw new SpecException(s.Message); throw; }
            mark("1_candidates");
            var ranked = r.Candidates.Where(c => c.Score != null && c.Score.Accepted).OrderByDescending(c => c.Score.Total).ThenBy(c => c.Index).ToList();
            if (ranked.Count == 0)
            {
                // nothing passed: try to repair the least broken one instead of giving up
                ranked = r.Candidates.Where(c => c.Score != null).OrderBy(c => c.HardFailures).ThenByDescending(c => c.Score.WeightedBeforeGate).ThenBy(c => c.Index).ToList();
                if (ranked.Count == 0) { r.Message = "No candidate could be generated: " + r.Candidates.Select(c => c.Error).FirstOrDefault(e => e != null); return r; }
            }
            var finals = new List<PipelineResult>(); int k = Math.Max(1, Math.Min(spec.Generation.TopK, ranked.Count));
            for (int i = 0; i < k; i++)
            {
                cancel.ThrowIfCancellationRequested(); if (progress != null) progress("finish", i / (double)k); var c = ranked[i]; if (c.Map == null) c.Map = GenerateGraybox(spec, c.Seed, c.Index); var f = new PipelineResult { ChosenIndex = c.Index, Graybox = c.Map }; f.Map = c.Map.Clone(); f.Map.Generator.SpecHash = hash; EnvironmentStage.Apply(f.Map, spec, c.Seed); f.Qa = MapValidator.Run(f.Map, spec, false); f.Score = MapScorer.Score(f.Map, spec, f.Qa);
                for (int round = 1; round <= spec.Generation.MaxRepairIterations; round++)
                {
                    if (f.Qa.Checks.All(q => q.Status == "pass" || q.Repair == null)) break; var snap = f.Map.Clone(); var log = MapRepair.Apply(f.Map, spec, f.Qa, round); if (log.Count == 0) break; f.RepairRounds = round; var q2 = MapValidator.Run(f.Map, spec, false); var s2 = MapScorer.Score(f.Map, spec, q2);
                    // only a real improvement is kept; the next round tries another variant from the last good state
                    bool better = q2.HardFailures < f.Qa.HardFailures || (q2.HardFailures == f.Qa.HardFailures && (q2.Warnings < f.Qa.Warnings || (q2.Warnings == f.Qa.Warnings && s2.WeightedBeforeGate > f.Score.WeightedBeforeGate + 1e-9)));
                    if (!better) { f.Map = snap; f.Repairs.Add("round " + round + " discarded, no improvement: " + string.Join("; ", log)); continue; }
                    f.Repairs.AddRange(log); f.Qa = q2; f.Score = s2;
                }
                f.Playtest = PlaytestRunner.Run(f.Map, spec, c.Seed); f.Score = MapScorer.Score(f.Map, spec, f.Qa, f.Playtest); finals.Add(f);
            }
            mark("2_finish"); var best = finals.OrderByDescending(f => f.Score.Accepted).ThenByDescending(f => f.Score.WeightedBeforeGate).ThenBy(f => f.ChosenIndex).First();
            r.ChosenIndex = best.ChosenIndex; r.Map = best.Map; r.Graybox = best.Graybox; r.Graybox.Generator.SpecHash = hash; r.Qa = best.Qa; r.Playtest = best.Playtest; r.Score = best.Score; r.Repairs = best.Repairs; r.RepairRounds = best.RepairRounds; r.Success = best.Score.Accepted; r.Message = r.Success ? "Accepted candidate " + r.ChosenIndex + " with score " + r.Score.Total : "Best candidate still fails: " + string.Join("; ", r.Score.Reasons.Where(s => s.StartsWith("HARD") || s.StartsWith("playtest"))); if (progress != null) progress("done", 1); return r;
        }
    }
}
