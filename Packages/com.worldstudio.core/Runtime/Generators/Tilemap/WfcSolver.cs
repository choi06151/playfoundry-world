using System;
using System.Collections.Generic;
using DeBroglie;
using DeBroglie.Constraints;
using DeBroglie.Models;
using DeBroglie.Topo;
using DeBroglie.Wfc;

namespace WorldStudio.Core
{
    public sealed class WfcResult
    {
        public TileSetDef Set;
        public List<TileVariant> Variants;
        /// <summary>Size in tiles.</summary>
        public int Width, Height;
        /// <summary>Variant index per tile, row-major, y up.</summary>
        public int[] Tiles;
        public int Attempts, Backtracks;

        public TileVariant At(int x, int y) { return Variants[Tiles[y * Width + x]]; }
    }

    /// <summary>
    /// Runs DeBroglie (MIT, Adam Newgas) on a <see cref="TileSetDef"/>.
    /// Cells are visited in an order drawn from <see cref="Rng"/> rather than by minimum entropy: entropy uses Math.Log, whose last bit
    /// differs between C runtimes, and a single different pick would change the whole map.
    /// </summary>
    public static class WfcSolver
    {
        private const int Zones = 40;

        public static WfcResult Solve(TileSetDef set, int width, int height, Rng rng, int maxBacktracks = 2000, int maxAttempts = 12, Func<WfcResult, bool> accept = null)
        {
            List<TileVariant> variants = TileSets.Compile(set);
            var tiles = new Tile[variants.Count];
            for (int i = 0; i < tiles.Length; i++) tiles[i] = new Tile(i);
            AdjacentModel model = MakeModel(variants, tiles);
            int backtracks = 0;
            string last = "no attempt";
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                TilePropagator p = Prepare(set, variants, tiles, model, width, height, rng.Fork("wfc", attempt), maxBacktracks);
                try
                {
                    while (p.Status == Resolution.Undecided)
                    {
                        p.Step();
                        if (p.BacktrackCount > maxBacktracks) throw new BudgetException();
                    }
                }
                catch (BudgetException) { last = "backtrack budget"; backtracks += p.BacktrackCount; continue; }
                backtracks += p.BacktrackCount;
                if (p.Status != Resolution.Decided) { last = p.ContradictionReason ?? "contradiction"; continue; }
                var r = new WfcResult { Set = set, Variants = variants, Width = width, Height = height, Attempts = attempt + 1, Backtracks = backtracks, Tiles = new int[width * height] };
                for (int i = 0; i < r.Tiles.Length; i++) r.Tiles[i] = p.GetValue<int>(i, -1, -1);
                if (accept == null || accept(r)) return r;
                last = "layout rejected";
            }
            throw new GenerationException("WFC '" + set.Id + "' " + width + "x" + height + " failed after " + maxAttempts + " attempts (" + last + ").");
        }

        private static AdjacentModel MakeModel(List<TileVariant> variants, Tile[] tiles)
        {
            var model = new AdjacentModel(DirectionSet.Cartesian2d);
            for (int a = 0; a < variants.Count; a++)
            {
                for (int b = 0; b < variants.Count; b++)
                {
                    // sockets: 0 N, 1 E, 2 S, 3 W. b lies east / north of a.
                    if (variants[a].Sockets[1] == variants[b].Sockets[3]) model.AddAdjacency(tiles[a], tiles[b], 1, 0, 0);
                    if (variants[a].Sockets[0] == variants[b].Sockets[2]) model.AddAdjacency(tiles[a], tiles[b], 0, 1, 0);
                }
            }
            for (int a = 0; a < variants.Count; a++) model.SetFrequency(tiles[a], variants[a].Weight);
            return model;
        }

        private static TilePropagator Prepare(TileSetDef set, List<TileVariant> variants, Tile[] tiles, AdjacentModel model, int width, int height, Rng rng, int maxBacktracks)
        {
            var topology = new GridTopology(DirectionSet.Cartesian2d, width, height, false, false);
            var constraints = new List<ITileConstraint> { new Budget(width * height * 2 + maxBacktracks * 4) };
            if (set.BorderSocket != null)
            {
                BorderSides[] sides = { BorderSides.YMax, BorderSides.XMax, BorderSides.YMin, BorderSides.XMin };
                for (int s = 0; s < 4; s++)
                {
                    var allowed = new List<Tile>();
                    for (int i = 0; i < tiles.Length; i++) if (variants[i].Sockets[s] == set.BorderSocket) allowed.Add(tiles[i]);
                    if (allowed.Count == 0) throw new SpecException("Tile set '" + set.Id + "' has no tile with the border socket.");
                    constraints.Add(new BorderConstraint { Tiles = allowed.ToArray(), Sides = sides[s] });
                }
            }
            if (set.Connected)
            {
                var exits = new Dictionary<Tile, ISet<Direction>>();
                Direction[] dir = { Direction.YPlus, Direction.XPlus, Direction.YMinus, Direction.XMinus };
                for (int i = 0; i < tiles.Length; i++)
                {
                    if (!variants[i].Walkable) continue;
                    var e = new HashSet<Direction>();
                    for (int s = 0; s < 4; s++) if (variants[i].Exits[s]) e.Add(dir[s]);
                    exits.Add(tiles[i], e);
                }
                constraints.Add(new ConnectedConstraint { PathSpec = new EdgedPathSpec { Exits = exits }, UsePickHeuristic = set.Guidance <= 0 });
            }
            var options = new TilePropagatorOptions
            {
                BacktrackType = BacktrackType.Backtrack, RandomDouble = rng.Fork("tiles").Next, Constraints = constraints.ToArray(),
                IndexPickerType = IndexPickerType.Ordered, IndexOrder = GrowthOrder(width, height, rng.Fork("order")),
                ModelConstraintAlgorithm = ModelConstraintAlgorithm.Ac4
            };
            if (set.Guidance > 0)
            {
                options.TilePickerType = TilePickerType.ArrayPriority;
                options.WeightSetByIndex = TopoArray.Create(HeightZones(width, height, rng.Fork("height")), topology);
                options.WeightSets = new Dictionary<int, IDictionary<Tile, PriorityAndWeight>>();
                double lowest = double.MaxValue, highest = double.MinValue;
                foreach (TileVariant v in variants) { lowest = Math.Min(lowest, v.Def.Elevation); highest = Math.Max(highest, v.Def.Elevation); }
                for (int z = 0; z < Zones; z++)
                {
                    double target = Terrace(set.Plateaus, Num.Clamp((z + 0.5) / Zones, lowest, highest));
                    var w = new Dictionary<Tile, PriorityAndWeight>();
                    for (int i = 0; i < tiles.Length; i++)
                    {
                        double d = (variants[i].Def.Elevation - target) * 60 * set.Guidance;
                        w.Add(tiles[i], new PriorityAndWeight { Priority = 0, Weight = variants[i].Weight / (1 + d * d * d * d) });
                    }
                    options.WeightSets.Add(z, w);
                }
            }
            return new TilePropagator(model, topology, options);
        }

