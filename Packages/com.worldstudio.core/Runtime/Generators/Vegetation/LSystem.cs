using System;
using System.Collections.Generic;
using System.Text;

namespace WorldStudio.Core
{
    /// <summary>One successor of a stochastic L-system rule.</summary>
    public sealed class LRule
    {
        public char Symbol; public string To; public double Weight;
        public LRule(char symbol, string to, double weight = 1) { Symbol = symbol; To = to; Weight = weight; }
    }

    public struct LSegment { public Vec3 A, B; public double RadiusA, RadiusB; public int Depth; }

    /// <summary>
    /// Stochastic, bracketed L-system with a 3D turtle. F = draw forward, + - = yaw, &amp; ^ = pitch, / \ = roll, [ ] = branch, L = leaf cluster.
    /// Other letters only take part in rewriting.
    /// </summary>
    public sealed class LSystem
    {
        public string Axiom = "A"; public List<LRule> Rules = new List<LRule>(); public int Iterations = 5;
        public double Angle = 25, Length = 0.6, LengthDecay = 0.86, Radius = 0.18, RadiusDecay = 0.7, AngleJitter = 6;
        public int MaxSymbols = 200000;
        public readonly List<LSegment> Segments = new List<LSegment>(); public readonly List<Vec3> Leaves = new List<Vec3>();

        public static LSystem Tree(string kind)
        {
            var l = new LSystem();
            switch (kind)
            {
                case "oak": l.Rules.Add(new LRule('A', "F[&+AL]//[&-AL]////[&AL]", 3)); l.Rules.Add(new LRule('A', "F[&AL]///[&AL]", 1)); l.Iterations = 5; l.Angle = 32; break;
                case "pine": l.Rules.Add(new LRule('A', "F[&BL]///[&BL]///[&BL]/A")); l.Rules.Add(new LRule('B', "FFL")); l.Iterations = 8; l.Angle = 72; l.Length = 0.45; l.LengthDecay = 0.92; l.RadiusDecay = 0.45; break;
                case "dead": l.Rules.Add(new LRule('A', "F[&+A]//[^A]", 2)); l.Rules.Add(new LRule('A', "FF[&-A]", 1)); l.Iterations = 7; l.Angle = 38; l.AngleJitter = 14; break;
                default: throw new SpecException("Unknown tree kind '" + kind + "'. Options: oak, pine, dead");
            }
            return l;
        }

        public string Expand(Rng rng)
        {
            string s = Axiom;
            for (int i = 0; i < Iterations; i++)
            {
                var b = new StringBuilder(s.Length * 4);
                foreach (char c in s)
                {
                    var opt = Rules.FindAll(r => r.Symbol == c);
                    if (opt.Count == 0) b.Append(c);
                    else if (opt.Count == 1) b.Append(opt[0].To);
                    else b.Append(opt[rng.WeightedIndex(opt.ConvertAll(r => r.Weight))].To);
                    if (b.Length > MaxSymbols) throw new GenerationException("L-system grew past " + MaxSymbols + " symbols; lower the iterations.");
                }
                s = b.ToString();
            }
            return s;
        }

        private struct State { public Vec3 P, F, L, U; public double Len, Rad; public int Depth; }

        /// <summary>Expands the grammar and walks the turtle. Fills <see cref="Segments"/> and <see cref="Leaves"/>.</summary>
        public LSystem Grow(Rng rng)
        {
            string s = Expand(rng.Fork("expand")); var j = rng.Fork("turtle"); Segments.Clear(); Leaves.Clear();
            var t = new State { P = new Vec3(0, 0, 0), F = new Vec3(0, 1, 0), L = new Vec3(1, 0, 0), U = new Vec3(0, 0, 1), Len = Length, Rad = Radius }; var stack = new Stack<State>();
            foreach (char c in s)
            {
                double a = (Angle + (j.Next() * 2 - 1) * AngleJitter) * Math.PI / 180;
                switch (c)
                {
                    case 'F':
                        var b = t.P + t.F * t.Len; Segments.Add(new LSegment { A = t.P.Rounded(), B = b.Rounded(), RadiusA = Num.R(t.Rad), RadiusB = Num.R(t.Rad * 0.9), Depth = t.Depth }); t.P = b; t.Rad *= 0.9; break;
                    case '+': Turn(ref t.F, ref t.L, a); break;
                    case '-': Turn(ref t.F, ref t.L, -a); break;
                    case '&': Turn(ref t.F, ref t.U, a); break;
                    case '^': Turn(ref t.F, ref t.U, -a); break;
                    case '/': Turn(ref t.L, ref t.U, 1.0471975511965976 + a * 0.2); break;
                    case '\\': Turn(ref t.L, ref t.U, -1.0471975511965976 - a * 0.2); break;
                    case '[': stack.Push(t); t.Len *= LengthDecay; t.Rad *= RadiusDecay; t.Depth++; break;
                    case ']': if (stack.Count == 0) throw new GenerationException("L-system: ']' without '['."); t = stack.Pop(); break;
                    case 'L': Leaves.Add(t.P.Rounded()); break;
                }
            }
            return this;
        }

