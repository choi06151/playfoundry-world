using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    /// <summary>
    /// Draws a map in its look without a game engine, with the same light steps, tinted shadows, dressing and colours as the engine shader. For judging
    /// colour, silhouette and shape early. Placements are simple stand-ins, there is no bloom or texture: it does not replace an engine picture.
    /// </summary>
    public static class LookPreview
    {
        private struct Vert { public Vec3 P, N; public double G; }
        private sealed class Layer { public int W, H; public double[] Z; public Vec3[] P, N; public double[] G; public int[] C; }

        private sealed class Soup
        {
            public readonly List<Vert> V = new List<Vert>(); public readonly List<int> Color = new List<int>(); public readonly List<double[]> Colors = new List<double[]>();
            public int Paint(double[] c, double k) { Colors.Add(new[] { c[0] * k, c[1] * k, c[2] * k }); return Colors.Count - 1; }
            public void Add(SoftMesh m, Vec3 at, double yaw, int color, bool gradient)
            {
                double a = yaw * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a), lo = double.MaxValue, hi = double.MinValue; foreach (var v in m.V) { lo = Math.Min(lo, v.Y); hi = Math.Max(hi, v.Y); }
                for (int i = 0; i < m.I.Count; i++)
                {
                    Vec3 p = m.V[m.I[i]], n = m.N[m.I[i]];
                    V.Add(new Vert { P = new Vec3(p.X * c + p.Z * s, p.Y, -p.X * s + p.Z * c) + at, N = new Vec3(n.X * c + n.Z * s, n.Y, -n.X * s + n.Z * c), G = gradient ? (p.Y - lo) / Math.Max(1e-6, hi - lo) : 1 });
                    if (i % 3 == 0) Color.Add(color);
                }
            }
        }

        private static double Dot(Vec3 a, Vec3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
        private static Vec3 Cross(Vec3 a, Vec3 b) { return new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); }
        private static Vec3 Unit(Vec3 a) { double l = a.Length(); return l < 1e-12 ? new Vec3(0, 1, 0) : a * (1 / l); }

        /// <summary>Light steps, identical to WS_Bands in the Unity shader.</summary>
        public static double Bands(double v, int bands, double softness)
        {
            v = Num.Clamp(v, 0, 1); if (bands < 1) return v; double s = v * bands, i = Math.Min(bands - 1, Math.Floor(s)), e = Math.Max(0.02, softness) / 2, t = Num.Clamp((s - i - (0.5 - e)) / (2 * e), 0, 1);
            return (i + t * t * (3 - 2 * t)) / bands;
        }

        private static double Lattice(int x, int y, int z) { return (Hash.Mix(unchecked((ulong)(x * 73856093L ^ y * 19349663L ^ z * 83492791L))) >> 40) / 16777216.0; }
        private static double Noise(Vec3 p)
        {
            int x = (int)Math.Floor(p.X), y = (int)Math.Floor(p.Y), z = (int)Math.Floor(p.Z); double a = p.X - x, b = p.Y - y, c = p.Z - z, r = 0; a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b); c = c * c * (3 - 2 * c);
            for (int k = 0; k < 8; k++) r += Lattice(x + (k & 1), y + (k >> 1 & 1), z + (k >> 2)) * ((k & 1) == 0 ? 1 - a : a) * ((k >> 1 & 1) == 0 ? 1 - b : b) * (k >> 2 == 0 ? 1 - c : c); return r;
        }
        /// <summary>Broad brush patches in 0..1: large, few steps, no grain. Same rule as WS_Patches in the Unity shader.</summary>
        public static double Patches(Vec3 p) { return Bands(0.65 * Noise(p * 0.55) + 0.35 * Noise(p * 1.4 + new Vec3(17, 5, 9)), 4, 0.5); }

        /// <summary>Places worth a picture: start, the middle of the main route, landmark or boss, goal.</summary>
        public static List<Vec3> Targets(MapData map)
        {
            var l = new List<Vec3> { map.Spawn }; var cp = map.Graph.CriticalPath; if (cp != null && cp.Count > 4) { var n = map.Graph.Node(cp[cp.Count / 2]); if (n != null) l.Add(n.Center); }
            var b = map.Placements.FirstOrDefault(p => p.Kind == Kinds.Boss) ?? map.Placements.FirstOrDefault(p => p.Kind == Kinds.Landmark); l.Add(b != null ? b.Position : map.Goal); return l;
        }

        /// <summary>Rooms and platforms can be drawn here; terrain, voxels, cube worlds and 2D maps need an engine.</summary>
        public static bool Supports(MapData map) { return map.Look != null && (map.Grid == null || map.Grid.Plane == "xz") && map.CubeWorld == null && map.Terrain == null && map.Voxels == null; }

        public static byte[] Render(MapData map, Vec3 target, int w = 1280, int h = 720)
        {
            if (map.Look == null) throw new SpecException("This map has no look. Decorate it with look 'stylized' or 'cartoon' first."); if (!Supports(map)) throw new SpecException("The look preview draws rooms and platforms only; map type " + map.MapType + " needs an engine.");
            var look = map.Look; var light = map.Lighting ?? new LightingSetup { AmbientColor = new[] { 0.35, 0.38, 0.45 }, SunColor = new[] { 1, 0.95, 0.85 }, SunIntensity = 1.1, SunPitch = 50, SunYaw = 330, FogColor = new[] { 0.5, 0.55, 0.6 } };
            var cam = map.Camera; bool follow = cam.Type == "third_person" || cam.Type == "first_person"; double pitch = (follow ? 32 : cam.PitchDegrees) * Math.PI / 180, yaw = cam.YawDegrees * Math.PI / 180, dist = follow ? 15 : Math.Max(9, cam.Distance), fov = Math.Max(30, Math.Min(70, cam.FovDegrees)) * Math.PI / 180;
            var f = new Vec3(Math.Sin(yaw) * Math.Cos(pitch), -Math.Sin(pitch), Math.Cos(yaw) * Math.Cos(pitch)); var r = new Vec3(Math.Cos(yaw), 0, -Math.Sin(yaw)); var u = Cross(f, r); var eye = target + new Vec3(0, 1, 0) - f * dist; double far = dist * 4;
            var soup = Collect(map, target, far); double k = h / 2.0 / Math.Tan(fov / 2);
            var view = Draw(soup, w, h, p => { var d = p - eye; return new Vec3(Dot(d, r), Dot(d, u), Dot(d, f)); }, (p) => new Vec3(w / 2.0 + p.X / p.Z * k, h / 2.0 - p.Y / p.Z * k, 1 / p.Z), 0.1);
            // shadow map: the same triangles seen from the sun
            double sp = light.SunPitch * Math.PI / 180, sy = light.SunYaw * Math.PI / 180; var sf = new Vec3(Math.Sin(sy) * Math.Cos(sp), -Math.Sin(sp), Math.Cos(sy) * Math.Cos(sp)); var sr = Unit(Cross(new Vec3(0, 1, 0), sf)); var su = Cross(sf, sr); const int SM = 1600; double half = dist * 1.7, sk = SM / 2.0 / half;
            Func<Vec3, Vec3> toSun = p => { var d = p - target; return new Vec3(Dot(d, sr), Dot(d, su), Dot(d, sf) + 200); }; var sun = Draw(soup, SM, SM, toSun, p => new Vec3(SM / 2.0 + p.X * sk, SM / 2.0 - p.Y * sk, 1 / p.Z), 0.1);
            var img = new Raster(w, h); double[] fog = light.FogColor; double ex = Math.Pow(2, light.Exposure); var lights = light.Lights.Where(q => Vec3.Distance(q.Position, target) < far).ToList(); double line = look.Outline * h / 1000;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = y * w + x; var c = new double[3];
                if (view.C[i] < 0) for (int q = 0; q < 3; q++) c[q] = fog[q] * 0.5;
                else
                {
                    Vec3 p = view.P[i], n = Unit(view.N[i]), v = Unit(eye - p); var alb = soup.Colors[view.C[i]]; double grad = 1 - look.Gradient * (1 - view.G[i]), nv = Num.Clamp(Dot(n, v), 0, 1), depth = 1 / view.Z[i], paint = 1 + (Patches(p) - 0.5) * 0.5 * look.Pattern;
                    double nl = Math.Max(0, -Dot(n, sf)), lit = Bands(nl * Shadow(sun, toSun(p + n * 0.09), SM, sk), look.ShadeBands, look.BandSoftness), rim = Bands(Math.Pow(1 - nv, 3) * 1.4, 1, look.BandSoftness) * look.Rim * (0.3 + 0.7 * lit);
                    for (int q = 0; q < 3; q++) c[q] = light.SunColor[q] * light.SunIntensity * (lit + rim) + light.AmbientColor[q] + look.ShadowTint[q] * 0.35 * (1 - lit);
                    foreach (var pl in lights)
                    {
                        var d = pl.Position - p; double dl = d.Length(); if (dl > pl.Range) continue; double q4 = dl * dl / (pl.Range * pl.Range), win = Num.Clamp(1 - q4 * q4, 0, 1), reach = Math.Min(1, 1.2 * win / Math.Max(0.1, dl)), a = Bands(Math.Max(0, Dot(n, d) / Math.Max(1e-6, dl)) * reach, look.ShadeBands, Math.Max(0.8, look.BandSoftness)) * 0.55 * pl.Intensity;
                        for (int q = 0; q < 3; q++) c[q] += pl.Color[q] * a;
                    }
                    double fg = 1 - Math.Exp(-light.FogDensity * depth); for (int q = 0; q < 3; q++) c[q] = c[q] * alb[q] * grad * paint * (1 - fg) + fog[q] * fg;
                }
                if (line > 0 && Edge(view, x, y, Math.Max(1, (int)Math.Round(line / 2)))) for (int q = 0; q < 3; q++) c[q] = c[q] * 0.12 + look.ShadowTint[q] * 0.02;
                for (int q = 0; q < 3; q++) { double t = c[q] * ex; t = t / (1 + Math.Max(0, t - 0.7) * 0.6); c[q] = Math.Pow(Num.Clamp(t, 0, 1), 1 / 2.2); }
                double g = 0.3 * c[0] + 0.59 * c[1] + 0.11 * c[2], sat = 1 + light.Saturation / 100; img.Set(x, y, g + (c[0] - g) * sat, g + (c[1] - g) * sat, g + (c[2] - g) * sat);
            }
            return img.Png();
        }

        private static double Shadow(Layer s, Vec3 p, int size, double k)
        {
            double sum = 0; int n = 0;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int x = (int)(size / 2.0 + p.X * k) + dx, y = (int)(size / 2.0 - p.Y * k) + dy; n++; if (x < 0 || y < 0 || x >= size || y >= size) { sum++; continue; } double z = s.Z[y * size + x]; if (z <= 0 || 1 / z > p.Z - 0.12) sum++; }
            return sum / n;
        }

        private static bool Edge(Layer v, int x, int y, int t)
        {
            int i = y * v.W + x; if (v.C[i] < 0) return false; double d = 1 / v.Z[i];
            foreach (var o in new[] { new Cell(t, 0), new Cell(-t, 0), new Cell(0, t), new Cell(0, -t) })
            {
                int a = x + o.X, b = y + o.Y; if (a < 0 || b < 0 || a >= v.W || b >= v.H) continue; int j = b * v.W + a; if (v.C[j] < 0) return true;
                if (1 / v.Z[j] > d + 0.25 && Dot(v.P[j] - v.P[i], v.N[i]) < -0.12) return true; // something clearly behind this surface
            }
            return false;
        }

        private static Soup Collect(MapData map, Vec3 target, double far)
        {
            var s = new Soup(); var look = map.Look; var col = look.Colors; Func<string, double[]> c = k => { double[] v; return col.TryGetValue(k, out v) ? v : new[] { 0.5, 0.5, 0.5 }; }; Func<Vec3, Vec3, bool> near = (p, z) => Vec3.DistanceXZ(p, target) - z.LengthXZ() / 2 < far;
            var cache = new Dictionary<string, int>(); Func<string, double, int> paint = (k, b) => { int id; string key = k + b; if (!cache.TryGetValue(key, out id)) cache[key] = id = s.Paint(c(k), b); return id; };
            bool ceilings = false; foreach (var b in map.Graybox) { if (!near(b.Center, b.Size) || (b.Kind == "ceiling" && !ceilings) || (b.Kind == "platform" && map.Platforms != null)) continue; s.Add(SoftMesh.Block(b.Size, 0.0002), b.Center, b.Yaw, paint(b.Kind == "floor" || b.Kind == "stair" ? "floor" : b.Kind == "pillar" ? "pillar" : b.Kind == "door" ? "accent" : b.Kind == "platform" ? "trim" : "wall", b.Kind == "stair" ? 1.12 : 1), b.Kind == "wall" || b.Kind == "pillar"); }
            if (map.Platforms != null) foreach (var p in map.Platforms) if (near(p.Top, p.Size)) { s.Add(SoftMesh.Block(p.Size, 0.05), p.Top - new Vec3(0, p.Size.Y / 2, 0), 0, paint(p.Kind == "static" ? "floor" : "accent", 1), true); double kr = Math.Min(p.Size.X, p.Size.Z) * 0.5, kh = Num.Clamp(kr * 1.1, 0.6, 2.2); s.Add(SoftMesh.Turned(kr * 0.15, kr * 0.85, kh, 16, 0.1), p.Top - new Vec3(0, p.Size.Y + kh, 0), 0, paint("wall", 1), true); }
            foreach (var p in Dresser.Build(map).Pieces) if (near(p.Center, p.Size)) s.Add(p.Mesh(map.Seed), p.Center, p.Yaw, paint(p.Slot, p.Shade), p.Rule == "base" || p.Rule == "frame");
            foreach (var p in map.Placements)
            {
                double r = Math.Max(0.12, p.Radius), h = Math.Max(0.05, p.Height > 0 ? p.Height : 1); if (!near(p.Position, new Vec3(r, 0, r)) || p.Kind == Kinds.Trap) continue; bool live = p.Kind == Kinds.Enemy || p.Kind == Kinds.Boss || p.Kind == Kinds.Npc;
                string slot = p.Kind == Kinds.Enemy || p.Kind == Kinds.Boss || p.Kind == Kinds.Treasure || p.Kind == Kinds.Key ? "accent" : p.Kind == Kinds.Landmark ? "trim" : "pillar";
                if (h < 0.12) continue; if (live) s.Add(SoftMesh.Turned(r * 0.7, r * 0.35, h, 16, 0.35), p.Position, p.Yaw, paint(slot, 1), true); else if (p.Kind == Kinds.Landmark) { s.Add(SoftMesh.Block(new Vec3(r * 1.8, h * 0.18, r * 1.8), 0.08), p.Position + new Vec3(0, h * 0.09, 0), p.Yaw, paint("pillar", 1), true); s.Add(SoftMesh.Turned(r * 0.6, r * 0.42, h * 0.78, 16, 0.18), p.Position + new Vec3(0, h * 0.18, 0), p.Yaw, paint(slot, 1), true); }
                else s.Add(SoftMesh.Turned(r * 0.75, r * 0.62, h, 14, 0.25), p.Position, p.Yaw, paint(slot, 1.1), true);
            }
            return s;
        }

        /// <summary>Plain z-buffer. <paramref name="project"/> returns x, y and 1/depth; attributes are interpolated with 1/depth, exact for flat views and for perspective.</summary>
        private static Layer Draw(Soup s, int w, int h, Func<Vec3, Vec3> toView, Func<Vec3, Vec3> project, double nearZ)
        {
            var l = new Layer { W = w, H = h, Z = new double[w * h], P = new Vec3[w * h], N = new Vec3[w * h], G = new double[w * h], C = new int[w * h] }; for (int i = 0; i < l.C.Length; i++) l.C[i] = -1; var poly = new List<Vert>(); var vz = new List<Vec3>();
            for (int t = 0; t < s.Color.Count; t++)
            {
                poly.Clear(); vz.Clear();
                for (int k = 0; k < 3; k++)
                {
                    Vert a = s.V[t * 3 + k], b = s.V[t * 3 + (k + 1) % 3]; Vec3 pa = toView(a.P), pb = toView(b.P); if (pa.Z > nearZ) { poly.Add(a); vz.Add(pa); }
                    if ((pa.Z > nearZ) != (pb.Z > nearZ)) { double q = (nearZ - pa.Z) / (pb.Z - pa.Z); poly.Add(new Vert { P = a.P + (b.P - a.P) * q, N = a.N + (b.N - a.N) * q, G = a.G + (b.G - a.G) * q }); var m = pa + (pb - pa) * q; m.Z = nearZ; vz.Add(m); }
                }
                for (int k = 1; k + 1 < poly.Count; k++) Tri(l, poly[0], poly[k], poly[k + 1], project(vz[0]), project(vz[k]), project(vz[k + 1]), s.Color[t]);
            }
            return l;
        }

        private static void Tri(Layer l, Vert a, Vert b, Vert c, Vec3 A, Vec3 B, Vec3 C, int color)
        {
            double area = (B.X - A.X) * (C.Y - A.Y) - (B.Y - A.Y) * (C.X - A.X); if (area <= 1e-9) return; // back face: clockwise on a screen whose y points down has positive area
            int x0 = (int)Math.Max(0, Math.Floor(Math.Min(A.X, Math.Min(B.X, C.X)))), x1 = (int)Math.Min(l.W - 1, Math.Ceiling(Math.Max(A.X, Math.Max(B.X, C.X)))), y0 = (int)Math.Max(0, Math.Floor(Math.Min(A.Y, Math.Min(B.Y, C.Y)))), y1 = (int)Math.Min(l.H - 1, Math.Ceiling(Math.Max(A.Y, Math.Max(B.Y, C.Y))));
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
            {
                double px = x + 0.5, py = y + 0.5, wa = ((B.X - px) * (C.Y - py) - (B.Y - py) * (C.X - px)) / area, wb = ((C.X - px) * (A.Y - py) - (C.Y - py) * (A.X - px)) / area, wc = 1 - wa - wb; if (wa < 0 || wb < 0 || wc < 0) continue;
                double z = wa * A.Z + wb * B.Z + wc * C.Z; int i = y * l.W + x; if (z <= l.Z[i]) continue; double qa = wa * A.Z / z, qb = wb * B.Z / z, qc = wc * C.Z / z;
                l.Z[i] = z; l.C[i] = color; l.P[i] = a.P * qa + b.P * qb + c.P * qc; l.N[i] = a.N * qa + b.N * qb + c.N * qc; l.G[i] = a.G * qa + b.G * qb + c.G * qc;
            }
        }
    }
}
