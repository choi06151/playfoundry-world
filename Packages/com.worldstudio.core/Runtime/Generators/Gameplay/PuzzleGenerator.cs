using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    public sealed class PuzzleAnalysis
    {
        public bool Solvable; public List<string> Solution = new List<string>();
        public int ReachableStates; public int DeadStates;
        /// <summary>A reachable state from which the goal cannot be reached any more.</summary>
        public int DeadExample = -1;
    }

    /// <summary>Exhaustive search of a boolean puzzle: shortest solution forward, softlocks by backward reachability.</summary>
    public static class PuzzleSolver
    {
        public const int MaxVariables = 16;
        public static bool Allowed(PuzzleAction a, int s) { return (s & a.RequireMask) == a.RequireValue; }
        public static int Next(PuzzleAction a, int s) { return ((s | a.SetMask) & ~a.ClearMask) ^ a.ToggleMask; }
        public static bool Goal(PuzzleDef p, int s) { return (s & p.GoalMask) == p.GoalValue; }

        public static PuzzleAnalysis Analyse(PuzzleDef p)
        {
            var r = new PuzzleAnalysis();
            if (p.Variables.Count > MaxVariables) throw new SpecException("Puzzle " + p.Id + " has too many variables for exhaustive search.");
            var from = new Dictionary<int, KeyValuePair<int, string>>(); var order = new List<int>(); var rev = new Dictionary<int, List<int>>();
            var q = new Queue<int>(); q.Enqueue(p.Initial); from[p.Initial] = new KeyValuePair<int, string>(-1, null);
            int goal = -1;
            while (q.Count > 0)
            {
                int s = q.Dequeue(); order.Add(s);
                if (Goal(p, s)) { if (goal < 0) goal = s; continue; } // solved: the puzzle stops accepting input
                foreach (var a in p.Actions)
                {
                    if (!Allowed(a, s)) continue; int n = Next(a, s);
                    List<int> l; if (!rev.TryGetValue(n, out l)) rev[n] = l = new List<int>(); l.Add(s);
                    if (!from.ContainsKey(n)) { from[n] = new KeyValuePair<int, string>(s, a.Id); q.Enqueue(n); }
                }
            }
            r.ReachableStates = order.Count;
            if (goal >= 0) { r.Solvable = true; for (int s = goal; from[s].Value != null; s = from[s].Key) r.Solution.Insert(0, from[s].Value); }
            var ok = new HashSet<int>(); var b = new Queue<int>();
            foreach (int s in order) if (Goal(p, s) && ok.Add(s)) b.Enqueue(s);
            while (b.Count > 0) { List<int> l; if (rev.TryGetValue(b.Dequeue(), out l)) foreach (int s in l) if (ok.Add(s)) b.Enqueue(s); }
            foreach (int s in order) if (!ok.Contains(s)) { r.DeadStates++; if (r.DeadExample < 0) r.DeadExample = s; }
            return r;
        }
    }

    public static class PuzzleGenerator
    {
        public static readonly string[] Types = { "lever_toggle", "sequence", "key_chain" };

        /// <summary>Generates until the solver confirms: solvable, no softlock, solution length in the wanted band.</summary>
        public static PuzzleDef Generate(string id, string room, string type, double difficulty, Rng rng)
        {
            int want = 2 + (int)Math.Round(difficulty * 3);
            PuzzleDef best = null; int bestErr = int.MaxValue;
            for (int t = 0; t < 60; t++)
            {
                var p = Make(id, room, type, difficulty, rng.Fork("try", t));
                var a = PuzzleSolver.Analyse(p);
                if (!a.Solvable || a.DeadStates > 0 || a.Solution.Count == 0) continue;
                p.Solution = a.Solution; int err = Math.Abs(a.Solution.Count - want);
                if (err < bestErr) { best = p; bestErr = err; }
                if (err == 0) break;
            }
            if (best == null) throw new GenerationException("No solvable " + type + " puzzle found for " + room + ".");
            return best;
        }

        private static PuzzleDef Make(string id, string room, string type, double difficulty, Rng rng)
        {
            int n = 3 + (int)Math.Round(difficulty * 2); var p = new PuzzleDef { Id = id, Type = type, Room = room, GoalMask = (1 << n) - 1, GoalValue = (1 << n) - 1 };
            for (int i = 0; i < n; i++) p.Variables.Add((type == "lever_toggle" ? "brazier_" : type == "sequence" ? "rune_" : "seal_") + i);
            for (int i = 0; i < n; i++)
            {
                var a = new PuzzleAction { Id = "act_" + i };
                if (type == "lever_toggle")
                {
                    a.ToggleMask = 1 << i;
                    for (int k = 0; k < n; k++) if (k != i && rng.Chance(0.35)) a.ToggleMask |= 1 << k;
                }
                else if (type == "sequence")
                {
                    // step i needs steps 0..i-1; a wrong plate resets, expressed as a second action on the same plate
                    a.RequireMask = (1 << n) - 1; a.RequireValue = (1 << i) - 1; a.SetMask = 1 << i;
                    p.Actions.Add(new PuzzleAction { Id = "act_" + i + "_wrong", RequireMask = 1 << i, RequireValue = 0, ClearMask = (1 << n) - 1 });
                }
                else { int req = 0; for (int k = 0; k < i; k++) if (rng.Chance(0.6)) req |= 1 << k; a.RequireMask = a.RequireValue = req; a.SetMask = 1 << i; }
                p.Actions.Add(a);
            }
            if (type == "lever_toggle")
            {
                int s = p.GoalValue; foreach (var a in p.Actions) if (rng.Chance(0.6)) s = PuzzleSolver.Next(a, s);
                p.Initial = s;
            }
            return p;
        }
    }
}