        /// <summary>Rotates two perpendicular axes in their plane; the values are quantised so that every runtime agrees.</summary>
        private static void Turn(ref Vec3 a, ref Vec3 b, double ang)
        {
            double c = Num.R(Math.Cos(ang), 9), s = Num.R(Math.Sin(ang), 9); Vec3 x = a * c + b * s, y = b * c - a * s; a = x; b = y;
        }

        /// <summary>Tapered prisms for wood and octahedra for leaves. Palette: Log and Leaves of the voxel palette.</summary>
        public MeshData Mesh(int sides = 6, double leafSize = 0.35)
        {
            var m = new MeshData.Builder(); int wood = VoxelPalette.Log, leaf = VoxelPalette.Leaves;
            foreach (var g in Segments)
            {
                var d = g.B - g.A; double len = Vec3.Distance(g.A, g.B); if (len < 1e-6) continue; d = d * (1 / len); var u = Cross(d, Math.Abs(d.Y) < 0.9 ? new Vec3(0, 1, 0) : new Vec3(1, 0, 0)); u = u * (1 / Vec3.Distance(u, new Vec3(0, 0, 0))); var v = Cross(d, u); int first = m.VP.Count;
                for (int i = 0; i < sides; i++) { double a = 2 * Math.PI * i / sides; var n = u * Math.Cos(a) + v * Math.Sin(a); var p = g.A + n * g.RadiusA; var q = g.B + n * g.RadiusB; m.Add(p.X, p.Y, p.Z, n.X, n.Y, n.Z, wood); m.Add(q.X, q.Y, q.Z, n.X, n.Y, n.Z, wood); }
                for (int i = 0; i < sides; i++) { int a = first + 2 * i, b = first + 2 * ((i + 1) % sides); m.Tri(a, b, a + 1, wood); m.Tri(b, b + 1, a + 1, wood); }
            }
            var o = new[] { new Vec3(1, 0, 0), new Vec3(0, 0, 1), new Vec3(-1, 0, 0), new Vec3(0, 0, -1) };
            foreach (var c in Leaves)
                for (int i = 0; i < 4; i++) for (int up = 1; up >= -1; up -= 2)
                    {
                        Vec3 a = o[i], b = o[(i + 1) % 4], t = new Vec3(0, up, 0); var n = (a + b + t) * 0.5773502691896258; int k = m.VP.Count; foreach (var p in up > 0 ? new[] { b, a, t } : new[] { a, b, t }) { var w = c + p * leafSize; m.Add(w.X, w.Y, w.Z, n.X, n.Y, n.Z, leaf); }
                        m.Tri(k, k + 1, k + 2, leaf);
                    }
            return m.Build();
        }

        private static Vec3 Cross(Vec3 a, Vec3 b) { return new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); }
    }

    /// <summary>Nearest-site regions with Lloyd relaxation: districts, biome patches, cracked ground.</summary>
    public static class VoronoiRegions
    {
        /// <summary>Site index per cell. relax rounds move each site to the centre of its region, which evens out the sizes.</summary>
        public static int[] Build(int w, int h, int count, Rng rng, out List<Vec3> sites, int relax = 2)
        {
            if (count < 1 || count > w * h) throw new SpecException("voronoi: count must be 1..cells"); sites = new List<Vec3>(); for (int i = 0; i < count; i++) sites.Add(new Vec3(rng.Range(0.0, w), 0, rng.Range(0.0, h)));
            var owner = new int[w * h];
            for (int round = 0; ; round++)
            {
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { double bd = double.MaxValue; int b = 0; for (int i = 0; i < sites.Count; i++) { double dx = sites[i].X - x - 0.5, dz = sites[i].Z - y - 0.5, d = dx * dx + dz * dz; if (d < bd) { bd = d; b = i; } } owner[y * w + x] = b; }
                if (round >= relax) return owner; var sx = new double[count]; var sz = new double[count]; var n = new int[count];
                for (int i = 0; i < owner.Length; i++) { sx[owner[i]] += i % w + 0.5; sz[owner[i]] += i / w + 0.5; n[owner[i]]++; } for (int i = 0; i < count; i++) if (n[i] > 0) sites[i] = new Vec3(sx[i] / n[i], 0, sz[i] / n[i]);
            }
        }
    }
}
