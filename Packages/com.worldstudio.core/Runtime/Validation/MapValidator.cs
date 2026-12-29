using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    /// <summary>All checks. Structure and navigation decide pass/fail; gameplay, visual and performance mostly inform the score.</summary>
    public static class MapValidator
    {
        private const string S = "structural", N = "navigation", G = "gameplay", V = "visual", P = "performance";

        /// <param name="graybox">Skip visual checks: nothing is decorated yet.</param>
        public static QaReport Run(MapData map, LevelSpec spec, bool graybox)
        {
            var q = new QaReport(); INavGraph nav;
            Structure(map, spec, q);
            try { nav = NavFactory.For(map); } catch (GenerationException e) { q.Add(N, "nav.build", false, true, null, null, Evidence.Computed, e.Message); q.Seal(map); return q; }
            var pr = Navigation(map, spec, q, nav);
            Gameplay(map, spec, q, nav, pr);
            if (!graybox) Visual(map, spec, q, nav);
            Performance(map, spec, q);
            q.Seal(map);
            return q;
        }

        private static List<int>[] GraphAdj(MapData map)
        {
            var idx = new Dictionary<string, int>(); for (int i = 0; i < map.Graph.Nodes.Count; i++) idx[map.Graph.Nodes[i].Id] = i;
            return GraphAlgorithms.Adjacency(map.Graph.Nodes.Count, map.Graph.Edges.Where(e => idx.ContainsKey(e.From) && idx.ContainsKey(e.To)).Select(e => new IndexEdge(idx[e.From], idx[e.To], e.Length)));
        }

        public static void Structure(MapData map, LevelSpec spec, QaReport q)
        {
            var g = map.Graph; var ids = new HashSet<string>(); var dup = new List<string>();
            foreach (var n in g.Nodes) if (!ids.Add(n.Id)) dup.Add(n.Id);
            var pid = new HashSet<string>(); foreach (var p in map.Placements) if (!pid.Add(p.Id)) dup.Add(p.Id);
            q.Add(S, "ids.unique", dup.Count == 0, true, dup.Count, "= 0", Evidence.Computed, dup.Count == 0 ? "All ids are unique." : "Duplicate ids.", null, dup);
            var dangling = g.Edges.Where(e => !ids.Contains(e.From) || !ids.Contains(e.To)).Select(e => e.Id).ToList();
            q.Add(S, "graph.edges_valid", dangling.Count == 0, true, dangling.Count, "= 0", Evidence.Computed, "Edges reference existing rooms.", null, dangling);
            bool finite = Finite(map.Spawn) && Finite(map.Goal) && map.Placements.All(p => Finite(p.Position));
            q.Add(S, "values.finite", finite, true, null, null, Evidence.Computed, "Positions are finite numbers.");
            if (g.Nodes.Count == 0) { q.Add(S, "graph.nodes", false, true, 0, ">= 1", Evidence.Computed, "Layout graph is empty."); return; }
            if (map.CubeWorld == null)
            {
                var adj = GraphAdj(map); var d = GraphAlgorithms.Bfs(adj, Math.Max(0, g.Nodes.FindIndex(n => n.Role == Roles.Start)));
                var iso = g.Nodes.Where((n, i) => d[i] < 0).Select(n => n.Id).ToList();
                q.Add(S, "graph.connected", iso.Count == 0, true, iso.Count, "= 0", Evidence.Computed, iso.Count == 0 ? "Every room is connected to the start." : "Isolated rooms.", null, iso);
                bool cp = g.CriticalPath.Count >= 2;
                for (int i = 1; i < g.CriticalPath.Count && cp; i++) cp = g.Edges.Any(e => (e.From == g.CriticalPath[i] && e.To == g.CriticalPath[i - 1]) || (e.To == g.CriticalPath[i] && e.From == g.CriticalPath[i - 1]));
                q.Add(S, "graph.critical_path", cp, true, g.CriticalPath.Count, ">= 2", Evidence.Computed, "Critical path exists and follows edges.");
            }
            bool counts = map.MapType == MapTypes.Dungeon || map.MapType == MapTypes.TilemapDungeon;
            if (counts && (spec.Directed == null || spec.Directed.Rooms.Count == 0))
            {
                var l = spec.Layout; Func<string, int> c = r => g.Nodes.Count(n => n.Role == r); var miss = new List<string>();
                if (g.Nodes.Count != l.RoomCount) miss.Add("rooms " + g.Nodes.Count + "/" + l.RoomCount);
                if (c(Roles.Boss) != l.BossRoomCount) miss.Add("boss " + c(Roles.Boss) + "/" + l.BossRoomCount);
                if (c(Roles.Shop) != l.ShopCount) miss.Add("shop " + c(Roles.Shop) + "/" + l.ShopCount);
                if (c(Roles.Secret) != l.SecretRoomCount) miss.Add("secret " + c(Roles.Secret) + "/" + l.SecretRoomCount);
                if (c(Roles.Treasure) < l.TreasureRoomCount) miss.Add("treasure " + c(Roles.Treasure) + "/" + l.TreasureRoomCount);
                if (l.CriticalPathLength > 0 && l.Algorithm != "bsp" && l.Algorithm != "random_walk" && map.MapType == MapTypes.Dungeon && g.CriticalPath.Count != l.CriticalPathLength) miss.Add("critical path " + g.CriticalPath.Count + "/" + l.CriticalPathLength);
                q.Add(S, "spec.room_counts", miss.Count == 0, true, miss.Count, "= 0 mismatches", Evidence.Computed, miss.Count == 0 ? "Room counts match the spec." : "Mismatch: " + string.Join("; ", miss));
            }
            if (map.Grid != null && map.Grid.Plane == "xz") GridStructure(map, spec, q);
            if (map.Voxels != null || map.Terrain != null) Biomes(map, spec, q);
            if (map.CubeWorld != null) Cube(map, spec, q);
        }

        private static bool Finite(Vec3 v) { return !double.IsNaN(v.X + v.Y + v.Z) && !double.IsInfinity(v.X + v.Y + v.Z); }

        private static void GridStructure(MapData map, LevelSpec spec, QaReport q)
        {
            var g = map.Grid; bool rooms = map.MapType == MapTypes.Dungeon || map.MapType == MapTypes.TilemapDungeon;
            var open = g.Cells.Select(CellType.IsOpen).ToArray(); var sizes = new List<int>(); var lab = CellularAutomata.Label(open, g.Width, g.Height, sizes);
            var sc = g.CellAt(map.Spawn); int main = g.In(sc.X, sc.Y) ? lab[g.Idx(sc.X, sc.Y)] : -1; int lost = 0;
            for (int i = 0; i < lab.Length; i++) if (lab[i] >= 0 && lab[i] != main) lost++;
            q.Add(S, "grid.isolated_cells", lost == 0, map.MapType != MapTypes.TilemapWfc, lost, "= 0", Evidence.Computed, lost == 0 ? "No isolated floor." : lost + " floor cells cannot be reached from the start area.");
            int leak = 0; for (int y = 0; y < g.Height; y++) for (int x = 0; x < g.Width; x++) if (g.Open(x, y) && (x == 0 || y == 0 || x == g.Width - 1 || y == g.Height - 1 || Enumerable.Range(0, 8).Any(k => g.At(x + Dirs.X8[k], y + Dirs.Y8[k]) == CellType.Void))) leak++;
            q.Add(S, "grid.enclosed", leak == 0, map.MapType != MapTypes.TilemapWfc, leak, "= 0", Evidence.Computed, "Floor is enclosed by walls (no holes into the void).");
            if (!rooms) return;
            // every corridor component must join exactly the rooms its edge says: catches accidental merges that bypass locks
            var cor = new bool[open.Length]; for (int i = 0; i < cor.Length; i++) cor[i] = open[i] && g.Room[i] < 0;
            sizes.Clear(); var cl = CellularAutomata.Label(cor, g.Width, g.Height, sizes); var touch = new SortedSet<int>[sizes.Count];
            for (int i = 0; i < touch.Length; i++) touch[i] = new SortedSet<int>();
            for (int y = 0; y < g.Height; y++) for (int x = 0; x < g.Width; x++) { int a = cl[g.Idx(x, y)]; if (a < 0) continue; for (int d = 0; d < 4; d++) if (g.Open(x + Dirs.X4[d], y + Dirs.Y4[d])) { int r = g.Room[g.Idx(x + Dirs.X4[d], y + Dirs.Y4[d])]; if (r >= 0) touch[a].Add(r); } }
            var real = new HashSet<long>(); foreach (var t in touch) foreach (int a in t) foreach (int b in t) if (a < b) real.Add((long)a * 4096 + b);
            var direct = 0; for (int y = 0; y < g.Height; y++) for (int x = 0; x < g.Width; x++) { int a = g.Room[g.Idx(x, y)]; if (a < 0 || !g.Open(x, y)) continue; for (int d = 0; d < 2; d++) if (g.Open(x + Dirs.X4[d], y + Dirs.Y4[d])) { int b = g.Room[g.Idx(x + Dirs.X4[d], y + Dirs.Y4[d])]; if (b >= 0 && b != a) direct++; } }
            var idx = new Dictionary<string, int>(); for (int i = 0; i < map.Graph.Nodes.Count; i++) idx[map.Graph.Nodes[i].Id] = i;
            var want = new HashSet<long>(map.Graph.Edges.Select(e => { int a = idx[e.From], b = idx[e.To]; return (long)Math.Min(a, b) * 4096 + Math.Max(a, b); }));
            int extra = real.Count(k => !want.Contains(k)) + direct, missing = want.Count(k => !real.Contains(k)); bool locks = map.Graph.Edges.Any(e => e.Requires != null);
            q.Add(S, "grid.matches_mission", missing == 0 && extra == 0, locks || missing > 0, extra + missing, "= 0", Evidence.Computed, missing == 0 && extra == 0 ? "Built corridors match the layout graph." : missing + " links missing, " + extra + " unintended links (corridors crossing).");
        }

        private static void Biomes(MapData map, LevelSpec spec, QaReport q)
        {
            if (map.Voxels != null)
            {
                var v = map.Voxels; q.Add(S, "voxel.chunks_complete", v.Chunks.Count == v.ChunksX * v.ChunksY * v.ChunksZ, true, v.Chunks.Count, "= " + v.ChunksX * v.ChunksY * v.ChunksZ, Evidence.Computed, "All chunks exist.");
                var need = spec.Voxel != null && spec.Voxel.Biomes != null ? spec.Voxel.Biomes : new List<string> { "forest", "plains", "snow" };
                var count = new int[v.BiomeNames.Count]; foreach (int b in v.ColumnBiome) count[b]++;
                var miss = need.Where(b => { int k = v.BiomeNames.IndexOf(b); return k < 0 || count[k] < v.ColumnBiome.Length * 0.03; }).ToList();
                q.Add(S, "biomes.present", miss.Count == 0, true, need.Count - miss.Count, "= " + need.Count, Evidence.Computed, miss.Count == 0 ? "All requested biomes cover at least 3% of the world." : "Missing or tiny biomes: " + string.Join(", ", miss));
                return;
            }
            var t = map.Terrain; bool range = t.Heights.All(h => h >= -1e-6 && h <= t.MaxHeight + 1e-6); q.Add(S, "terrain.height_range", range && t.Heights.Length == t.Resolution * t.Resolution, true, t.Heights.Max(), "0.." + t.MaxHeight, Evidence.Computed, "Heights are complete and inside the range.");
            double relief = t.Heights.Max() - t.Heights.Min(); q.Add(S, "terrain.relief", relief >= t.MaxHeight * 0.25, false, relief, ">= " + t.MaxHeight * 0.25, Evidence.Computed, "Terrain uses the vertical range.");
        }

        private static void Cube(MapData map, LevelSpec spec, QaReport q)
        {
            var c = map.CubeWorld; int n = c.SlotsPerFace; q.Add(S, "cube.slot_count", c.Slots.Count == 6 * n * n, true, c.Slots.Count, "= " + 6 * n * n, Evidence.Computed, "Six faces of " + n + "x" + n + " slots.");
            var idx = CubeTopology.Index(c.Slots); bool sym = c.Slots.All(s => s.Neighbors.All(o => c.Slots[idx[o]].Neighbors.Contains(s.Id)) && s.Neighbors.Distinct().Count() == 4);
            q.Add(S, "cube.adjacency_symmetric", sym, true, null, null, Evidence.Computed, "Every slot has four distinct neighbours, both ways, across face seams too.");
            var copy = map.Clone(); var topo = new CubeTopology(); string before = Json.WriteCompact(copy.CubeWorld.Slots); bool inv = true;
            foreach (var m in topo.Moves(copy)) { topo.Apply(copy, m); topo.Apply(copy, CubeTopology.Inverse(m)); if (Json.WriteCompact(copy.CubeWorld.Slots) != before) { inv = false; break; } }
            q.Add(S, "cube.moves_invertible", inv, true, null, null, Evidence.Computed, "Every layer turn followed by its inverse restores the world.");
        }

        public static ProgressionResult Navigation(MapData map, LevelSpec spec, QaReport q, INavGraph nav)
        {
            int start = nav.Nearest(map.Spawn), goal = nav.Nearest(map.Goal);
            q.Add(N, "spawn.standable", start >= 0 && Vec3.Distance(nav.Position(start), map.Spawn) < 2.5, true, null, null, Evidence.Computed, "Player spawn is on walkable ground.");
            if (map.CubeWorld != null)
            {
                bool now = CubeTopology.CoreReachable(map); List<string> sol = now ? new List<string>() : new CubeTopology().SolveCore(map, 3, 6000);
                // the scramble itself is a constructive proof: undoing it restores the fully connected world
                bool byUndo = !now && sol == null && map.CubeWorld.Moves.Count > 0; if (byUndo) { var u = map.Clone(); var mv = new List<string>(u.CubeWorld.Moves); mv.Reverse(); var tp = new CubeTopology(); foreach (var m in mv) tp.Apply(u, CubeTopology.Inverse(m)); byUndo = CubeTopology.CoreReachable(u); }
                q.Add(N, "goal.reachable", now || sol != null || byUndo, true, now ? 0 : sol != null ? sol.Count : map.CubeWorld.Moves.Count, "core reachable by layer turns", Evidence.Computed, now ? "Core is open and reachable now." : sol != null ? "Core reachable after turns: " + string.Join(" ", sol) : byUndo ? "Core reachable by undoing the scramble; no solution of 3 turns or fewer found within the search budget." : "Core cannot be reached.");
                var f = Pathfinder.Flood(nav, new[] { start }, null); double share = f.Count(b => b) / (double)nav.Count; q.Add(N, "cube.start_region", share >= 0.1, false, share, ">= 0.1", Evidence.Computed, "Share of slots reachable without turning.");
                return null;
            }
            var pr = Progression.Analyse(map, nav);
            // routes only use drops a designer would plan, but a player can fall off any cliff: dead ends are searched with unlimited falls
            if (map.Voxels != null) { var fall = Progression.Analyse(map, new VoxelNav(map, 1e6)); pr.SoftlockFree = fall.SoftlockFree; pr.SoftlockAt = fall.SoftlockAt; pr.SoftlockItems = fall.SoftlockItems; pr.States = fall.States; }
            q.Add(N, "goal.reachable", pr.GoalReachable, true, null, null, Evidence.Computed, pr.GoalReachable ? "Goal reachable; items in order: " + (pr.Spheres.Count == 0 ? "none needed" : string.Join(" > ", pr.Spheres.Select(s => string.Join("+", s)))) : "Goal cannot be reached from the start.", "clear_path", null, map.Goal);
            if (pr.SoftlockFree.HasValue) q.Add(N, "softlock.free", pr.SoftlockFree.Value, true, pr.States, "all states can reach the goal", Evidence.Computed, pr.SoftlockFree.Value ? "Exhaustive search over " + pr.States + " (position, items) states found no dead end." : "Dead end holding [" + pr.SoftlockItems + "].", null, null, pr.SoftlockAt);
            else q.Unknown(N, "softlock.free", true, "State budget exceeded; softlocks not excluded.");

            var unreach = map.Placements.Where(p => !Kinds.IsDecoration(p.Kind) && p.Kind != Kinds.PlayerSpawn).Where(p => { int k = nav.Nearest(p.Position); return k < 0 || !pr.ReachableWithAll[k]; }).ToList();
            var opt = unreach.Where(p => p.Params != null && p.Params.ContainsKey("optional")).ToList(); foreach (var o in opt) unreach.Remove(o);
            q.Add(N, "content.reachable", unreach.Count == 0, true, unreach.Count, "= 0", Evidence.Computed, unreach.Count == 0 ? "All gameplay objects can be reached." : "Unreachable objects.", "move_content", unreach.Select(p => p.Id));

            if (map.Grid != null && map.Grid.Plane == "xz")
            {
                var g = map.Grid; var gn = (GridNav)nav; double r = map.Player.CharacterRadius;
                // widest path (max-min clearance) along the critical route
                double w = Widest(gn, g, start, goal) * 2;
                q.Add(N, "path.min_width", w >= 2 * r * 1.25 - 1e-9, true, w, ">= " + Num.R(2 * r * 1.25), Evidence.Computed, "Narrowest point of the widest start-to-goal route, metres.", "clear_path");
                q.Add(N, "path.comfort_width", w >= 4 * r, false, w, ">= " + Num.R(4 * r) + " (two characters)", Evidence.Computed, "Main route leaves room to pass an enemy.");
                var stuck = new List<string>(); var cache = new Dictionary<double, bool[]>();
                foreach (var p in map.Placements.Where(p => p.Kind == Kinds.Enemy || p.Kind == Kinds.Boss))
                {
                    double er = Num.R(p.Radius); bool[] walk; if (!cache.TryGetValue(er, out walk)) cache[er] = walk = new GridNav(map, er).Walk;
                    var room = map.Graph.Node(p.Room); int idx = map.Graph.Nodes.IndexOf(room); var c = g.CellAt(p.Position); int from = Near(g, walk, c); if (from < 0) { stuck.Add(p.Id); continue; }
                    int reach = FloodRoom(g, walk, from, idx), total = 0; for (int i = 0; i < g.Room.Length; i++) if (g.Room[i] == idx && gn.Walk[i]) total++;
                    if (reach < total * (p.Kind == Kinds.Boss ? 0.35 : 0.45)) stuck.Add(p.Id);
                }
                q.Add(N, "enemy.mobility", stuck.Count == 0, false, stuck.Count, "= 0", Evidence.Computed, stuck.Count == 0 ? "Every enemy can cover its room at its own size." : "Enemies boxed in at their own radius.", "clear_room", stuck);
            }
            if (map.Platforms != null) Jumps(map, q);
            return pr;
        }

        private static int Near(GridData g, bool[] walk, Cell c) { for (int d = 0; d <= 2; d++) for (int y = -d; y <= d; y++) for (int x = -d; x <= d; x++) if (g.In(c.X + x, c.Y + y) && walk[g.Idx(c.X + x, c.Y + y)]) return g.Idx(c.X + x, c.Y + y); return -1; }
        private static int FloodRoom(GridData g, bool[] walk, int s, int room)
        {
            var seen = new HashSet<int> { s }; var q = new Queue<int>(); q.Enqueue(s);
            while (q.Count > 0) { int c = q.Dequeue(); for (int d = 0; d < 4; d++) { int x = c % g.Width + Dirs.X4[d], y = c / g.Width + Dirs.Y4[d]; if (!g.In(x, y)) continue; int k = g.Idx(x, y); if (walk[k] && g.Room[k] == room && seen.Add(k)) q.Enqueue(k); } }
            return seen.Count;
        }
        private static double Widest(GridNav n, GridData g, int s, int t)
        {
            if (s < 0 || t < 0) return 0; var mask = new double[n.Count]; var extra = GridNav.PropMask(MapOf(n), 0); var clear = DistanceField.ToBlocked(g, extra); for (int i = 0; i < mask.Length; i++) mask[i] = -1;
            var h = new MinHeap(); mask[s] = clear[s] * g.CellSize; h.Push(s, -mask[s]); var links = new List<NavLink>();
            while (h.Count > 0) { double c; int i = h.Pop(out c); if (i == t) return mask[i]; if (-c < mask[i] - 1e-12) continue; n.Links(i, links); foreach (var l in links) { double w = Math.Min(mask[i], clear[l.To] * g.CellSize); if (w > mask[l.To] + 1e-12) { mask[l.To] = w; h.Push(l.To, -w); } } }
            return 0;
        }
        private static MapData MapOf(GridNav n) { return n.Map; }

        private static void Jumps(MapData map, QaReport q)
        {
            var ab = new AbilityModel(map.Player); double worst = 0, sim = 1; string wid = null, sid = null; Vec3 at = map.Spawn;
            for (int i = 1; i < map.Platforms.Count; i++)
            {
                Platform a = map.Platforms[i - 1], b = map.Platforms[i]; if (b.Kind == "optional") continue; double dy = b.Top.Y - a.Top.Y, gap = PlatformNav.Gap(a, b), safe = ParkourGenerator.Safe(ab, b, dy), st = safe <= 0 ? 9 : gap / safe;
                if (st > worst) { worst = st; wid = b.Id; at = b.Top; }
                double rate = JumpSimulator.SuccessRate(map.Player, a, b, b.Technique); if (rate < sim) { sim = rate; sid = b.Id; }
            }
            q.Add(N, "jump.stretch", worst <= 1.0001, true, worst, "<= 1 of the safe reach", Evidence.Estimate, "Hardest required jump as a share of the safe reach (safety factor " + map.Player.ReachSafety + ").", null, wid == null ? null : new[] { wid }, at);
            q.Add(N, "jump.simulated", sim >= 0.66, true, sim, ">= 0.66 of input variations", Evidence.Simulated, "Worst landing rate over take-off and timing variations, 50 Hz controller.", null, sid == null ? null : new[] { sid });
        }

        public static void Gameplay(MapData map, LevelSpec spec, QaReport q, INavGraph nav, ProgressionResult pr)
        {
            foreach (var z in map.Puzzles)
            {
                var a = PuzzleSolver.Analyse(z); q.Add(G, "puzzle.solvable." + z.Id, a.Solvable && a.DeadStates == 0, true, a.ReachableStates, "goal reachable from every state", Evidence.Computed, a.Solvable ? "Solvable in " + a.Solution.Count + " actions; " + a.DeadStates + " dead states of " + a.ReachableStates + "." : "Unsolvable.", null, new[] { z.Id });
                var nodes = z.Actions.Select(k => map.Placements.Find(p => p.Id == k.Placement)).ToList(); bool all = nodes.All(p => p != null && nav.Nearest(p.Position) >= 0);
                if (all && pr != null) { var ns = nodes.Select(p => nav.Nearest(p.Position)).ToList(); var f = Pathfinder.Flood(nav, new[] { ns[0] }, null); all = ns.All(k => f[k]); }
                q.Add(G, "puzzle.accessible." + z.Id, all, true, null, null, Evidence.Computed, "All puzzle controls can be reached from each other without leaving through a gate.", "clear_room", new[] { z.Room });
            }
            var foes = map.Placements.Where(p => p.Kind == Kinds.Enemy).ToList();
            if (spec.Gameplay.CombatEnabled && foes.Count > 0)
            {
                var spots = new SpotFinder(map, nav); var close = new List<string>(); double min = 99;
                foreach (var e in foes) { var room = map.Graph.Node(e.Room); if (room == null) continue; double lim = Math.Min(4, Math.Sqrt(Math.Max(1, room.Area)) * 0.3); foreach (var d in spots.DoorsOf(room)) { double k = Vec3.DistanceXZ(d, e.Position); min = Math.Min(min, k); if (k < lim) { close.Add(e.Id); break; } } }
                if (map.Grid != null) q.Add(G, "encounter.entry_distance", close.Count == 0, false, min, ">= 4 m (less in small rooms)", Evidence.Computed, "Closest enemy to any doorway of its room.", "drop_enemy", close);
                double sp = foes.Min(e => Vec3.Distance(e.Position, map.Spawn)); q.Add(G, "encounter.spawn_distance", sp >= 6, true, sp, ">= 6 m", Evidence.Computed, "Closest enemy to the player spawn.", "drop_enemy", foes.Where(e => Vec3.Distance(e.Position, map.Spawn) < 6).Select(e => e.Id));
                var under = map.Encounters.Where(e => e.Kind != "boss" && e.Threat < e.ThreatBudget * 0.55).Select(e => e.Id).ToList(); double fill = map.Encounters.Where(e => e.Kind != "boss").Select(e => e.Threat / Math.Max(0.1, e.ThreatBudget)).DefaultIfEmpty(1).Average();
                q.Add(G, "encounter.budget_fill", under.Count == 0, false, fill, ">= 0.55 each", Evidence.Computed, "Average share of the planned threat actually placed.", null, under);
                if (map.Grid != null && map.Graph.Nodes.Count > 0)
                {
                    double need = Math.Pow(RoomSizing.CombatSide(map.Player) * 0.75, 2); var small = map.Encounters.Where(e => map.Graph.Node(e.Room) != null && map.Graph.Node(e.Room).Area < need).Select(e => e.Room).ToList(); bool td = map.MapType == MapTypes.TilemapDungeon || map.MapType == MapTypes.Cave;
                    q.Add(G, "encounter.room_area", small.Count == 0 || td, false, small.Count, "= 0 rooms below " + Num.R(need, 0) + " m2", Evidence.Computed, "Fight rooms have space to dash.", null, small);
                }
            }
            foreach (var e in map.Encounters.Where(e => e.Kind == "boss" && e.Attacks != null && map.Grid != null)) Boss(map, q, e);
            var cp = map.Graph.CriticalPath.Select(i => map.Graph.Node(i)).Where(n => n != null).ToList();
            if (cp.Count >= 5 && spec.Gameplay.CombatEnabled && spec.Gameplay.ExplorationEnabled && (map.MapType == MapTypes.Dungeon || map.MapType == MapTypes.TilemapDungeon))
            {
                Func<GraphNode, bool> hot = n => n.Role == Roles.Combat || n.Role == Roles.Elite || n.Role == Roles.Boss; int ch = 0; for (int i = 1; i < cp.Count; i++) if (hot(cp[i]) != hot(cp[i - 1])) ch++;
                double alt = ch / (double)(cp.Count - 1); q.Add(G, "pacing.alternation", alt >= 0.6, false, alt, ">= 0.6", Evidence.Computed, "Share of steps on the critical path that switch between fight and calm.");
            }
            var ints = cp.Where(n => n.Intensity > 0.3 && n.Role != Roles.Boss).Select(n => n.Intensity).ToList(); double spike = 1; for (int i = 1; i < ints.Count; i++) spike = Math.Max(spike, ints[i] / Math.Max(0.05, ints[i - 1]));
            if (ints.Count > 1) q.Add(G, "pacing.spike", spike <= 1.8, false, spike, "<= 1.8", Evidence.Computed, "Largest jump of target intensity between consecutive fights.");
            var boss = map.Graph.First(Roles.Boss); int since = 0, worst = 0; bool any = false;
            foreach (var n in cp) { since++; if (map.Placements.Any(p => (p.Kind == Kinds.Checkpoint || p.Kind == Kinds.SavePoint) && p.Room == n.Id) || n.Role == Roles.Start) { any = true; since = 0; } worst = Math.Max(worst, since); }
            if (cp.Count >= 4) q.Add(G, "checkpoint.spacing", any && worst <= 5, false, worst, "<= 5 beats", Evidence.Computed, "Longest run of critical rooms without a checkpoint.", "add_checkpoint");
            var side = map.Graph.Nodes.Where(n => !n.Critical && n.Role != Roles.Key && n.Role != Roles.Shop && n.Role != Roles.Combat && n.Role != Roles.Section).ToList(); var chests = map.Placements.Where(p => p.Kind == Kinds.Treasure).ToList();
            if (side.Count > 0) { double s = side.Count(n => chests.Any(c => c.Room == n.Id)) / (double)side.Count; q.Add(G, "reward.side_rooms", s >= 0.8, false, s, ">= 0.8", Evidence.Computed, "Share of optional rooms that pay off with a reward."); }
            var t = Playtime.Estimate(map, nav, spec);
            if (spec.Gameplay.TargetPlaytimeMinutes > 0) { double r = t.Minutes / spec.Gameplay.TargetPlaytimeMinutes; q.Add(G, "playtime.ratio", r >= 0.6 && r <= 1.5, false, r, "0.6..1.5", Evidence.Estimate, "Estimated " + Num.R(t.Minutes, 1) + " min (travel " + Num.R(t.Travel, 1) + ", fights " + Num.R(t.Combat, 1) + ", puzzles " + Num.R(t.Puzzle, 1) + ", looking around " + Num.R(t.Explore, 1) + ") of " + spec.Gameplay.TargetPlaytimeMinutes + " wanted."); }
            else q.Add(G, "playtime.minutes", true, false, t.Minutes, "no target set", Evidence.Estimate, "Estimated playtime in minutes.");
        }

        private static void Boss(MapData map, QaReport q, Encounter e)
        {
            var b = map.Placements.Find(p => p.Kind == Kinds.Boss); if (b == null) return; var p2 = map.Player;
            foreach (var a in e.Attacks) { double left = a.TelegraphSeconds - DodgeAnalysis.ReactionSeconds; q.Add(G, "boss.telegraph." + a.Id, left >= 0.1, true, left, ">= 0.1 s after reaction", Evidence.Computed, "Time to act once the player has reacted (" + DodgeAnalysis.ReactionSeconds + " s).", "slow_boss", new[] { a.Id }); }
            foreach (var r in DodgeAnalysis.Run(map, e.Room, e.Attacks, b.Radius))
            {
                q.Add(G, "boss.dodge_dash." + r.Attack, r.WithDash >= 0.9, map.MapType == MapTypes.BossArena, r.WithDash, ">= 0.9", Evidence.Estimate, "Share of threatened positions that can escape with dash ready (" + r.Samples + " samples).", "slow_boss", new[] { r.Attack }, r.HasWorst ? r.Worst : (Vec3?)null);
                q.Add(G, "boss.dodge_run." + r.Attack, r.WithoutDash >= 0.35, false, r.WithoutDash, ">= 0.35", Evidence.Estimate, "Same while the dash is on cooldown.", "slow_boss", new[] { r.Attack });
            }
            int idx = map.Graph.Nodes.FindIndex(n => n.Id == e.Room); var g = map.Grid; var walk = new GridNav(map, p2.CharacterRadius).Walk; int open = 0, all = 0;
            for (int i = 0; i < g.Room.Length; i++) if (g.Room[i] == idx) { all++; if (walk[i]) open++; }
            double ratio = open / (double)Math.Max(1, all); q.Add(G, "boss.open_ratio", ratio >= 0.6 && ratio <= 0.97, false, ratio, "0.6..0.97", Evidence.Computed, "Usable share of the arena: enough space, but not an empty box.", ratio < 0.6 ? "clear_room" : null, new[] { e.Room }); // removing props cannot help an empty room
            var cam = map.Camera; if (cam.Type == "quarter_view" || cam.Type == "top_down")
            {
                double depth = 2 * cam.Distance * Math.Tan(cam.FovDegrees * Math.PI / 360) / Math.Max(0.3, Math.Sin(cam.PitchDegrees * Math.PI / 180)); var n = map.Graph.Nodes[idx]; double size = Math.Min(n.Rect.W, n.Rect.H) * g.CellSize;
                q.Add(G, "boss.camera_fit", size / depth <= 2.0, false, size / depth, "<= 2 screens", Evidence.Estimate, "Arena width against the visible ground depth. Above 1.2 the game needs off-screen indicators or a pulled-back boss camera.");
            }
        }

        public static void Visual(MapData map, LevelSpec spec, QaReport q, INavGraph nav)
        {
            q.Add(V, "lighting.present", map.Lighting != null, false, map.Lighting == null ? 0 : map.Lighting.Lights.Count, "setup exists", Evidence.Computed, "Lighting setup.", "redecorate");
            if (map.Look != null)
            {
                var pal = LookColors.Problems(map.Look.Colors); q.Add(V, "look.colors", pal.Count == 0, false, pal.Count, "= 0", Evidence.Computed, pal.Count == 0 ? "Floor, walls and accent are told apart by brightness and colour." : string.Join("; ", pal));
                var dress = Dresser.Build(map); var bad = Dresser.Problems(map, dress);
                q.Add(V, "look.dressing_clear", bad.Count == 0, false, bad.Count, "= 0", Evidence.Computed, bad.Count == 0 ? dress.Pieces.Count + " dressing pieces (" + dress.Triangles + " triangles) stay out of the way" + (dress.Dropped.Count > 0 ? "; left out for the triangle limit: " + string.Join(", ", dress.Dropped) : "") + "." : "Dressing gets in the way: " + string.Join("; ", bad.Take(3)));
            }
            var props = map.Placements.Where(p => p.Kind == Kinds.Prop || p.Kind == Kinds.Decal).ToList();
            if (props.Count > 0)
            {
                double worst = 0; string wr = null; foreach (var grp in props.GroupBy(p => p.Room)) { int n = grp.Count(); if (n < 6) continue; double s = grp.GroupBy(p => p.Type).Max(k => k.Count()) / (double)n; if (s > worst) { worst = s; wr = grp.Key; } }
                q.Add(V, "props.repetition", worst <= 0.5, false, worst, "<= 0.5", Evidence.Computed, "Largest share of one prop type inside a room.", "redecorate", wr == null ? null : new[] { wr });
            }
            var solid = map.Placements.Where(p => p.Blocks && p.Radius > 0).ToList(); var hit = new List<string>();
            var cells = new Dictionary<long, List<Placement>>(); foreach (var p in solid) { long k = (long)Math.Floor(p.Position.X / 8) * 100003 + (long)Math.Floor(p.Position.Z / 8); List<Placement> l; if (!cells.TryGetValue(k, out l)) cells[k] = l = new List<Placement>(); l.Add(p); }
            foreach (var p in solid) for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) { List<Placement> l; if (!cells.TryGetValue((long)(Math.Floor(p.Position.X / 8) + dx) * 100003 + (long)Math.Floor(p.Position.Z / 8) + dz, out l)) continue; foreach (var o in l) if (string.CompareOrdinal(o.Id, p.Id) > 0 && Vec3.Distance(o.Position, p.Position) < (o.Radius + p.Radius) * 0.75) hit.Add(o.Id); }
            q.Add(V, "props.overlap", hit.Count == 0, false, hit.Count, "= 0", Evidence.Computed, "Solid props that intersect clearly.", "remove_props", hit);
            if (map.Grid != null && map.Grid.Plane == "xz")
            {
                var g = map.Grid; var outside = map.Placements.Where(p => Kinds.IsDecoration(p.Kind) && p.Kind != Kinds.Light).Where(p => { var c = g.CellAt(p.Position); return !g.Open(c.X, c.Y); }).Select(p => p.Id).ToList();
                q.Add(V, "props.inside_walls", outside.Count == 0, false, outside.Count, "= 0", Evidence.Computed, "Props standing in walls or outside.", "remove_props", outside);
                if (map.Lighting != null) { var dark = map.Graph.Nodes.Where(n => n.Critical && !map.Lighting.Lights.Any(l => l.Room == n.Id)).Select(n => n.Id).ToList(); q.Add(V, "lighting.critical_rooms", dark.Count == 0, false, dark.Count, "= 0 dark rooms", Evidence.Computed, "Critical rooms without any light.", null, dark); }
                Occlusion(map, q, nav);
            }
            var marks = map.Placements.Where(p => p.Kind == Kinds.Landmark).ToList();
            if (map.Grid == null || map.Grid.Plane == "xz") if (map.CubeWorld == null && map.Platforms == null)
            {
                int start = nav.Nearest(map.Spawn), goal = nav.Nearest(map.Goal); var path = Pathfinder.AStar(nav, start, goal, null, true); int see = 0, n = 0;
                if (path.Found) for (int i = 0; i < path.Nodes.Count; i += 4) { n++; var a = nav.Position(path.Nodes[i]); if (marks.Any(m => map.Grid != null ? Vec3.DistanceXZ(a, m.Position) < 30 && EnvironmentStage.Sight(map.Grid, a, m.Position) : Visible(map, a, m))) see++; }
                double s = n == 0 ? 0 : see / (double)n; double th = map.Grid != null ? 0.15 : 0.4; q.Add(V, "landmark.visibility", s >= th, false, s, ">= " + th, Evidence.Estimate, "Share of the main route with a landmark in line of sight.", "redecorate");
            }
        }

        private static bool Visible(MapData map, Vec3 a, Placement m)
        {
            if (map.Terrain == null) return Vec3.DistanceXZ(a, m.Position) < 45; double d = Vec3.DistanceXZ(a, m.Position); int n = (int)(d / 4) + 1; Vec3 e = a + new Vec3(0, 1.7, 0), t = m.Position + new Vec3(0, Math.Max(2, m.Height), 0);
            for (int i = 1; i < n; i++) { var p = e + (t - e) * (i / (double)n); if (map.Terrain.Sample(p.X, p.Z) > p.Y) return false; }
            return true;
        }

        /// <summary>Rays from sample points of the critical path to the camera against wall height. Walls that fade in game make this pessimistic.</summary>
        private static void Occlusion(MapData map, QaReport q, INavGraph nav)
        {
            var cam = map.Camera; if (cam.Type != "quarter_view") return; var g = map.Grid; double wall = 0; foreach (var b in map.Graybox) if (b.Kind == "wall") { wall = Math.Max(wall, b.Size.Y - GrayboxBuilder.FloorThickness); }
            double pitch = cam.PitchDegrees * Math.PI / 180, yaw = cam.YawDegrees * Math.PI / 180, dx = -Math.Sin(yaw) * Math.Cos(pitch), dz = -Math.Cos(yaw) * Math.Cos(pitch), dy = Math.Sin(pitch); int hid = 0, n = 0;
            for (int i = 0; i < g.Cells.Length; i++) { if (!CellType.IsOpen(g.Cells[i]) || g.Room[i] < 0 || i % 3 != 0) continue; n++; var p = g.World(i % g.Width, i / g.Width); p.Y += 1.2; double fy = p.Y - 1.2; for (double t = 0.4; t < cam.Distance; t += 0.4) { double y = p.Y + dy * t; if (y > fy + wall) break; var c = g.CellAt(new Vec3(p.X + dx * t, 0, p.Z + dz * t)); int k = g.At(c.X, c.Y); if (k == CellType.Wall || k == CellType.Pillar) { hid++; break; } } }
            double s = hid / (double)Math.Max(1, n); q.Add(V, "camera.occlusion", s <= 0.25, false, s, "<= 0.25", Evidence.Estimate, "Share of room floor where a wall hides the character from the default camera. Above the limit the game needs wall fade or lower near walls.");
        }

        public static void Performance(MapData map, LevelSpec spec, QaReport q)
        {
            var b = spec.Performance.Budget ?? new PerformanceBudget(); double tris = map.Graybox.Count * 12; double v;
            if (map.Stats.TryGetValue("voxel.triangles", out v)) tris += v; if (map.Terrain != null) tris += (map.Terrain.Resolution - 1.0) * (map.Terrain.Resolution - 1) * 2;
            tris += map.Placements.Count(p => p.Kind == Kinds.Vegetation) * 160.0 + map.Placements.Count(p => p.Kind != Kinds.Vegetation) * 300.0;
            int objects = map.Placements.Count + map.Graybox.Count / 8 + (map.Voxels != null ? map.Voxels.Chunks.Count : 0), colliders = map.Graybox.Count + map.Placements.Count(p => p.Blocks) + (map.Voxels != null ? map.Voxels.Chunks.Count : 0), lights = map.Lighting == null ? 0 : map.Lighting.Lights.Count;
            int draws = map.Placements.Where(p => p.Kind != Kinds.Vegetation).Select(p => p.Type + p.Room).Distinct().Count() * 2 + map.Placements.Where(p => p.Kind == Kinds.Vegetation).Select(p => p.Type).Distinct().Count() * 8 + map.Graph.Nodes.Count * 4 + (map.Voxels != null ? map.Voxels.Chunks.Count : 0);
            q.Add(P, "budget.triangles", tris <= b.MaxTriangles, false, tris, "<= " + b.MaxTriangles, Evidence.Estimate, "Triangles in the whole level before culling.", "thin_vegetation");
            q.Add(P, "budget.objects", objects <= b.MaxObjects, false, objects, "<= " + b.MaxObjects, Evidence.Estimate, "Scene objects.", "thin_vegetation"); q.Add(P, "budget.colliders", colliders <= b.MaxColliders, false, colliders, "<= " + b.MaxColliders, Evidence.Estimate, "Colliders.", "thin_vegetation");
            q.Add(P, "budget.draw_calls", draws <= b.MaxDrawCalls, false, draws, "<= " + b.MaxDrawCalls, Evidence.Estimate, "Draw calls with instancing, whole level visible."); q.Add(P, "budget.lights", lights <= b.MaxRealtimeLights, false, lights, "<= " + b.MaxRealtimeLights, Evidence.Computed, "Realtime lights.", "trim_lights");
        }
    }

    public struct PlaytimeParts { public double Travel, Combat, Puzzle, Explore; public double Minutes { get { return Travel + Combat + Puzzle + Explore; } } }

    public static class Playtime
    {
        /// <summary>Section-sum model in minutes: walking + fights + puzzles + looking around. A model, not a measurement.</summary>
        public static PlaytimeParts Estimate(MapData map, INavGraph nav, LevelSpec spec)
        {
            var t = new PlaytimeParts(); double len = map.Graph.Edges.Sum(e => e.Length); if (map.Grid != null) len += map.Graph.Nodes.Sum(n => Math.Sqrt(Math.Max(0, n.Area)));
            double back = 1 + 0.5 * map.Graph.Nodes.Count(n => !n.Critical) / (double)Math.Max(1, map.Graph.Nodes.Count); if (map.CubeWorld != null) len = map.CubeWorld.Slots.Count * map.CubeWorld.SlotSize;
            t.Travel = len * back / Math.Max(0.5, map.Player.MovementSpeed * 0.7) / 60; t.Combat = map.Encounters.Sum(e => e.EstimatedSeconds * (e.Kind == "boss" ? 1.6 : 1.1)) / 60;
            t.Puzzle = map.Puzzles.Sum(p => 25 + 9 * p.Solution.Count) / 60.0; t.Explore = (map.Graph.Nodes.Count * 9 + map.Placements.Count(p => p.Kind == Kinds.Treasure || p.Kind == Kinds.Resource) * 4 + map.Placements.Count(p => p.Kind == Kinds.Shop) * 45) / 60.0;
            if (map.Platforms != null) t.Travel += map.Platforms.Count * 2.5 / 60; return t;
        }
    }
}
