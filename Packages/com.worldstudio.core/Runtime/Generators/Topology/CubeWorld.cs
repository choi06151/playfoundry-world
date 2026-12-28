using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    /// <summary>
    /// Extension point for worlds that are not a plane. A topology owns its slots' adjacency and the moves that change it;
    /// the rest of the studio only sees an <see cref="INavGraph"/>.
    /// </summary>
    public interface IWorldTopology
    {
        string Id { get; }
        IReadOnlyList<string> Moves(MapData map);
        /// <summary>Applies a move in place and refreshes links, stability and environment state.</summary>
        void Apply(MapData map, string move);
        INavGraph Nav(MapData map);
    }

    public static class Topologies
    {
        private static readonly Dictionary<string, IWorldTopology> Map = new Dictionary<string, IWorldTopology> { { MapTypes.CubeWorld, new CubeTopology() } };
        public static IWorldTopology For(string mapType) { IWorldTopology t; return Map.TryGetValue(mapType ?? "", out t) ? t : null; }
        public static void Register(string mapType, IWorldTopology t) { Map[mapType] = t; }
    }

    /// <summary>
    /// Cube surface with n x n slots per face. Everything is derived from integer geometry in half-slot units: two slots are neighbours
    /// when they share an edge midpoint, and a layer turn rotates content (biome, sockets) between fixed slots.
    /// </summary>
    public sealed class CubeTopology : IWorldTopology
    {
        public string Id { get { return "cube"; } }
        internal static readonly int[][] N = { new[] { 0, 1, 0 }, new[] { 0, -1, 0 }, new[] { 1, 0, 0 }, new[] { -1, 0, 0 }, new[] { 0, 0, 1 }, new[] { 0, 0, -1 } };
        internal static readonly int[][] U = { new[] { 1, 0, 0 }, new[] { 1, 0, 0 }, new[] { 0, 0, 1 }, new[] { 0, 0, 1 }, new[] { 1, 0, 0 }, new[] { 1, 0, 0 } };
        internal static readonly int[][] V = { new[] { 0, 0, 1 }, new[] { 0, 0, 1 }, new[] { 0, 1, 0 }, new[] { 0, 1, 0 }, new[] { 0, 1, 0 }, new[] { 0, 1, 0 } };

        internal static int[] Center(int face, int u, int v, int n)
        {
            var c = new int[3];
            for (int k = 0; k < 3; k++) c[k] = N[face][k] * n + U[face][k] * (2 * u + 1 - n) + V[face][k] * (2 * v + 1 - n);
            return c;
        }
        internal static int[] Side(int face, int s) { var a = s % 2 == 0 ? U[face] : V[face]; int k = s < 2 ? 1 : -1; return new[] { a[0] * k, a[1] * k, a[2] * k }; }
        private static string Key(int[] a) { return a[0] + "," + a[1] + "," + a[2]; }
        private static int[] Add(int[] a, int[] b) { return new[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] }; }

        public static List<CubeSlot> Build(int n, double size)
        {
            var slots = new List<CubeSlot>(); var mid = new Dictionary<string, List<int[]>>();
            for (int f = 0; f < 6; f++) for (int v = 0; v < n; v++) for (int u = 0; u < n; u++)
            {
                var c = Center(f, u, v, n);
                for (int s = 0; s < 4; s++)
                {
                    string k = Key(Add(c, Side(f, s))); List<int[]> l;
                    if (!mid.TryGetValue(k, out l)) mid[k] = l = new List<int[]>();
                    l.Add(new[] { slots.Count, s });
                }
                slots.Add(new CubeSlot
                {
                    Id = "slot_" + f + "_" + u + "_" + v, Face = f, U = u, V = v, Sockets = new int[4], Linked = new int[4], Neighbors = new string[4],
                    Position = (new Vec3(c[0], c[1], c[2]) * (size / 2)).Rounded(), Normal = new Vec3(N[f][0], N[f][1], N[f][2])
                });
            }
            foreach (var l in mid.Values) { slots[l[0][0]].Neighbors[l[0][1]] = slots[l[1][0]].Id; slots[l[1][0]].Neighbors[l[1][1]] = slots[l[0][0]].Id; }
            return slots;
        }

        public static int Opposite(List<CubeSlot> slots, int a, int side, Dictionary<string, int> index, out int other)
        {
            other = index[slots[a].Neighbors[side]];
            var n = slots[other].Neighbors;
            // two slots share at most one edge for n >= 2; corners of n = 1 also share one edge per pair
            for (int s = 0; s < 4; s++) if (n[s] == slots[a].Id) return s;
            throw new InvalidOperationException("cube adjacency is not symmetric");
        }

        public static Dictionary<string, int> Index(List<CubeSlot> s) { var d = new Dictionary<string, int>(); for (int i = 0; i < s.Count; i++) d[s[i].Id] = i; return d; }

        public static void Refresh(MapData map)
        {
            var c = map.CubeWorld; var idx = Index(c.Slots); int match = 0, paths = 0;
            for (int i = 0; i < c.Slots.Count; i++) for (int s = 0; s < 4; s++)
            {
                int o; int os = Opposite(c.Slots, i, s, idx, out o);
                bool a = c.Slots[i].Sockets[s] == 1, b = c.Slots[o].Sockets[os] == 1;
                c.Slots[i].Linked[s] = a && b ? 1 : 0;
                if (o > i || (o == i && os > s)) { if (a || b) { paths++; if (a && b) match++; } }
            }
            c.Stability = paths == 0 ? 1 : Num.R(match / (double)paths);
            c.EnvironmentState = c.Stability >= 0.85 ? "calm" : c.Stability >= c.CoreThreshold ? "unsettled" : "collapsing";
            c.CoreOpen = c.Stability >= c.CoreThreshold;
            map.Graph.Edges.Clear();
            for (int i = 0; i < c.Slots.Count; i++) for (int s = 0; s < 4; s++) if (c.Slots[i].Linked[s] == 1 && idx[c.Slots[i].Neighbors[s]] > i)
                map.Graph.Edges.Add(new GraphEdge { Id = "edge_" + map.Graph.Edges.Count.ToString("000"), From = c.Slots[i].Id, To = c.Slots[i].Neighbors[s], Kind = c.Slots[i].Face == c.Slots[idx[c.Slots[i].Neighbors[s]]].Face ? "corridor" : "seam", Length = c.SlotSize });
            for (int i = 0; i < c.Slots.Count; i++) map.Graph.Nodes[i].Notes = c.Slots[i].Biome;
            if (map.Lighting != null) ApplyEnvironment(map);
        }

        /// <summary>The world visibly reacts to stability.</summary>
        public static void ApplyEnvironment(MapData map)
        {
            var c = map.CubeWorld; double bad = 1 - c.Stability;
            map.Lighting.FogDensity = Num.R(0.004 + 0.03 * bad); map.Lighting.Saturation = Num.R(10 - 60 * bad); map.Lighting.Weather = c.EnvironmentState == "calm" ? "clear" : c.EnvironmentState == "unsettled" ? "mist" : "ash";
        }

        public IReadOnlyList<string> Moves(MapData map)
        {
            var l = new List<string>(); int n = map.CubeWorld.SlotsPerFace;
            foreach (char ax in "xyz") for (int i = 0; i < n; i++) { l.Add(ax + i.ToString() + "+"); l.Add(ax + i.ToString() + "-"); }
            return l;
        }
        public static string Inverse(string m) { return m.Substring(0, m.Length - 1) + (m.EndsWith("+") ? "-" : "+"); }

        /// <summary>move = axis, layer, sign: "x0+" turns the x = 0 layer by +90 degrees.</summary>
        public void Apply(MapData map, string move)
        {
            var c = map.CubeWorld; int n = c.SlotsPerFace;
            int ax = "xyz".IndexOf(move[0]), layer, sg = move[move.Length - 1] == '+' ? 1 : -1;
            if (ax < 0 || !int.TryParse(move.Substring(1, move.Length - 2), out layer) || layer < 0 || layer >= n) throw new SpecException("Unknown cube move '" + move + "'. Use e.g. x0+, y2-.");
            Func<int[], int[]> rot = a => { int b = (ax + 1) % 3, d = (ax + 2) % 3; var r = new int[3]; r[ax] = a[ax]; r[b] = -sg * a[d]; r[d] = sg * a[b]; return r; };
            var find = new Dictionary<string, int>();
            for (int i = 0; i < c.Slots.Count; i++) { var s = c.Slots[i]; find[Key(Center(s.Face, s.U, s.V, n)) + "|" + Key(N[s.Face])] = i; }
            int lo = 2 * layer - n; // layer spans [lo, lo+2] in half-slot units
            var content = new List<KeyValuePair<int, CubeSlot>>();
            foreach (var s in c.Slots)
            {
                var p = Center(s.Face, s.U, s.V, n);
                bool onFace = N[s.Face][ax] != 0;
                bool inside = onFace ? (N[s.Face][ax] > 0 ? layer == n - 1 : layer == 0) : p[ax] == lo + 1;
                if (!inside) continue;
                int t = find[Key(rot(p)) + "|" + Key(rot(N[s.Face]))];
                var dst = c.Slots[t]; var sock = new int[4];
                for (int k = 0; k < 4; k++)
                {
                    var d = rot(Side(s.Face, k));
                    for (int q = 0; q < 4; q++) if (Key(Side(dst.Face, q)) == Key(d)) sock[q] = s.Sockets[k];
                }
                content.Add(new KeyValuePair<int, CubeSlot>(t, new CubeSlot { Biome = s.Biome, Sockets = sock, HasCoreGate = s.HasCoreGate }));
            }
            foreach (var kv in content) { var d = c.Slots[kv.Key]; d.Biome = kv.Value.Biome; d.Sockets = kv.Value.Sockets; d.HasCoreGate = kv.Value.HasCoreGate; }
            c.Moves.Add(move);
            var gate = c.Slots.Find(s => s.HasCoreGate);
            if (gate != null) { map.Goal = gate.Position; map.Graph.CriticalPath = new List<string>(); }
            Refresh(map);
        }

        public INavGraph Nav(MapData map) { return new CubeNav(map); }

        private sealed class CubeNav : INavGraph
        {
            private readonly CubeWorldData _c; private readonly Dictionary<string, int> _i;
            public CubeNav(MapData m) { _c = m.CubeWorld; _i = Index(_c.Slots); }
            public int Count { get { return _c.Slots.Count; } }
            public Vec3 Position(int n) { return _c.Slots[n].Position; }
            public int Nearest(Vec3 p) { int b = 0; for (int i = 1; i < Count; i++) if (Vec3.Distance(Position(i), p) < Vec3.Distance(Position(b), p)) b = i; return b; }
            public void Links(int n, List<NavLink> r) { r.Clear(); for (int s = 0; s < 4; s++) if (_c.Slots[n].Linked[s] == 1) r.Add(new NavLink(_i[_c.Slots[n].Neighbors[s]], _c.SlotSize)); }
        }

        /// <summary>Breadth-first search over layer turns for a state where the core is open and reachable. Null = none within maxDepth.</summary>
        public List<string> SolveCore(MapData map, int maxDepth, int maxStates)
        {
            var start = map.Clone(); start.CubeWorld.Moves.Clear();
            Func<MapData, string> sig = m => string.Join("", m.CubeWorld.Slots.Select(s => (s.HasCoreGate ? "G" : "") + s.Sockets[0] + s.Sockets[1] + s.Sockets[2] + s.Sockets[3]));
            var seen = new HashSet<string> { sig(start) }; var q = new Queue<MapData>(); q.Enqueue(start);
            while (q.Count > 0 && seen.Count < maxStates)
            {
                var m = q.Dequeue();
                if (CoreReachable(m)) return m.CubeWorld.Moves;
                if (m.CubeWorld.Moves.Count >= maxDepth) continue;
                foreach (string mv in Moves(m))
                {
                    if (m.CubeWorld.Moves.Count > 0 && mv == Inverse(m.CubeWorld.Moves[m.CubeWorld.Moves.Count - 1])) continue;
                    var k = m.Clone(); Apply(k, mv);
                    if (seen.Add(sig(k))) q.Enqueue(k);
                }
            }
            return null;
        }

        public static bool CoreReachable(MapData m)
        {
            if (!m.CubeWorld.CoreOpen) return false;
            var nav = new CubeNav(m);
            return Pathfinder.AStar(nav, nav.Nearest(m.Spawn), nav.Nearest(m.Goal)).Found;
        }
    }

    public sealed class CubeWorldGenerator : IMapGenerator
    {
        public string Id { get { return "cube_world"; } }
        public string Version { get { return "1.0"; } }
        public IReadOnlyList<string> MapTypes { get { return new[] { WorldStudio.Core.MapTypes.CubeWorld }; } }

        public MapData Generate(LevelSpec spec, long seed)
        {
            var s = spec.CubeWorld ?? new CubeWorldSpec(); var rng = new Rng(seed);
            if (s.SlotsPerFace < 2 || s.SlotsPerFace > 8) throw new SpecException("cube_world.slots_per_face must be 2..8.");
            var map = MapFactory.New(spec, seed, this); int n = s.SlotsPerFace;
            var biomes = s.Biomes != null && s.Biomes.Count > 0 ? s.Biomes : new List<string> { "forest", "desert", "snow", "volcanic", "swamp", "crystal" };
            var slots = CubeTopology.Build(n, s.SlotSize); var idx = CubeTopology.Index(slots);
            map.CubeWorld = new CubeWorldData { SlotsPerFace = n, SlotSize = s.SlotSize, Slots = slots, CoreThreshold = s.CoreStabilityThreshold };
            var order = Enumerable.Range(0, 6).ToList(); rng.Fork("biomes").Shuffle(order);
            foreach (var q in slots) q.Biome = biomes[order[q.Face] % biomes.Count];
            // solved state: a spanning tree over all slots plus ~35% extra links, so the calm world is fully connected with loops
            var r2 = rng.Fork("paths"); var edges = new List<IndexEdge>();
            for (int i = 0; i < slots.Count; i++) foreach (string o in slots[i].Neighbors) if (idx[o] > i) edges.Add(new IndexEdge(i, idx[o], r2.Next()));
            GraphAlgorithms.Sort(edges);
            var rest = new List<IndexEdge>(); var use = GraphAlgorithms.MinimumSpanningTree(slots.Count, edges, rest);
            use.AddRange(rest.Where(e => r2.Chance(0.35)));
            foreach (var e in use)
            {
                int side = Array.IndexOf(slots[e.A].Neighbors, slots[e.B].Id), o; int os = CubeTopology.Opposite(slots, e.A, side, idx, out o);
                slots[e.A].Sockets[side] = 1; slots[o].Sockets[os] = 1;
            }
            int c = n / 2;
            int spawn = idx["slot_0_" + c + "_" + c], gate = idx["slot_1_" + c + "_" + c];
            slots[gate].HasCoreGate = true;
            map.Spawn = slots[spawn].Position; map.Goal = slots[gate].Position;
            for (int i = 0; i < slots.Count; i++) map.Graph.Nodes.Add(new GraphNode { Id = slots[i].Id, Role = i == spawn ? Roles.Start : i == gate ? Roles.Goal : Roles.Section, Center = slots[i].Position, Area = Num.R(s.SlotSize * s.SlotSize) });
            var topo = new CubeTopology(); CubeTopology.Refresh(map);
            var r3 = rng.Fork("scramble"); var moves = topo.Moves(map); string last = null;
            for (int k = 0; k < s.ScrambleMoves; k++) { string m; do m = r3.Pick(moves); while (last != null && m == CubeTopology.Inverse(last)); topo.Apply(map, m); last = m; }
            foreach (var nd in map.Graph.Nodes) nd.Role = nd.Role == Roles.Goal ? Roles.Section : nd.Role;
            map.Graph.Nodes[slots.FindIndex(q => q.HasCoreGate)].Role = Roles.Goal;
            double e2 = n * s.SlotSize / 2;
            map.BoundsMin = new Vec3(-e2, -e2, -e2).Rounded(); map.BoundsMax = new Vec3(e2, e2, e2).Rounded();
            map.Stats["cube.stability"] = map.CubeWorld.Stability;
            map.History.Add("cube " + n + "x" + n + "x6, scramble " + string.Join(" ", map.CubeWorld.Moves) + ", stability " + map.CubeWorld.Stability + " (" + map.CubeWorld.EnvironmentState + ")");
            return map;
        }
    }
}