        private static double Terrace(double[] p, double v)
        {
            if (p == null) return v;
            for (int i = 0; i + 1 < p.Length; i++)
                if (v >= p[i] && v < p[i + 1]) return Num.Lerp(p[i], p[i + 1], Num.SmoothStep(0.35, 0.65, (v - p[i]) / (p[i + 1] - p[i])));
            return v;
        }

        /// <summary>A blob growing from the middle: each new cell touches solved ones, which avoids seams, and no sweep direction shows in the result.</summary>
        private static int[] GrowthOrder(int w, int h, Rng rng)
        {
            var order = new List<int>(w * h);
            var queued = new bool[w * h];
            var frontier = new List<int> { h / 2 * w + w / 2 };
            queued[frontier[0]] = true;
            while (frontier.Count > 0)
            {
                int k = rng.Range(0, frontier.Count), i = frontier[k];
                frontier[k] = frontier[frontier.Count - 1];
                frontier.RemoveAt(frontier.Count - 1);
                order.Add(i);
                for (int d = 0; d < 4; d++)
                {
                    int x = i % w + Dirs.X4[d], y = i / w + Dirs.Y4[d];
                    if (x < 0 || y < 0 || x >= w || y >= h || queued[y * w + x]) continue;
                    queued[y * w + x] = true;
                    frontier.Add(y * w + x);
                }
            }
            return order.ToArray();
        }

        /// <summary>Two octaves of value noise, lowered towards the rim, as zone index 0 (deep water) .. Zones-1 (dense forest).</summary>
        private static int[] HeightZones(int w, int h, Rng rng)
        {
            double cell = Math.Max(5.0, Math.Min(w, h) / 4.5);
            var a = new Lattice((int)(w / cell) + 3, (int)(h / cell) + 3, rng);
            var b = new Lattice((int)(2.3 * w / cell) + 3, (int)(2.3 * h / cell) + 3, rng);
            var zone = new int[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double n = 0.7 * a.At(x / cell, y / cell) + 0.3 * b.At(2.3 * x / cell, 2.3 * y / cell);
                    double u = 2 * (x + 0.5) / w - 1, v = 2 * (y + 0.5) / h - 1;
                    double rim = Math.Max(u * u, v * v);
                    double land = 0.52 + 1.9 * (n - 0.5) + 0.12 * (1 - rim) - 0.7 * rim * rim * rim;
                    zone[y * w + x] = Num.Clamp((int)(Num.Clamp01(land) * Zones), 0, Zones - 1);
                }
            return zone;
        }

        private sealed class Lattice
        {
            private readonly int _w, _h;
            private readonly double[] _v;
            public Lattice(int w, int h, Rng rng) { _w = w; _h = h; _v = new double[w * h]; for (int i = 0; i < _v.Length; i++) _v[i] = rng.Next(); }
            public double At(double x, double y)
            {
                int x0 = Math.Min((int)x, _w - 2), y0 = Math.Min((int)y, _h - 2);
                double tx = Num.SmoothStep(0, 1, x - x0), ty = Num.SmoothStep(0, 1, y - y0);
                return Num.Lerp(Num.Lerp(_v[y0 * _w + x0], _v[y0 * _w + x0 + 1], tx), Num.Lerp(_v[(y0 + 1) * _w + x0], _v[(y0 + 1) * _w + x0 + 1], tx), ty);
            }
        }

        private sealed class BudgetException : Exception { }

        /// <summary>Stops an attempt after a fixed number of propagation rounds. A clock would make the result depend on the machine.</summary>
        private sealed class Budget : ITileConstraint
        {
            private int _left;
            public Budget(int rounds) { _left = rounds; }
            public void Init(TilePropagator propagator) { }
            public void Check(TilePropagator propagator) { if (--_left < 0) throw new BudgetException(); }
        }
    }
}
