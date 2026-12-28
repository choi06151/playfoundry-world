using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>Turns a cell grid into a small set of solid boxes (greedy rectangle merging per level and material).</summary>
    public static class GrayboxBuilder
    {
        public const double FloorThickness = 0.5;

        public static void FromGrid(MapData map, double wallHeight, bool ceiling = false)
        {
            var g = map.Grid;
            map.Graybox.RemoveAll(b => b.Kind != "platform");
            if (g.Plane == "xy")
            {
                Merge(g, i => CellKeySide(g, i), (key, r) =>
                {
                    double cs = g.CellSize;
                    bool one = key == 2, hz = key == 3;
                    double h = one ? cs * 0.25 : r.H * cs;
                    double top = g.Origin.Y + (r.Y + r.H) * cs;
                    map.Graybox.Add(Box(one ? "platform" : hz ? "hazard" : "wall", new Vec3(g.Origin.X + (r.X + r.W * 0.5) * cs, top - h / 2, g.Origin.Z), new Vec3(r.W * cs, h, cs), null));
                });
                return;
            }
            string[] room = new string[g.Cells.Length];
            for (int i = 0; i < room.Length; i++) room[i] = g.Room != null && g.Room[i] >= 0 && g.Room[i] < map.Graph.Nodes.Count ? map.Graph.Nodes[g.Room[i]].Id : null;
            Func<int, int> lvl = i => g.Level == null ? 0 : g.Level[i];
            // floors (also under doors and pillars)
            Merge(g, i => { int c = g.Cells[i]; return CellType.IsOpen(c) || c == CellType.Pillar ? 1 + (lvl(i) + 4096) * 512 + (g.Room[i] + 1) + (c == CellType.Hazard ? 1 << 24 : 0) : 0; }, (key, r) =>
            {
                int i = g.Idx(r.X, r.Y);
                double y = g.Origin.Y + lvl(i) * g.LevelStep;
                string kind = g.Cells[i] == CellType.Hazard ? "hazard" : g.Room[i] < 0 && lvl(i) != 0 ? "stair" : "floor";
                map.Graybox.Add(Box(kind, Mid(g, r, y - FloorThickness / 2), new Vec3(r.W * g.CellSize, FloorThickness, r.H * g.CellSize), room[i]));
            });
            // walls and pillars span from the lowest neighbouring floor to wallHeight above the highest
            var lo = new int[g.Cells.Length]; var hi = new int[g.Cells.Length];
            for (int y = 0; y < g.Height; y++) for (int x = 0; x < g.Width; x++)
            {
                int i = g.Idx(x, y); lo[i] = int.MaxValue; hi[i] = int.MinValue;
                if (g.Cells[i] == CellType.Pillar) { lo[i] = hi[i] = lvl(i); continue; }
                if (g.Cells[i] != CellType.Wall) continue;
                for (int d = 0; d < 8; d++) { int nx = x + Dirs.X8[d], ny = y + Dirs.Y8[d]; if (!g.Open(nx, ny)) continue; int l = lvl(g.Idx(nx, ny)); lo[i] = Math.Min(lo[i], l); hi[i] = Math.Max(hi[i], l); }
            }
            Merge(g, i => lo[i] == int.MaxValue ? 0 : 1 + (lo[i] + 512) * 2048 * 2 + (hi[i] + 512) * 2 + (g.Cells[i] == CellType.Pillar ? 1 : 0), (key, r) =>
            {
                int i = g.Idx(r.X, r.Y);
                double y0 = g.Origin.Y + lo[i] * g.LevelStep - FloorThickness, y1 = g.Origin.Y + hi[i] * g.LevelStep + wallHeight;
                bool pillar = g.Cells[i] == CellType.Pillar;
                map.Graybox.Add(Box(pillar ? "pillar" : "wall", Mid(g, r, (y0 + y1) / 2), new Vec3(r.W * g.CellSize, y1 - y0, r.H * g.CellSize), pillar ? room[i] : null));
            });
            // closed doors are separate, removable solids
            var done = new HashSet<string>();
            foreach (var d in g.Doors)
            {
                if (d.Kind != "locked" && d.Kind != "secret") continue;
                string k = d.Edge + d.Kind;
                if (!done.Add(k)) continue;
                int x0 = int.MaxValue, x1 = int.MinValue, z0 = int.MaxValue, z1 = int.MinValue;
                foreach (var o in g.Doors) if (o.Edge == d.Edge && o.Kind == d.Kind) { x0 = Math.Min(x0, o.X); x1 = Math.Max(x1, o.X); z0 = Math.Min(z0, o.Y); z1 = Math.Max(z1, o.Y); }
                var r = new RectI(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
                double y = g.FloorY(x0, z0);
                bool alongX = r.W >= r.H;
                double thick = g.CellSize * 0.4;
                var b = Box("door", Mid(g, r, y + wallHeight / 2), new Vec3(alongX ? r.W * g.CellSize : thick, wallHeight, alongX ? thick : r.H * g.CellSize), null);
                b.Edge = d.Edge;
                map.Graybox.Add(b);
            }
        }

        private static int CellKeySide(GridData g, int i)
        {
            int c = g.Cells[i];
            return c == CellType.Wall || c == CellType.Pillar ? 1 : c == CellType.OneWay ? 2 : c == CellType.Hazard ? 3 : 0;
        }

        private static Vec3 Mid(GridData g, RectI r, double y) { return new Vec3(g.Origin.X + (r.X + r.W * 0.5) * g.CellSize, y, g.Origin.Z + (r.Y + r.H * 0.5) * g.CellSize); }
        private static GrayBox Box(string kind, Vec3 c, Vec3 s, string room) { return new GrayBox { Kind = kind, Center = c.Rounded(), Size = s.Rounded(), Room = room }; }

        /// <summary>Greedy rectangles over equal non-zero keys, scanning rows then columns.</summary>
        public static void Merge(GridData g, Func<int, int> key, Action<int, RectI> emit)
        {
            int w = g.Width, h = g.Height;
            var k = new int[w * h];
            for (int i = 0; i < k.Length; i++) k[i] = key(i);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int v = k[y * w + x];
                if (v == 0) continue;
                int rw = 1; while (x + rw < w && k[y * w + x + rw] == v) rw++;
                int rh = 1;
                while (y + rh < h)
                {
                    bool same = true;
                    for (int i = 0; i < rw && same; i++) same = k[(y + rh) * w + x + i] == v;
                    if (!same) break;
                    rh++;
                }
                for (int b = 0; b < rh; b++) for (int a = 0; a < rw; a++) k[(y + b) * w + x + a] = 0;
                emit(v, new RectI(x, y, rw, rh));
            }
        }

        public static void FromPlatforms(MapData map)
        {
            foreach (var p in map.Platforms)
                map.Graybox.Add(new GrayBox { Kind = "platform", Center = new Vec3(p.Top.X, p.Top.Y - p.Size.Y / 2, p.Top.Z).Rounded(), Size = p.Size, Room = null });
        }

        public static void Bounds(MapData map)
        {
            if (map.Graybox.Count == 0) return;
            double x0 = 1e9, y0 = 1e9, z0 = 1e9, x1 = -1e9, y1 = -1e9, z1 = -1e9;
            foreach (var b in map.Graybox)
            {
                x0 = Math.Min(x0, b.Center.X - b.Size.X / 2); x1 = Math.Max(x1, b.Center.X + b.Size.X / 2);
                y0 = Math.Min(y0, b.Center.Y - b.Size.Y / 2); y1 = Math.Max(y1, b.Center.Y + b.Size.Y / 2);
                z0 = Math.Min(z0, b.Center.Z - b.Size.Z / 2); z1 = Math.Max(z1, b.Center.Z + b.Size.Z / 2);
            }
            map.BoundsMin = new Vec3(x0, y0, z0).Rounded(); map.BoundsMax = new Vec3(x1, y1, z1).Rounded();
        }
    }
}
