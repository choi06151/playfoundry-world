using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    /// <summary>Lock-and-key mission graph embedded in space. Default for 3D / roguelite dungeons and AI-directed layouts.</summary>
    public sealed class MissionDungeonGenerator : IMapGenerator
    {
        public string Id { get { return "mission_graph"; } }
        public string Version { get { return "1.0"; } }
        public IReadOnlyList<string> MapTypes { get { return new[] { WorldStudio.Core.MapTypes.Dungeon }; } }

        public MapData Generate(LevelSpec spec, long seed)
        {
            var root = new Rng(seed);
            int cw = DungeonAssembler.CorridorWidth(spec);
            for (int attempt = 0; attempt < 40; attempt++)
            {
                var rng = root.Fork("attempt", attempt);
                var mission = spec.Directed != null && spec.Directed.Rooms.Count > 0 ? MissionGrammar.FromDirected(spec, rng.Fork("mission")) : MissionGrammar.Generate(spec, rng.Fork("mission"));
                var map = MapFactory.New(spec, seed, this);
                map.History.AddRange(mission.Derivation);
                var asm = new DungeonAssembler(spec, mission, cw, false, map.History);
                if (!asm.PlaceOrganic(rng.Fork("place"))) continue;
                if (spec.Layout.Width > 0 && (asm.W > spec.Layout.Width || asm.H > Math.Max(spec.Layout.Height, spec.Layout.Width)) && attempt < 39) continue;
                if (!asm.RouteAll()) continue;
                int loops = asm.AddLoops(spec.Directed != null ? 0 : spec.Layout.LoopCount, rng.Fork("loops"));
                asm.Emit(map, rng.Fork("emit"));
                map.History.Add("layout attempt " + attempt + ", loops " + loops + ", " + asm.W + "x" + asm.H + " cells, corridor " + cw);
                GrayboxBuilder.FromGrid(map, spec.Layout.WallHeight);
                GrayboxBuilder.Bounds(map);
                map.Stats["layout.attempts"] = attempt + 1;
                return map;
            }
            throw new GenerationException("mission_graph: no valid spatial embedding in 40 attempts (seed " + seed + "). Reduce room_count/room_max or raise layout.width.");
        }
    }

    /// <summary>
    /// Space first, roles second. Rooms come from BSP leaves or a drunkard's walk on a lattice; connections from Delaunay + minimum
    /// spanning tree + extra edges; roles from graph analysis. Fits a fixed canvas, which mission_graph does not.
    /// </summary>
    public sealed class SpaceFirstDungeonGenerator : IMapGenerator
    {
        private readonly string _id;
        public SpaceFirstDungeonGenerator(string id) { _id = id; }
        public string Id { get { return _id; } }
        public string Version { get { return "1.0"; } }
        public IReadOnlyList<string> MapTypes { get { return new[] { WorldStudio.Core.MapTypes.TilemapDungeon, WorldStudio.Core.MapTypes.Dungeon }; } }

        public MapData Generate(LevelSpec spec, long seed)
        {
            var root = new Rng(seed);
            bool flat2D = spec.MapType == WorldStudio.Core.MapTypes.TilemapDungeon;
            int cw = spec.Layout.CorridorWidth > 0 ? spec.Layout.CorridorWidth | 1 : flat2D ? 1 : DungeonAssembler.CorridorWidth(spec);
            string last = "";
            for (int attempt = 0; attempt < 40; attempt++)
            {
                var rng = root.Fork("attempt", attempt);
                var map = MapFactory.New(spec, seed, this);
                int half = (cw - 1) / 2, gap = 2 * (half + 2) - 1;
                int w, h;
                List<RectI> rooms;
                if (_id == "bsp") rooms = BspRooms(spec, rng.Fork("rooms"), gap, flat2D, out w, out h);
                else rooms = WalkRooms(spec, rng.Fork("rooms"), gap, out w, out h);
                if (rooms.Count < spec.Layout.RoomCount) { last = "only " + rooms.Count + " rooms fit"; continue; }
                var mission = Analyse(spec, rooms, rng.Fork("graph"));
                if (mission == null) { last = "graph too shallow"; continue; }
                map.History.AddRange(mission.Derivation);
                bool strict = mission.KeyNodes.Count > 0;
                var asm = new DungeonAssembler(spec, mission, cw, !strict, map.History);
                asm.SetRooms(rooms, w, h);
                if (!asm.RouteAll()) { last = "corridor routing failed"; continue; }
                asm.Emit(map, rng.Fork("emit"));
                map.History.Add(_id + " attempt " + attempt + ", " + w + "x" + h + " cells");
                GrayboxBuilder.FromGrid(map, spec.Layout.WallHeight);
                GrayboxBuilder.Bounds(map);
                map.Stats["layout.attempts"] = attempt + 1;
                return map;
            }
            throw new GenerationException(_id + ": no valid layout in 40 attempts (seed " + seed + "): " + last + ".");
        }

        private static List<RectI> BspRooms(LevelSpec spec, Rng rng, int gap, bool flat2D, out int w, out int h)
        {
            int lo = spec.Layout.RoomMin > 0 ? spec.Layout.RoomMin : flat2D ? 5 : 8;
            int hi = spec.Layout.RoomMax > 0 ? spec.Layout.RoomMax : flat2D ? 13 : 20;
            int auto = (int)Math.Ceiling(Math.Sqrt(spec.Layout.RoomCount * 1.5) * ((lo + hi) / 2.0 + gap));
            w = spec.Layout.Width > 0 ? spec.Layout.Width : flat2D ? 64 : auto;
            h = spec.Layout.Height > 0 ? spec.Layout.Height : w;
            int minLeaf = lo + gap;
            int margin = 2;
            var leaves = BspTree.Split(new RectI(margin, margin, w - 2 * margin, h - 2 * margin), spec.Layout.RoomCount, minLeaf, rng);
            var rooms = new List<RectI>();
            foreach (var l in leaves)
            {
                int mw = Math.Min(hi, l.W - gap), mh = Math.Min(hi, l.H - gap);
                if (mw < lo || mh < lo) continue;
                int rw = rng.RangeInclusive(Math.Max(lo, (int)(mw * 0.65)), mw), rh = rng.RangeInclusive(Math.Max(lo, (int)(mh * 0.65)), mh);
                rooms.Add(new RectI(l.X + rng.RangeInclusive(0, l.W - gap - rw) + gap / 2, l.Y + rng.RangeInclusive(0, l.H - gap - rh) + gap / 2, rw, rh));
            }
            return rooms;
        }

        private static List<RectI> WalkRooms(LevelSpec spec, Rng rng, int gap, out int w, out int h)
        {
            int lo = spec.Layout.RoomMin > 0 ? spec.Layout.RoomMin : 8, hi = spec.Layout.RoomMax > 0 ? spec.Layout.RoomMax : 16;
            int pitch = hi + gap;
            var cells = new List<Cell> { new Cell(0, 0) };
            var used = new HashSet<Cell> { new Cell(0, 0) };
            Cell at = cells[0];
            int guard = 0;
            while (cells.Count < spec.Layout.RoomCount && guard++ < 10000)
            {
                if (rng.Chance(0.25)) at = rng.Pick(cells);
                int d = rng.Range(0, 4);
                var n = new Cell(at.X + Dirs.X4[d], at.Y + Dirs.Y4[d]);
                if (used.Contains(n)) { at = n; continue; }
                int near = 0;
                for (int k = 0; k < 4; k++) if (used.Contains(new Cell(n.X + Dirs.X4[k], n.Y + Dirs.Y4[k]))) near++;
                if (near > 1 && rng.Chance(0.7)) continue; // avoid blobs
                used.Add(n); cells.Add(n); at = n;
            }
            int x0 = cells.Min(c => c.X), y0 = cells.Min(c => c.Y);
            w = (cells.Max(c => c.X) - x0 + 1) * pitch + gap + 4; h = (cells.Max(c => c.Y) - y0 + 1) * pitch + gap + 4;
            var rooms = new List<RectI>();
            foreach (var c in cells)
            {
                int rw = rng.RangeInclusive(lo, hi), rh = rng.RangeInclusive(lo, hi);
                rooms.Add(new RectI((c.X - x0) * pitch + gap + 2 + (hi - rw) / 2, (c.Y - y0) * pitch + gap + 2 + (hi - rh) / 2, rw, rh));
            }
            return rooms;
        }

        /// <summary>MST + extra edges, then assigns roles so that the mission constraints hold.</summary>
        private static Mission Analyse(LevelSpec spec, List<RectI> rooms, Rng rng)
        {
            int n = rooms.Count;
            var xs = rooms.Select(r => r.X + r.W * 0.5).ToList(); var ys = rooms.Select(r => r.Y + r.H * 0.5).ToList();
            var rest = new List<IndexEdge>();
            var tree = GraphAlgorithms.MinimumSpanningTree(n, GraphAlgorithms.Delaunay(xs, ys), rest);
            var adj = GraphAlgorithms.Adjacency(n, tree);
            // tree diameter = longest unavoidable route
            int a = Farthest(GraphAlgorithms.Bfs(adj, 0));
            var parent = new int[n];
            var dist = GraphAlgorithms.Bfs(adj, a, parent);
            int b = Farthest(dist);
            if (rng.Chance(0.5)) { int t = a; a = b; b = t; dist = GraphAlgorithms.Bfs(adj, a, parent); }
            if (dist[b] < 3) return null;

            var m = new Mission();
            for (int i = 0; i < n; i++) { var node = m.Add(Roles.Combat, -1, false); node.Width = rooms[i].W; node.Height = rooms[i].H; }
            for (int c = b; c >= 0; c = parent[c]) { m.Critical.Insert(0, c); m.Nodes[c].Critical = true; }
            for (int i = 0; i < n; i++) m.Nodes[i].Parent = parent[i];
            var byDepth = Enumerable.Range(0, n).OrderBy(i => dist[i]).ThenBy(i => i).ToList();
            foreach (int i in byDepth) if (parent[i] >= 0) m.Link(parent[i], i).Critical = m.Nodes[i].Critical;

            m.Nodes[a].Role = Roles.Start;
            m.Nodes[b].Role = spec.Layout.BossRoomCount > 0 ? Roles.Boss : Roles.Goal;
            foreach (int i in byDepth)
            {
                if (i == a || i == b) continue;
                bool pf = m.Nodes[parent[i]].Role == Roles.Combat;
                m.Nodes[i].Role = !spec.Gameplay.CombatEnabled || (pf && spec.Gameplay.ExplorationEnabled) ? Roles.Explore : Roles.Combat;
            }
            var leaves = byDepth.Where(i => i != a && i != b && !m.Nodes[i].Critical && m.Degree(i) == 1).OrderByDescending(i => dist[i]).ThenBy(i => rooms[i].Area()).ToList();
            var special = new HashSet<int>();

            // one lock per requested count, as deep as possible, with the key in a side branch before it
            int locks = 0;
            for (int k = 0; k < spec.Layout.LockCount; k++)
            {
                int at = Num.Clamp((int)Math.Round((k + 1.0) / (spec.Layout.LockCount + 1.0) * m.Critical.Count), 2, m.Critical.Count - 1);
                for (; at < m.Critical.Count; at++)
                {
                    var before = new HashSet<int>(m.Critical.Take(at));
                    int key = leaves.Where(l => !special.Contains(l) && before.Contains(CriticalAncestor(m, l))).DefaultIfEmpty(-1).First();
                    var e = m.EdgeTo(m.Critical[at]);
                    if (key < 0 || e.Requires != null) continue;
                    e.Kind = "locked"; e.Requires = "key_" + locks.ToString("00"); locks++;
                    special.Add(key); m.Nodes[key].Role = Roles.Key; m.KeyNodes.Add(key);
                    break;
                }
            }
            // zones
            foreach (int i in byDepth) if (parent[i] >= 0) m.Nodes[i].Zone = m.Nodes[parent[i]].Zone + (m.EdgeTo(i).Requires != null ? 1 : 0);

            var open = leaves.Where(l => !special.Contains(l)).ToList();
            int secrets = 0, shops = 0, treasure = 0;
            // smallest leaves become secrets, deepest become treasure
            foreach (int l in open.OrderBy(i => rooms[i].Area()).ThenBy(i => i).ToList()) { if (secrets >= spec.Layout.SecretRoomCount) break; m.Nodes[l].Role = Roles.Secret; m.EdgeTo(l).Kind = "secret"; special.Add(l); open.Remove(l); secrets++; }
            foreach (int l in open.ToList()) { if (treasure >= spec.Layout.TreasureRoomCount) break; m.Nodes[l].Role = Roles.Treasure; special.Add(l); open.Remove(l); treasure++; }
            var side = byDepth.Where(i => i != a && i != b && !special.Contains(i)).OrderBy(i => m.Nodes[i].Critical ? 1 : 0).ThenBy(i => Math.Abs(dist[i] - dist[b] * 0.6)).ThenBy(i => i).ToList();
            foreach (int i in side) { if (shops >= spec.Layout.ShopCount) break; m.Nodes[i].Role = Roles.Shop; special.Add(i); shops++; }
            // Missing special rooms are a property of this seed's tree; another attempt may offer more leaves.
            if (secrets < spec.Layout.SecretRoomCount || treasure < spec.Layout.TreasureRoomCount || shops < spec.Layout.ShopCount || locks < spec.Layout.LockCount) return null;

            int loops = 0;
            foreach (var e in rest)
            {
                if (loops >= spec.Layout.LoopCount) break;
                var p = m.Nodes[e.A]; var q = m.Nodes[e.B];
                if (p.Zone != q.Zone || Bad(p) || Bad(q) || Math.Abs(dist[e.A] - dist[e.B]) > 3) continue;
                m.Link(e.A, e.B).Loop = true; loops++;
            }
            m.Derivation.Add("space-first: " + n + " rooms, critical " + m.Critical.Count + ", locks " + locks + ", loops " + loops);
            return m;
        }

        private static bool Bad(MissionNode n) { return n.Role == Roles.Boss || n.Role == Roles.Secret || n.Role == Roles.Key || n.Role == Roles.Treasure; }
        private static int CriticalAncestor(Mission m, int i) { while (i >= 0 && !m.Nodes[i].Critical) i = m.Nodes[i].Parent; return i; }
        private static int Farthest(int[] d) { int b = 0; for (int i = 1; i < d.Length; i++) if (d[i] > d[b]) b = i; return b; }
    }

    /// <summary>Organic cave from cellular automata, analysed into chambers by clearance.</summary>
    public sealed class CaveGenerator : IMapGenerator
    {
        public string Id { get { return "cellular_cave"; } }
        public string Version { get { return "1.0"; } }
        public IReadOnlyList<string> MapTypes { get { return new[] { WorldStudio.Core.MapTypes.Cave }; } }

        public MapData Generate(LevelSpec spec, long seed)
        {
            var root = new Rng(seed);
            int w = spec.Layout.Width > 0 ? spec.Layout.Width : 90, h = spec.Layout.Height > 0 ? spec.Layout.Height : w;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                var rng = root.Fork("attempt", attempt);
                bool[] solid = CellularAutomata.Run(w, h, 0.455, 6, rng.Fork("ca"));
                var open = solid.Select(s => !s).ToArray();
                Connect(open, w, h);
                var g = new GridData(w, h, spec.Layout.CellSize) { Level = new int[w * h] };
                for (int i = 0; i < open.Length; i++) if (open[i]) g.Cells[i] = CellType.Floor;
                Widen(g);
                int openCount = g.Cells.Count(c => c == CellType.Floor);
                if (openCount < w * h * 0.25) continue;
                DungeonAssembler.Walls(g);
                var map = MapFactory.New(spec, seed, this);
                map.Grid = g;
                if (!Chambers(map, spec)) continue;
                GrayboxBuilder.FromGrid(map, spec.Layout.WallHeight);
                GrayboxBuilder.Bounds(map);
                map.History.Add("cellular automata attempt " + attempt + ", open " + openCount + " cells");
                return map;
            }
            throw new GenerationException("cellular_cave: no usable cave in 20 attempts (seed " + seed + ").");
        }

        /// <summary>Drops small pockets and tunnels the remaining components to the largest one.</summary>
        private static void Connect(bool[] open, int w, int h)
        {
            var sizes = new List<int>();
            var lab = CellularAutomata.Label(open, w, h, sizes);
            for (int i = 0; i < open.Length; i++) if (open[i] && sizes[lab[i]] < 40) open[i] = false;
            while (true)
            {
                sizes.Clear();
                lab = CellularAutomata.Label(open, w, h, sizes);
                if (sizes.Count <= 1) return;
                int main = 0; for (int i = 1; i < sizes.Count; i++) if (sizes[i] > sizes[main]) main = i;
                // multi-source BFS from the main cave through rock to the nearest other component
                var from = new int[open.Length]; var q = new Queue<int>();
                for (int i = 0; i < open.Length; i++) { from[i] = -2; if (lab[i] == main) { from[i] = -1; q.Enqueue(i); } }
                int hit = -1;
                while (q.Count > 0 && hit < 0)
                {
                    int c = q.Dequeue(); int x = c % w, y = c / w;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + Dirs.X4[d], ny = y + Dirs.Y4[d];
                        if (nx < 2 || ny < 2 || nx >= w - 2 || ny >= h - 2) continue;
                        int k = ny * w + nx;
                        if (from[k] != -2) continue;
                        from[k] = c;
                        if (lab[k] >= 0) { hit = k; break; }
                        q.Enqueue(k);
                    }
                }
                if (hit < 0) return;
                for (int c = hit; c >= 0; c = from[c])
                {
                    int x = c % w, y = c / w;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                        if (x + dx >= 2 && y + dy >= 2 && x + dx < w - 2 && y + dy < h - 2) open[(y + dy) * w + x + dx] = true;
                }
            }
        }

        /// <summary>Removes one-cell pinches so that the player and mid-sized enemies fit.</summary>
        private static void Widen(GridData g)
        {
            var add = new List<int>();
            for (int y = 2; y < g.Height - 2; y++) for (int x = 2; x < g.Width - 2; x++)
            {
                if (!g.Open(x, y)) continue;
                if (!g.Open(x - 1, y) && !g.Open(x + 1, y)) add.Add(g.Idx(x + 1 < g.Width - 2 ? x + 1 : x - 1, y));
                if (!g.Open(x, y - 1) && !g.Open(x, y + 1)) add.Add(g.Idx(x, y + 1 < g.Height - 2 ? y + 1 : y - 1));
            }
            foreach (int i in add) g.Cells[i] = CellType.Floor;
        }

        private static bool Chambers(MapData map, LevelSpec spec)
        {
            var g = map.Grid; int w = g.Width, h = g.Height;
            var clear = DistanceField.ToBlocked(g);
            int want = Math.Max(4, spec.Layout.RoomCount);
            var centers = new List<int>();
            var order = Enumerable.Range(0, clear.Length).Where(i => clear[i] >= 2.0).OrderByDescending(i => clear[i]).ThenBy(i => i).ToList();
            foreach (int i in order)
            {
                if (centers.Count >= want) break;
                if (centers.All(c => { double dx = c % w - i % w, dy = c / w - i / w; return Math.Sqrt(dx * dx + dy * dy) > clear[c] + clear[i] + 3; })) centers.Add(i);
            }
            if (centers.Count < 4) return false;
            // geodesic Voronoi: every open cell belongs to the chamber it is closest to on foot
            var q = new Queue<int>();
            for (int c = 0; c < centers.Count; c++) { g.Room[centers[c]] = c; q.Enqueue(centers[c]); }
            var pairs = new HashSet<long>(); var edges = new List<IndexEdge>();
            while (q.Count > 0)
            {
                int i = q.Dequeue(); int x = i % w, y = i / w;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + Dirs.X4[d], ny = y + Dirs.Y4[d];
                    if (!g.Open(nx, ny)) continue;
                    int k = g.Idx(nx, ny);
                    if (g.Room[k] < 0) { g.Room[k] = g.Room[i]; q.Enqueue(k); }
                    else if (g.Room[k] != g.Room[i])
                    {
                        int a = Math.Min(g.Room[k], g.Room[i]), b = Math.Max(g.Room[k], g.Room[i]);
                        if (pairs.Add((long)a * 4096 + b))
                        {
                            double dx = centers[a] % w - centers[b] % w, dy = centers[a] / w - centers[b] / w;
                            edges.Add(new IndexEdge(a, b, Math.Sqrt(dx * dx + dy * dy) * g.CellSize));
                        }
                    }
                }
            }
            GraphAlgorithms.Sort(edges);
            var adj = GraphAlgorithms.Adjacency(centers.Count, edges);
            int s = 0; var ds = GraphAlgorithms.Bfs(adj, 0);
            for (int i = 0; i < ds.Length; i++) { if (ds[i] < 0) return false; if (ds[i] > ds[s]) s = i; }
            var par = new int[centers.Count]; ds = GraphAlgorithms.Bfs(adj, s, par);
            int e = s; for (int i = 0; i < ds.Length; i++) if (ds[i] > ds[e]) e = i;
            if (ds[e] < 2) return false;
            var crit = new List<int>(); for (int c = e; c >= 0; c = par[c]) crit.Insert(0, c);
            bool fight = false;
            for (int c = 0; c < centers.Count; c++)
            {
                string role = c == s ? Roles.Start : c == e ? (spec.Layout.BossRoomCount > 0 ? Roles.Boss : Roles.Goal) : adj[c].Count == 1 ? Roles.Treasure : (fight = !fight) && spec.Gameplay.CombatEnabled ? Roles.Combat : Roles.Explore;
                int minx = w, miny = h, maxx = 0, maxy = 0, area = 0;
                for (int i = 0; i < g.Room.Length; i++) if (g.Room[i] == c) { int x = i % w, y = i / w; area++; minx = Math.Min(minx, x); maxx = Math.Max(maxx, x); miny = Math.Min(miny, y); maxy = Math.Max(maxy, y); }
                map.Graph.Nodes.Add(new GraphNode { Id = "room_" + c.ToString("00"), Role = role, Critical = crit.Contains(c), Rect = new RectI(minx, miny, maxx - minx + 1, maxy - miny + 1), Center = g.World(centers[c] % w, centers[c] / w).Rounded(), Area = Num.R(area * g.CellSize * g.CellSize) });
            }
            for (int k = 0; k < edges.Count; k++)
            {
                bool cr = false; for (int i = 1; i < crit.Count; i++) cr |= (crit[i] == edges[k].A && crit[i - 1] == edges[k].B) || (crit[i] == edges[k].B && crit[i - 1] == edges[k].A);
                map.Graph.Edges.Add(new GraphEdge { Id = "edge_" + k.ToString("00"), From = map.Graph.Nodes[edges[k].A].Id, To = map.Graph.Nodes[edges[k].B].Id, Critical = cr, Length = Num.R(edges[k].Length) });
            }
            map.Graph.CriticalPath = crit.Select(c => map.Graph.Nodes[c].Id).ToList();
            GraphUtil.FillDepth(map);
            map.Spawn = map.Graph.Nodes[s].Center; map.Goal = map.Graph.Nodes[e].Center;
            return true;
        }
    }

    public static class DistanceField
    {
        /// <summary>Distance in cells from each open cell's centre to the nearest blocked cell's edge (8SSEDT-style two-pass chamfer).</summary>
        public static double[] ToBlocked(GridData g, bool[] extraBlocked = null)
        {
            int w = g.Width, h = g.Height; const double D = 1.41421356;
            var d = new double[w * h];
            for (int i = 0; i < d.Length; i++) d[i] = CellType.IsOpen(g.Cells[i]) && (extraBlocked == null || !extraBlocked[i]) ? 1e9 : 0;
            Func<int, int, double> at = (x, y) => x < 0 || y < 0 || x >= w || y >= h ? 0 : d[y * w + x];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = y * w + x; if (d[i] == 0) continue;
                d[i] = Math.Min(d[i], Math.Min(Math.Min(at(x - 1, y) + 1, at(x, y - 1) + 1), Math.Min(at(x - 1, y - 1) + D, at(x + 1, y - 1) + D)));
            }
            for (int y = h - 1; y >= 0; y--) for (int x = w - 1; x >= 0; x--)
            {
                int i = y * w + x; if (d[i] == 0) continue;
                d[i] = Math.Min(d[i], Math.Min(Math.Min(at(x + 1, y) + 1, at(x, y + 1) + 1), Math.Min(at(x + 1, y + 1) + D, at(x - 1, y + 1) + D)));
            }
            for (int i = 0; i < d.Length; i++) d[i] = Math.Max(0, d[i] - 0.5);
            return d;
        }
    }
}
