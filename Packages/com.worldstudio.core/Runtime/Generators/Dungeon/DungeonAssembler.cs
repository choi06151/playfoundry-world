using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    public sealed class PlacedRoom
    {
        public RectI Rect;
        /// <summary>Corner cut in cells (0 = plain rectangle).</summary>
        public int Cut;
    }

    public sealed class Route
    {
        public int A, B;
        /// <summary>Centre line from the first cell outside room A to the last cell outside room B.</summary>
        public List<Cell> Cells;
        public MissionEdge Edge;
    }

    /// <summary>
    /// Mission graph -> cells. Corridors are routed by A* and never share cells unless crossing is allowed, so that the
    /// walkable topology equals the mission topology and a lock cannot be bypassed.
    /// </summary>
    public sealed class DungeonAssembler
    {
        private readonly LevelSpec _spec;
        private readonly Mission _m;
        private readonly int _half;
        private readonly bool _allowCross;
        public readonly PlacedRoom[] Rooms;
        public readonly List<Route> Routes = new List<Route>();
        public int W, H;
        private byte[] _block;      // 1 = room zone, 2 = corridor zone
        private readonly List<string> _log;

        public DungeonAssembler(LevelSpec spec, Mission m, int corridorWidth, bool allowCross, List<string> log)
        {
            _spec = spec; _m = m; _half = (corridorWidth - 1) / 2; _allowCross = allowCross; _log = log;
            Rooms = new PlacedRoom[m.Nodes.Count];
        }

        public static int CorridorWidth(LevelSpec spec)
        {
            if (spec.Layout.CorridorWidth > 0) return spec.Layout.CorridorWidth | 1;
            // twice the player's width plus slack, and wide enough to be seen into from a raised camera
            double r = (spec.PlayerProfile ?? new PlayerProfile()).CharacterRadius;
            return Math.Max(3, (int)Math.Ceiling(r * 4 / spec.Layout.CellSize)) | 1;
        }

        public int StubLength { get { return _half + 2; } }
        /// <summary>Smallest distance between two rooms that still allows a straight corridor between facing doors.</summary>
        public int MinGap { get { return 2 * StubLength - 1; } }

        /// <summary>Grows rooms outward from the start, keeping the footprint compact and leaving routing space.</summary>
        public bool PlaceOrganic(Rng rng)
        {
            var order = Bfs();
            int cx = 0, cy = 0;
            foreach (int i in order)
            {
                var n = _m.Nodes[i];
                int w = n.Width, h = n.Height;
                if (n.Parent < 0) { Rooms[i] = Make(new RectI(-w / 2, -h / 2, w, h), n, rng); continue; }
                RectI p = Rooms[n.Parent].Rect;
                RectI best = new RectI(); double bestCost = double.MaxValue;
                for (int t = 0; t < 90; t++)
                {
                    int dir = rng.Range(0, 4);
                    int gap = MinGap + rng.Range(0, 5) + t / 12;
                    RectI r;
                    int slackX = (p.W + w) / 2 - 2, slackY = (p.H + h) / 2 - 2;
                    if (dir == 0) r = new RectI(p.Right + gap, p.CenterY - h / 2 + rng.RangeInclusive(-slackY, slackY), w, h);
                    else if (dir == 2) r = new RectI(p.X - gap - w, p.CenterY - h / 2 + rng.RangeInclusive(-slackY, slackY), w, h);
                    else if (dir == 1) r = new RectI(p.CenterX - w / 2 + rng.RangeInclusive(-slackX, slackX), p.Top + gap, w, h);
                    else r = new RectI(p.CenterX - w / 2 + rng.RangeInclusive(-slackX, slackX), p.Y - gap - h, w, h);
                    bool hit = false;
                    for (int k = 0; k < Rooms.Length && !hit; k++) hit = Rooms[k] != null && Rooms[k].Rect.Inflate(MinGap).Overlaps(r);
                    if (hit) continue;
                    double dx = r.CenterX - cx, dy = r.CenterY - cy;
                    // critical rooms head away from the centre of mass (progress), side rooms fill the gaps
                    double cost = Math.Sqrt(dx * dx + dy * dy) * (n.Critical ? 0.35 : 1.0) + gap * 0.8 + rng.Range(0.0, 9.0);
                    if (cost < bestCost) { bestCost = cost; best = r; }
                }
                if (bestCost == double.MaxValue) return false;
                Rooms[i] = Make(best, n, rng);
                int c = Rooms.Count(q => q != null);
                cx = (cx * (c - 1) + best.CenterX) / c; cy = (cy * (c - 1) + best.CenterY) / c;
            }
            Normalise();
            return true;
        }

        private PlacedRoom Make(RectI r, MissionNode n, Rng rng)
        {
            int min = Math.Min(r.W, r.H), cut = 0;
            if (n.Role == Roles.Boss) cut = min / 5;
            else if (min >= 12 && rng.Chance(0.45)) cut = rng.RangeInclusive(2, 3);
            int maxCut = (min - (2 * _half + 1) - 2) / 2 - 1;
            return new PlacedRoom { Rect = r, Cut = Math.Max(0, Math.Min(cut, maxCut)) };
        }

        public void SetRooms(IReadOnlyList<RectI> rects, int w, int h)
        {
            for (int i = 0; i < rects.Count; i++) Rooms[i] = new PlacedRoom { Rect = rects[i] };
            W = w; H = h;
        }

        private List<int> Bfs()
        {
            var order = new List<int>();
            var seen = new HashSet<int>();
            // critical path first: it gets the pick of the space
            foreach (int c in _m.Critical) { order.Add(c); seen.Add(c); }
            bool more = true;
            while (more)
            {
                more = false;
                foreach (var n in _m.Nodes) if (!seen.Contains(n.Index) && seen.Contains(n.Parent)) { seen.Add(n.Index); order.Add(n.Index); more = true; }
            }
            return order;
        }

        private void Normalise()
        {
            int margin = MinGap + 3;
            int x0 = Rooms.Min(r => r.Rect.X) - margin, y0 = Rooms.Min(r => r.Rect.Y) - margin;
            foreach (var r in Rooms) r.Rect = new RectI(r.Rect.X - x0, r.Rect.Y - y0, r.Rect.W, r.Rect.H);
            W = Rooms.Max(r => r.Rect.Right) + margin; H = Rooms.Max(r => r.Rect.Top) + margin;
        }

        public bool RouteAll()
        {
            _block = new byte[W * H];
            foreach (var r in Rooms) Mark(r.Rect.Inflate(_half + 1), 1);
            foreach (var e in _m.Edges.OrderBy(e => e.Loop ? 1 : 0).ThenBy(e => e.Kind == "corridor" && _allowCross ? 1 : 0).ThenBy(e => Dist(e)).ThenBy(e => e.From).ThenBy(e => e.To).ToList())
            {
                var cells = FindRoute(e.From, e.To, _allowCross && e.Kind == "corridor");
                if (cells == null)
                {
                    if (e.Loop) { _m.Edges.Remove(e); continue; }
                    return false;
                }
                Commit(e, cells);
            }
            return true;
        }

        /// <summary>Closes cycles between nearby rooms of the same lock zone. Returns how many were added.</summary>
        public int AddLoops(int count, Rng rng, double maxCost = 60)
        {
            var cands = new List<IndexEdge>();
            for (int a = 0; a < Rooms.Length; a++) for (int b = a + 1; b < Rooms.Length; b++)
            {
                var na = _m.Nodes[a]; var nb = _m.Nodes[b];
                if (na.Zone != nb.Zone || Excluded(na) || Excluded(nb)) continue;
                if (_m.Edges.Any(e => (e.From == a && e.To == b) || (e.From == b && e.To == a))) continue;
                if (_m.Degree(a) >= 4 || _m.Degree(b) >= 4) continue;
                // a loop must not let the player skip more than one beat of the critical path
                int ca = _m.Critical.IndexOf(a), cb = _m.Critical.IndexOf(b);
                if (ca >= 0 && cb >= 0 && Math.Abs(ca - cb) > 2) continue;
                double dx = Rooms[a].Rect.CenterX - Rooms[b].Rect.CenterX, dy = Rooms[a].Rect.CenterY - Rooms[b].Rect.CenterY;
                cands.Add(new IndexEdge(a, b, Math.Sqrt(dx * dx + dy * dy) * rng.Range(0.9, 1.25)));
            }
            GraphAlgorithms.Sort(cands);
            int added = 0;
            foreach (var c in cands)
            {
                if (added >= count) break;
                if (_m.Degree(c.A) >= 4 || _m.Degree(c.B) >= 4) continue;
                var cells = FindRoute(c.A, c.B, false);
                if (cells == null || cells.Count > maxCost) continue;
                var e = _m.Link(c.A, c.B); e.Loop = true;
                Commit(e, cells);
                added++;
            }
            return added;
        }

        private static bool Excluded(MissionNode n) { return n.Role == Roles.Boss || n.Role == Roles.Secret || n.Role == Roles.Key || n.Role == Roles.Treasure; }

        private double Dist(MissionEdge e) { return Rooms[e.From].Rect.Inflate(0).CenterX == 0 ? 0 : new Cell(Rooms[e.From].Rect.CenterX, Rooms[e.From].Rect.CenterY).Manhattan(new Cell(Rooms[e.To].Rect.CenterX, Rooms[e.To].Rect.CenterY)); }

        private void Mark(RectI r, byte bit)
        {
            for (int y = Math.Max(0, r.Y); y < Math.Min(H, r.Top); y++) for (int x = Math.Max(0, r.X); x < Math.Min(W, r.Right); x++) _block[y * W + x] |= bit;
        }

        private void Commit(MissionEdge e, List<Cell> cells)
        {
            int m = 2 * _half + 1;
            foreach (var c in cells) Mark(new RectI(c.X - m, c.Y - m, 2 * m + 1, 2 * m + 1), 2);
            Routes.Add(new Route { A = e.From, B = e.To, Cells = cells, Edge = e });
        }

        private IEnumerable<KeyValuePair<Cell, int>> Doors(int room)
        {
            // yields (first cell outside the wall line, outward direction)
            var pr = Rooms[room]; RectI r = pr.Rect;
            int m = Math.Min(_half + 1 + pr.Cut, (Math.Min(r.W, r.H) - 1) / 2);
            for (int y = r.Y + m; y < r.Top - m; y++) { yield return new KeyValuePair<Cell, int>(new Cell(r.Right, y), 0); yield return new KeyValuePair<Cell, int>(new Cell(r.X - 1, y), 2); }
            for (int x = r.X + m; x < r.Right - m; x++) { yield return new KeyValuePair<Cell, int>(new Cell(x, r.Top), 1); yield return new KeyValuePair<Cell, int>(new Cell(x, r.Y - 1), 3); }
        }

        private List<Cell> FindRoute(int a, int b, bool cross)
        {
            // state = cell * 4 + direction of travel
            var best = new double[W * H * 4];
            for (int i = 0; i < best.Length; i++) best[i] = double.MaxValue;
            var from = new int[W * H * 4];
            var heap = new MinHeap();
            int stub = StubLength - 1;
            RectI rb = Rooms[b].Rect;
            Func<int, bool> free = i => (_block[i] & 1) == 0 && (cross || (_block[i] & 2) == 0);
            Func<Cell, int, bool> stubFree = (c, dir) =>
            {
                if (cross) return true;
                for (int s = 0; s <= stub; s++)
                {
                    int x = c.X + Dirs.X4[dir] * s, y = c.Y + Dirs.Y4[dir] * s;
                    if (x < 0 || y < 0 || x >= W || y >= H || (_block[y * W + x] & 2) != 0) return false;
                }
                return true;
            };
            var startDoor = new Dictionary<int, Cell>();
            foreach (var d in Doors(a))
            {
                Cell s = new Cell(d.Key.X + Dirs.X4[d.Value] * stub, d.Key.Y + Dirs.Y4[d.Value] * stub);
                if (s.X < 0 || s.Y < 0 || s.X >= W || s.Y >= H) continue;
                int i = s.Y * W + s.X;
                if (!free(i) || !stubFree(d.Key, d.Value)) continue;
                int st = i * 4 + d.Value;
                double c0 = CenterBias(a, d.Key, d.Value);
                if (c0 >= best[st]) continue;
                best[st] = c0; from[st] = -1; startDoor[st] = d.Key;
                heap.Push(st, c0 + Est(s, rb));
            }
            var goals = new Dictionary<int, Cell>();
            foreach (var d in Doors(b))
            {
                Cell g = new Cell(d.Key.X + Dirs.X4[d.Value] * stub, d.Key.Y + Dirs.Y4[d.Value] * stub);
                if (g.X < 0 || g.Y < 0 || g.X >= W || g.Y >= H) continue;
                int i = g.Y * W + g.X;
                if (!free(i) || !stubFree(d.Key, d.Value)) continue;
                goals[i * 4 + (d.Value + 2) % 4] = d.Key;
            }
            if (goals.Count == 0) return null;
            while (heap.Count > 0)
            {
                double f; int st = heap.Pop(out f);
                int i = st / 4, dir = st % 4, x = i % W, y = i / W;
                double g = best[st];
                if (f > g + Est(new Cell(x, y), rb) + 1e-9) continue;
                Cell gd;
                if (goals.TryGetValue(st, out gd))
                {
                    var mid = new List<Cell>();
                    int c = st; int first = st;
                    while (c != -1) { mid.Add(new Cell(c / 4 % W, c / 4 / W)); first = c; c = from[c]; }
                    mid.Reverse();
                    var cells = new List<Cell>();
                    Cell sd = startDoor[first]; int sdir = first % 4;
                    for (int s = 0; s < stub; s++) cells.Add(new Cell(sd.X + Dirs.X4[sdir] * s, sd.Y + Dirs.Y4[sdir] * s));
                    foreach (var k in mid) if (cells.Count == 0 || !cells[cells.Count - 1].Equals(k)) cells.Add(k);
                    int gout = (dir + 2) % 4;
                    for (int s = stub - 1; s >= 0; s--) cells.Add(new Cell(gd.X + Dirs.X4[gout] * s, gd.Y + Dirs.Y4[gout] * s));
                    return cells;
                }
                for (int nd = 0; nd < 4; nd++)
                {
                    if (nd == (dir + 2) % 4) continue;
                    int nx = x + Dirs.X4[nd], ny = y + Dirs.Y4[nd];
                    if (nx < _half + 1 || ny < _half + 1 || nx >= W - _half - 1 || ny >= H - _half - 1) continue;
                    int k = ny * W + nx;
                    if (!free(k)) continue;
                    double nc = g + 1 + (nd == dir ? 0 : 4) + ((_block[k] & 2) != 0 ? 3 : 0);
                    int ns = k * 4 + nd;
                    if (nc < best[ns] - 1e-12) { best[ns] = nc; from[ns] = st; heap.Push(ns, nc + Est(new Cell(nx, ny), rb)); }
                }
            }
            return null;
        }

        /// <summary>Doors near the middle of a wall read better than doors in corners.</summary>
        private double CenterBias(int room, Cell d, int dir)
        {
            RectI r = Rooms[room].Rect;
            return dir % 2 == 0 ? Math.Abs(d.Y - r.CenterY) * 0.3 : Math.Abs(d.X - r.CenterX) * 0.3;
        }

        private static double Est(Cell c, RectI r)
        {
            int dx = Math.Max(Math.Max(r.X - c.X, c.X - r.Right + 1), 0), dy = Math.Max(Math.Max(r.Y - c.Y, c.Y - r.Top + 1), 0);
            return Math.Max(0, dx + dy - 4);
        }

        /// <summary>Writes cells, floor levels, doors, walls, pillars and the layout graph into the map.</summary>
        public void Emit(MapData map, Rng rng)
        {
            var g = new GridData(W, H, _spec.Layout.CellSize);
            g.LevelStep = Math.Min(0.25, Math.Floor(map.Player.StepHeight * 20) / 20);
            if (g.LevelStep <= 0) g.LevelStep = 0.05;
            g.Level = new int[W * H];
            int[] level = AssignLevels(g, rng.Fork("levels"));

            for (int i = 0; i < Rooms.Length; i++)
            {
                RectI r = Rooms[i].Rect; int cut = Rooms[i].Cut;
                for (int y = r.Y; y < r.Top; y++) for (int x = r.X; x < r.Right; x++)
                {
                    int ex = Math.Min(x - r.X, r.Right - 1 - x), ey = Math.Min(y - r.Y, r.Top - 1 - y);
                    if (ex + ey < cut) continue;
                    int k = g.Idx(x, y);
                    g.Cells[k] = CellType.Floor; g.Room[k] = i; g.Level[k] = level[i];
                }
            }
            for (int ri = 0; ri < Routes.Count; ri++) CarveRoute(g, Routes[ri], level, ri);
            Walls(g);
            for (int i = 0; i < Rooms.Length; i++) Pillars(g, i, rng.Fork("pillars", i));
            map.Grid = g;
            EmitGraph(map, g);
        }

        private int RampCapacity(Route r)
        {
            int cap = 0;
            foreach (var s in Straights(r.Cells)) cap += Math.Max(0, s.Value - s.Key + 1 - 2 * (_half + 1));
            return cap;
        }

        private static IEnumerable<KeyValuePair<int, int>> Straights(List<Cell> c)
        {
            int s = 0;
            for (int i = 1; i <= c.Count; i++)
            {
                bool turn = i == c.Count || (i >= 2 && i - 1 > s && (c[i].X - c[i - 1].X != c[i - 1].X - c[i - 2].X || c[i].Y - c[i - 1].Y != c[i - 1].Y - c[i - 2].Y));
                if (turn) { yield return new KeyValuePair<int, int>(s, i - 1); s = i - 1; }
            }
        }

        private int[] AssignLevels(GridData g, Rng rng)
        {
            var level = new int[Rooms.Length];
            int maxSteps = (int)Math.Floor(_spec.Layout.MaxElevationChange / g.LevelStep + 1e-9);
            if (maxSteps == 0) return level;
            var done = new HashSet<int> { _m.Critical[0] };
            bool more = true;
            while (more)
            {
                more = false;
                foreach (var r in Routes)
                {
                    if (r.Edge.Loop || !done.Contains(r.A) || done.Contains(r.B)) continue;
                    int cap = Math.Min(maxSteps, RampCapacity(r));
                    int d = cap == 0 ? 0 : rng.RangeInclusive(-cap, cap);
                    if (Math.Abs(d) < 2) d = 0;
                    level[r.B] = level[r.A] + d;
                    done.Add(r.B); more = true;
                }
            }
            foreach (var r in Routes.Where(r => r.Edge.Loop).ToList())
                if (Math.Abs(level[r.A] - level[r.B]) > RampCapacity(r)) { Routes.Remove(r); _m.Edges.Remove(r.Edge); _log.Add("loop " + _m.Nodes[r.A].Id + "-" + _m.Nodes[r.B].Id + " dropped: too steep"); }
            int min = level.Min();
            for (int i = 0; i < level.Length; i++) level[i] -= min;
            return level;
        }

        private void CarveRoute(GridData g, Route r, int[] level, int index)
        {
            var c = r.Cells; var lv = new int[c.Count];
            int cur = level[r.A], target = level[r.B], dir = Math.Sign(target - cur), left = Math.Abs(target - cur);
            var ramp = new bool[c.Count];
            foreach (var s in Straights(c)) for (int i = s.Key + _half + 1; i <= s.Value - _half - 1; i++) ramp[i] = true;
            int rampCount = ramp.Count(b => b);
            int seen = 0;
            for (int i = 0; i < c.Count; i++)
            {
                // spread the steps evenly over the usable cells
                if (ramp[i] && left > 0) { seen++; int want = (int)Math.Ceiling(Math.Abs(target - level[r.A]) * seen / (double)rampCount); int done = Math.Abs(target - level[r.A]) - left; if (want > done) { cur += dir; left--; } }
                lv[i] = cur;
            }
            var bestD = new Dictionary<int, double>();
            var touched = new List<int>();
            for (int i = 0; i < c.Count; i++)
                for (int dy = -_half; dy <= _half; dy++) for (int dx = -_half; dx <= _half; dx++)
                {
                    int x = c[i].X + dx, y = c[i].Y + dy;
                    if (!g.In(x, y)) continue;
                    int k = g.Idx(x, y);
                    if (g.Room[k] >= 0) continue;
                    // cells beside the first/last centre cell but inside the room's wall line must not widen the opening
                    double d = dx * dx + dy * dy; double old;
                    if (bestD.TryGetValue(k, out old)) { if (d < old) { bestD[k] = d; g.Level[k] = lv[i]; } }
                    else
                    {
                        if (g.Cells[k] == CellType.Void) { g.Cells[k] = CellType.Floor; g.Level[k] = lv[i]; }
                        bestD[k] = d; touched.Add(k);
                        if (g.Cells[k] == CellType.Floor && !_allowCross) g.Level[k] = lv[i];
                    }
                }
            MakeDoor(g, r, true); MakeDoor(g, r, false);
        }

        private void MakeDoor(GridData g, Route r, bool atA)
        {
            var c = r.Cells;
            Cell d = atA ? c[0] : c[c.Count - 1], n = atA ? c[1] : c[c.Count - 2];
            bool horizontal = d.Y == n.Y; // travelling along x: the opening spans y
            // A lock or secret wall sits only at the far (B) side: the player sees it from the corridor or the host room.
            string kind = "door", req = null;
            if (r.Edge.Kind == "locked" && atA) { kind = "locked"; req = r.Edge.Requires; }
            if (r.Edge.Kind == "secret" && atA) kind = "secret";
            for (int o = -_half; o <= _half; o++)
            {
                int x = d.X + (horizontal ? 0 : o), y = d.Y + (horizontal ? o : 0);
                int k = g.Idx(x, y);
                g.Cells[k] = CellType.Door;
                g.Doors.Add(new DoorCell { X = x, Y = y, Edge = EdgeId(r.Edge), Kind = kind, Requires = req });
            }
        }

        private string EdgeId(MissionEdge e) { return "edge_" + _m.Edges.IndexOf(e).ToString("00"); }

        public static void Walls(GridData g)
        {
            for (int y = 0; y < g.Height; y++) for (int x = 0; x < g.Width; x++)
            {
                if (g.At(x, y) != CellType.Void) continue;
                for (int d = 0; d < 8; d++) if (g.Open(x + Dirs.X8[d], y + Dirs.Y8[d])) { g.Cells[g.Idx(x, y)] = CellType.Wall; break; }
            }
        }

        private void Pillars(GridData g, int i, Rng rng)
        {
            var n = _m.Nodes[i]; RectI r = Rooms[i].Rect;
            bool fight = n.Role == Roles.Combat || n.Role == Roles.Elite || n.Role == Roles.Boss;
            if (!fight && n.Role != Roles.Explore) return;
            if (Math.Min(r.W, r.H) < 10) return;
            // spacing keeps a dash lane between pillars and walls
            double lane = Math.Max(3, (_spec.PlayerProfile ?? new PlayerProfile()).DashDistance * 0.75 / g.CellSize);
            int inset = (int)Math.Ceiling(lane);
            bool boss = n.Role == Roles.Boss;
            int kind = boss ? 0 : rng.Range(0, 4), size = Math.Min(r.W, r.H) >= 16 ? 2 : 1;
            var spots = new List<Cell>();
            int x0 = r.X + inset, x1 = r.Right - 1 - inset, y0 = r.Y + inset, y1 = r.Top - 1 - inset;
            if (boss)
            {
                // mirrored around the centre and far enough in that a room with cut corners keeps all four
                int ix = Math.Max(inset, (int)Math.Round(r.W * 0.25)), iy = Math.Max(inset, (int)Math.Round(r.H * 0.25));
                x0 = r.X + ix; x1 = r.Right - size - ix; y0 = r.Y + iy; y1 = r.Top - size - iy;
            }
            if (x1 <= x0 || y1 <= y0) return;
            if (kind == 0 || kind == 1) { spots.Add(new Cell(x0, y0)); spots.Add(new Cell(x1, y0)); spots.Add(new Cell(x0, y1)); spots.Add(new Cell(x1, y1)); }
            if (kind == 2) { spots.Add(new Cell(x0, r.CenterY)); spots.Add(new Cell(x1, r.CenterY)); }
            if (kind == 1 && Math.Min(r.W, r.H) >= 4 * inset + 2) spots.Add(new Cell(r.CenterX, r.CenterY));
            if (kind == 3 && n.Role == Roles.Explore) for (int k = 0; k < 3; k++) spots.Add(new Cell(rng.RangeInclusive(x0, x1), rng.RangeInclusive(y0, y1)));
            foreach (var s in spots)
            {
                bool ok = true;
                for (int dy = -2; dy <= size + 1 && ok; dy++) for (int dx = -2; dx <= size + 1 && ok; dx++)
                    ok = g.At(s.X + dx, s.Y + dy) == CellType.Floor && g.Room[g.Idx(s.X + dx, s.Y + dy)] == i;
                if (!ok) continue;
                for (int dy = 0; dy < size; dy++) for (int dx = 0; dx < size; dx++) g.Cells[g.Idx(s.X + dx, s.Y + dy)] = CellType.Pillar;
            }
        }

        private void EmitGraph(MapData map, GridData g)
        {
            var graph = new LayoutGraph();
            for (int i = 0; i < _m.Nodes.Count; i++)
            {
                var n = _m.Nodes[i]; RectI r = Rooms[i].Rect;
                var c = g.World(r.CenterX, r.CenterY);
                double area = 0;
                for (int y = r.Y; y < r.Top; y++) for (int x = r.X; x < r.Right; x++) if (g.Room[g.Idx(x, y)] == i && g.Open(x, y)) area += g.CellSize * g.CellSize;
                graph.Nodes.Add(new GraphNode { Id = n.Id, Role = n.Role, Critical = n.Critical, Rect = r, Center = c.Rounded(), Area = Num.R(area), Notes = n.Notes });
            }
            foreach (var r in Routes)
            {
                var path = r.Cells.Select(c => g.World(c.X, c.Y).Rounded()).ToList();
                graph.Edges.Add(new GraphEdge
                {
                    Id = EdgeId(r.Edge), From = _m.Nodes[r.A].Id, To = _m.Nodes[r.B].Id, Kind = r.Edge.Kind, Requires = r.Edge.Requires,
                    Critical = r.Edge.Critical, Loop = r.Edge.Loop, Path = Simplify(path), Length = Num.R(r.Cells.Count * g.CellSize)
                });
            }
            graph.Edges.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            graph.CriticalPath = _m.Critical.Select(i => _m.Nodes[i].Id).ToList();
            map.Graph = graph;
            GraphUtil.FillDepth(map);
            var s = graph.Node(graph.CriticalPath[0]); var e = graph.Node(graph.CriticalPath[graph.CriticalPath.Count - 1]);
            map.Spawn = s.Center; map.Goal = e.Center;
            for (int k = 0; k < _m.KeyNodes.Count; k++)
            {
                // the key itself is placed here because it is part of the mission's solvability, not decoration
                var room = graph.Nodes[_m.KeyNodes[k]];
                var p = map.Place(Kinds.Key, "key", room.Center, 0, room.Id);
                p.Ref = "key_" + k.ToString("00"); p.Radius = 0.3; p.Height = 0.5;
            }
        }

        private static List<Vec3> Simplify(List<Vec3> p)
        {
            var o = new List<Vec3>();
            for (int i = 0; i < p.Count; i++)
            {
                if (i > 0 && i < p.Count - 1)
                {
                    Vec3 a = p[i] - p[i - 1], b = p[i + 1] - p[i];
                    if (Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z) < 1e-6) continue;
                }
                o.Add(p[i]);
            }
            return o;
        }
    }

    public static class GraphUtil
    {
        /// <summary>Depth, progress and target intensity of every node from the layout graph.</summary>
        public static void FillDepth(MapData map)
        {
            var g = map.Graph;
            if (g.Nodes.Count == 0) return;
            var idx = new Dictionary<string, int>();
            for (int i = 0; i < g.Nodes.Count; i++) idx[g.Nodes[i].Id] = i;
            var edges = g.Edges.Select(e => new IndexEdge(idx[e.From], idx[e.To], e.Length)).ToList();
            var adj = GraphAlgorithms.Adjacency(g.Nodes.Count, edges);
            int start = g.CriticalPath.Count > 0 ? idx[g.CriticalPath[0]] : 0;
            var depth = GraphAlgorithms.Bfs(adj, start);
            // progress of a side room = progress of the critical room it hangs off
            var prog = new double[g.Nodes.Count];
            var dist = new int[g.Nodes.Count];
            for (int i = 0; i < dist.Length; i++) dist[i] = -1;
            var q = new Queue<int>();
            for (int i = 0; i < g.CriticalPath.Count; i++) { int k = idx[g.CriticalPath[i]]; prog[k] = i / (double)Math.Max(1, g.CriticalPath.Count - 1); dist[k] = 0; q.Enqueue(k); }
            while (q.Count > 0) { int c = q.Dequeue(); foreach (int o in adj[c]) if (dist[o] < 0) { dist[o] = dist[c] + 1; prog[o] = prog[c]; q.Enqueue(o); } }
            for (int i = 0; i < g.Nodes.Count; i++) { g.Nodes[i].Depth = depth[i]; g.Nodes[i].Progress = Num.R(prog[i]); }
        }
    }
}
