using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>Centre line of one river, source first. X/Z in samples (fractional), Y = water surface in metres.</summary>
    public sealed class RiverPath
    {
        public readonly List<Vec3> Points = new List<Vec3>();
        /// <summary>Half width in metres per point.</summary>
        public readonly List<double> HalfWidth = new List<double>();
        /// <summary>sea | edge | river</summary>
        public string Mouth;
    }

    /// <summary>
    /// Routes rivers from high ground to the sea (or the low map edge) and carves a bed whose water surface never rises
    /// downstream, so water is continuous over its whole length.
    /// </summary>
    public static class RiverCarver
    {
        /// <summary>Water depth over the flat river bed in metres: deeper than a character may wade.</summary>
        public const double Depth = 1.2;

        public static List<RiverPath> Carve(TerrainField f, int count, string preset, ulong seed, Rng rng)
        {
            var rivers = new List<RiverPath>();
            int n = f.N;
            bool fromEdge = preset == "plains" || preset == "forest_hills";
            var meander = NoiseStack.Simplex(seed, "meander", Math.Min(70, n * f.Spacing * 0.25), 3, 0.55);
            var noise = new double[n * n];
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) noise[z * n + x] = meander.At01(x * f.Spacing, z * f.Spacing);
            // Rivers follow the broad valleys, not every bump.
            double[] smooth = f.BoxMean(f.H, Math.Max(1, (int)Math.Round(4 / f.Spacing)));

            for (int r = 0; r < count; r++)
            {
                double[] dist; int[] next;
                bool hasSea = Route(f, smooth, noise, out dist, out next);
                int source = PickSource(f, dist, fromEdge && r == 0, rivers.Count > 0, rng);
                if (source < 0) break;
                var cells = new List<int>();
                for (int c = source; c >= 0 && cells.Count < n * n; c = next[c]) cells.Add(c);
                if (cells.Count * f.Spacing < 30) break;
                var river = Build(f, cells, rivers.Count, meander);
                Stamp(f, river);
                rivers.Add(river);
            }
            return rivers;
        }

        /// <summary>Dijkstra from every outlet, moving upstream; next[c] is the downstream neighbour.</summary>
        private static bool Route(TerrainField f, double[] h, double[] noise, out double[] dist, out int[] next)
        {
            int n = f.N;
            dist = new double[n * n]; next = new int[n * n];
            for (int i = 0; i < dist.Length; i++) { dist[i] = double.PositiveInfinity; next[i] = -1; }
            var heap = new MinHeap();
            int seaCells = 0;
            for (int i = 0; i < dist.Length; i++) if (f.H[i] < f.Sea - 0.4) seaCells++;
            bool sea = seaCells > n * n / 100;
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int i = z * n + x;
                    bool edge = x == 0 || z == 0 || x == n - 1 || z == n - 1;
                    double p = ((2.0 * x / (n - 1) - 1) * f.AxisX + (2.0 * z / (n - 1) - 1) * f.AxisZ);
                    bool outlet = sea ? f.H[i] < f.Sea - 0.4 : edge && p < -0.55;
                    if (outlet || f.River[i] != 0) { dist[i] = 0; heap.Push(i, 0); }
                }
            while (heap.Count > 0)
            {
                double k; int c = heap.Pop(out k);
                if (k > dist[c]) continue;
                int cx = c % n, cz = c / n;
                for (int d = 0; d < 8; d++)
                {
                    int x = cx + Dirs.X8[d], z = cz + Dirs.Y8[d];
                    if (!f.In(x, z)) continue;
                    int q = z * n + x;
                    double len = d < 4 ? 1 : 1.4142135623730951;
                    double climb = Math.Max(0, h[c] - h[q]); // water would have to flow uphill from q to c
                    int border = Math.Min(Math.Min(x, z), Math.Min(n - 1 - x, n - 1 - z));
                    double t = noise[q];
                    double cost = k + len * (0.25 + 3.0 * t * t + (border < 10 ? (10 - border) * 0.25 : 0)) + climb * 14;
                    if (cost < dist[q]) { dist[q] = cost; next[q] = c; heap.Push(q, cost); }
                }
            }
            return sea;
        }

        private static int PickSource(TerrainField f, double[] dist, bool fromEdge, bool tributary, Rng rng)
        {
            int n = f.N, best = -1;
            double bestScore = double.NegativeInfinity, max = 0, lo = f.Sea;
            foreach (double h in f.H) if (h > max) max = h;
            double[] riverDist = tributary ? f.DistanceTo(f.River) : null;
            if (fromEdge)
            {
                // Enters over the high map edge.
                for (int side = 0; side < 4; side++)
                    for (int t = n / 8; t < n - n / 8; t++)
                    {
                        int x = side == 0 ? 0 : side == 1 ? n - 1 : t, z = side == 2 ? 0 : side == 3 ? n - 1 : t;
                        double p = ((2.0 * x / (n - 1) - 1) * f.AxisX + (2.0 * z / (n - 1) - 1) * f.AxisZ);
                        int i = z * n + x;
                        if (p < 0.5 || double.IsInfinity(dist[i])) continue;
                        // Low saddles on that edge are where a valley enters the map.
                        double score = p - 1.6 * (f.H[i] - lo) / Math.Max(1, max - lo);
                        if (score > bestScore) { bestScore = score; best = i; }
                    }
                return best;
            }
            int m = Math.Max(8, n / 12);
            for (int k = 0; k < 600; k++)
            {
                int x = rng.Range(m, n - m), z = rng.Range(m, n - m), i = z * n + x;
                double e = (f.H[i] - lo) / Math.Max(1, max - lo);
                if (e < 0.35 || e > 0.80 || double.IsInfinity(dist[i])) continue;
                if (riverDist != null && riverDist[i] * f.Spacing < 28) continue;
                // Long run and a hollow rather than a crest.
                double hollow = (f.At(x - 6, z) + f.At(x + 6, z) + f.At(x, z - 6) + f.At(x, z + 6)) / 4 - f.H[i];
                double score = Math.Min(1, dist[i] / (n * 1.2)) + 0.05 * Num.Clamp(hollow, -4, 4) - Math.Abs(e - 0.6);
                if (score > bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        private static RiverPath Build(TerrainField f, List<int> cells, int index, NoiseStack meander)
        {
            int n = f.N, m = cells.Count;
            var px = new double[m]; var pz = new double[m];
            for (int i = 0; i < m; i++) { px[i] = cells[i] % n; pz[i] = cells[i] / n; }
            for (int pass = 0; pass < 24; pass++)
            {
                double ox = px[0], oz = pz[0];
                for (int i = 1; i < m - 1; i++)
                {
                    double nx = (ox + 2 * px[i] + px[i + 1]) / 4, nz = (oz + 2 * pz[i] + pz[i + 1]) / 4;
                    ox = px[i]; oz = pz[i];
                    px[i] = nx; pz[i] = nz;
                }
            }
            int last = cells[m - 1];
            bool joins = f.River[last] != 0;
            bool edge = !joins && f.H[last] >= f.Sea - 0.4;
            // A river running to the map edge keeps the terrain's own fall; otherwise its water ends at the level it flows into.
            double floor = joins ? f.RiverSurface[last] : edge ? double.NegativeInfinity : f.Sea;
            var path = new RiverPath { Mouth = joins ? "river" : edge ? "edge" : "sea" };
            double surface = double.PositiveInfinity, run = 0;
            double grow = index == 0 ? 1.0 : 0.7;
            for (int i = 0; i < m; i++)
            {
                double step = i == 0 ? 0 : Math.Sqrt((px[i] - px[i - 1]) * (px[i] - px[i - 1]) + (pz[i] - pz[i - 1]) * (pz[i] - pz[i - 1])) * f.Spacing;
                run += step;
                double ground = f.Sample(px[i], pz[i]) - 0.45;
                surface = Math.Min(ground, surface - step * 0.004);
                if (surface < floor) surface = floor;
                if (surface < Depth + 0.05) surface = Depth + 0.05;
                path.Points.Add(new Vec3(px[i], surface, pz[i]));
                double w = grow * (1.5 + 2.6 * Math.Min(1, run / 220.0)) * (1 + 0.22 * meander.At(run * 1.7 + 531, index * 77.0));
                path.HalfWidth.Add(Math.Max(w, 1.3 * f.Spacing));
            }
            return path;
        }

        private static void Stamp(TerrainField f, RiverPath path)
        {
            int n = f.N, m = path.Points.Count;
            var near = new int[n * n]; var nd = new double[n * n];
            for (int i = 0; i < nd.Length; i++) { nd[i] = double.PositiveInfinity; near[i] = -1; }
            double valley = 18;
            int reach = (int)Math.Ceiling((4.5 + valley) / f.Spacing);
            for (int i = 0; i < m; i++)
            {
                Vec3 p = path.Points[i];
                int cx = (int)p.X, cz = (int)p.Z;
                for (int z = Math.Max(0, cz - reach); z <= Math.Min(n - 1, cz + reach); z++)
                    for (int x = Math.Max(0, cx - reach); x <= Math.Min(n - 1, cx + reach); x++)
                    {
                        double dx = x - p.X, dz = z - p.Z, d = dx * dx + dz * dz;
                        int q = z * n + x;
                        if (d < nd[q]) { nd[q] = d; near[q] = i; }
                    }
            }
            for (int q = 0; q < near.Length; q++)
            {
                int i = near[q];
                if (i < 0) continue;
                double d = Math.Sqrt(nd[q]) * f.Spacing, hw = path.HalfWidth[i], surf = path.Points[i].Y, h = f.H[q];
                if (f.River[q] != 0) // confluence: keep the lower bed
                {
                    if (d <= hw && surf < f.RiverSurface[q]) { f.RiverSurface[q] = surf; f.H[q] = surf - Depth; }
                    continue;
                }
                bool sea = h < f.Sea - 0.4 && path.Mouth == "sea";
                if (d <= hw)
                {
                    if (sea) { f.H[q] = Math.Min(h, surf - Depth); if (h <= surf - Depth) continue; }
                    f.H[q] = surf - Depth;
                    f.River[q] = 1;
                    f.RiverSurface[q] = surf;
                    continue;
                }
                double b = d - hw;
                if (b > valley) continue;
                // Valley sides: gentle where the river has cut little, steeper in the mountains.
                double cut = Math.Max(0, h - surf);
                double grade = 0.10 + Num.Clamp(cut / valley, 0, 1.1);
                double cap = surf + 0.35 + b * grade * Num.SmoothStep(-2, 9, b);
                double t = Num.SmoothStep(valley * 0.45, valley, b);
                double v = Math.Min(h, Num.Lerp(cap, h, t));
                if (!sea && b < 2.6 * f.Spacing)
                {
                    double bank = surf + 0.30;
                    if (v < bank) v = bank;
                    if (bank > f.MinHeight[q]) f.MinHeight[q] = bank;
                }
                else if (!sea && b < 7 * f.Spacing)
                {
                    double levee = surf + 0.30 - (b - 2.6 * f.Spacing) * 0.35;
                    if (v < levee) v = levee;
                }
                f.H[q] = Num.Clamp(v, 0, f.MaxHeight);
            }
        }
    }

    /// <summary>Derives a renderable river surface from stored map data, for adapters and previews.</summary>
    public static class TerrainWater
    {
        /// <summary>
        /// Water surface (metres above origin.y) per sample, NaN where there is no river. Bank samples next to the river get the
        /// neighbouring level so that a mesh built from it meets the bank. The sea is a plain plane at water_level.
        /// </summary>
        public static double[] RiverSurface(HeightField hf, double riverDepth = RiverCarver.Depth)
        {
            int n = hf.Resolution;
            var s = new double[n * n];
            for (int i = 0; i < s.Length; i++) s[i] = hf.River != null && hf.River[i] != 0 ? hf.Heights[i] + riverDepth : double.NaN;
            for (int pass = 0; pass < 2; pass++)
            {
                var o = (double[])s.Clone();
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                    {
                        if (!double.IsNaN(s[z * n + x])) continue;
                        double sum = 0; int c = 0;
                        for (int k = 0; k < 8; k++)
                        {
                            int a = x + Dirs.X8[k], b = z + Dirs.Y8[k];
                            if (a < 0 || b < 0 || a >= n || b >= n || double.IsNaN(s[b * n + a])) continue;
                            sum += s[b * n + a]; c++;
                        }
                        if (c > 0) o[z * n + x] = sum / c;
                    }
                s = o;
            }
            return s;
        }
    }
}
