using System;
using System.Collections.Generic;
using DelaunatorSharp;

namespace WorldStudio.Core
{
    public struct IndexEdge
    {
        public int A, B;
        public double Length;
        public IndexEdge(int a, int b, double length) { A = Math.Min(a, b); B = Math.Max(a, b); Length = length; }
    }

    public static class GraphAlgorithms
    {
        /// <summary>Delaunay edges of 2D points (delaunator-sharp, MIT). Falls back to a complete graph for degenerate input.</summary>
        public static List<IndexEdge> Delaunay(IReadOnlyList<double> xs, IReadOnlyList<double> ys)
        {
            int n = xs.Count;
            var edges = new List<IndexEdge>();
            if (n < 2) return edges;
            var seen = new HashSet<long>();
            Action<int, int> add = (a, b) =>
            {
                int lo = Math.Min(a, b), hi = Math.Max(a, b);
                if (seen.Add((long)lo * n + hi)) edges.Add(new IndexEdge(lo, hi, Dist(xs, ys, lo, hi)));
            };
            bool ok = false;
            if (n >= 3 && !Collinear(xs, ys))
            {
                var pts = new IPoint[n];
                for (int i = 0; i < n; i++) pts[i] = new Point(xs[i], ys[i]);
                var d = new Delaunator(pts);
                for (int t = 0; t + 2 < d.Triangles.Length; t += 3)
                {
                    add(d.Triangles[t], d.Triangles[t + 1]);
                    add(d.Triangles[t + 1], d.Triangles[t + 2]);
                    add(d.Triangles[t + 2], d.Triangles[t]);
                }
                ok = edges.Count >= n - 1;
            }
            if (!ok) for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) add(i, j);
            Sort(edges);
            return edges;
        }

        private static bool Collinear(IReadOnlyList<double> xs, IReadOnlyList<double> ys)
        {
            for (int i = 2; i < xs.Count; i++)
                if (Math.Abs((xs[1] - xs[0]) * (ys[i] - ys[0]) - (ys[1] - ys[0]) * (xs[i] - xs[0])) > 1e-9) return false;
            return true;
        }

        private static double Dist(IReadOnlyList<double> xs, IReadOnlyList<double> ys, int a, int b)
        {
            double dx = xs[a] - xs[b], dy = ys[a] - ys[b];
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public static void Sort(List<IndexEdge> edges)
        {
            edges.Sort((p, q) =>
            {
                int c = p.Length.CompareTo(q.Length);
                if (c != 0) return c;
                c = p.A.CompareTo(q.A);
                return c != 0 ? c : p.B.CompareTo(q.B);
            });
        }

        /// <summary>Kruskal. Edges must be sorted. Returns tree edges; the rest go to <paramref name="unused"/>.</summary>
        public static List<IndexEdge> MinimumSpanningTree(int n, List<IndexEdge> sorted, List<IndexEdge> unused = null)
        {
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            Func<int, int> find = null;
            find = x => { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; };
            var tree = new List<IndexEdge>();
            foreach (var e in sorted)
            {
                int a = find(e.A), b = find(e.B);
                if (a == b) { if (unused != null) unused.Add(e); continue; }
                parent[a] = b;
                tree.Add(e);
            }
            return tree;
        }

        public static List<int>[] Adjacency(int n, IEnumerable<IndexEdge> edges)
        {
            var adj = new List<int>[n];
            for (int i = 0; i < n; i++) adj[i] = new List<int>();
            foreach (var e in edges) { adj[e.A].Add(e.B); adj[e.B].Add(e.A); }
            return adj;
        }

        /// <summary>Hop distances from a node (-1 = unreachable) with BFS parents.</summary>
        public static int[] Bfs(List<int>[] adj, int start, int[] parent = null)
        {
            var d = new int[adj.Length];
            for (int i = 0; i < d.Length; i++) { d[i] = -1; if (parent != null) parent[i] = -1; }
            var q = new Queue<int>();
            d[start] = 0; q.Enqueue(start);
            while (q.Count > 0)
            {
                int c = q.Dequeue();
                foreach (int o in adj[c]) if (d[o] < 0) { d[o] = d[c] + 1; if (parent != null) parent[o] = c; q.Enqueue(o); }
            }
            return d;
        }

        /// <summary>Nodes whose removal disconnects the graph (Tarjan). Used as a choke-point metric.</summary>
        public static HashSet<int> ArticulationPoints(List<int>[] adj)
        {
            int n = adj.Length, time = 0;
            var disc = new int[n]; var low = new int[n];
            var res = new HashSet<int>();
            Action<int, int> dfs = null;
            dfs = (u, p) =>
            {
                disc[u] = low[u] = ++time;
                int children = 0;
                foreach (int v in adj[u])
                {
                    if (v == p) continue;
                    if (disc[v] != 0) { low[u] = Math.Min(low[u], disc[v]); continue; }
                    children++;
                    dfs(v, u);
                    low[u] = Math.Min(low[u], low[v]);
                    if (p != -1 && low[v] >= disc[u]) res.Add(u);
                }
                if (p == -1 && children > 1) res.Add(u);
            };
            for (int i = 0; i < n; i++) if (disc[i] == 0) dfs(i, -1);
            return res;
        }
    }

