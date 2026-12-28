using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>A place on the terrain the trail network must reach.</summary>
    internal sealed class TrailStop
    {
        public string Id, Role, Type;
        public int X, Z;
        public double Visibility, Prominence;
        public int Cell(int n) { return Z * n + X; }
    }

    internal sealed class TrailLeg
    {
        public int From, To;
        public bool Critical, Loop;
        /// <summary>Samples from start to end. Two consecutive points further apart than 1.5 samples are a bridge.</summary>
        public List<int> Cells;
        public List<Vec3> Line; // X,Z in samples; Y = 1 on both ends of a bridge
        public double Cost;
    }

    internal sealed class RiverCrossing
    {
        public int A, B;
        public double Water;
        public bool Used;
        public double Deck;
    }

    /// <summary>
    /// Slope-aware trail network. Trails cross rivers only over bridges at right angles, and the ground under them is
    /// re-graded with a Lipschitz envelope: a closed-form guarantee that no step between neighbouring trail samples
    /// exceeds the design grade, junctions and bridge ramps included.
    /// </summary>
    internal sealed class TrailBuilder
    {
        private const double Diag = 1.4142135623730951;
        private readonly TerrainField _f;
        private readonly int _n;
        private readonly double _s;
        private readonly double[] _riverDist, _roughness;
        private readonly bool[] _open;
        private readonly List<RiverCrossing> _cross = new List<RiverCrossing>();
        private readonly int[] _crossAt;
        private readonly int[] _worn;
        public IReadOnlyList<RiverCrossing> Crossings { get { return _cross; } }
        public double DesignGrade { get { return _s; } }

        public TrailBuilder(TerrainField f, List<RiverPath> rivers, double maxSlopeDegrees, ulong seed)
        {
            _f = f; _n = f.N;
            // tan from the runtime's maths library, rounded so that a last-bit difference cannot leak into the map
            double tan = Num.R(Math.Tan(Num.Clamp(maxSlopeDegrees, 5, 80) * Math.PI / 180));
            _s = Math.Min(tan * 0.6, 0.45);
            _riverDist = f.DistanceTo(f.River);
            _open = new bool[_n * _n];
            _worn = new int[_n * _n];
            _crossAt = new int[_n * _n];
            _roughness = new double[_n * _n];
            var wander = NoiseStack.Simplex(seed, "trail_wander", 46, 3);
            int margin = Math.Max(2, (int)Math.Round(3 / f.Spacing));
            for (int z = 0; z < _n; z++)
                for (int x = 0; x < _n; x++)
                {
                    int i = z * _n + x;
                    _crossAt[i] = -1;
                    _open[i] = f.H[i] > f.Sea + 0.25 && _riverDist[i] >= 1.9 && x >= margin && z >= margin && x < _n - margin && z < _n - margin;
                    _roughness[i] = 1 + 2.2 * Num.SmoothStep(0.25, 0.75, wander.At01(x * f.Spacing, z * f.Spacing));
                }
            FindCrossings(rivers);
        }

        private void FindCrossings(List<RiverPath> rivers)
        {
            foreach (RiverPath r in rivers)
            {
                int stride = Math.Max(3, (int)Math.Round(5 / _f.Spacing));
                for (int i = stride; i < r.Points.Count - stride; i += stride)
                {
                    Vec3 a = r.Points[i - 3], b = r.Points[i + 3], p = r.Points[i];
                    double tx = b.X - a.X, tz = b.Z - a.Z, l = Math.Sqrt(tx * tx + tz * tz);
                    if (l < 1e-6) continue;
                    double nx = -tz / l, nz = tx / l;
                    int left = Landing(p, nx, nz, r.HalfWidth[i]), right = Landing(p, -nx, -nz, r.HalfWidth[i]);
                    if (left < 0 || right < 0 || _crossAt[left] >= 0 || _crossAt[right] >= 0) continue;
                    // Only one channel below the deck.
                    int channels = 0; bool wet = false; double water = double.NegativeInfinity;
                    for (int k = 0; k <= 40; k++)
                    {
                        double t = k / 40.0;
                        int x = (int)(Num.Lerp(left % _n, right % _n, t) + 0.5), z = (int)(Num.Lerp(left / _n, right / _n, t) + 0.5), q = z * _n + x;
                        bool w = _f.River[q] != 0;
                        if (w) water = Math.Max(water, _f.RiverSurface[q]);
                        if (w && !wet) channels++;
                        wet = w;
                    }
                    if (channels != 1) continue;
                    _crossAt[left] = _crossAt[right] = _cross.Count;
                    _cross.Add(new RiverCrossing { A = left, B = right, Water = water });
                }
            }
        }

        private int Landing(Vec3 p, double nx, double nz, double halfWidth)
        {
            for (double d = halfWidth / _f.Spacing + 2.4; d < halfWidth / _f.Spacing + 6; d += 0.5)
            {
                int x = (int)Math.Floor(p.X + nx * d + 0.5), z = (int)Math.Floor(p.Z + nz * d + 0.5);
                if (!_f.In(x, z)) return -1;
                if (_open[z * _n + x]) return z * _n + x;
            }
            return -1;
        }

        /// <summary>Component id of dry land without using any bridge; -1 for blocked samples.</summary>
        public int[] Banks()
        {
            var id = new int[_n * _n];
            for (int i = 0; i < id.Length; i++) id[i] = -1;
            var stack = new Stack<int>();
            int next = 0;
            for (int i = 0; i < id.Length; i++)
            {
                if (!_open[i] || id[i] >= 0) continue;
                id[i] = next; stack.Push(i);
                while (stack.Count > 0)
                {
                    int c = stack.Pop();
                    for (int d = 0; d < 4; d++)
                    {
                        int q = c + Dirs.X4[d] + Dirs.Y4[d] * _n; // the border is never open
                        if (_open[q] && id[q] < 0) { id[q] = next; stack.Push(q); }
                    }
                }
                next++;
            }
            return id;
        }

        /// <summary>Trail cost from one sample to all others (or until <paramref name="goal"/> is settled).</summary>
        public double[] Search(int start, int goal, int[] prev)
        {
            var dist = new double[_n * _n];
            for (int i = 0; i < dist.Length; i++) { dist[i] = double.PositiveInfinity; if (prev != null) prev[i] = -1; }
            var heap = new MinHeap();
            dist[start] = 0; heap.Push(start, 0);
            double[] h = _f.H;
            while (heap.Count > 0)
            {
                double k; int c = heap.Pop(out k);
                if (k > dist[c]) continue;
                if (c == goal) break;
                for (int d = 0; d < 8; d++)
                {
                    int q = c + Dirs.X8[d] + Dirs.Y8[d] * _n;
                    if (!_open[q]) continue;
                    double len = (d < 4 ? 1 : Diag) * _f.Spacing, g = Math.Abs(h[q] - h[c]) / len / _s;
                    double cost = len * (_roughness[q] + 2.2 * g * g + (g > 1 ? 9 * (g - 1) : 0) + (_riverDist[q] < 4 ? 0.6 : 0));
                    if (_worn[q] != 0) cost *= 0.45;
                    cost += k;
                    if (cost < dist[q]) { dist[q] = cost; if (prev != null) prev[q] = c; heap.Push(q, cost); }
                }
                int s = _crossAt[c];
                if (s >= 0)
                {
                    RiverCrossing x = _cross[s];
                    int q = x.A == c ? x.B : x.A;
                    double span = Span(x), cost = k + (x.Used ? span : 22 + 2 * span + 7 * Math.Abs(h[x.A] - h[x.B]));
                    if (cost < dist[q]) { dist[q] = cost; if (prev != null) prev[q] = c; heap.Push(q, cost); }
                }
            }
            return dist;
        }

        private double Span(RiverCrossing x)
        {
            double dx = x.A % _n - x.B % _n, dz = x.A / _n - x.B / _n;
            return Math.Sqrt(dx * dx + dz * dz) * _f.Spacing;
        }

        public bool IsOpen(int cell) { return _open[cell]; }
        public double RiverDistance(int cell) { return _riverDist[cell] * _f.Spacing; }

        /// <summary>Finds the route of a leg and marks it as worn so that later legs prefer to share it.</summary>
        public bool Route(TrailLeg leg, IList<TrailStop> stops)
        {
            int a = stops[leg.From].Cell(_n), b = stops[leg.To].Cell(_n);
            var prev = new int[_n * _n];
            double[] dist = Search(a, b, prev);
            if (double.IsInfinity(dist[b])) return false;
            leg.Cost = dist[b];
            leg.Cells = new List<int>();
            for (int c = b; c >= 0; c = prev[c]) leg.Cells.Add(c);
            leg.Cells.Reverse();
            leg.Line = Smooth(leg.Cells);
            for (int i = 1; i < leg.Line.Count; i++)
                Segment(leg.Line[i - 1], leg.Line[i], (x, z) => { if (_open[z * _n + x]) _worn[z * _n + x] = 1; });
            return true;
        }

        private static void Segment(Vec3 a, Vec3 b, Action<int, int> visit)
        {
            int k = Math.Max(1, (int)Math.Ceiling(Vec3.DistanceXZ(a, b) * 2));
            for (int i = 0; i <= k; i++) visit((int)(Num.Lerp(a.X, b.X, (double)i / k) + 0.5), (int)(Num.Lerp(a.Z, b.Z, (double)i / k) + 0.5));
        }

        private bool IsBridge(int a, int b) { return Math.Abs(a % _n - b % _n) > 1 || Math.Abs(a / _n - b / _n) > 1; }

        /// <summary>Drops unused bridge sites so close that their landings would overlap those of site s.</summary>
        private void Reserve(int s)
        {
            double min = 9 / _f.Spacing;
            for (int i = 0; i < _cross.Count; i++)
            {
                RiverCrossing c = _cross[i];
                if (i == s || c.Used) continue;
                bool near = false;
                foreach (int a in new[] { c.A, c.B })
                    foreach (int b in new[] { _cross[s].A, _cross[s].B })
                    {
                        double dx = a % _n - b % _n, dz = a / _n - b / _n;
                        if (dx * dx + dz * dz < min * min) near = true;
                    }
                if (near) { _crossAt[c.A] = -1; _crossAt[c.B] = -1; }
            }
        }

        private List<Vec3> Smooth(List<int> cells)
        {
            int m = cells.Count;
            var x = new double[m]; var z = new double[m]; var pin = new bool[m];
            for (int i = 0; i < m; i++) { x[i] = cells[i] % _n; z[i] = cells[i] / _n; }
            pin[0] = pin[m - 1] = true;
            for (int i = 1; i < m; i++)
                if (IsBridge(cells[i - 1], cells[i]))
                {
                    pin[i - 1] = pin[i] = true;
                    int s = _crossAt[cells[i]];
                    if (s >= 0 && !_cross[s].Used) { _cross[s].Used = true; Reserve(s); }
                }
            for (int pass = 0; pass < 40; pass++)
                for (int i = 1; i < m - 1; i++)
                {
                    if (pin[i]) continue;
                    double nx = (x[i - 1] + 2 * x[i] + x[i + 1]) / 4, nz = (z[i - 1] + 2 * z[i] + z[i + 1]) / 4;
                    // Never smooth into water: need the four surrounding samples dry.
                    int cx = (int)nx, cz = (int)nz, q = cz * _n + cx;
                    if (_open[q] && _open[q + 1] && _open[q + _n] && _open[q + _n + 1]) { x[i] = nx; z[i] = nz; }
                }
            var line = new List<Vec3>(m);
            for (int i = 0; i < m; i++)
            {
                bool bridge = (i > 0 && IsBridge(cells[i - 1], cells[i])) || (i < m - 1 && IsBridge(cells[i], cells[i + 1]));
                line.Add(new Vec3(x[i], bridge ? 1 : 0, z[i]));
            }
            return line;
        }

        /// <summary>Re-grades the terrain under all legs. Returns the volume moved in m³.</summary>
        public double Grade(IList<TrailStop> stops, IList<TrailLeg> legs, double trailHalfWidth, double plazaRadius)
        {
            int n = _n, total = n * n;
            double sp = _f.Spacing;
            var used = new List<RiverCrossing>();
            foreach (RiverCrossing c in _cross) if (c.Used) used.Add(c);
            var factor = new double[total]; // 0 = not part of the graded surface, else share of the design grade allowed there
            var need = new double[total];
            var bridgeOf = new int[total];
            for (int i = 0; i < total; i++) { need[i] = Math.Max(_f.Sea + 0.5, _f.MinHeight[i]); bridgeOf[i] = -1; }
            double r = Math.Max(trailHalfWidth, sp * 1.05) / sp;
            foreach (TrailLeg leg in legs)
                for (int i = 1; i < leg.Line.Count; i++)
                {
                    Vec3 a = leg.Line[i - 1], b = leg.Line[i];
                    if (a.Y > 0 && b.Y > 0 && Vec3.DistanceXZ(a, b) > 1.6) continue; // bridge
                    int k = Math.Max(1, (int)Math.Ceiling(Vec3.DistanceXZ(a, b) * 2));
                    for (int t = 0; t <= k; t++)
                        Disc(Num.Lerp(a.X, b.X, (double)t / k), Num.Lerp(a.Z, b.Z, (double)t / k), r, q => { factor[q] = 1; _f.Trail[q] = 1; });
                }
            foreach (TrailStop s in stops)
                Disc(s.X, s.Z, plazaRadius / sp, q => { if (_riverDist[q] >= 1.9) factor[q] = 0.05; });
            for (int b = 0; b < used.Count; b++)
            {
                int id = b;
                foreach (int end in new[] { used[b].A, used[b].B })
                    Disc(end % n, end / n, Math.Max(2.0 / sp, 1.5), q =>
                    {
                        factor[q] = 0.05; _f.Trail[q] = 1;
                        if (bridgeOf[q] < 0) bridgeOf[q] = id;
                        need[q] = Math.Max(need[q], used[id].Water + 1.0);
                    });
            }

            // Average of the lower and the upper Lipschitz envelope of the ground, then raised to the constraints.
            var key = new double[total + used.Count];
            for (int i = 0; i < total; i++) key[i] = factor[i] > 0 ? Math.Max(_f.H[i], need[i]) : double.PositiveInfinity;
            for (int b = 0; b < used.Count; b++) key[total + b] = double.PositiveInfinity;
            double[] low = Envelope(key, factor, bridgeOf, used);
            for (int i = 0; i < total; i++) if (factor[i] > 0) key[i] = -key[i];
            double[] high = Envelope(key, factor, bridgeOf, used);
            for (int i = 0; i < total; i++) key[i] = factor[i] > 0 ? -need[i] : double.PositiveInfinity;
            double[] min = Envelope(key, factor, bridgeOf, used);

            var target = new double[total];
            for (int i = 0; i < total; i++) if (factor[i] > 0) target[i] = Math.Max((low[i] - high[i]) / 2, -min[i]);
            foreach (RiverCrossing c in used) c.Deck = Num.R(target[c.A], 3);

            // Cut and fill slopes: blend outwards from the nearest graded sample.
            var from = new int[total]; var d = new double[total];
            var heap = new MinHeap();
            for (int i = 0; i < total; i++)
            {
                from[i] = factor[i] > 0 ? i : -1; d[i] = factor[i] > 0 ? 0 : double.PositiveInfinity;
                if (factor[i] > 0) heap.Push(i, 0);
            }
            double limit = 26 / sp;
            while (heap.Count > 0)
            {
                double k; int c = heap.Pop(out k);
                if (k > d[c]) continue;
                int cx = c % n, cz = c / n;
                for (int e = 0; e < 8; e++)
                {
                    int x = cx + Dirs.X8[e], z = cz + Dirs.Y8[e];
                    if (!_f.In(x, z)) continue;
                    int q = z * n + x, src = from[c];
                    double dx = x - src % n, dz = z - src / n, v = Math.Sqrt(dx * dx + dz * dz);
                    if (v < d[q] && v <= limit) { d[q] = v; from[q] = src; heap.Push(q, v); }
                }
            }
            double moved = 0;
            var old = (double[])_f.H.Clone();
            var blend = new List<int>();
            for (int i = 0; i < total; i++)
            {
                if (from[i] < 0 || _f.River[i] != 0) continue;
                double t = target[from[i]], v;
                if (factor[i] > 0) v = t;
                else
                {
                    double diff = Math.Abs(t - old[i]), w = Num.Clamp(2.5 + 1.7 * diff, 2.5, 26);
                    v = Num.Lerp(t, old[i], Num.SmoothStep(-w * 0.15, w, d[i] * sp));
                    if (v < _f.MinHeight[i]) v = _f.MinHeight[i];
                    if (d[i] * sp < w) blend.Add(i);
                }
                if (old[i] < _f.Sea && factor[i] <= 0) v = Math.Min(v, Math.Max(old[i], _f.Sea - 0.3));
                _f.H[i] = Num.Clamp(v, 0, _f.MaxHeight);
            }
            // The nearest graded sample changes abruptly along the slope, which leaves fine ribs: relax them.
            var relaxed = new double[total];
            for (int pass = 0; pass < 5; pass++)
            {
                foreach (int i in blend)
                {
                    int x = i % n, z = i / n;
                    double avg = (4 * _f.H[i] + 2 * (_f.At(x - 1, z) + _f.At(x + 1, z) + _f.At(x, z - 1) + _f.At(x, z + 1))
                        + _f.At(x - 1, z - 1) + _f.At(x + 1, z - 1) + _f.At(x - 1, z + 1) + _f.At(x + 1, z + 1)) / 16;
                    bool shore = _riverDist[i] < 4 || old[i] < _f.Sea + 0.3;
                    relaxed[i] = shore ? _f.H[i] : Math.Max(avg, _f.MinHeight[i]);
                }
                foreach (int i in blend) _f.H[i] = relaxed[i];
            }
            for (int i = 0; i < total; i++) moved += Math.Abs(_f.H[i] - old[i]);
            return moved * sp * sp;
        }

        private void Disc(double cx, double cz, double r, Action<int> visit)
        {
            for (int z = Math.Max(0, (int)Math.Floor(cz - r)); z <= Math.Min(_n - 1, (int)Math.Ceiling(cz + r)); z++)
                for (int x = Math.Max(0, (int)Math.Floor(cx - r)); x <= Math.Min(_n - 1, (int)Math.Ceiling(cx + r)); x++)
                    if ((x - cx) * (x - cx) + (z - cz) * (z - cz) <= r * r && _f.River[z * _n + x] == 0) visit(z * _n + x);
        }

        /// <summary>min over q of key[q] + (allowed rise between p and q), along the graded surface.</summary>
        private double[] Envelope(double[] key, double[] factor, int[] bridgeOf, List<RiverCrossing> used)
        {
            int n = _n, total = n * n;
            var o = (double[])key.Clone();
            var members = new List<int>[used.Count];
            for (int b = 0; b < members.Length; b++) members[b] = new List<int>();
            var heap = new MinHeap();
            for (int i = 0; i < total; i++)
            {
                if (factor[i] <= 0) continue;
                heap.Push(i, o[i]);
                if (bridgeOf[i] >= 0) members[bridgeOf[i]].Add(i);
            }
            while (heap.Count > 0)
            {
                double k; int c = heap.Pop(out k);
                if (k > o[c]) continue;
                if (c >= total) // both landings of a bridge share one level
                {
                    foreach (int q in members[c - total]) if (k < o[q]) { o[q] = k; heap.Push(q, k); }
                    continue;
                }
                if (bridgeOf[c] >= 0 && k < o[total + bridgeOf[c]]) { o[total + bridgeOf[c]] = k; heap.Push(total + bridgeOf[c], k); }
                int cx = c % n, cz = c / n;
                for (int e = 0; e < 8; e++)
                {
                    int x = cx + Dirs.X8[e], z = cz + Dirs.Y8[e];
                    if (!_f.In(x, z)) continue;
                    int q = z * n + x;
                    if (factor[q] <= 0) continue;
                    double v = k + _s * _f.Spacing * (e < 4 ? 1 : Diag) * Math.Min(factor[c], factor[q]);
                    if (v < o[q]) { o[q] = v; heap.Push(q, v); }
                }
            }
            return o;
        }
    }
}
