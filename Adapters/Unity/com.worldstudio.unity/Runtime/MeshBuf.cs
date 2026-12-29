using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    /// <summary>
    /// Growable mesh with box / prism / sphere primitives. Every face is flat shaded and wound clockwise seen from outside.
    /// With <see cref="Soft"/> the same calls give the rounded shapes of the stylized look.
    /// </summary>
    public sealed class MeshBuf
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Vector2> UV = new List<Vector2>();
        public readonly List<Vector4> T = new List<Vector4>();
        public readonly List<int> I = new List<int>();
        /// <summary>Applied to every primitive that is added.</summary>
        public Matrix4x4 M = Matrix4x4.identity;
        /// <summary>UV used by palette primitives (a texel centre of the palette texture).</summary>
        public Vector2 PaletteUV;
        /// <summary>Bevelled boxes, smooth round bodies and the data the stylized shader needs (TEXCOORD2).</summary>
        public bool Soft;
        /// <summary>0..1: how much soft boxes taper and round bodies bulge.</summary>
        public float Exaggeration = 0.6f;
        /// <summary>Per vertex: brightness of the stone and height inside its shape. Filled by soft shapes; -1 = from the bounds of the whole mesh.</summary>
        private readonly List<Vector2> _tone = new List<Vector2>();

        public int Triangles { get { return I.Count / 3; } }

        /// <summary>Copies a rounded shape of the core.</summary>
        /// <param name="ownHeight">The darker foot belongs to this shape rather than to the whole mesh.</param>
        public void Add(SoftMesh s, Vector3 at, float yaw, float brightness = 1, bool ownHeight = false, bool noGradient = false)
        {
            Matrix4x4 m = M * Matrix4x4.TRS(at, Quaternion.Euler(0, yaw, 0), Vector3.one);
            bool mirrored = m.determinant < 0; Pad(); int first = V.Count; float lo = float.MaxValue, hi = float.MinValue;
            foreach (var v in s.V) { lo = Mathf.Min(lo, (float)v.Y); hi = Mathf.Max(hi, (float)v.Y); }
            for (int i = 0; i < s.V.Count; i++)
            {
                V.Add(m.MultiplyPoint3x4(s.V[i].V())); N.Add(m.MultiplyVector(s.N[i].V()).normalized); UV.Add(PaletteUV); T.Add(new Vector4(1, 0, 0, 1));
                _tone.Add(new Vector2(brightness, noGradient ? 1 : ownHeight ? ((float)s.V[i].Y - lo) / Mathf.Max(1e-5f, hi - lo) : -1));
            }
            for (int i = 0; i < s.I.Count; i += 3) { I.Add(first + s.I[i]); I.Add(first + s.I[i + (mirrored ? 2 : 1)]); I.Add(first + s.I[i + (mirrored ? 1 : 2)]); }
        }
        private void Pad() { while (_tone.Count < V.Count) _tone.Add(new Vector2(1, -1)); }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            a = M.MultiplyPoint3x4(a); b = M.MultiplyPoint3x4(b); c = M.MultiplyPoint3x4(c);
            outward = M.MultiplyVector(outward);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(n, outward) < 0) { var t = b; b = c; c = t; n = -n; }
            n.Normalize();
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c);
            for (int k = 0; k < 3; k++) { N.Add(n); UV.Add(PaletteUV); T.Add(new Vector4(1, 0, 0, 1)); I.Add(i + k); }
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
        {
            a = M.MultiplyPoint3x4(a); b = M.MultiplyPoint3x4(b); c = M.MultiplyPoint3x4(c); d = M.MultiplyPoint3x4(d);
            RawQuad(a, b, c, d, M.MultiplyVector(outward), PaletteUV, PaletteUV, PaletteUV, PaletteUV, new Vector4(1, 0, 0, 1));
        }

        private void RawQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector4 tangent)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-14f) n = Vector3.Cross(c - a, d - a);
            if (n.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(n, outward) < 0) { var t = b; b = d; d = t; var u = ub; ub = ud; ud = u; n = -n; }
            n.Normalize();
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            UV.Add(ua); UV.Add(ub); UV.Add(uc); UV.Add(ud);
            for (int k = 0; k < 4; k++) { N.Add(n); T.Add(tangent); }
            I.Add(i); I.Add(i + 1); I.Add(i + 2); I.Add(i); I.Add(i + 2); I.Add(i + 3);
        }

        /// <summary>Box with texture coordinates in metres of the unrotated box position, so that neighbouring boxes tile seamlessly.</summary>
        /// <param name="skipBottom">Leaves out the face that lies on the ground.</param>
        public void WorldBox(Vector3 center, Vector3 size, float yaw, float metresPerTile, bool skipBottom)
        {
            Quaternion q = Quaternion.Euler(0, yaw, 0);
            Vector3 h = size * 0.5f;
            for (int f = 0; f < 6; f++)
            {
                if (skipBottom && f == 3) continue;
                Vector3 n, u, v;
                switch (f)
                {
                    case 0: n = Vector3.right; u = Vector3.forward; v = Vector3.up; break;
                    case 1: n = Vector3.left; u = Vector3.forward; v = Vector3.up; break;
                    case 2: n = Vector3.up; u = Vector3.right; v = Vector3.forward; break;
                    case 3: n = Vector3.down; u = Vector3.right; v = Vector3.forward; break;
                    case 4: n = Vector3.forward; u = Vector3.right; v = Vector3.up; break;
                    default: n = Vector3.back; u = Vector3.right; v = Vector3.up; break;
                }
                float hu = Mathf.Abs(Vector3.Dot(h, u)), hv = Mathf.Abs(Vector3.Dot(h, v)), hn = Mathf.Abs(Vector3.Dot(h, n));
                Vector3 o = n * hn;
                // World aligned coordinates for unrotated boxes, local ones otherwise.
                Vector3 basis = Mathf.Abs(yaw) < 0.01f ? center : Vector3.zero;
                float cu = Vector3.Dot(basis, u), cv = Vector3.Dot(basis, v);
                Vector2 A = new Vector2(cu - hu, cv - hv) / metresPerTile, B = new Vector2(cu + hu, cv - hv) / metresPerTile,
                    C = new Vector2(cu + hu, cv + hv) / metresPerTile, D = new Vector2(cu - hu, cv + hv) / metresPerTile;
                Vector3 tu = q * u;
                float w = Vector3.Dot(Vector3.Cross(n, u), v) > 0 ? 1 : -1;
                RawQuad(center + q * (o - u * hu - v * hv), center + q * (o + u * hu - v * hv), center + q * (o + u * hu + v * hv), center + q * (o - u * hu + v * hv),
                    q * n, A, B, C, D, new Vector4(tu.x, tu.y, tu.z, w));
            }
        }

        public void Box(Vector3 c, Vector3 s)
        {
            if (Soft)
            {
                float min = Mathf.Min(Mathf.Abs(s.x), Mathf.Min(Mathf.Abs(s.y), Mathf.Abs(s.z)));
                if (min > 0.004f) { Add(SoftMesh.Block(new Vec3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)), min * (0.18f + 0.1f * Exaggeration), 0.05 * Exaggeration), c, 0); return; }
            }
            Vector3 h = s * 0.5f;
            Vector3 p000 = c + new Vector3(-h.x, -h.y, -h.z), p100 = c + new Vector3(h.x, -h.y, -h.z), p010 = c + new Vector3(-h.x, h.y, -h.z), p110 = c + new Vector3(h.x, h.y, -h.z),
                p001 = c + new Vector3(-h.x, -h.y, h.z), p101 = c + new Vector3(h.x, -h.y, h.z), p011 = c + new Vector3(-h.x, h.y, h.z), p111 = c + new Vector3(h.x, h.y, h.z);
            Quad(p100, p101, p111, p110, Vector3.right); Quad(p000, p001, p011, p010, Vector3.left);
            Quad(p010, p110, p111, p011, Vector3.up); Quad(p000, p100, p101, p001, Vector3.down);
            Quad(p001, p101, p111, p011, Vector3.forward); Quad(p000, p100, p110, p010, Vector3.back);
        }

        /// <summary>Prism or frustum standing on <paramref name="foot"/>. top radius 0 gives a cone.</summary>
        public void Prism(Vector3 foot, float bottomRadius, float topRadius, float height, int sides, float twist = 0)
        {
            // up to six sides are meant as edges: crystals, posts, roofs
            if (Soft && sides > 6) { Add(SoftMesh.Turned(bottomRadius, topRadius, height, Mathf.Clamp(sides * 2, 14, 24), topRadius > 1e-4f && bottomRadius > 1e-4f ? 0.10 * Exaggeration : 0), foot, 0); return; }
            Vector3 up = Vector3.up * height;
            for (int i = 0; i < sides; i++)
            {
                float a0 = (i + twist) * Mathf.PI * 2 / sides, a1 = (i + 1 + twist) * Mathf.PI * 2 / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)), o = d0 + d1;
                Vector3 b0 = foot + d0 * bottomRadius, b1 = foot + d1 * bottomRadius, t0 = foot + up + d0 * topRadius, t1 = foot + up + d1 * topRadius;
                if (topRadius < 1e-4f) Tri(b0, b1, foot + up, o + Vector3.up * 0.01f);
                else if (bottomRadius < 1e-4f) Tri(foot, t1, t0, o);
                else Quad(b0, b1, t1, t0, o);
                if (topRadius > 1e-4f) Tri(foot + up, t0, t1, Vector3.up);
                if (bottomRadius > 1e-4f) Tri(foot, b0, b1, Vector3.down);
            }
        }

        /// <summary>Low-poly ellipsoid.</summary>
        public void Ball(Vector3 c, Vector3 r, int sides = 8, int rings = 5)
        {
            if (Soft) { Add(SoftMesh.Ball(new Vec3(r.x, r.y, r.z), Mathf.Clamp(sides * 2, 14, 24), Mathf.Clamp(rings * 2, 8, 14)), c, 0); return; }
            for (int j = 0; j < rings; j++)
            {
                float p0 = Mathf.PI * j / rings, p1 = Mathf.PI * (j + 1) / rings;
                for (int i = 0; i < sides; i++)
                {
                    float a0 = 2 * Mathf.PI * i / sides, a1 = 2 * Mathf.PI * (i + 1) / sides;
                    Vector3 A = S(p0, a0), B = S(p0, a1), C = S(p1, a1), D = S(p1, a0), o = A + B + C + D;
                    A = c + Vector3.Scale(A, r); B = c + Vector3.Scale(B, r); C = c + Vector3.Scale(C, r); D = c + Vector3.Scale(D, r);
                    if (j == 0) Tri(A, C, D, o); else if (j == rings - 1) Tri(A, B, C, o); else Quad(A, B, C, D, o);
                }
            }
        }
        private static Vector3 S(float p, float a) { return new Vector3(Mathf.Sin(p) * Mathf.Cos(a), Mathf.Cos(p), Mathf.Sin(p) * Mathf.Sin(a)); }

        /// <summary>Upright ring in the XY plane.</summary>
        public void Ring(Vector3 c, float radius, float thickness, int sides, float startDeg = 0, float sweepDeg = 360)
        {
            var keep = M;
            float step = sweepDeg / sides, len = 2 * radius * Mathf.Tan(step * 0.5f * Mathf.Deg2Rad) + thickness * 0.35f;
            for (int i = 0; i < sides; i++)
            {
                float a = startDeg + (i + 0.5f) * step;
                M = keep * Matrix4x4.TRS(c + new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad), 0) * radius, Quaternion.Euler(0, 0, a), Vector3.one);
                Box(Vector3.zero, new Vector3(thickness, len, thickness));
            }
            M = keep;
        }

        public Mesh ToMesh(string name, bool tangents)
        {
            var m = new Mesh { name = name };
            if (V.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(V);
            m.SetNormals(N);
            m.SetUVs(0, UV);
            if (tangents) m.SetTangents(T);
            if (Soft) m.SetUVs(2, Shape());
            m.SetTriangles(I, 0, true);
            return m;
        }

        /// <summary>Outline direction (average normal of all corners at one spot, so that the hull stays closed), brightness as its length, height in w.</summary>
        private List<Vector4> Shape()
        {
            Pad(); var sum = new Dictionary<Vector3Int, Vector3>(); var l = new List<Vector4>(V.Count); float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < V.Count; i++) { var k = Vector3Int.RoundToInt(V[i] * 500); Vector3 s; sum.TryGetValue(k, out s); sum[k] = s + N[i]; lo = Mathf.Min(lo, V[i].y); hi = Mathf.Max(hi, V[i].y); }
            for (int i = 0; i < V.Count; i++)
            {
                Vector3 d = sum[Vector3Int.RoundToInt(V[i] * 500)]; d = (d.sqrMagnitude < 1e-6f ? N[i] : d.normalized) * _tone[i].x;
                l.Add(new Vector4(d.x, d.y, d.z, _tone[i].y >= 0 ? _tone[i].y : (V[i].y - lo) / Mathf.Max(1e-5f, hi - lo)));
            }
            return l;
        }
    }
}
