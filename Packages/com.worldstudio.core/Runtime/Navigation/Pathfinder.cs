using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    public sealed class PathResult
    {
        public bool Found;
        public double Cost;
        public List<int> Nodes = new List<int>();
        public List<string> Moves = new List<string>();
    }

    public static class Pathfinder
    {
        /// <summary>A* with straight-line distance / speed-free heuristic. heldItems null = ignore gates entirely.</summary>
        public static PathResult AStar(INavGraph g, int start, int goal, ISet<string> heldItems = null, bool ignoreGates = false)
        {
            var r = new PathResult();
            if (start < 0 || goal < 0) return r;
            var cost = new double[g.Count]; var from = new int[g.Count]; var move = new string[g.Count];
            for (int i = 0; i < cost.Length; i++) { cost[i] = double.MaxValue; from[i] = -1; }
            var heap = new MinHeap(); var links = new List<NavLink>(16);
            Vec3 gp = g.Position(goal);
            cost[start] = 0; heap.Push(start, Vec3.DistanceXZ(g.Position(start), gp));
            while (heap.Count > 0)
            {
                double f; int c = heap.Pop(out f);
                if (c == goal)
                {
                    r.Found = true; r.Cost = cost[c];
                    for (int k = c; k >= 0; k = from[k]) { r.Nodes.Add(k); r.Moves.Add(move[k]); }
                    r.Nodes.Reverse(); r.Moves.Reverse();
                    return r;
                }
                if (f > cost[c] + Vec3.DistanceXZ(g.Position(c), gp) + 1e-9) continue;
                g.Links(c, links);
                for (int i = 0; i < links.Count; i++)
                {
                    var l = links[i];
                    if (!ignoreGates && l.Requires != null && (heldItems == null || !heldItems.Contains(l.Requires))) continue;
                    double nc = cost[c] + l.Cost;
                    if (nc < cost[l.To] - 1e-12)
                    {
                        cost[l.To] = nc; from[l.To] = c; move[l.To] = l.Move;
                        heap.Push(l.To, nc + Vec3.DistanceXZ(g.Position(l.To), gp));
                    }
                }
            }
            return r;
        }

        /// <summary>Everything reachable from start with the given items.</summary>
        public static bool[] Flood(INavGraph g, IEnumerable<int> starts, ISet<string> held, bool ignoreGates = false)
        {
            var seen = new bool[g.Count]; var q = new Queue<int>(); var links = new List<NavLink>(16);
            foreach (int s in starts) if (s >= 0 && !seen[s]) { seen[s] = true; q.Enqueue(s); }
            while (q.Count > 0)
            {
                g.Links(q.Dequeue(), links);
                for (int i = 0; i < links.Count; i++)
                {
                    var l = links[i];
                    if (seen[l.To] || (!ignoreGates && l.Requires != null && (held == null || !held.Contains(l.Requires)))) continue;
                    seen[l.To] = true; q.Enqueue(l.To);
                }
            }
            return seen;
        }

        /// <summary>Reversed adjacency (for "from where can the goal still be reached").</summary>
        public static bool[] FloodBackward(INavGraph g, int goal, ISet<string> held, bool ignoreGates = false)
        {
            var rev = new List<int>[g.Count]; var links = new List<NavLink>(16);
            for (int n = 0; n < g.Count; n++)
            {
                g.Links(n, links);
                for (int i = 0; i < links.Count; i++)
                {
                    var l = links[i];
                    if (!ignoreGates && l.Requires != null && (held == null || !held.Contains(l.Requires))) continue;
                    if (rev[l.To] == null) rev[l.To] = new List<int>(8);
                    rev[l.To].Add(n);
                }
            }
            var seen = new bool[g.Count]; var q = new Queue<int>();
            if (goal >= 0) { seen[goal] = true; q.Enqueue(goal); }
            while (q.Count > 0) { var r = rev[q.Dequeue()]; if (r == null) continue; foreach (int p in r) if (!seen[p]) { seen[p] = true; q.Enqueue(p); } }
            return seen;
        }
    }

    /// <summary>Walkable cells of a top-down grid for a disc of the given radius, honouring steps, blocking props and gates.</summary>
    public sealed class GridNav : INavGraph
    {
        private readonly GridData _g; public readonly MapData Map;
        public readonly bool[] Walk; public readonly double[] Clearance;
        private readonly int _maxStep; private readonly int _maxDrop; private readonly int _maxJump;
        private readonly Dictionary<int, string> _gate = new Dictionary<int, string>();
        public const string SecretWall = "secret_wall";

        /// <param name="secretsClosed">Treat undiscovered secret walls as gates requiring <see cref="SecretWall"/>.</param>
        public GridNav(MapData map, double radius, bool includeProps = true, bool secretsClosed = false)
        {
            Map = map; _g = map.Grid;
            var blocked = includeProps ? PropMask(map, radius) : null;
            Clearance = DistanceField.ToBlocked(_g);
            Walk = new bool[_g.Cells.Length];
            for (int i = 0; i < Walk.Length; i++)
                Walk[i] = CellType.IsOpen(_g.Cells[i]) && _g.Cells[i] != CellType.Hazard && Clearance[i] * _g.CellSize >= Math.Min(radius, _g.CellSize * 0.5) + (radius > _g.CellSize * 0.5 ? 1e-9 : -1e-9) && (blocked == null || !blocked[i]);
            _maxStep = Math.Max(1, (int)Math.Floor(map.Player.StepHeight / _g.LevelStep + 1e-9));
            _maxJump = (int)Math.Floor(map.Player.JumpHeight * 0.85 / _g.LevelStep);
            _maxDrop = int.MaxValue; // a player can walk off any ledge, so softlock analysis must know about it
            foreach (var d in _g.Doors)
            {
                if (d.Requires != null) _gate[_g.Idx(d.X, d.Y)] = d.Requires;
                else if (secretsClosed && d.Kind == "secret") _gate[_g.Idx(d.X, d.Y)] = SecretWall;
            }
        }

        /// <summary>Cells whose centre is closer to a blocking prop than its radius plus the mover's radius.</summary>
        public static bool[] PropMask(MapData map, double radius)
        {
            var g = map.Grid; var m = new bool[g.Cells.Length];
            foreach (var p in map.Placements)
            {
                if (!p.Blocks || p.Radius <= 0) continue;
                double r = p.Radius + radius;
                int n = (int)Math.Ceiling(r / g.CellSize) + 1; Cell c = g.CellAt(p.Position);
                for (int y = c.Y - n; y <= c.Y + n; y++) for (int x = c.X - n; x <= c.X + n; x++)
                    if (g.In(x, y) && Vec3.DistanceXZ(g.World(x, y), p.Position) < r) m[g.Idx(x, y)] = true;
            }
            return m;
        }

        public int Count { get { return _g.Cells.Length; } }
        public Vec3 Position(int n) { return _g.World(n % _g.Width, n / _g.Width); }
        public int Nearest(Vec3 p)
        {
            Cell c = _g.CellAt(p);
            if (_g.In(c.X, c.Y) && Walk[_g.Idx(c.X, c.Y)]) return _g.Idx(c.X, c.Y);
            int best = -1; double bd = 1e9;
            for (int y = c.Y - 3; y <= c.Y + 3; y++) for (int x = c.X - 3; x <= c.X + 3; x++)
            {
                if (!_g.In(x, y) || !Walk[_g.Idx(x, y)]) continue;
                double d = Vec3.DistanceXZ(_g.World(x, y), p);
                if (d < bd) { bd = d; best = _g.Idx(x, y); }
            }
            return best;
        }

        public void Links(int n, List<NavLink> result)
        {
            result.Clear();
            int w = _g.Width, x = n % w, y = n / w;
            for (int d = 0; d < 8; d++)
            {
                int nx = x + Dirs.X8[d], ny = y + Dirs.Y8[d];
                if (!_g.In(nx, ny)) continue;
                int k = ny * w + nx;
                if (!Walk[k]) continue;
                if (d >= 4 && (!Walk[y * w + nx] || !Walk[ny * w + x])) continue;
                int dl = _g.Level == null ? 0 : _g.Level[k] - _g.Level[n];
                string move = "walk";
                if (dl > _maxStep) { if (dl > _maxJump) continue; move = "jump"; }
                else if (dl < -_maxStep) { if (-dl > _maxDrop) continue; move = "drop"; }
                string req; _gate.TryGetValue(k, out req);
                if (req == null) _gate.TryGetValue(n, out req); // leaving through the gate from the far side needs the key too
                result.Add(new NavLink(k, (d < 4 ? 1 : 1.41421356) * _g.CellSize, move, req));
            }
        }
    }

    /// <summary>Free-standing platforms. A link exists when the ability model says the gap is within the safe reach.</summary>
    public sealed class PlatformNav : INavGraph
    {
        private readonly List<Platform> _p; private readonly List<NavLink>[] _links;
        public PlatformNav(MapData map)
        {
            _p = map.Platforms; _links = new List<NavLink>[_p.Count];
            var ab = new AbilityModel(map.Player);
            for (int i = 0; i < _p.Count; i++)
            {
                _links[i] = new List<NavLink>();
                for (int j = 0; j < _p.Count; j++)
                {
                    if (i == j) continue;
                    double gap = Gap(_p[i], _p[j]), dy = _p[j].Top.Y - _p[i].Top.Y;
                    if (dy < -12) continue;
                    string t = ab.Technique(gap, dy);
                    if (t != null) _links[i].Add(new NavLink(j, Vec3.Distance(_p[i].Top, _p[j].Top), t));
                }
            }
        }
        /// <summary>Edge-to-edge horizontal distance between two axis-aligned tops.</summary>
        public static double Gap(Platform a, Platform b)
        {
            double dx = Math.Max(0, Math.Abs(a.Top.X - b.Top.X) - (a.Size.X + b.Size.X) / 2), dz = Math.Max(0, Math.Abs(a.Top.Z - b.Top.Z) - (a.Size.Z + b.Size.Z) / 2);
            return Math.Sqrt(dx * dx + dz * dz);
        }
        public int Count { get { return _p.Count; } }
        public Vec3 Position(int n) { return _p[n].Top; }
        public int Nearest(Vec3 p)
        {
            int best = -1; double bd = 6;
            for (int i = 0; i < _p.Count; i++)
            {
                double dx = Math.Max(0, Math.Abs(p.X - _p[i].Top.X) - _p[i].Size.X / 2), dz = Math.Max(0, Math.Abs(p.Z - _p[i].Top.Z) - _p[i].Size.Z / 2), dy = Math.Abs(p.Y - _p[i].Top.Y);
                double d = dx + dz + dy; if (d < bd) { bd = d; best = i; }
            }
            return best;
        }
        public void Links(int n, List<NavLink> r) { r.Clear(); r.AddRange(_links[n]); }
    }
}