    /// <summary>Binary space partitioning into leaves of at least minLeaf cells.</summary>
    public static class BspTree
    {
        public static List<RectI> Split(RectI area, int targetLeaves, int minLeaf, Rng rng)
        {
            var leaves = new List<RectI> { area };
            while (leaves.Count < targetLeaves)
            {
                // Always split the largest leaf that can still be split: keeps room sizes balanced.
                int best = -1;
                for (int i = 0; i < leaves.Count; i++)
                    if ((leaves[i].W >= 2 * minLeaf || leaves[i].H >= 2 * minLeaf) && (best < 0 || leaves[i].Area() > leaves[best].Area())) best = i;
                if (best < 0) break;
                RectI r = leaves[best];
                bool vertical = r.W >= 2 * minLeaf && (r.H < 2 * minLeaf || (r.W > r.H * 1.25) || (r.H <= r.W * 1.25 && rng.Chance(0.5)));
                int size = vertical ? r.W : r.H;
                int cut = Num.Clamp((int)Math.Round(size * rng.Range(0.38, 0.62)), minLeaf, size - minLeaf);
                leaves.RemoveAt(best);
                if (vertical) { leaves.Add(new RectI(r.X, r.Y, cut, r.H)); leaves.Add(new RectI(r.X + cut, r.Y, r.W - cut, r.H)); }
                else { leaves.Add(new RectI(r.X, r.Y, r.W, cut)); leaves.Add(new RectI(r.X, r.Y + cut, r.W, r.H - cut)); }
            }
            return leaves;
        }
    }

    public static class CellularAutomata
    {
        /// <summary>Classic cave smoothing. true = solid.</summary>
        public static bool[] Run(int w, int h, double fill, int steps, Rng rng, int birth = 5, int survive = 4)
        {
            var a = new bool[w * h];
            for (int i = 0; i < a.Length; i++)
            {
                int x = i % w, y = i / w;
                a[i] = x < 2 || y < 2 || x >= w - 2 || y >= h - 2 || rng.Chance(fill);
            }
            for (int s = 0; s < steps; s++)
            {
                var b = new bool[a.Length];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    if (x < 2 || y < 2 || x >= w - 2 || y >= h - 2) { b[y * w + x] = true; continue; }
                    int n = 0;
                    for (int d = 0; d < 8; d++) if (a[(y + Dirs.Y8[d]) * w + x + Dirs.X8[d]]) n++;
                    b[y * w + x] = a[y * w + x] ? n >= survive : n >= birth;
                }
                a = b;
            }
            return a;
        }

        /// <summary>4-connected components of cells where open is true. Label -1 = closed.</summary>
        public static int[] Label(bool[] open, int w, int h, List<int> sizes)
        {
            var lab = new int[open.Length];
            for (int i = 0; i < lab.Length; i++) lab[i] = -1;
            var stack = new Stack<int>();
            for (int i = 0; i < open.Length; i++)
            {
                if (!open[i] || lab[i] >= 0) continue;
                int id = sizes.Count, count = 0;
                lab[i] = id; stack.Push(i);
                while (stack.Count > 0)
                {
                    int c = stack.Pop(); count++;
                    int x = c % w, y = c / w;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + Dirs.X4[d], ny = y + Dirs.Y4[d];
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int k = ny * w + nx;
                        if (open[k] && lab[k] < 0) { lab[k] = id; stack.Push(k); }
                    }
                }
                sizes.Add(count);
            }
            return lab;
        }
    }
}
