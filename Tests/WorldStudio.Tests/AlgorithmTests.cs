using System;
using System.Collections.Generic;
using System.Linq;
using WorldStudio.Core;
using Xunit;

namespace WorldStudio.Tests
{
    public class AlgorithmTests
    {
        [Fact] public void RngIsStableAndForksAreIndependent()
        {
            var a = new Rng(1); var b = new Rng(1); for (int i = 0; i < 1000; i++) Assert.Equal(a.Range(0, 1000000), b.Range(0, 1000000));
            var root = new Rng(7); double first = root.Fork("x").Range(0.0, 1.0); root.Fork("y"); Assert.Equal(first, root.Fork("x").Range(0.0, 1.0)); Assert.NotEqual(first, root.Fork("y").Range(0.0, 1.0));
            Assert.Equal(5, Hash.CandidateSeed(5, 0)); Assert.Equal(200, Enumerable.Range(0, 200).Select(i => Hash.CandidateSeed(5, i)).Distinct().Count());
        }

        [Fact] public void DelaunayHasEmptyCircumcirclesAndMstMatchesBruteForce()
        {
            for (int seed = 0; seed < 30; seed++)
            {
                var r = new Rng(seed); int n = 12; var x = Enumerable.Range(0, n).Select(_ => r.Range(0.0, 100.0)).ToList(); var y = Enumerable.Range(0, n).Select(_ => r.Range(0.0, 100.0)).ToList(); var e = GraphAlgorithms.Delaunay(x, y);
                Func<int, int, double> d = (i, j) => Math.Sqrt((x[i] - x[j]) * (x[i] - x[j]) + (y[i] - y[j]) * (y[i] - y[j]));
                // Gabriel edges (nothing inside the diametral circle) are always Delaunay
                for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) { double cx = (x[i] + x[j]) / 2, cy = (y[i] + y[j]) / 2, rr = d(i, j) / 2; bool empty = Enumerable.Range(0, n).All(k => k == i || k == j || Math.Sqrt((x[k] - cx) * (x[k] - cx) + (y[k] - cy) * (y[k] - cy)) > rr + 1e-9); if (empty) Assert.Contains(e, k => k.A == i && k.B == j); }
                Assert.True(e.Count <= 3 * n - 6); GraphAlgorithms.Sort(e); double mst = GraphAlgorithms.MinimumSpanningTree(n, e).Sum(k => k.Length);
                // Prim on the complete graph
                var inT = new bool[n]; inT[0] = true; double prim = 0; for (int s = 1; s < n; s++) { double b = 1e9; int bi = -1; for (int i = 0; i < n; i++) if (inT[i]) for (int j = 0; j < n; j++) if (!inT[j] && d(i, j) < b) { b = d(i, j); bi = j; } inT[bi] = true; prim += b; }
                Assert.Equal(prim, mst, 6);
            }
        }

        [Fact] public void ArticulationPointsMatchRemoval()
        {
            for (int seed = 0; seed < 60; seed++)
            {
                var r = new Rng(seed); int n = 9; var edges = new List<IndexEdge>(); for (int i = 1; i < n; i++) edges.Add(new IndexEdge(i, r.Range(0, i), 1)); for (int k = 0; k < 4; k++) { int a = r.Range(0, n), b = r.Range(0, n); if (a != b) edges.Add(new IndexEdge(a, b, 1)); }
                var adj = GraphAlgorithms.Adjacency(n, edges); var got = GraphAlgorithms.ArticulationPoints(adj); var want = new HashSet<int>();
                for (int cut = 0; cut < n; cut++) { int s = cut == 0 ? 1 : 0; var seen = new HashSet<int> { s }; var q = new Queue<int>(seen); while (q.Count > 0) foreach (int t in adj[q.Dequeue()]) if (t != cut && seen.Add(t)) q.Enqueue(t); if (seen.Count < n - 1) want.Add(cut); }
                Assert.Equal(want.OrderBy(i => i), got.OrderBy(i => i));
            }
        }

