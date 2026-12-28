using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    public sealed class ProgressionResult
    {
        public bool GoalReachable;
        /// <summary>null when the state budget ran out (unknown, not a pass).</summary>
        public bool? SoftlockFree;
        public int States; public int Items;
        public Vec3? SoftlockAt; public string SoftlockItems;
        /// <summary>Order in which items become available ("spheres").</summary>
        public List<List<string>> Spheres = new List<List<string>>();
        public bool[] ReachableWithAll;
    }

    /// <summary>
    /// Proof by exhaustive search over (position, items held). A map is softlock-free when every state reachable from the start can still
    /// reach the goal; "completable" alone does not imply that when there are drops, one-way jumps or consumables.
    /// </summary>
    public static class Progression
    {
        public const int StateBudget = 6000000;

        public static Dictionary<string, List<int>> ItemNodes(MapData map, INavGraph nav)
        {
            var d = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
            foreach (var p in map.Placements)
                if (p.Kind == Kinds.Key && p.Ref != null) { int n = nav.Nearest(p.Position); if (n >= 0) d[p.Ref] = new List<int> { n }; }
            foreach (var z in map.Puzzles)
            {
                if (z.Solution.Count == 0) continue;
                // solved once the player stands at the last action of the shortest solution (levers are checked to be mutually reachable)
                var a = z.Actions.Find(k => k.Id == z.Solution[z.Solution.Count - 1]); var p = a == null ? null : map.Placements.Find(k => k.Id == a.Placement);
                if (p != null) { int n = nav.Nearest(p.Position); if (n >= 0) d[z.Id] = new List<int> { n }; }
            }
            return new Dictionary<string, List<int>>(d);
        }

        public static ProgressionResult Analyse(MapData map, INavGraph nav)
        {
            var r = new ProgressionResult(); int start = nav.Nearest(map.Spawn), goal = nav.Nearest(map.Goal);
            r.ReachableWithAll = new bool[nav.Count];
            if (start < 0 || goal < 0) return r;
            var items = ItemNodes(map, nav); var names = items.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList(); r.Items = names.Count;
            var held = new HashSet<string>();
            while (true)
            {
                r.ReachableWithAll = Pathfinder.Flood(nav, new[] { start }, held);
                var got = names.Where(n => !held.Contains(n) && items[n].Any(i => r.ReachableWithAll[i])).ToList();
                if (got.Count == 0) break;
                r.Spheres.Add(got); foreach (var g in got) held.Add(g);
            }
            r.GoalReachable = r.ReachableWithAll[goal];

            // exact state search
            int bits = names.Count; if (bits > 12) return r;
            int count = nav.Count; var pickup = new int[count];
            for (int b = 0; b < bits; b++) foreach (int n in items[names[b]]) pickup[n] |= 1 << b;
            var gateBit = new Dictionary<string, int>(); for (int b = 0; b < bits; b++) gateBit[names[b]] = 1 << b;
            // links once per node
            var links = new NavLink[count][]; var buf = new List<NavLink>();
            var id = new Dictionary<long, int>(); var states = new List<long>(); var preds = new List<int>(); var predHead = new List<int>(); var predNext = new List<int>();
            Func<int, int, int> add = (node, mask) => { long k = (long)mask * count + node; int s; if (!id.TryGetValue(k, out s)) { s = states.Count; id[k] = s; states.Add(k); predHead.Add(-1); } return s; };
            add(start, pickup[start]);
            for (int s = 0; s < states.Count; s++)
            {
                if (states.Count > StateBudget) return r;
                int node = (int)(states[s] % count), mask = (int)(states[s] / count);
                if (links[node] == null) { nav.Links(node, buf); links[node] = buf.ToArray(); }
                foreach (var l in links[node])
                {
                    if (l.Requires != null) { int gb; if (!gateBit.TryGetValue(l.Requires, out gb) || (mask & gb) == 0) continue; }
                    int t = add(l.To, mask | pickup[l.To]);
                    preds.Add(s); predNext.Add(predHead[t]); predHead[t] = preds.Count - 1;
                }
            }
            r.States = states.Count;
            var ok = new bool[states.Count]; var q = new Queue<int>();
            for (int s = 0; s < states.Count; s++) if (states[s] % count == goal) { ok[s] = true; q.Enqueue(s); }
            while (q.Count > 0) for (int e = predHead[q.Dequeue()]; e >= 0; e = predNext[e]) if (!ok[preds[e]]) { ok[preds[e]] = true; q.Enqueue(preds[e]); }
            r.SoftlockFree = true;
            for (int s = 0; s < ok.Length; s++) if (!ok[s])
            {
                r.SoftlockFree = false; r.SoftlockAt = nav.Position((int)(states[s] % count)); int m = (int)(states[s] / count);
                r.SoftlockItems = string.Join(",", names.Where((n, b) => (m & (1 << b)) != 0)); break;
            }
            return r;
        }
    }

    /// <summary>Simulates one platform-to-platform move with the fixed-step controller.</summary>
    public static class JumpSimulator
    {
        /// <param name="late">Seconds the player is early (&lt;0) or late (&gt;0) with the follow-up inputs (second jump, dash).</param>
        /// <param name="edge">Metres before the edge at which the jump is pressed.</param>
        public static bool Try(PlayerProfile p, Platform a, Platform b, string technique, double edge = 0.15, double late = 0)
        {
            bool dbl = technique != null && technique.StartsWith("double"), dash = technique != null && technique.Contains("dash");
            // the player aims at the nearest spot of b that is comfortably inside its edge
            Vec3 pa, pb; Closest(a, b, out pa, out pb); double inX = Math.Min(0.7, b.Size.X / 2), inZ = Math.Min(0.7, b.Size.Z / 2);
            var aim = new Vec3(Num.Clamp(pa.X, b.Top.X - b.Size.X / 2 + inX, b.Top.X + b.Size.X / 2 - inX), b.Top.Y, Num.Clamp(pa.Z, b.Top.Z - b.Size.Z / 2 + inZ, b.Top.Z + b.Size.Z / 2 - inZ));
            double dx = aim.X - pa.X, dz = aim.Z - pa.Z, gap = Math.Max(1e-6, Math.Sqrt(dx * dx + dz * dz)), ux = dx / gap, uz = dz / gap;
            // run-up from inside platform a
            double run = Math.Min(2.0, RunUp(a, pa, ux, uz));
            var s = new MovementSim(p, new Vec3(pa.X - ux * run, a.Top.Y, pa.Z - uz * run)); var wish = new Vec3(ux, 0, uz);
            Func<double, double, double, double> ground = (x, z, y) => { double g = double.NaN; foreach (var k in new[] { a, b }) if (Math.Abs(x - k.Top.X) <= k.Size.X / 2 && Math.Abs(z - k.Top.Z) <= k.Size.Z / 2 && k.Top.Y <= y + 0.05 && (double.IsNaN(g) || k.Top.Y > g)) g = k.Top.Y; return g; };
            bool jumped = false, second = false, dashed = false; double t2 = 0;
            for (int i = 0; i < 400; i++)
            {
                double along = (s.Pos.X - pa.X) * ux + (s.Pos.Z - pa.Z) * uz; bool j = false, d = false;
                if (!jumped && along >= -Math.Max(edge, p.MovementSpeed * s.Dt)) /* the last frame on the ground */ { j = true; jumped = true; }
                else if (jumped && dbl && !second && s.Vel.Y <= 0) { t2 += s.Dt; if (t2 >= Math.Max(0, late)) { j = true; second = true; } }
                else if (jumped && dash && !dashed && (!dbl || second) && s.Vel.Y <= 0 && s.DashLeft <= 0) { t2 += s.Dt; if (t2 >= Math.Max(0, late)) { d = true; dashed = true; } }
                // steer to the aim point and brake in time to stop there
                double rx = aim.X - s.Pos.X, rz = aim.Z - s.Pos.Z, rest = Math.Sqrt(rx * rx + rz * rz), dec = Math.Max(1, p.Acceleration * p.AirControl), v = Math.Min(p.MovementSpeed, Math.Sqrt(2 * dec * rest)); if (rest < 0.05) v = 0;
                var steer = jumped && rest > 1e-6 ? new Vec3(rx / rest * v / p.MovementSpeed, 0, rz / rest * v / p.MovementSpeed) : wish;
                // a dash that would carry past the far side is not pressed
                if (d) { double far = Exit(b, s.Pos, rx / Math.Max(1e-6, rest), rz / Math.Max(1e-6, rest)); if (far < p.DashDistance + 0.1) { d = false; dashed = false; } else steer = new Vec3(rx / rest, 0, rz / rest); }
                s.Step(steer, j, d, ground);
                if (jumped && s.Grounded) { bool onB = Math.Abs(s.Pos.X - b.Top.X) <= b.Size.X / 2 + 1e-6 && Math.Abs(s.Pos.Z - b.Top.Z) <= b.Size.Z / 2 + 1e-6 && Math.Abs(s.Pos.Y - b.Top.Y) < 0.01; if (onB) return true; if (i > 200) return false; }
                if (s.Pos.Y < Math.Min(a.Top.Y, b.Top.Y) - 3) return false;
            }
            return false;
        }

        /// <summary>Distance from q along (ux, uz) to the far side of the platform.</summary>
        private static double Exit(Platform b, Vec3 q, double ux, double uz)
        {
            double t = 1e9; if (Math.Abs(ux) > 1e-6) t = Math.Min(t, (b.Top.X + Math.Sign(ux) * b.Size.X / 2 - q.X) / ux); if (Math.Abs(uz) > 1e-6) t = Math.Min(t, (b.Top.Z + Math.Sign(uz) * b.Size.Z / 2 - q.Z) / uz); return t;
        }

        private static double RunUp(Platform a, Vec3 e, double ux, double uz)
        {
            double t = 1e9; if (Math.Abs(ux) > 1e-6) t = Math.Min(t, (e.X - (a.Top.X - Math.Sign(ux) * a.Size.X / 2)) / ux); if (Math.Abs(uz) > 1e-6) t = Math.Min(t, (e.Z - (a.Top.Z - Math.Sign(uz) * a.Size.Z / 2)) / uz);
            return Math.Max(0.1, t);
        }
        private static void Closest(Platform a, Platform b, out Vec3 pa, out Vec3 pb)
        {
            double ax, bx, az, bz; Axis(a.Top.X, a.Size.X, b.Top.X, b.Size.X, out ax, out bx); Axis(a.Top.Z, a.Size.Z, b.Top.Z, b.Size.Z, out az, out bz); pa = new Vec3(ax, a.Top.Y, az); pb = new Vec3(bx, b.Top.Y, bz);
        }
        private static void Axis(double a, double sa, double b, double sb, out double pa, out double pb)
        {
            double a0 = a - sa / 2, a1 = a + sa / 2, b0 = b - sb / 2, b1 = b + sb / 2;
            if (a1 < b0) { pa = a1; pb = b0; } else if (b1 < a0) { pa = a0; pb = b1; } else { double m = (Math.Max(a0, b0) + Math.Min(a1, b1)) / 2; pa = pb = m; }
        }

        /// <summary>Share of input variations (take-off point, timing) that land.</summary>
        public static double SuccessRate(PlayerProfile p, Platform a, Platform b, string technique)
        {
            int ok = 0, n = 0;
            foreach (double e in new[] { 0.02, 0.10, 0.20 }) foreach (double l in new[] { 0.0, 0.04, 0.08 }) { n++; if (Try(p, a, b, technique, e, l)) ok++; }
            return ok / (double)n;
        }
    }
}
