using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    /// <summary>One rounded stone or beam laid over the graybox. Never solid: the graybox stays the collision.</summary>
    public sealed class DressPiece
    {
        /// <summary>floor | wall | pillar | trim | accent: which colour of the look it takes.</summary>
        public string Slot;
        /// <summary>cap | base | face | corner | pillar | frame | slab | rim</summary>
        public string Rule;
        public Vec3 Center, Size;
        public double Yaw, Bevel, Taper, Wobble;
        public string Room;
        /// <summary>Own random stream of the piece's shape.</summary>
        public int Index;
        /// <summary>Brightness of this stone against its neighbours, around 1.</summary>
        public double Shade = 1;
        public SoftMesh Mesh(long seed) { return SoftMesh.Block(Size, Bevel, Taper, Wobble, new Rng(seed).Fork("dress", Index)); }
    }

    public sealed class Dressing
    {
        public readonly List<DressPiece> Pieces = new List<DressPiece>();
        /// <summary>Rules left out to stay within the triangle limit.</summary>
        public readonly List<string> Dropped = new List<string>();
        public int Triangles { get { return Pieces.Count * SoftMesh.BlockTriangles; } }
    }

    /// <summary>
    /// Gives plain boxes the shapes a stylized place is read by: thick wall caps, a heavy foot, a few big stones instead of an even brick pattern,
    /// framed doorways, pillars with foot and head. Computed from the map and its seed, so it is not stored and is the same in every engine.
    /// </summary>
    public static class Dresser
    {
        /// <summary>A piece may stand out this far into walkable cells. Less than any player radius, so nobody walks through visible stone.</summary>
        public const double MaxIntrusion = 0.15;
        /// <summary>Slabs on the floor may rise this far above it.</summary>
        public const double MaxSlab = 0.03;
        private const double MaxWobble = 0.03;
        /// <summary>First to go when there are too many triangles.</summary>
        private static readonly string[] DropOrder = { "face", "slab", "base", "corner", "cap" };

        private sealed class Run { public int X, Y, Dir, Cells; public double Floor, Top; public string Room; public bool EndsA, EndsB; }

        public static Dressing Build(MapData map)
        {
            var d = new Dressing(); if (map.Look == null) return d; var rng = new Rng(map.Seed).Fork("dressing"); double x = Num.Clamp(map.Look.Exaggeration, 0, 1);
            if (map.Grid != null && map.Grid.Plane == "xz") Grid(map, d, rng, x);
            if (map.Platforms != null) foreach (var p in map.Platforms) Rim(p, d, rng.Fork(p.Id ?? "platform"), x);
            foreach (string rule in DropOrder)
            {
                if (d.Triangles <= map.Look.DressingTriangles) break;
                if (d.Pieces.RemoveAll(p => p.Rule == rule) > 0) d.Dropped.Add(rule);
            }
            for (int i = 0; i < d.Pieces.Count; i++) d.Pieces[i].Index = i;
            return d;
        }

        private static void Grid(MapData map, Dressing d, Rng rng, double x)
        {
            var g = map.Grid; double cs = g.CellSize; var top = Tops(map);
            var runs = Runs(map, top); double reach = Math.Min(MaxIntrusion - MaxWobble, 0.06 + 0.08 * x);
            foreach (var r in runs) Wall(g, d, r, rng.Fork("wall", g.Idx(r.X, r.Y) * 4 + r.Dir), x, reach);
            Corners(map, d, top, rng.Fork("corners"), x, reach);
            foreach (var b in map.Graybox) if (b.Kind == "pillar") Pillar(g, d, b, rng.Fork("pillar", d.Pieces.Count), x, reach);
            Frames(map, d, top, rng.Fork("frames"), x, reach);
            Slabs(map, d, rng.Fork("slabs"), x);
        }

        /// <summary>Upper end of the wall in every cell, NaN where there is none.</summary>
        private static double[] Tops(MapData map)
        {
            var g = map.Grid; var t = new double[g.Cells.Length]; for (int i = 0; i < t.Length; i++) t[i] = double.NaN;
            foreach (var b in map.Graybox)
            {
                if (b.Kind != "wall") continue;
                int x0 = (int)Math.Round((b.Center.X - b.Size.X / 2 - g.Origin.X) / g.CellSize), x1 = (int)Math.Round((b.Center.X + b.Size.X / 2 - g.Origin.X) / g.CellSize), y0 = (int)Math.Round((b.Center.Z - b.Size.Z / 2 - g.Origin.Z) / g.CellSize), y1 = (int)Math.Round((b.Center.Z + b.Size.Z / 2 - g.Origin.Z) / g.CellSize);
                for (int y = Math.Max(0, y0); y < Math.Min(g.Height, y1); y++) for (int x = Math.Max(0, x0); x < Math.Min(g.Width, x1); x++) if (g.Cells[g.Idx(x, y)] == CellType.Wall) t[g.Idx(x, y)] = b.Center.Y + b.Size.Y / 2;
            }
            return t;
        }

        /// <summary>Straight stretches of wall seen from the open side. X, Y is the first open cell, Dir points to the wall.</summary>
        private static List<Run> Runs(MapData map, double[] top)
        {
            var g = map.Grid; var l = new List<Run>();
            for (int dir = 0; dir < 4; dir++)
            {
                bool alongX = Dirs.X4[dir] == 0; int ux = alongX ? 1 : 0, uy = 1 - ux;
                Func<int, int, bool> face = (cx, cy) => g.Open(cx, cy) && g.At(cx, cy) != CellType.Door && g.At(cx + Dirs.X4[dir], cy + Dirs.Y4[dir]) == CellType.Wall && !double.IsNaN(top[g.Idx(cx + Dirs.X4[dir], cy + Dirs.Y4[dir])]);
                for (int y = 0; y < g.Height; y++) for (int x = 0; x < g.Width; x++)
                {
                    if (!face(x, y)) continue; double f = g.FloorY(x, y), t = top[g.Idx(x + Dirs.X4[dir], y + Dirs.Y4[dir])];
                    Func<int, int, bool> same = (cx, cy) => face(cx, cy) && Math.Abs(g.FloorY(cx, cy) - f) < 1e-6 && Math.Abs(top[g.Idx(cx + Dirs.X4[dir], cy + Dirs.Y4[dir])] - t) < 1e-6;
                    if (same(x - ux, y - uy)) continue;
                    int n = 1; while (same(x + ux * n, y + uy * n)) n++; int ri = g.Room == null ? -1 : g.Room[g.Idx(x, y)];
                    l.Add(new Run { X = x, Y = y, Dir = dir, Cells = n, Floor = f, Top = t, Room = ri >= 0 && ri < map.Graph.Nodes.Count ? map.Graph.Nodes[ri].Id : null });
                }
            }
            return l;
        }

        private static DressPiece Piece(Dressing d, string rule, string slot, Vec3 c, Vec3 s, double x, Rng rng, string room)
        {
            double small = Math.Min(s.X, Math.Min(s.Y, s.Z));
            var p = new DressPiece { Rule = rule, Slot = slot, Center = c.Rounded(), Size = s.Rounded(), Bevel = Num.R(small * (0.16 + 0.12 * x)), Wobble = Num.R(Math.Min(MaxWobble, small * 0.10 * x)), Room = room, Shade = Num.R(1 + rng.Range(-0.10, 0.10) * (0.5 + x), 3) };
            d.Pieces.Add(p); return p;
        }

        /// <summary>Lengths that fill a stretch exactly, each different from the last.</summary>
        private static List<double> Split(double length, double min, double max, Rng rng)
        {
            var l = new List<double>(); double left = length;
            while (left > max) { double v = rng.Range(min, max); if (left - v < min) v = left - min; l.Add(v); left -= v; }
            l.Add(left); return l;
        }

        private static void Wall(GridData g, Dressing d, Run r, Rng rng, double x, double reach)
        {
            double cs = g.CellSize, h = r.Top - r.Floor, len = r.Cells * cs; bool alongX = Dirs.X4[r.Dir] == 0; double nx = Dirs.X4[r.Dir], nz = Dirs.Y4[r.Dir]; if (h < 0.4) return;
            Vec3 foot = g.World(r.X, r.Y) + new Vec3(nx * cs / 2, 0, nz * cs / 2) - (alongX ? new Vec3(cs / 2, 0, 0) : new Vec3(0, 0, cs / 2)); // start of the wall line on the floor
            // `into` = how far the stone's front stands out of the wall face, `deep` = how far it goes back
            Action<string, string, double, double, double, double, double, double> put = (rule, slot, at, w, y0, y1, into, deep) =>
            {
                double t = into + deep, off = (deep - into) / 2;
                Piece(d, rule, slot, new Vec3(foot.X + (alongX ? at + w / 2 : nx * off), foot.Y + (y0 + y1) / 2, foot.Z + (alongX ? nz * off : at + w / 2)), alongX ? new Vec3(w, y1 - y0, t) : new Vec3(t, y1 - y0, w), x, rng, r.Room);
            };
            // the cap covers the whole wall, or its own half when another room lies behind it
            bool thin = false; for (int k = 0; k < r.Cells; k++) thin |= g.At(r.X + Dirs.X4[r.Dir] * 2 + (alongX ? k : 0), r.Y + Dirs.Y4[r.Dir] * 2 + (alongX ? 0 : k)) != CellType.Wall && g.Open(r.X + Dirs.X4[r.Dir] * 2 + (alongX ? k : 0), r.Y + Dirs.Y4[r.Dir] * 2 + (alongX ? 0 : k));
            double gap = 0.02 + 0.03 * x, pos = 0, back = thin ? cs * 0.5 : cs * 0.97;
            foreach (double w in Split(len, 0.8, 1.9, rng.Fork("cap")))
            {
                bool tall = rng.Chance(0.16 * x); double ch = Math.Min(h * 0.22, 0.22 + 0.16 * x) * rng.Range(0.85, 1.15) * (tall ? 1.7 : 1);
                put("cap", "trim", pos + gap / 2, w - gap, h - ch * 0.45, h + ch * 0.55, reach * rng.Range(0.75, 1), back); pos += w;
            }
            if (h < 1.2) return; pos = 0;
            foreach (double w in Split(len, 0.6, 1.6, rng.Fork("base")))
            {
                put("base", "pillar", pos + gap / 2, w - gap, -0.05, Math.Min(h * 0.25, 0.32 + 0.22 * x) * rng.Range(0.7, 1.25), reach * rng.Range(0.6, 1), 0.12); pos += w;
            }
            // Suggested masonry: a few groups of big stones and calm wall between them.
            for (double at = rng.Range(0.6, 2.2); at < len - 1.2 && h > 1.8; at += rng.Range(3.2, 6.0))
            {
                double y = rng.Range(0.3, 0.55) * h; int n = rng.RangeInclusive(2, 4);
                for (int i = 0; i < n; i++)
                {
                    double w = rng.Range(0.45, 0.95), sh = rng.Range(0.24, 0.42), dx = (i % 2) * rng.Range(0.35, 0.7) + rng.Range(-0.1, 0.1), a = Math.Max(0.05, Math.Min(len - w - 0.05, at + dx));
                    if (y + sh > h * 0.82) break; put("face", "wall", a, w, y, y + sh, reach * rng.Range(0.25, 0.5), 0.08); y += sh + gap;
                }
            }
        }

        private static void Corners(MapData map, Dressing d, double[] top, Rng rng, double x, double reach)
        {
            var g = map.Grid; double cs = g.CellSize;
            for (int y = 0; y < g.Height; y++) for (int cx = 0; cx < g.Width; cx++)
            {
                int i = g.Idx(cx, y); if (double.IsNaN(top[i])) continue;
                // walls that meet here leave this cell without a cap of their own
                if (!g.Open(cx + 1, y) && !g.Open(cx - 1, y) && !g.Open(cx, y + 1) && !g.Open(cx, y - 1))
                {
                    double ch = 0.24 + 0.16 * x; Piece(d, "cap", "trim", new Vec3(g.Origin.X + (cx + 0.5) * cs, top[i] + ch * 0.1, g.Origin.Z + (y + 0.5) * cs), new Vec3(cs * 0.98, ch, cs * 0.98), x, rng, null); continue;
                }
                for (int sx = -1; sx <= 1; sx += 2) for (int sz = -1; sz <= 1; sz += 2)
                {
                    // an outer corner with open floor all around it
                    if (!g.Open(cx + sx, y) || !g.Open(cx, y + sz) || !g.Open(cx + sx, y + sz) || g.At(cx + sx, y) == CellType.Door || g.At(cx, y + sz) == CellType.Door) continue;
                    double f = Math.Min(g.FloorY(cx + sx, y), Math.Min(g.FloorY(cx, y + sz), g.FloorY(cx + sx, y + sz))), h = top[i] - f, at = f; if (h < 1.2) continue; bool wide = rng.Chance(0.5);
                    Vec3 e = new Vec3(g.Origin.X + (cx + 0.5 + sx * 0.5) * cs, 0, g.Origin.Z + (y + 0.5 + sz * 0.5) * cs);
                    while (at < top[i] - 0.5)
                    {
                        double sh = Math.Min(rng.Range(0.38, 0.62), top[i] - 0.25 - at), a = Math.Min(cs, wide ? 0.62 : 0.36), b = Math.Min(cs, wide ? 0.36 : 0.62), o = reach * rng.Range(0.55, 0.9);
                        Piece(d, "corner", "pillar", new Vec3(e.X + sx * (o - a) / 2, at + sh / 2, e.Z + sz * (o - b) / 2), new Vec3(a + o, sh - 0.03, b + o), x, rng, null); at += sh; wide = !wide;
                    }
                }
            }
        }

        private static void Pillar(GridData g, Dressing d, GrayBox b, Rng rng, double x, double reach)
        {
            double y1 = b.Center.Y + b.Size.Y / 2, y0 = b.Center.Y - b.Size.Y / 2 + GrayboxBuilder.FloorThickness, h = y1 - y0; if (h < 1) return; double o = reach * 2;
            Action<string, double, double, double, double> put = (slot, a, c, grow, taper) => { var p = Piece(d, "pillar", slot, new Vec3(b.Center.X, y0 + (a + c) / 2, b.Center.Z), new Vec3(b.Size.X + grow, c - a, b.Size.Z + grow), x, rng, b.Room); p.Taper = taper; };
            double fh = Math.Min(0.5, h * 0.16) * (1 + 0.3 * x), hh = Math.Min(0.45, h * 0.14) * (1 + 0.3 * x);
            put("trim", -0.05, fh * 0.55, o, 0.02); put("pillar", fh * 0.5, fh, o * 0.55, 0.06); put("pillar", h - hh, h - hh * 0.5, o * 0.55, -0.06); put("trim", h - hh * 0.55, h + 0.06 + 0.08 * x, o, -0.02);
        }

        /// <summary>Two posts and a lintel around every doorway. The opening keeps its width: posts stand on the wall cells beside it.</summary>
        private static void Frames(MapData map, Dressing d, double[] top, Rng rng, double x, double reach)
        {
            var g = map.Grid; double cs = g.CellSize, clear = Math.Max(2.2, map.Player.CharacterHeight + 0.4); var done = new HashSet<int>();
            foreach (var c in g.Doors)
            {
                if (c.Kind == "secret" || done.Contains(g.Idx(c.X, c.Y))) continue; // a framed secret door would not be secret
                foreach (bool alongX in new[] { true, false })
                {
                    int ux = alongX ? 1 : 0, uy = 1 - ux, a = 0, b = 0; Func<int, bool> door = k => g.Doors.Any(q => q.X == c.X + ux * k && q.Y == c.Y + uy * k && q.Edge == c.Edge);
                    while (door(a - 1)) a--; while (door(b + 1)) b++;
                    int lx = c.X + ux * (a - 1), ly = c.Y + uy * (a - 1), rx = c.X + ux * (b + 1), ry = c.Y + uy * (b + 1);
                    if (g.At(lx, ly) != CellType.Wall || g.At(rx, ry) != CellType.Wall || double.IsNaN(top[g.Idx(lx, ly)]) || double.IsNaN(top[g.Idx(rx, ry)])) continue;
                    for (int k = a; k <= b; k++) done.Add(g.Idx(c.X + ux * k, c.Y + uy * k));
                    double f = g.FloorY(c.X, c.Y), h = Math.Min(top[g.Idx(lx, ly)], top[g.Idx(rx, ry)]) - f; if (h < clear) break; double open = (b - a + 1) * cs, post = Math.Min(cs * 0.8, 0.34 + 0.2 * x), deep = cs + reach * 1.9;
                    Vec3 m = g.World(c.X, c.Y) + new Vec3(ux * (a + b) * cs / 2, 0, uy * (a + b) * cs / 2);
                    foreach (int side in new[] { -1, 1 })
                    {
                        double at = side * (open / 2 + post / 2 - reach * 0.6); int parts = h > 3 ? 3 : 2; double y = 0;
                        for (int k = 0; k < parts; k++) { double ph = h / parts, grow = k == 0 ? 0.0 : -0.04 * x; Piece(d, "frame", k == 0 ? "trim" : "pillar", m + new Vec3(ux * at, y + ph / 2, uy * at), alongX ? new Vec3(post + grow, ph - 0.02, deep + grow) : new Vec3(deep + grow, ph - 0.02, post + grow), x, rng, null); y += ph; }
                    }
                    double beam = Math.Min(h - clear + 0.35, 0.42 + 0.3 * x); var lintel = Piece(d, "frame", "trim", m + new Vec3(0, h - beam / 2 + 0.2, 0), alongX ? new Vec3(open + post * 2 + 0.3, beam, deep + 0.06) : new Vec3(deep + 0.06, beam, open + post * 2 + 0.3), x, rng, null); lintel.Taper = -0.05 * x;
                    Piece(d, "frame", "accent", m + new Vec3(0, h - beam / 2 + 0.2, 0), alongX ? new Vec3(0.34 + 0.12 * x, beam * 1.18, deep + 0.12) : new Vec3(deep + 0.12, beam * 1.18, 0.34 + 0.12 * x), x, rng, null).Taper = -0.12 * x; // keystone
                    break;
                }
            }
        }

        private static void Slabs(MapData map, Dressing d, Rng rng, double x)
        {
            var g = map.Grid; double cs = g.CellSize;
            for (int ri = 0; ri < map.Graph.Nodes.Count; ri++)
            {
                var room = map.Graph.Nodes[ri]; var r = rng.Fork(room.Id ?? ri.ToString()); var cells = new List<int>(); if (g.Room == null) return;
                for (int i = 0; i < g.Cells.Length; i++) if (g.Room[i] == ri && g.Cells[i] == CellType.Floor) cells.Add(i);
                if (cells.Count == 0) continue; int groups = Math.Max(1, (int)(cells.Count * cs * cs / 26)); r.Shuffle(cells); var used = new HashSet<int>();
                for (int k = 0; k < Math.Min(groups, cells.Count); k++)
                {
                    int c = cells[k], n = r.RangeInclusive(2, 5);
                    for (int s = 0; s < n; s++)
                    {
                        int i = c, cx = i % g.Width, cy = i / g.Width; if (g.At(cx, cy) != CellType.Floor || !used.Add(i)) break;
                        double w = cs * r.Range(0.74, 0.94), l = cs * r.Range(0.74, 0.94); var p = Piece(d, "slab", "floor", g.World(cx, cy) + new Vec3(0, MaxSlab * 0.9 - 0.06, 0), new Vec3(w, 0.12, l), x, r, room.Id); p.Yaw = Num.R(r.Range(-4, 4) * x, 1); p.Wobble = 0; p.Bevel = 0.02;
                        int dir = r.Range(0, 4), nx = cx + Dirs.X4[dir], ny = cy + Dirs.Y4[dir]; if (!g.In(nx, ny) || g.Room[g.Idx(nx, ny)] != ri || Math.Abs(g.FloorY(nx, ny) - g.FloorY(cx, cy)) > 1e-6) break; c = g.Idx(nx, ny);
                    }
                }
            }
        }

        /// <summary>Stones around the upper edge of a floating platform, outside of and just below the surface the player lands on.</summary>
        private static void Rim(Platform p, Dressing d, Rng rng, double x)
        {
            double hx = p.Size.X / 2, hz = p.Size.Z / 2, o = 0.05 + 0.06 * x, h = Math.Min(p.Size.Y * 0.7, 0.24 + 0.16 * x); if (Math.Min(hx, hz) < 0.5 || h < 0.08) return;
            foreach (bool alongX in new[] { true, false }) foreach (int side in new[] { -1, 1 })
            {
                double len = (alongX ? hx : hz) * 2 + (alongX ? o * 2 : 0), at = -len / 2;
                foreach (double w in Split(len, 0.7, 1.6, rng.Fork("rim" + alongX + side)))
                {
                    double t = o + 0.10, m = side * ((alongX ? hz : hx) + (o - 0.10) / 2); var c = alongX ? new Vec3(at + w / 2, 0, m) : new Vec3(m, 0, at + w / 2);
                    Piece(d, "rim", "trim", p.Top + c - new Vec3(0, 0.02 + h / 2, 0), alongX ? new Vec3(w - 0.03, h * rng.Range(0.85, 1.1), t) : new Vec3(t, h * rng.Range(0.85, 1.1), w - 0.03), x, rng, p.Id).Wobble = 0; at += w;
                }
            }
        }

        /// <summary>What a dressing does wrong in this map; empty = fine. Written against the cells, not against the rules above.</summary>
        public static List<string> Problems(MapData map, Dressing d)
        {
            var bad = new List<string>(); int limit = map.Look == null ? 0 : map.Look.DressingTriangles; double head = map.Player.CharacterHeight;
            if (d.Triangles > limit) bad.Add("dressing has " + d.Triangles + " triangles, limit " + limit);
            foreach (var p in d.Pieces)
            {
                string name = p.Rule + " " + p.Index + " at " + p.Center;
                if (!(p.Size.X > 0 && p.Size.Y > 0 && p.Size.Z > 0) || double.IsNaN(p.Center.X + p.Center.Y + p.Center.Z)) { bad.Add(name + " has no size"); continue; }
                if (map.Grid == null || map.Grid.Plane != "xz" || p.Rule == "rim") continue;
                var g = map.Grid; double a = p.Yaw * Math.PI / 180, hx = p.Wobble + Math.Abs(Math.Cos(a)) * p.Size.X / 2 + Math.Abs(Math.Sin(a)) * p.Size.Z / 2, hz = p.Wobble + Math.Abs(Math.Sin(a)) * p.Size.X / 2 + Math.Abs(Math.Cos(a)) * p.Size.Z / 2, lo = p.Center.Y - p.Size.Y / 2, hi = p.Center.Y + p.Size.Y / 2;
                var c0 = g.CellAt(new Vec3(p.Center.X - hx, 0, p.Center.Z - hz)); var c1 = g.CellAt(new Vec3(p.Center.X + hx, 0, p.Center.Z + hz));
                for (int y = c0.Y; y <= c1.Y; y++) for (int x = c0.X; x <= c1.X; x++)
                {
                    if (!g.Open(x, y)) continue; double f = g.FloorY(x, y); if (hi <= f + MaxSlab + 1e-6 || lo >= f + head) continue; // underfoot or overhead
                    double ox = Math.Min(p.Center.X + hx, g.Origin.X + (x + 1) * g.CellSize) - Math.Max(p.Center.X - hx, g.Origin.X + x * g.CellSize), oz = Math.Min(p.Center.Z + hz, g.Origin.Z + (y + 1) * g.CellSize) - Math.Max(p.Center.Z - hz, g.Origin.Z + y * g.CellSize);
                    if (Math.Min(ox, oz) > MaxIntrusion + 1e-6) { bad.Add(name + " stands " + Num.R(Math.Min(ox, oz), 2) + " m inside the walkable cell " + x + "," + y); break; }
                }
            }
            return bad;
        }
    }
}