        [Fact] public void BspLeavesDoNotOverlapAndCoverTheArea()
        {
            for (int s = 0; s < 40; s++) { var area = new RectI(0, 0, 64, 48); var l = BspTree.Split(area, 10, 8, new Rng(s)); var hit = new int[64 * 48]; foreach (var r in l) for (int y = r.Y; y < r.Y + r.H; y++) for (int x = r.X; x < r.X + r.W; x++) hit[y * 64 + x]++; Assert.All(hit, h => Assert.Equal(1, h)); Assert.All(l, r => Assert.True(r.W >= 8 && r.H >= 8)); }
        }

        [Fact] public void PuzzlesAreSolvableWithoutDeadEnds()
        {
            foreach (var t in PuzzleGenerator.Types) for (int s = 0; s < 40; s++)
            {
                var p = PuzzleGenerator.Generate("p", "r", t, s / 40.0, new Rng(s)); int state = p.Initial; Assert.False(PuzzleSolver.Goal(p, state));
                foreach (var id in p.Solution) { var a = p.Actions.Single(k => k.Id == id); Assert.True(PuzzleSolver.Allowed(a, state)); state = PuzzleSolver.Next(a, state); } Assert.True(PuzzleSolver.Goal(p, state));
                // own search: from every reachable state the goal can still be reached
                var reach = new HashSet<int> { p.Initial }; var q = new Queue<int>(reach); while (q.Count > 0) { int c = q.Dequeue(); foreach (var a in p.Actions) if (PuzzleSolver.Allowed(a, c) && reach.Add(PuzzleSolver.Next(a, c))) q.Enqueue(PuzzleSolver.Next(a, c)); }
                foreach (int from in reach) { var seen = new HashSet<int> { from }; q = new Queue<int>(seen); bool ok = PuzzleSolver.Goal(p, from); while (q.Count > 0 && !ok) { int c = q.Dequeue(); foreach (var a in p.Actions) if (PuzzleSolver.Allowed(a, c)) { int nx = PuzzleSolver.Next(a, c); if (seen.Add(nx)) { ok |= PuzzleSolver.Goal(p, nx); q.Enqueue(nx); } } } Assert.True(ok, t + " seed " + s + " state " + from); }
            }
        }

        [Fact] public void DeadEndPuzzleIsDetected()
        {
            var p = new PuzzleDef { Variables = { "a", "b" }, GoalMask = 3, GoalValue = 3, Actions = { new PuzzleAction { Id = "a", SetMask = 1 }, new PuzzleAction { Id = "b", RequireMask = 1, RequireValue = 0, SetMask = 2 } } };
            var r = PuzzleSolver.Analyse(p); Assert.True(r.Solvable); Assert.True(r.DeadStates > 0);
        }

        [Fact] public void SimulatedJumpsAgreeWithTheFormula()
        {
            foreach (var p in new[] { new PlayerProfile(), new PlayerProfile { DoubleJump = true, DashDistance = 4 }, new PlayerProfile { MovementSpeed = 9, Gravity = 35 } })
            {
                var ab = new AbilityModel(p); Func<double, string, double> rate = (gap, t) => JumpSimulator.SuccessRate(p, new Platform { Top = new Vec3(0, 0, 0), Size = new Vec3(6, 1, 6) }, new Platform { Top = new Vec3(6 + gap, 0, 0), Size = new Vec3(6, 1, 6) }, t);
                Assert.True(rate(ab.SafeGap(0, false, false), "jump") > 0.99, "safe jump missed"); Assert.Equal(0, rate(ab.MaxGap(0, false, false) + 0.8, "jump")); if (p.DoubleJump) { Assert.True(rate(ab.SafeGap(0, true, false), "double_jump") > 0.7); Assert.Equal(0, rate(ab.AbsoluteGap(0) + 1, "double_dash_jump")); }
            }
        }
    }
}
