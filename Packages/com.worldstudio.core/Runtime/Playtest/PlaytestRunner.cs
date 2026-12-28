using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    public sealed class PlaytestRun
    {
        /// <summary>goal_runner | completionist | stress | combat | course | cube_solver</summary>
        public string Bot { get; set; }
        public long Seed { get; set; }
        public bool Success { get; set; }
        public string Evidence { get; set; }
        public double Seconds { get; set; }
        public double Distance { get; set; }
        public int StuckEvents { get; set; }
        public int Dashes { get; set; }
        public int Jumps { get; set; }
        public Dictionary<string, double> Metrics { get; set; } = new Dictionary<string, double>();
        /// <summary>Timestamped log: "12.4 enter room_03".</summary>
        public List<string> Log { get; set; } = new List<string>();
        /// <summary>Position about every half second, for drawing and heatmaps.</summary>
        public List<Vec3> Trace { get; set; } = new List<Vec3>();
        public string Failure { get; set; }
    }

    public sealed class PlaytestReport
    {
        public string ReportVersion { get; set; } = "1.0";
        public string MapHash { get; set; }
        public string LevelName { get; set; }
        public bool Passed { get; set; }
        public string PlayerSource { get; set; }
        public List<PlaytestRun> Runs { get; set; } = new List<PlaytestRun>();
    }

    /// <summary>
    /// Deterministic bots. Grid maps are walked with a moving disc against walls and solid props at 50 Hz; other maps use their movement graph.
    /// This is the studio's own simulation: the Unity play-mode agent is the check against real physics.
    /// </summary>
    public static class PlaytestRunner
    {
        public static PlaytestReport Run(MapData map, LevelSpec spec, long seed, int stressRuns = 3)
        {
            var rep = new PlaytestReport { MapHash = map.ContentHash(), LevelName = map.LevelName, PlayerSource = map.Player.Source };
            if (map.CubeWorld != null) rep.Runs.Add(CubeSolver(map));
            else if (map.Platforms != null) { rep.Runs.Add(Course(map)); }
            else
            {
                var nav = NavFactory.For(map);
                rep.Runs.Add(Walk(map, nav, "goal_runner", Itinerary(map, nav, false), seed)); rep.Runs.Add(Walk(map, nav, "completionist", Itinerary(map, nav, true), seed));
                for (int i = 0; i < stressRuns; i++) rep.Runs.Add(Stress(map, nav, Hash.CandidateSeed(seed, i + 1)));
                if (map.Encounters.Count > 0) rep.Runs.Add(Combat(map));
            }
            // the combat model informs balance; it does not decide whether a level is playable
            rep.Passed = rep.Runs.All(r => r.Success || r.Bot == "combat");
            return rep;
        }

        private sealed class Stop { public int Node; public string Label; public string Gives; }

        /// <summary>Order of visits: nearest reachable useful thing first, picking up keys and solving puzzles as gates demand.</summary>
        private static List<Stop> Itinerary(MapData map, INavGraph nav, bool everything)
        {
            var items = Progression.ItemNodes(map, nav); var held = new HashSet<string>(); var plan = new List<Stop>(); int cur = nav.Nearest(map.Spawn), goal = nav.Nearest(map.Goal);
            var todo = new List<Stop>();
            foreach (var z in map.Puzzles)
            {
                // walk to every lever of the solution, in order
                for (int i = 0; i < z.Solution.Count; i++) { var a = z.Actions.Find(k => k.Id == z.Solution[i]); var p = map.Placements.Find(k => k.Id == a.Placement); if (p != null) todo.Add(new Stop { Node = nav.Nearest(p.Position), Label = "puzzle " + z.Id + " " + a.Id, Gives = i == z.Solution.Count - 1 ? z.Id : "step:" + z.Id }); }
            }
            foreach (var p in map.Placements.Where(p => p.Kind == Kinds.Key && p.Ref != null)) todo.Add(new Stop { Node = nav.Nearest(p.Position), Label = "take " + p.Ref, Gives = p.Ref });
            if (everything)
            {
                foreach (var n in map.Graph.Nodes) if (n.Role != Roles.Start) todo.Add(new Stop { Node = nav.Nearest(n.Center), Label = "visit " + n.Id });
                foreach (var p in map.Placements.Where(p => p.Kind == Kinds.Treasure || p.Kind == Kinds.Checkpoint || p.Kind == Kinds.Shop)) todo.Add(new Stop { Node = nav.Nearest(p.Position), Label = "use " + p.Id });
                todo.RemoveAll(s => s.Node < 0);
            }
            int guard = 0;
            while (guard++ < 2000)
            {
                var direct = Pathfinder.AStar(nav, cur, goal, held); bool want = everything ? todo.Count > 0 : !direct.Found;
                if (!want) break;
                Stop best = null; double bc = double.MaxValue; bool puzzleOpen = false;
                foreach (var s in todo)
                {
                    if (!everything && s.Gives == null) continue;
                    if (s.Label.StartsWith("puzzle ")) { string z = s.Label.Split(' ')[1]; var first = todo.Find(k => k.Label.StartsWith("puzzle " + z + " ")); if (!ReferenceEquals(first, s)) continue; }
                    var pth = Pathfinder.AStar(nav, cur, s.Node, held); if (!pth.Found) continue;
                    double c = pth.Cost - (s.Label.StartsWith("puzzle ") && puzzleOpen ? 1000 : 0); if (c < bc) { bc = c; best = s; }
                }
                if (best == null) break;
                todo.Remove(best); plan.Add(best); cur = best.Node; if (best.Gives != null) held.Add(best.Gives);
            }
            foreach (var s in todo) if (everything) plan.Add(new Stop { Node = -1, Label = "unreachable: " + s.Label });
            plan.Add(new Stop { Node = goal, Label = "goal" }); return plan;
        }

        private static PlaytestRun Walk(MapData map, INavGraph nav, string bot, List<Stop> plan, long seed)
        {
            var run = new PlaytestRun { Bot = bot, Seed = seed, Evidence = Evidence.Simulated }; var held = new HashSet<string>(); int cur = nav.Nearest(map.Spawn); var seen = new HashSet<string>(); var gn = nav as GridNav;
            if (cur < 0) { run.Failure = "spawn is not on walkable ground"; return run; }
            var body = gn != null ? new Disc(map, gn) : null; if (body != null) body.Pos = nav.Position(cur); int skipped = 0;
            foreach (var s in plan)
            {
                if (s.Node < 0) { run.Log.Add(T(run) + s.Label); skipped++; continue; }
                var path = Pathfinder.AStar(nav, cur, s.Node, held);
                if (!path.Found) { run.Failure = "no path to " + s.Label + " holding [" + string.Join(",", held.Where(h => !h.StartsWith("step:"))) + "]"; run.Log.Add(T(run) + "BLOCKED " + s.Label); return run; }
                if (body != null) { if (!body.Follow(path, run, held)) { run.Failure = "stuck on the way to " + s.Label + " at " + body.Pos; run.Log.Add(T(run) + "STUCK at " + body.Pos); return run; } }
                else
                {
                    for (int i = 1; i < path.Nodes.Count; i++)
                    {
                        Vec3 a = nav.Position(path.Nodes[i - 1]), b = nav.Position(path.Nodes[i]); double d = Vec3.Distance(a, b); run.Distance += d; string m = path.Moves[i];
                        run.Seconds += d / Math.Max(0.5, map.Player.MovementSpeed * (m == "swim" ? 0.5 : m == "climb" ? 0.4 : 1)) + (m == "jump" || m == "double_jump" ? 0.25 : 0); if (m != null && m.Contains("jump")) run.Jumps++; if (m != null && m.Contains("dash")) run.Dashes++;
                        if (run.Trace.Count == 0 || Vec3.Distance(run.Trace[run.Trace.Count - 1], b) > 3) run.Trace.Add(b.Rounded());
                    }
                }
                foreach (int n in path.Nodes) { string r = RoomAt(map, nav.Position(n)); if (r != null && seen.Add(r)) run.Log.Add(T(run) + "enter " + r); }
                if (s.Gives != null) held.Add(s.Gives); run.Log.Add(T(run) + s.Label); cur = s.Node;
            }
            run.Success = skipped == 0; if (skipped > 0) run.Failure = skipped + " optional stops unreachable";
            run.Metrics["rooms_visited"] = seen.Count; run.Metrics["rooms_total"] = map.Graph.Nodes.Count; run.Seconds = Num.R(run.Seconds, 2); run.Distance = Num.R(run.Distance, 2); return run;
        }

        private static string T(PlaytestRun r) { return Num.R(r.Seconds, 1).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " "; }
        public static string RoomAt(MapData map, Vec3 p)
        {
            if (map.Grid != null && map.Grid.Room != null) { var c = map.Grid.CellAt(p); int r = map.Grid.In(c.X, c.Y) ? map.Grid.Room[map.Grid.Idx(c.X, c.Y)] : -1; return r >= 0 && r < map.Graph.Nodes.Count ? map.Graph.Nodes[r].Id : null; }
            foreach (var n in map.Graph.Nodes) if (Vec3.Distance(n.Center, p) < 8) return n.Id; return null;
        }

        /// <summary>A moving circle with acceleration, wall and prop collision.</summary>
        private sealed class Disc
        {
            private readonly MapData _m; private readonly GridData _g; private readonly GridNav _n; private readonly Dictionary<int, List<Placement>> _props = new Dictionary<int, List<Placement>>(); private readonly Dictionary<int, string> _gates = new Dictionary<int, string>();
            public Vec3 Pos, Vel; private double _cd, _lastTrace;
            public Disc(MapData m, GridNav n)
            {
                _m = m; _g = m.Grid; _n = n; foreach (var d in _g.Doors) if (d.Requires != null) _gates[_g.Idx(d.X, d.Y)] = d.Requires;
                foreach (var p in m.Placements) { if (!p.Blocks || p.Radius <= 0) continue; int r = (int)Math.Ceiling(p.Radius / _g.CellSize) + 1; var c = _g.CellAt(p.Position); for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++) if (_g.In(c.X + x, c.Y + y)) { int k = _g.Idx(c.X + x, c.Y + y); List<Placement> l; if (!_props.TryGetValue(k, out l)) _props[k] = l = new List<Placement>(); l.Add(p); } }
            }
            private bool Solid(int x, int y, ISet<string> held) { if (!_g.Open(x, y)) return true; string r; return _gates.TryGetValue(_g.Idx(x, y), out r) && !held.Contains(r); }

            public bool Follow(PathResult path, PlaytestRun run, ISet<string> held)
            {
                var pl = _m.Player; const double dt = 0.02; int i = 1; double stuck = 0; Vec3 mark = Pos; if (path.Nodes.Count < 2) return true; double limit = run.Seconds + 30 + path.Cost / pl.MovementSpeed * 5;
                while (i < path.Nodes.Count)
                {
                    // look ahead: skip waypoints that are in a clear straight line
                    while (i + 1 < path.Nodes.Count && i < path.Nodes.Count - 1 && Clear(Pos, _n.Position(path.Nodes[i + 1]))) i++;
                    Vec3 t = _n.Position(path.Nodes[i]); double dx = t.X - Pos.X, dz = t.Z - Pos.Z, d = Math.Sqrt(dx * dx + dz * dz); bool last = i == path.Nodes.Count - 1; if (d < (last ? 0.15 : 0.35)) { i++; continue; }
                    double slow = last ? Math.Min(1, d / 0.6 + 0.15) : 1, tx = dx / d * pl.MovementSpeed * slow - Vel.X, tz = dz / d * pl.MovementSpeed * slow - Vel.Z, tl = Math.Sqrt(tx * tx + tz * tz), a = pl.Acceleration * dt; if (tl > a) { tx *= a / tl; tz *= a / tl; }
                    Vel.X += tx; Vel.Z += tz; double sx = Vel.X * dt, sz = Vel.Z * dt; _cd -= dt;
                    if (pl.DashDistance > 0 && _cd <= 0 && d > pl.DashDistance + 1) { sx = dx / d * pl.DashDistance; sz = dz / d * pl.DashDistance; _cd = pl.DashCooldown; run.Dashes++; run.Seconds += pl.DashDuration - dt; int sub = (int)Math.Ceiling(pl.DashDistance / 0.2); for (int s = 0; s < sub; s++) { Pos.X += sx / sub; Pos.Z += sz / sub; Collide(held); } run.Distance += pl.DashDistance; }
                    else { Pos.X += sx; Pos.Z += sz; Collide(held); run.Distance += Math.Sqrt(sx * sx + sz * sz); }
                    run.Seconds += dt; if (run.Seconds - _lastTrace >= 0.5) { _lastTrace = run.Seconds; var c = _g.CellAt(Pos); Pos.Y = _g.FloorY(c.X, c.Y); run.Trace.Add(Pos.Rounded()); }
                    stuck += dt; if (stuck > 1.5) { if (Vec3.DistanceXZ(Pos, mark) < 0.4) { run.StuckEvents++; if (run.StuckEvents > 6) return false; Vel = new Vec3(); Pos = _n.Position(path.Nodes[Math.Max(0, i - 1)]); } mark = Pos; stuck = 0; }
                    if (run.Seconds > limit) return false;
                }
                return true;
            }

            private bool Clear(Vec3 a, Vec3 b)
            {
                double d = Vec3.DistanceXZ(a, b); if (d > 14) return false; int n = (int)Math.Ceiling(d / (_g.CellSize * 0.4)); if (n == 0) return true; double ux = (b.X - a.X) / d, uz = (b.Z - a.Z) / d, r = _m.Player.CharacterRadius;
                for (int k = 0; k <= n; k++) for (int s = -1; s <= 1; s++) { var c = _g.CellAt(new Vec3(a.X + ux * d * k / n - uz * r * s, 0, a.Z + uz * d * k / n + ux * r * s)); if (!_g.In(c.X, c.Y) || !_g.Open(c.X, c.Y) || (s == 0 && !_n.Walk[_g.Idx(c.X, c.Y)])) return false; }
                return true;
            }

            private void Collide(ISet<string> held)
            {
                double r = _m.Player.CharacterRadius, cs = _g.CellSize;
                for (int it = 0; it < 2; it++)
                {
                    var c = _g.CellAt(Pos); int n = (int)Math.Ceiling(r / cs);
                    for (int y = c.Y - n; y <= c.Y + n; y++) for (int x = c.X - n; x <= c.X + n; x++)
                    {
                        if (!Solid(x, y, held)) continue; double x0 = _g.Origin.X + x * cs, z0 = _g.Origin.Z + y * cs, nx = Num.Clamp(Pos.X, x0, x0 + cs), nz = Num.Clamp(Pos.Z, z0, z0 + cs), dx = Pos.X - nx, dz = Pos.Z - nz, d = Math.Sqrt(dx * dx + dz * dz);
                        if (d >= r) continue; if (d < 1e-9) { dx = Pos.X - (x0 + cs / 2); dz = Pos.Z - (z0 + cs / 2); if (Math.Abs(dx) > Math.Abs(dz)) Pos.X = dx > 0 ? x0 + cs + r : x0 - r; else Pos.Z = dz > 0 ? z0 + cs + r : z0 - r; } else { Pos.X = nx + dx / d * r; Pos.Z = nz + dz / d * r; }
                    }
                    List<Placement> l; if (_g.In(c.X, c.Y) && _props.TryGetValue(_g.Idx(c.X, c.Y), out l)) foreach (var p in l) { double dx = Pos.X - p.Position.X, dz = Pos.Z - p.Position.Z, d = Math.Sqrt(dx * dx + dz * dz), m = r + p.Radius; if (d < m && d > 1e-9) { Pos.X = p.Position.X + dx / d * m; Pos.Z = p.Position.Z + dz / d * m; } }
                }
            }
        }

        /// <summary>Random legal moves; afterwards the goal must still be reachable from wherever the bot ended up.</summary>
        private static PlaytestRun Stress(MapData map, INavGraph nav, long seed)
        {
            var run = new PlaytestRun { Bot = "stress", Seed = seed, Evidence = Evidence.Computed }; var rng = new Rng(seed); int cur = nav.Nearest(map.Spawn), goal = nav.Nearest(map.Goal); if (cur < 0) { run.Failure = "no spawn"; return run; }
            var items = Progression.ItemNodes(map, nav); var held = new HashSet<string>(); var links = new List<NavLink>(); int steps = 4000, bias = rng.Range(0, 8); var seen = new HashSet<int>();
            for (int i = 0; i < steps; i++)
            {
                if (i % 12 == 0) bias = rng.Range(0, 8); nav.Links(cur, links); var ok = links.Where(l => l.Requires == null || held.Contains(l.Requires)).ToList(); if (ok.Count == 0) { run.Failure = "no way to move from " + nav.Position(cur); return run; }
                var c = nav.Position(cur); int pick = rng.WeightedIndex(ok.Select(l => { var d = nav.Position(l.To) - c; double dot = d.X * Dirs.X8[bias] + d.Z * Dirs.Y8[bias]; return dot > 0 ? 6.0 : 1.0; }).ToList());
                run.Distance += ok[pick].Cost; cur = ok[pick].To; seen.Add(cur); foreach (var kv in items) if (kv.Value.Contains(cur)) held.Add(kv.Key); if (i % 25 == 0) run.Trace.Add(nav.Position(cur).Rounded());
            }
            // finish the level from here, still collecting whatever is needed
            var reach = new HashSet<string>(held); bool done = false; while (true) { var f = Pathfinder.Flood(nav, new[] { cur }, reach); if (f[goal]) { done = true; break; } var got = items.Where(k => !reach.Contains(k.Key) && k.Value.Any(n => f[n])).Select(k => k.Key).ToList(); if (got.Count == 0) break; foreach (var g in got) reach.Add(g); }
            run.Success = done; if (!done) run.Failure = "goal unreachable after random play at " + nav.Position(cur); run.Metrics["distinct_nodes"] = seen.Count; run.Distance = Num.R(run.Distance, 1); run.Seconds = Num.R(run.Distance / Math.Max(0.5, map.Player.MovementSpeed), 1); return run;
        }

        private static PlaytestRun Course(MapData map)
        {
            var run = new PlaytestRun { Bot = "course", Evidence = Evidence.Simulated, Success = true }; run.Trace.Add(map.Platforms[0].Top); int fails = 0;
            var main = map.Platforms.Where(p => p.Kind != "optional").ToList();
            for (int i = 1; i < main.Count; i++)
            {
                var a = main[i - 1]; var b = main[i]; double d = Vec3.Distance(a.Top, b.Top); run.Distance += d; run.Seconds += d / Math.Max(0.5, map.Player.MovementSpeed) + 0.35; run.Jumps += b.Technique != null && b.Technique.StartsWith("double") ? 2 : 1; if (b.Technique != null && b.Technique.Contains("dash")) run.Dashes++;
                double rate = JumpSimulator.SuccessRate(map.Player, a, b, b.Technique); run.Metrics["landing_rate." + b.Id] = Num.R(rate, 3); bool ok = JumpSimulator.Try(map.Player, a, b, b.Technique); run.Trace.Add(b.Top);
                run.Log.Add(T(run) + (ok ? "land " : "MISS ") + b.Id + " (" + b.Technique + ", gap " + Num.R(PlatformNav.Gap(a, b), 2) + " m, dy " + Num.R(b.Top.Y - a.Top.Y, 2) + " m, lands " + Num.R(rate * 100, 0) + "% of input variations)"); if (b.Kind == "checkpoint") run.Log.Add(T(run) + "checkpoint section " + (b.Section + 1)); if (!ok) fails++;
            }
            run.Success = fails == 0; if (fails > 0) run.Failure = fails + " jumps missed with nominal inputs"; run.Seconds = Num.R(run.Seconds, 2); run.Distance = Num.R(run.Distance, 2); return run;
        }

        private static PlaytestRun CubeSolver(MapData map)
        {
            var run = new PlaytestRun { Bot = "cube_solver", Evidence = Evidence.Computed }; var topo = new CubeTopology(); var m = map.Clone(); List<string> sol = CubeTopology.CoreReachable(m) ? new List<string>() : topo.SolveCore(m, 3, 6000);
            if (sol == null) { sol = new List<string>(m.CubeWorld.Moves); sol.Reverse(); sol = sol.Select(CubeTopology.Inverse).ToList(); run.Log.Add("no short solution found; undoing the scramble"); }
            run.Log.Add("stability " + m.CubeWorld.Stability + " " + m.CubeWorld.EnvironmentState); foreach (string mv in sol) { topo.Apply(m, mv); run.Log.Add("turn " + mv + " -> stability " + m.CubeWorld.Stability + " " + m.CubeWorld.EnvironmentState + (m.CubeWorld.CoreOpen ? ", core open" : "")); }
            var nav = topo.Nav(m); var p = Pathfinder.AStar(nav, nav.Nearest(m.Spawn), nav.Nearest(m.Goal)); run.Success = m.CubeWorld.CoreOpen && p.Found; if (run.Success) { foreach (int n in p.Nodes) run.Trace.Add(nav.Position(n)); run.Distance = Num.R(p.Cost, 1); run.Seconds = Num.R(p.Cost / Math.Max(0.5, map.Player.MovementSpeed) + sol.Count * 4, 1); run.Log.Add("walk " + p.Nodes.Count + " slots to the core"); } else run.Failure = "core not reachable"; run.Metrics["turns"] = sol.Count; return run;
        }

        /// <summary>Coarse duel model: damage race with approach time, one active attacker slot per 2 enemies, dodge by dash availability.</summary>
        private static PlaytestRun Combat(MapData map)
        {
            var run = new PlaytestRun { Bot = "combat", Evidence = Evidence.Simulated, Success = true }; var p = map.Player; double hp = p.MaxHealth, low = hp; var order = map.Encounters.Select(e => new { e, n = map.Graph.Node(e.Room) }).Where(k => k.n != null).OrderBy(k => k.n.Depth).ThenBy(k => k.e.Id, StringComparer.Ordinal).ToList(); double dodge = p.DashDistance > 0 ? Num.Clamp(0.35 + 0.45 / Math.Max(0.5, p.DashCooldown), 0, 0.8) : 0.35;
            foreach (var k in order)
            {
                double t = 0, before = hp;
                if (k.e.Kind == "boss")
                {
                    var b = map.Placements.Find(q => q.Kind == Kinds.Boss); double bh = b != null && b.Params != null ? b.Params["health"] : 1500, cycle = 0, taken = 0; var dg = map.Grid != null && b != null ? DodgeAnalysis.Run(map, k.e.Room, k.e.Attacks, b.Radius) : null; hp = p.MaxHealth;
                    foreach (var a in k.e.Attacks) { cycle += a.TelegraphSeconds + a.ActiveSeconds + a.RecoverSeconds; double dr = dg != null ? dg.Find(q => q.Attack == a.Id).WithDash : 0.9; taken += a.Damage * (1 - dr * 0.9); }
                    double up = k.e.Attacks.Sum(a => a.RecoverSeconds + a.TelegraphSeconds * 0.5) / cycle; t = bh / (p.DamagePerSecond * up); double loss = taken * t / cycle; run.Metrics["boss_seconds"] = Num.R(t, 1); run.Metrics["boss_damage_per_player_health"] = Num.R(loss / p.MaxHealth, 2); hp -= Math.Min(loss, p.MaxHealth * 0.99);
                }
                else
                {
                    var es = k.e.Enemies.Select(i => map.Placements.Find(q => q.Id == i)).Where(q => q != null && q.Params != null).OrderBy(q => q.Params["health"]).Select(q => new double[] { q.Params["health"], q.Params["dps"], 6 / Math.Max(1, q.Params["speed"]) }).ToList();
                    while (es.Count > 0 && t < 300) { t += 0.1; es[0][0] -= p.DamagePerSecond * 0.55 * 0.1; int act = Math.Max(1, (es.Count + 1) / 2), c = 0; foreach (var e in es) { if (t < e[2]) continue; if (c++ >= act) break; hp -= e[1] * (1 - dodge) * 0.1; } if (es[0][0] <= 0) es.RemoveAt(0); }
                }
                run.Seconds += t; low = Math.Min(low, hp); run.Log.Add(T(run) + k.e.Id + " in " + k.e.Room + ": " + Num.R(t, 1) + " s, health " + Num.R(before, 0) + " -> " + Num.R(hp, 0)); if (map.Placements.Any(q => q.Kind == Kinds.Checkpoint && q.Room == k.e.Room)) hp = p.MaxHealth; else hp = Math.Min(p.MaxHealth, Math.Max(hp, 0) + p.MaxHealth * 0.12);
                foreach (var n in map.Graph.Nodes) if (n.Critical && n.Depth == k.n.Depth + 1 && map.Placements.Any(q => q.Kind == Kinds.Checkpoint && q.Room == n.Id)) hp = p.MaxHealth;
            }
            run.Metrics["lowest_health_ratio"] = Num.R(low / p.MaxHealth, 3); run.Success = low > 0; if (!run.Success) run.Failure = "modelled player dies: too hard for the assumed damage numbers"; run.Seconds = Num.R(run.Seconds, 1); return run;
        }
    }
}
