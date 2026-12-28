using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    /// <summary>
    /// Bounded, logged fixes for content problems. Structural failures are not patched: another candidate is cheaper and safer.
    /// </summary>
    public static class MapRepair
    {
        /// <summary>Applies one round of fixes for the failed checks. Returns descriptions; empty = nothing applicable.</summary>
        public static List<string> Apply(MapData map, LevelSpec spec, QaReport q, int round)
        {
            var log = new List<string>(); var done = new HashSet<string>();
            foreach (var c in q.Checks.Where(c => c.Status != "pass" && c.Repair != null).OrderByDescending(c => c.Hard).ToList())
            {
                string key = c.Repair + "|" + (c.Repair == "slow_boss" ? string.Join(",", c.Subjects ?? new List<string>()) : ""); if (!done.Add(key)) continue; string r = One(map, spec, c, round); if (r != null) log.Add("round " + round + " " + c.Id + " -> " + c.Repair + ": " + r);
            }
            map.History.AddRange(log); return log;
        }

        private static string One(MapData map, LevelSpec spec, QaCheck c, int round)
        {
            var sub = c.Subjects ?? new List<string>();
            switch (c.Repair)
            {
                case "remove_props": { int n = map.Placements.RemoveAll(p => sub.Contains(p.Id) && Kinds.IsDecoration(p.Kind)); return n > 0 ? "removed " + n + " props" : null; }
                case "clear_path":
                {
                    if (map.Grid == null || map.Grid.Plane == "xy") return null; var bare = new GridNav(map, map.Player.CharacterRadius, false); var path = Pathfinder.AStar(bare, bare.Nearest(map.Spawn), bare.Nearest(map.Goal), null, true); if (!path.Found) return null;
                    int n = map.Placements.RemoveAll(p => p.Blocks && Kinds.IsDecoration(p.Kind) && path.Nodes.Any(i => Vec3.DistanceXZ(bare.Position(i), p.Position) < p.Radius + map.Player.CharacterRadius * 2.5)); return n > 0 ? "removed " + n + " solid props from the main route" : null;
                }
                case "clear_room":
                {
                    var rooms = new HashSet<string>(sub.Select(s => { var p = map.Placements.Find(k => k.Id == s); return p != null ? p.Room : s; })); var cand = map.Placements.Where(p => p.Blocks && p.Kind == Kinds.Prop && rooms.Contains(p.Room)).OrderByDescending(p => p.Radius).ThenBy(p => p.Id, StringComparer.Ordinal).Take(2 + round * 2).ToList(); foreach (var p in cand) map.Placements.Remove(p); return cand.Count > 0 ? "removed " + cand.Count + " solid props in " + string.Join(",", rooms) : null;
                }
                case "move_content":
                {
                    var nav = NavFactory.For(map); var pr = Progression.Analyse(map, nav); int moved = 0; foreach (string id in sub) { var p = map.Placements.Find(k => k.Id == id); if (p == null) continue; int best = -1; double bd = 1e9; for (int i = 0; i < nav.Count; i++) { if (!pr.ReachableWithAll[i]) continue; double d = Vec3.Distance(nav.Position(i), p.Position); if (d < bd) { bd = d; best = i; } } if (best >= 0 && bd < 40) { p.Position = nav.Position(best).Rounded(); moved++; } } return moved > 0 ? "moved " + moved + " objects to reachable ground" : null;
                }
                case "drop_enemy":
                {
                    int n = 0; foreach (string id in sub) { var e = map.Placements.Find(p => p.Id == id && p.Kind == Kinds.Enemy); if (e == null) continue; map.Placements.Remove(e); n++; foreach (var k in map.Encounters) if (k.Enemies.Remove(id)) k.Threat = Num.R(k.Enemies.Sum(i => map.Placements.Find(p => p.Id == i).Params["threat"])); } map.Encounters.RemoveAll(k => k.Enemies.Count == 0); return n > 0 ? "removed " + n + " enemies too close to an entrance" : null;
                }
                case "slow_boss":
                {
                    var enc = map.Encounters.Find(k => k.Kind == "boss"); if (enc == null) return null; var a = enc.Attacks.Find(k => sub.Contains(k.Id)); if (a == null || a.TelegraphSeconds >= 1.8) return null; var boss = map.Placements.Find(k => k.Kind == Kinds.Boss); if (boss == null) return null;
                    // straight to the shortest warning that is fair, instead of one step per round
                    do a.TelegraphSeconds = Num.R(a.TelegraphSeconds + 0.1, 2); while (a.TelegraphSeconds < 1.8 && DodgeAnalysis.Run(map, enc.Room, new List<BossAttack> { a }, boss.Radius).Any(k => k.WithDash < 0.9 || k.WithoutDash < 0.35)); return a.Id + " telegraph raised to " + a.TelegraphSeconds + " s";
                }
                case "add_checkpoint":
                {
                    var cp = map.Graph.CriticalPath; int since = 0, at = -1; for (int i = 1; i < cp.Count; i++) { since = map.Placements.Any(p => p.Kind == Kinds.Checkpoint && p.Room == cp[i]) ? 0 : since + 1; if (since >= 3 && map.Graph.Node(cp[i]).Role != Roles.Boss) { at = i; break; } } if (at < 0) return null;
                    var nav = NavFactory.For(map); var sp = new SpotFinder(map, nav); var n = map.Graph.Node(cp[at]); int k = sp.Best(n, 0.5, 1.2, new Rng(map.Seed).Fork("repair", round), p => -Vec3.DistanceXZ(p, n.Center)); if (k < 0) return null; var c2 = map.Place(Kinds.Checkpoint, "bonfire", nav.Position(k), 0, n.Id); c2.Radius = 0.6; c2.Height = 0.8; return "checkpoint added in " + n.Id;
                }
                case "redecorate": EnvironmentStage.Apply(map, spec, Hash.CandidateSeed(map.Seed, 7000 + round)); return "environment rebuilt with another sub-seed";
                case "trim_lights": { int b = (spec.Performance.Budget ?? new PerformanceBudget()).MaxRealtimeLights; if (map.Lighting == null || map.Lighting.Lights.Count <= b) return null; map.Lighting.Lights.RemoveRange(b, map.Lighting.Lights.Count - b); return "lights cut to " + b; }
                case "thin_vegetation": { int k = 0, n = map.Placements.RemoveAll(p => p.Kind == Kinds.Vegetation && k++ % 3 == 0); return n > 0 ? "removed every third plant (" + n + ")" : null; }
            }
            return null;
        }
    }
}
