using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    /// <summary>Top-down (or side) schematic. North (+Z) is up. Routes of playtest runs can be drawn on top.</summary>
    public static class PreviewRenderer
    {
        private static double[] C(int rgb) { return new[] { ((rgb >> 16) & 255) / 255.0, ((rgb >> 8) & 255) / 255.0, (rgb & 255) / 255.0 }; }
        public static readonly SortedDictionary<string, double[]> RoleColors = new SortedDictionary<string, double[]>(StringComparer.Ordinal)
        { { "start", C(0x2F7D4F) }, { "combat", C(0x7A3B3B) }, { "elite", C(0x96402A) }, { "boss", C(0xA3202F) }, { "explore", C(0x3D5A73) }, { "puzzle", C(0x5B4A8A) }, { "shop", C(0x8A7430) }, { "treasure", C(0xA38524) }, { "secret", C(0x4F3D66) }, { "rest", C(0x2F7473) }, { "key", C(0x8F6A2B) }, { "goal", C(0x2A8F6F) }, { "section", C(0x44505C) }, { "landmark", C(0x4E6B8A) } };
        private static readonly double[] White = C(0xF2F2F2), Cyan = C(0x36C5F0), Red = C(0xFF5A4F), Gold = C(0xFFD24A), Green = C(0x57D98A), Violet = C(0xB48CFF), Grey = C(0x9AA3AD), Black = C(0x0B0C0F);

        public static byte[] Render(MapData map, PlaytestReport play = null, int size = 1100)
        {
            if (map.CubeWorld != null) return Cube(map, size); bool side = map.Grid != null && map.Grid.Plane == "xy";
            double x0, z0, x1, z1;
            if (map.Grid != null) { x0 = map.Grid.Origin.X; z0 = side ? map.Grid.Origin.Y : map.Grid.Origin.Z; x1 = x0 + map.Grid.Width * map.Grid.CellSize; z1 = z0 + map.Grid.Height * map.Grid.CellSize; }
            else if (map.Terrain != null) { x0 = map.Terrain.Origin.X; z0 = map.Terrain.Origin.Z; x1 = x0 + (map.Terrain.Resolution - 1) * map.Terrain.Spacing; z1 = z0 + (map.Terrain.Resolution - 1) * map.Terrain.Spacing; }
            else { x0 = map.BoundsMin.X - 2; z0 = map.BoundsMin.Z - 2; x1 = map.BoundsMax.X + 2; z1 = map.BoundsMax.Z + 2; }
            double s = (size - 20) / Math.Max(1, Math.Max(x1 - x0, z1 - z0)); s = side ? Math.Max(s, 6) : s; int W = Math.Min(4000, (int)((x1 - x0) * s) + 20), H = Math.Min(4000, (int)((z1 - z0) * s) + 20); var r = new Raster(W, H); Func<double, double> X = v => 10 + (v - x0) * s, Y = v => H - 10 - (v - z0) * s; Func<Vec3, double> V = p => side ? p.Y : p.Z;
            if (map.Grid != null) Grid(map, r, X, Y, s, side); else if (map.Terrain != null) Terrain(map, r, X, Y, s); else if (map.Voxels != null) Voxel(map, r, X, Y, s); else if (map.Platforms != null) Platforms(map, r, X, Y, s);
            if (map.Grid == null || map.Grid.Plane == "xz") foreach (var e in map.Graph.Edges) if (map.Terrain != null || map.Voxels != null || (map.Grid != null && map.MapType == MapTypes.Cave)) { var a = map.Graph.Node(e.From); var b = map.Graph.Node(e.To); if (e.Path != null && e.Path.Count > 1) for (int i = 1; i < e.Path.Count; i++) r.Line(X(e.Path[i - 1].X), Y(e.Path[i - 1].Z), X(e.Path[i].X), Y(e.Path[i].Z), 2, Gold, 0.6); else r.Line(X(a.Center.X), Y(a.Center.Z), X(b.Center.X), Y(b.Center.Z), 2, Gold, 0.35); }
            if (play != null) foreach (var run in play.Runs.Where(k => k.Bot == "goal_runner" || k.Bot == "course")) for (int i = 1; i < run.Trace.Count; i++) if (Vec3.Distance(run.Trace[i - 1], run.Trace[i]) < 40) r.Line(X(run.Trace[i - 1].X), Y(V(run.Trace[i - 1])), X(run.Trace[i].X), Y(V(run.Trace[i])), 2.4, Cyan, 0.75);
            foreach (var p in map.Placements.OrderBy(p => Kinds.IsDecoration(p.Kind) ? 0 : 1)) Mark(r, p, X(p.Position.X), Y(V(p.Position)), s);
            return r.Png();
        }

        private static void Mark(Raster r, Placement p, double x, double y, double s)
        {
            double k = Math.Max(3.2, Math.Min(9, s * 0.55));
            switch (p.Kind)
            {
                case Kinds.Vegetation: r.Disc(x, y, Math.Max(0.8, p.Radius * s * 1.2), C(0x1F5A2E), 0.6); return; case Kinds.Prop: r.Disc(x, y, Math.Max(1, p.Radius * s), p.Blocks ? C(0x8C7B62) : C(0x6A6256), 0.85); return; case Kinds.Decal: return; case Kinds.Light: r.Disc(x, y, Math.Max(1.5, s * 0.2), C(0xFF9A3D)); return;
                case Kinds.Landmark: r.Disc(x, y, k * 1.3, Black); r.Disc(x, y, k * 1.05, C(0x8FD0FF)); return; case Kinds.PlayerSpawn: r.Disc(x, y, k * 1.5, Black); r.Disc(x, y, k * 1.25, Green); r.Disc(x, y, k * 0.5, White); return; case Kinds.Goal: r.Disc(x, y, k * 1.5, Black); r.Disc(x, y, k * 1.25, White); r.Disc(x, y, k * 0.6, Red); return;
                case Kinds.Enemy: r.Disc(x, y, k * 0.85, Black); r.Disc(x, y, k * 0.65, Red); return; case Kinds.Boss: r.Disc(x, y, Math.Max(k * 1.8, p.Radius * s), Black); r.Disc(x, y, Math.Max(k * 1.8, p.Radius * s) - 2, C(0xFF2D3F)); return; case Kinds.Treasure: r.Rect(x - k, y - k, x + k, y + k, Black); r.Rect(x - k + 1.5, y - k + 1.5, x + k - 1.5, y + k - 1.5, Gold); return;
                case Kinds.Key: r.Disc(x, y, k * 1.2, Black); r.Disc(x, y, k, Gold); r.Disc(x, y, k * 0.45, Black); return; case Kinds.Checkpoint: r.Disc(x, y, k * 1.1, Black); r.Disc(x, y, k * 0.9, C(0x36E0C8)); return; case Kinds.Shop: r.Rect(x - k * 1.2, y - k * 1.2, x + k * 1.2, y + k * 1.2, Black); r.Rect(x - k, y - k, x + k, y + k, Green); return; case Kinds.Puzzle: r.Rect(x - k * 0.8, y - k * 0.8, x + k * 0.8, y + k * 0.8, Violet); return; case Kinds.Trap: r.Line(x - k * 0.6, y - k * 0.6, x + k * 0.6, y + k * 0.6, 2, Red); r.Line(x - k * 0.6, y + k * 0.6, x + k * 0.6, y - k * 0.6, 2, Red); return; default: r.Disc(x, y, k * 0.5, Grey); return;
            }
        }

        private static void Grid(MapData map, Raster r, Func<double, double> X, Func<double, double> Y, double s, bool side)
        {
            var g = map.Grid; double cs = g.CellSize; int max = g.Level == null ? 0 : g.Level.Max(); double oz = side ? g.Origin.Y : g.Origin.Z; bool tiles = map.MapType == MapTypes.TilemapWfc && g.TileNames != null;
            for (int y = 0; y < g.Height; y++) for (int x = 0; x < g.Width; x++)
            {
                int i = g.Idx(x, y), c = g.Cells[i]; if (c == CellType.Void && !tiles) continue; double[] col; double lift = max > 0 && g.Level != null ? 0.75 + 0.45 * g.Level[i] / max : 1;
                switch (c)
                {
                    case CellType.Wall: col = side ? C(0x565E69) : C(0x23262C); break; case CellType.Pillar: col = C(0x5A5F69); break; case CellType.Door: col = C(0xB08A4A); foreach (var d in g.Doors) if (d.X == x && d.Y == y) { if (d.Kind == "locked") col = C(0xFF8C1A); else if (d.Kind == "secret") col = C(0xB45CFF); else if (d.Kind == "gate") col = C(0xD94A4A); break; } break;
                    case CellType.Hazard: col = C(0xC2452D); break; case CellType.Water: col = C(0x2C6EA6); break; case CellType.OneWay: col = C(0xA98B5D); break; case CellType.Ladder: col = C(0xC9A66B); break;
                    default: double[] rc; int ri = g.Room == null ? -1 : g.Room[i]; col = side ? C(0x1B2430) : ri >= 0 && ri < map.Graph.Nodes.Count && RoleColors.TryGetValue(map.Graph.Nodes[ri].Role ?? "", out rc) ? rc : C(0x4A4F57); col = new[] { col[0] * lift, col[1] * lift, col[2] * lift }; break;
                }
                if (tiles && g.Tiles[i] >= 0) col = TileColor(g.TileNames[g.Tiles[i]], c);
                r.Rect(X(g.Origin.X + x * cs), Y(oz + (y + 1) * cs), X(g.Origin.X + (x + 1) * cs), Y(oz + y * cs), col);
            }
        }
        private static double[] TileColor(string n, int cell)
        {
            if (n.Contains("deep")) return C(0x1F4E7D); if (n.Contains("water")) return C(0x2C6EA6); if (n.Contains("sand")) return C(0xD9C27E); if (n.Contains("forest") || n.Contains("tree")) return C(0x2F6B3A); if (n.Contains("grass")) return C(0x6FA84F); if (n.Contains("rock") || n.Contains("mountain")) return C(0x7A7A7A); return CellType.IsOpen(cell) ? C(0x6D7480) : C(0x23262C);
        }

        public static double[] BiomeColor(string b)
        {
            b = b ?? ""; if (b.Contains("snow")) return C(0xE8EEF4); if (b.Contains("rock") || b.Contains("mountain")) return C(0x85817B); if (b.Contains("forest")) return C(0x3F6E3A); if (b.Contains("beach") || b.Contains("sand") || b.Contains("desert")) return C(0xD8C48A); if (b.Contains("river") || b.Contains("water") || b.Contains("lake") || b.Contains("ocean") || b.Contains("sea")) return C(0x3E7FB1); if (b.Contains("meadow") || b.Contains("plains") || b.Contains("grass")) return C(0x86A653); if (b.Contains("swamp")) return C(0x55613A); if (b.Contains("volcan")) return C(0x5A2A22); if (b.Contains("crystal")) return C(0x7FC7D9); return C(0x7D8B5A);
        }

        private static void Terrain(MapData map, Raster r, Func<double, double> X, Func<double, double> Y, double s)
        {
            var t = map.Terrain; double a = t.Origin.X, b = t.Origin.Z, len = (t.Resolution - 1) * t.Spacing;
            for (int py = 10; py < r.H - 10; py++) for (int px = 10; px < r.W - 10; px++)
            {
                double wx = a + (px - 10) / s, wz = b + (r.H - 10 - py) / s; int ix = Num.Clamp((int)Math.Floor((wx - a) / t.Spacing + 0.5), 0, t.Resolution - 1), iz = Num.Clamp((int)Math.Floor((wz - b) / t.Spacing + 0.5), 0, t.Resolution - 1), i = iz * t.Resolution + ix; double h = t.Sample(wx, wz), e = t.Spacing, dx = (t.Sample(wx + e, wz) - t.Sample(wx - e, wz)) / (2 * e), dz = (t.Sample(wx, wz + e) - t.Sample(wx, wz - e)) / (2 * e), sh = Num.Clamp((0.55 * -dx * -1 + 0.55 * -dz + 0.75) / Math.Sqrt(1 + dx * dx + dz * dz) * 1.15, 0.35, 1.3);
                double[] c = BiomeColor(t.Biomes == null ? "" : t.BiomeNames[t.Biomes[i]]); double wet = t.WaterLevel - (h - t.Origin.Y); if (wet > 0) { double k = Num.Clamp01(wet / 8); c = new[] { 0.24 - 0.14 * k, 0.50 - 0.22 * k, 0.69 - 0.22 * k }; sh = 1; } else if (t.River != null && t.River[i] == 1) { c = C(0x4A8FC4); sh = 1; } else if (t.Trail != null && t.Trail[i] == 1) c = C(0xC79A5B); r.Set(px, py, c[0] * sh, c[1] * sh, c[2] * sh);
            }
        }

        private static void Voxel(MapData map, Raster r, Func<double, double> X, Func<double, double> Y, double s)
        {
            var v = map.Voxels; var vol = VoxelVolume.From(v); int nx = v.SizeX(), nz = v.SizeZ(), ny = v.SizeY(); var top = new int[nx * nz]; var pal = new int[nx * nz];
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++) { int y = ny - 1; while (y > 0 && vol.Get(x, y, z) == 0) y--; top[z * nx + x] = y; pal[z * nx + x] = vol.Get(x, y, z); }
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++) { int i = z * nx + x; string n = v.Palette[pal[i]]; double[] c = VoxelColor(n); double sh = 0.7 + 0.5 * top[i] / ny + 0.06 * Num.Clamp(top[i] - top[z * nx + Math.Max(0, x - 1)], -2, 2) + 0.05 * Num.Clamp(top[i] - top[Math.Min(nz - 1, z + 1) * nx + x], -2, 2); double w = v.VoxelSize; r.Rect(X(v.Origin.X + x * w), Y(v.Origin.Z + (z + 1) * w), X(v.Origin.X + (x + 1) * w), Y(v.Origin.Z + z * w), new[] { c[0] * sh, c[1] * sh, c[2] * sh }); }
        }
        public static double[] VoxelColor(string n)
        {
            if (n.Contains("water")) return C(0x3C78B4); if (n.Contains("snow") || n.Contains("ice")) return C(0xE6EDF5); if (n.Contains("leaves") || n.Contains("needle")) return C(0x3B7A3A); if (n.Contains("log") || n.Contains("wood")) return C(0x6B4A2B); if (n.Contains("grass")) return n.Contains("forest") ? C(0x4F8A3D) : C(0x82AD4C); if (n.Contains("sand")) return C(0xD9C78B); if (n.Contains("dirt")) return C(0x7A5836); if (n.Contains("ore") || n.Contains("coal") || n.Contains("iron") || n.Contains("gold")) return C(0xB08B4F); return C(0x7F8288);
        }

        private static void Platforms(MapData map, Raster r, Func<double, double> X, Func<double, double> Y, double s)
        {
            double lo = map.Platforms.Min(p => p.Top.Y), hi = map.Platforms.Max(p => p.Top.Y);
            foreach (var p in map.Platforms.OrderBy(p => p.Top.Y)) { double t = (p.Top.Y - lo) / Math.Max(1, hi - lo); double[] c = p.Kind == "checkpoint" ? C(0x36B5A2) : p.Kind == "goal" ? C(0xF2F2F2) : p.Kind == "start" ? Green : p.Technique == "double_jump" ? C(0x7C6BD6) : p.Technique == "dash_jump" ? C(0xE08A3A) : p.Technique == "double_dash_jump" ? C(0xD9503F) : C(0x6E7B8C); double k = 0.6 + 0.4 * t; r.Rect(X(p.Top.X - p.Size.X / 2) - 1, Y(p.Top.Z + p.Size.Z / 2) - 1, X(p.Top.X + p.Size.X / 2) + 1, Y(p.Top.Z - p.Size.Z / 2) + 1, Black); r.Rect(X(p.Top.X - p.Size.X / 2), Y(p.Top.Z + p.Size.Z / 2), X(p.Top.X + p.Size.X / 2), Y(p.Top.Z - p.Size.Z / 2), new[] { c[0] * k, c[1] * k, c[2] * k }); }
        }

        /// <summary>Unfolded cube: rows are faces +Y -Y +X -X +Z -Z, each n x n.</summary>
        private static byte[] Cube(MapData map, int size)
        {
            var c = map.CubeWorld; int n = c.SlotsPerFace, cell = size / (3 * n + 2); var r = new Raster(cell * (3 * n + 2), cell * (2 * n + 1)); var spawn = map.Graph.First(Roles.Start);
            for (int i = 0; i < c.Slots.Count; i++)
            {
                var s = c.Slots[i]; double x = (s.Face % 3) * (n * cell + cell * 0.5) + cell * 0.5 + s.U * cell, y = (s.Face / 3) * (n * cell + cell * 0.5) + cell * 0.25 + (n - 1 - s.V) * cell, m = cell / 2.0; r.Rect(x + 1, y + 1, x + cell - 1, y + cell - 1, BiomeColor(s.Biome));
                for (int k = 0; k < 4; k++) if (s.Sockets[k] == 1) { int dx = k == 0 ? 1 : k == 2 ? -1 : 0, dy = k == 1 ? -1 : k == 3 ? 1 : 0; r.Line(x + m, y + m, x + m + dx * m * 0.9, y + m + dy * m * 0.9, cell * 0.12, s.Linked[k] == 1 ? White : C(0x8A2B2B)); }
                if (s.HasCoreGate) { r.Disc(x + m, y + m, cell * 0.24, Black); r.Disc(x + m, y + m, cell * 0.18, c.CoreOpen ? Gold : Red); } if (spawn != null && spawn.Id == s.Id) r.Disc(x + m, y + m, cell * 0.16, Green);
            }
            return r.Png();
        }
    }
}
