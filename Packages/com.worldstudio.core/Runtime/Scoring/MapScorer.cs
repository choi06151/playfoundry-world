using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    public sealed class ScoreCard
    {
        public string Note { get; set; } = "Relative index for comparing candidates of the same spec. It does not measure fun.";
        public bool Accepted { get; set; }
        /// <summary>0..100; 0 when a hard check failed.</summary>
        public double Total { get; set; }
        public double WeightedBeforeGate { get; set; }
        public SortedDictionary<string, double> Metrics { get; set; } = new SortedDictionary<string, double>(StringComparer.Ordinal);
        public SortedDictionary<string, double> Weights { get; set; } = new SortedDictionary<string, double>(StringComparer.Ordinal);
        public List<string> Reasons { get; set; } = new List<string>();
    }

    public static class MapScorer
    {
        public static readonly string[] Names = { "connectivity", "gameplay_validity", "player_flow", "exploration", "encounter_quality", "visual_quality", "performance", "design_intent" };
        public static SortedDictionary<string, double> Weights(LevelSpec spec)
        {
            double[] w = { 15, 20, 15, 10, 10, 10, 10, 10 };
            switch (spec.MapType)
            {
                case MapTypes.BossArena: case MapTypes.CombatArena: w = new double[] { 5, 25, 15, 0, 30, 10, 10, 5 }; break;
                case MapTypes.Terrain: case MapTypes.Voxel: case MapTypes.Cave: w = new double[] { 15, 10, 15, 25, 5, 15, 10, 5 }; break;
                case MapTypes.Parkour: case MapTypes.Platformer2D: w = new double[] { 15, 35, 25, 5, 0, 5, 5, 10 }; break;
                case MapTypes.CubeWorld: w = new double[] { 25, 25, 15, 15, 0, 5, 5, 10 }; break;
            }
            var d = new SortedDictionary<string, double>(StringComparer.Ordinal); for (int i = 0; i < 8; i++) d[Names[i]] = w[i];
            if (spec.ScoringWeights != null) foreach (var k in spec.ScoringWeights) { if (!d.ContainsKey(k.Key)) throw new SpecException("scoring_weights: unknown metric '" + k.Key + "'. Known: " + string.Join(", ", Names)); if (k.Value < 0) throw new SpecException("scoring_weights." + k.Key + " must not be negative."); d[k.Key] = k.Value; }
            double sum = d.Values.Sum(); if (sum <= 0) throw new SpecException("scoring_weights add up to zero."); foreach (string n in Names) d[n] = Num.R(d[n] / sum); return d;
        }

        private static double Pass(QaReport q, Func<QaCheck, bool> f) { var c = q.Checks.Where(f).ToList(); return c.Count == 0 ? 1 : c.Count(k => k.Status == "pass") / (double)c.Count; }
        /// <summary>1 inside [a,b], falling linearly to 0 over the width of slack on either side.</summary>
        private static double Band(double v, double a, double b, double slack) { return v >= a && v <= b ? 1 : Num.Clamp01(1 - (v < a ? a - v : v - b) / slack); }

        public static ScoreCard Score(MapData map, LevelSpec spec, QaReport q, PlaytestReport pt = null)
        {
            var s = new ScoreCard { Weights = Weights(spec) }; var g = map.Graph; int n = Math.Max(1, g.Nodes.Count); var m = s.Metrics;
            m["connectivity"] = Pass(q, c => c.Category == "structural" || c.Id == "goal.reachable" || c.Id == "content.reachable");
            m["gameplay_validity"] = Pass(q, c => c.Category == "gameplay" && !c.Id.StartsWith("encounter") && !c.Id.StartsWith("playtime") || c.Id == "softlock.free" || c.Id.StartsWith("jump"));

            double loops = g.Edges.Count - g.Nodes.Count + 1, per10 = loops / n * 10; double flow = Pass(q, c => c.Id.StartsWith("path.") || c.Id == "enemy.mobility" || c.Id == "checkpoint.spacing");
            if (map.CubeWorld != null) flow = q.Val("cube.start_region", 0.5); else if (map.Platforms != null) flow = 0.5 * q.Val("jump.simulated", 0.5) + 0.5 * Rising(map);
            else if (map.Grid != null && n >= 5) { var idx = new Dictionary<string, int>(); for (int i = 0; i < g.Nodes.Count; i++) idx[g.Nodes[i].Id] = i; var art = GraphAlgorithms.ArticulationPoints(GraphAlgorithms.Adjacency(n, g.Edges.Select(e => new IndexEdge(idx[e.From], idx[e.To], 1)))); double straight = Directness(map); flow = 0.4 * flow + 0.25 * Band(per10, 0.6, 3, 1.5) + 0.15 * (1 - art.Count / (double)n) + 0.2 * Band(straight, 1.15, 2.8, 1.2); }
            m["player_flow"] = flow;

            int side = g.Nodes.Count(k => !k.Critical), roles = g.Nodes.Select(k => k.Role).Distinct().Count(); double opt = side / (double)n;
            m["exploration"] = map.Grid != null && map.Platforms == null ? 0.4 * Band(opt, 0.3, 0.6, 0.3) + 0.3 * q.Val("reward.side_rooms", side > 0 ? 0.5 : 0) + 0.3 * Num.Clamp01(roles / 7.0) : map.Terrain != null || map.Voxels != null ? 0.5 * Num.Clamp01(g.Nodes.Count(k => k.Role != Roles.Start && k.Role != Roles.Goal) / 4.0) + 0.5 * Num.Clamp01(Spread(map)) : Num.Clamp01(opt * 2);
            double fight = Pass(q, c => c.Id.StartsWith("encounter") || c.Id.StartsWith("boss") || c.Id.StartsWith("pacing")); var fights = map.Encounters.Where(e => e.Kind != "boss").ToList();
            if (fights.Count > 1) { double variety = map.Placements.Where(p => p.Kind == Kinds.Enemy).Select(p => p.Type).Distinct().Count() / 5.0; fight = 0.6 * fight + 0.2 * Num.Clamp01(variety) + 0.2 * Num.Clamp01(q.Val("encounter.budget_fill", 1)); }
            var dod = q.Checks.Where(c => c.Id.StartsWith("boss.dodge")).ToList(); if (dod.Count > 0) fight = 0.5 * fight + 0.5 * dod.Average(c => c.Value ?? 0); m["encounter_quality"] = spec.Gameplay.CombatEnabled ? fight : 1;
            bool decorated = q.Checks.Any(c => c.Category == "visual"); m["visual_quality"] = decorated ? Pass(q, c => c.Category == "visual") : 0.5; if (!decorated) s.Reasons.Add("visual_quality is a neutral 0.5: the map is still graybox.");
            m["performance"] = Pass(q, c => c.Category == "performance");
            double intent = Pass(q, c => c.Id == "spec.room_counts" || c.Id == "biomes.present"); var pl = q.Find("playtime.ratio"); if (pl != null) intent = 0.5 * intent + 0.5 * Band(pl.Value ?? 1, 0.8, 1.25, 0.6); var al = q.Find("pacing.alternation"); if (al != null) intent = 0.7 * intent + 0.3 * Num.Clamp01((al.Value ?? 0) / 0.8); m["design_intent"] = intent;

            double t = 0; foreach (string k in Names) { m[k] = Num.R(Num.Clamp01(m[k])); t += m[k] * s.Weights[k]; } s.WeightedBeforeGate = Num.R(t * 100, 2); s.Accepted = q.Passed && (pt == null || pt.Passed); s.Total = s.Accepted ? s.WeightedBeforeGate : 0;
            foreach (var c in q.Checks.Where(c => c.Status != "pass")) s.Reasons.Add((c.Hard ? "HARD " : "") + c.Id + ": " + c.Message + (c.Value.HasValue ? " (" + c.Value + ", wanted " + c.Threshold + ")" : "")); if (pt != null) foreach (var r in pt.Runs.Where(r => !r.Success)) s.Reasons.Add("playtest " + r.Bot + ": " + r.Failure); return s;
        }

        /// <summary>Walking distance start to goal over straight distance: 1 is a corridor, very high is a maze.</summary>
        private static double Directness(MapData map) { double len = 0; for (int i = 1; i < map.Graph.CriticalPath.Count; i++) { string a = map.Graph.CriticalPath[i - 1], b = map.Graph.CriticalPath[i]; len += Vec3.DistanceXZ(map.Graph.Node(a).Center, map.Graph.Node(b).Center); } return len / Math.Max(1, Vec3.DistanceXZ(map.Spawn, map.Goal)); }
        /// <summary>Correlation-like share of increasing stretch between sections.</summary>
        private static double Rising(MapData map) { var v = map.Stats.Where(k => k.Key.StartsWith("jump.")).Select(k => k.Value).ToList(); if (v.Count < 6) return 0.5; int h = v.Count / 3; double a = v.Take(h).Average(), b = v.Skip(v.Count - h).Average(); return Num.Clamp01((b - a) / 0.25); }
        private static double Spread(MapData map) { double w = Math.Max(1, map.BoundsMax.X - map.BoundsMin.X); var c = map.Graph.Nodes.Select(k => k.Center).ToList(); if (c.Count < 2) return 0; return ((c.Max(p => p.X) - c.Min(p => p.X)) + (c.Max(p => p.Z) - c.Min(p => p.Z))) / (1.2 * w); }
    }
}
