using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>
    /// Rounded shapes of the stylized look, engine independent. Flat faces keep their own normal and the narrow bevels blend between them, which
    /// reads as a soft, hand-carved edge at a fraction of the triangles of a real rounding. Triangles are clockwise seen from outside (Y up, left-handed).
    /// </summary>
    public sealed class SoftMesh
    {
        public readonly List<Vec3> V = new List<Vec3>();
        public readonly List<Vec3> N = new List<Vec3>();
        public readonly List<int> I = new List<int>();
        public const int BlockTriangles = 44;
        public int Triangles { get { return I.Count / 3; } }

        private static Vec3 Cross(Vec3 a, Vec3 b) { return new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); }
        private static double Dot(Vec3 a, Vec3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
        private static Vec3 Unit(Vec3 a) { double l = a.Length(); return l < 1e-12 ? new Vec3(0, 1, 0) : a * (1 / l); }

        private void Face(int a, int b, int c, Vec3 outward)
        {
            var n = Cross(V[b] - V[a], V[c] - V[a]); if (n.Length() < 1e-12) return;
            I.Add(a); if (Dot(n, outward) >= 0) { I.Add(b); I.Add(c); } else { I.Add(c); I.Add(b); }
        }

        /// <summary>Block with bevelled edges around the origin.</summary>
        /// <param name="taper">The top is this share narrower than the foot (negative = wider).</param>
        /// <param name="wobble">Moves each corner by up to this many metres, so that no two stones are alike. Needs <paramref name="rng"/>.</param>
        public static SoftMesh Block(Vec3 size, double bevel, double taper = 0, double wobble = 0, Rng rng = null)
        {
            var m = new SoftMesh(); double b = Math.Max(1e-4, Math.Min(bevel, Math.Min(size.X, Math.Min(size.Y, size.Z)) * 0.45));
            var id = new int[8, 3]; var off = new Vec3[8];
            for (int k = 0; k < 8; k++) off[k] = rng == null || wobble <= 0 ? new Vec3() : new Vec3(rng.Range(-wobble, wobble), rng.Range(-wobble, wobble), rng.Range(-wobble, wobble));
            for (int k = 0; k < 8; k++)
            {
                double sx = (k & 1) == 0 ? -1 : 1, sy = (k & 2) == 0 ? -1 : 1, sz = (k & 4) == 0 ? -1 : 1, t = sy > 0 ? 1 - taper : 1;
                double hx = size.X / 2 * t, hy = size.Y / 2, hz = size.Z / 2 * t, c = Math.Min(b, Math.Min(hx, hz) * 0.9);
                for (int axis = 0; axis < 3; axis++) // one vertex per touching face
                {
                    id[k, axis] = m.V.Count;
                    m.V.Add(new Vec3(sx * (hx - (axis == 0 ? 0 : c)), sy * (hy - (axis == 1 ? 0 : c)), sz * (hz - (axis == 2 ? 0 : c))) + off[k]);
                    m.N.Add(axis == 0 ? Unit(new Vec3(sx, taper * size.X / size.Y / 2, 0)) : axis == 1 ? new Vec3(0, sy, 0) : Unit(new Vec3(0, taper * size.Z / size.Y / 2, sz)));
                }
            }
            for (int axis = 0; axis < 3; axis++)
            {
                int bit = 1 << axis, u = 1 << ((axis + 1) % 3), v = 1 << ((axis + 2) % 3);
                for (int s = 0; s < 2; s++)
                {
                    int o = s * bit; var n = Axis(axis, s == 0 ? -1 : 1); int a = id[o, axis], e = id[o | u, axis], f = id[o | u | v, axis], g = id[o | v, axis];
                    m.Face(a, e, f, n); m.Face(a, f, g, n);
                }
                // the four edges parallel to this axis
                int ax1 = (axis + 1) % 3, ax2 = (axis + 2) % 3;
                for (int s = 0; s < 4; s++)
                {
                    int o = ((s & 1) == 0 ? 0 : u) | ((s & 2) == 0 ? 0 : v); var n = Axis(ax1, (s & 1) == 0 ? -1 : 1) + Axis(ax2, (s & 2) == 0 ? -1 : 1);
                    int a = id[o, ax1], c = id[o, ax2], d = id[o | bit, ax1], e = id[o | bit, ax2]; m.Face(a, c, e, n); m.Face(a, e, d, n);
                }
            }
            for (int k = 0; k < 8; k++) m.Face(id[k, 0], id[k, 1], id[k, 2], new Vec3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
            return m;
        }
        private static Vec3 Axis(int a, double s) { return a == 0 ? new Vec3(s, 0, 0) : a == 1 ? new Vec3(0, s, 0) : new Vec3(0, 0, s); }

        /// <summary>Round body standing on the origin: foot and top radius, a belly in between and rounded rims.</summary>
        /// <param name="belly">Extra radius at mid height as a share of the mean radius.</param>
        public static SoftMesh Turned(double foot, double top, double height, int sides, double belly = 0, double bevel = -1)
        {
            double r0 = Math.Max(0, foot), r1 = Math.Max(0, top), mean = (r0 + r1) / 2, b = bevel >= 0 ? bevel : Math.Min(height * 0.2, Math.Max(r0, r1) * 0.18); var ring = new List<double[]>(); // radius, height
            double b0 = Math.Min(b, r0 * 0.6), b1 = Math.Min(b, r1 * 0.6);
            if (r0 > 1e-6) { ring.Add(new[] { 0.0, 0.0 }); ring.Add(new[] { r0 - b0, 0.0 }); ring.Add(new[] { r0, b0 }); } else ring.Add(new[] { 0.0, 0.0 });
            foreach (double t in belly == 0 ? new[] { 0.5 } : new[] { 0.3, 0.5, 0.7 }) ring.Add(new[] { r0 + (r1 - r0) * t + belly * mean * Math.Sin(Math.PI * t), height * t });
            if (r1 > 1e-6) { ring.Add(new[] { r1, height - b1 }); ring.Add(new[] { r1 - b1, height }); ring.Add(new[] { 0.0, height }); } else ring.Add(new[] { 0.0, height });
            return Lathe(ring, sides);
        }

        /// <summary>Ellipsoid around the origin with shared, smooth normals.</summary>
        public static SoftMesh Ball(Vec3 radius, int sides, int rings)
        {
            var ring = new List<double[]>(); for (int j = 0; j <= rings; j++) { double p = Math.PI * j / rings; ring.Add(new[] { j == 0 || j == rings ? 0 : Math.Sin(p), -Math.Cos(p) }); }
            var m = Lathe(ring, sides);
            for (int i = 0; i < m.V.Count; i++) { var n = m.V[i]; m.V[i] = new Vec3(n.X * radius.X, n.Y * radius.Y, n.Z * radius.Z); m.N[i] = Unit(new Vec3(n.X / Math.Max(1e-6, radius.X), n.Y / Math.Max(1e-6, radius.Y), n.Z / Math.Max(1e-6, radius.Z))); }
            return m;
        }

        private static SoftMesh Lathe(List<double[]> ring, int sides)
        {
            var m = new SoftMesh(); int n = ring.Count;
            for (int j = 0; j < n; j++)
            {
                // the profile runs upwards on the outside, so its outward normal is (dy, -dr)
                double nr = 0, ny = 0; if (j > 0) Add(ring[j - 1], ring[j], ref nr, ref ny); if (j < n - 1) Add(ring[j], ring[j + 1], ref nr, ref ny);
                if (ring[j][0] < 1e-9) { nr = 0; ny = j == 0 ? -1 : 1; } var u = Unit(new Vec3(nr, ny, 0));
                for (int i = 0; i < sides; i++) { double a = 2 * Math.PI * i / sides, c = Math.Cos(a), s = Math.Sin(a); m.V.Add(new Vec3(ring[j][0] * c, ring[j][1], ring[j][0] * s)); m.N.Add(new Vec3(u.X * c, u.Y, u.X * s)); }
            }
            for (int j = 0; j + 1 < n; j++) for (int i = 0; i < sides; i++)
            {
                int k = (i + 1) % sides, a = j * sides + i, b = j * sides + k, c = (j + 1) * sides + k, d = (j + 1) * sides + i; var o = m.N[a] + m.N[b] + m.N[c] + m.N[d];
                if (ring[j][0] > 1e-9) m.Face(a, b, c, o); if (ring[j + 1][0] > 1e-9) m.Face(a, c, d, o); else if (ring[j][0] <= 1e-9) continue;
            }
            return m;
        }
        private static void Add(double[] a, double[] b, ref double nr, ref double ny) { double dr = b[0] - a[0], dy = b[1] - a[1], l = Math.Sqrt(dr * dr + dy * dy); if (l < 1e-12) return; nr += dy / l; ny -= dr / l; }
    }
}
