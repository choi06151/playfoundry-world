using System;
using UnityEngine;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    /// <summary>Quick top-down (or side) picture of a map without building it. Used by the editor window.</summary>
    public static class MapPreview
    {
        public static Texture2D Render(MapData map, int size = 512)
        {
            var style = StylePalette.For(map.Theme, map.ArtStyle);
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, name = "WorldStudioPreview" };
            var px = new Color[size * size];
            Color bg = new Color(0.09f, 0.1f, 0.12f);
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            Vec3 lo = map.BoundsMin, hi = map.BoundsMax; bool side = map.Grid != null && map.Grid.Plane == "xy";
            if (map.Grid != null) { lo = map.Grid.Origin; hi = new Vec3(lo.X + map.Grid.Width * map.Grid.CellSize, side ? lo.Y + map.Grid.Height * map.Grid.CellSize : hi.Y, side ? 0 : lo.Z + map.Grid.Height * map.Grid.CellSize); }
            else if (map.Terrain != null) { lo = map.Terrain.Origin; double s = (map.Terrain.Resolution - 1) * map.Terrain.Spacing; hi = new Vec3(lo.X + s, hi.Y, lo.Z + s); }
            else if (map.Voxels != null) { lo = map.Voxels.Origin; hi = new Vec3(lo.X + map.Voxels.SizeX() * map.Voxels.VoxelSize, hi.Y, lo.Z + map.Voxels.SizeZ() * map.Voxels.VoxelSize); }
            double y0 = side ? lo.Y : lo.Z, y1 = side ? hi.Y : hi.Z, span = Math.Max(1, Math.Max(hi.X - lo.X, y1 - y0)) * 1.04;
            double ox = (lo.X + hi.X - span) / 2, oy = (y0 + y1 - span) / 2, step = span / size;
            VoxelWorld vw = map.Voxels != null ? new VoxelWorld(map.Voxels) : null;

            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    double x = ox + (i + 0.5) * step, y = oy + (j + 0.5) * step; Color c = bg;
                    if (map.Grid != null)
                    {
                        int gx = (int)Math.Floor((x - map.Grid.Origin.X) / map.Grid.CellSize), gy = (int)Math.Floor((y - y0) / map.Grid.CellSize);
                        if (map.Grid.In(gx, gy)) c = CellColor(map, style, gx, gy, bg);
                    }
                    else if (map.Terrain != null)
                    {
                        var h = map.Terrain; int sx = (int)Math.Round((x - lo.X) / h.Spacing), sz = (int)Math.Round((y - lo.Z) / h.Spacing);
                        if (sx >= 0 && sz >= 0 && sx < h.Resolution && sz < h.Resolution)
                        {
                            int k = sz * h.Resolution + sx;
                            c = style.Natural(h.Biomes != null && h.BiomeNames != null ? h.BiomeNames[h.Biomes[k]] : "grass");
                            float shade = 0.85f + (float)((h.At(sx + 1, sz) - h.At(sx - 1, sz)) / h.Spacing) * -0.35f + (float)(h.Heights[k] / Math.Max(1, h.MaxHeight)) * 0.3f;
                            if (h.Trail != null && h.Trail[k] != 0) c = style.Natural("trail");
                            if (h.Heights[k] < h.WaterLevel || (h.River != null && h.River[k] != 0)) c = style[Slot.Water];
                            c *= Mathf.Clamp(shade, 0.4f, 1.4f); c.a = 1;
                        }
                    }
                    else if (vw != null)
                    {
                        int sx = (int)Math.Floor((x - lo.X) / map.Voxels.VoxelSize), sz = (int)Math.Floor((y - lo.Z) / map.Voxels.VoxelSize);
                        if (sx >= 0 && sz >= 0 && sx < vw.SX && sz < vw.SZ) for (int k = vw.SY - 1; k >= 0; k--) { int v = vw.Get(sx, k, sz); if (v == 0) continue; c = style.Natural(map.Voxels.Palette[v]) * (0.55f + 0.7f * k / vw.SY); c.a = 1; break; }
                    }
                    px[j * size + i] = c;
                }
            if (map.Grid == null && map.Terrain == null && vw == null)
            {
                foreach (var b in map.Graybox) Box(px, size, (b.Center.X - ox) / step, (b.Center.Z - oy) / step, b.Size.X / step / 2, b.Size.Z / step / 2, b.Kind == "wall" ? style[Slot.Wall] : style[Slot.Floor]);
                if (map.Platforms != null) foreach (var p in map.Platforms) Box(px, size, (p.Top.X - ox) / step, (p.Top.Z - oy) / step, p.Size.X / step / 2, p.Size.Z / step / 2, p.Kind == "goal" ? style[Slot.Gold] : p.Kind == "checkpoint" ? style[Slot.Npc] : style[Slot.Platform]);
                if (map.CubeWorld != null) foreach (var s in map.CubeWorld.Slots) if (s.Face == 0) Box(px, size, (s.Position.X - ox) / step, (s.Position.Z - oy) / step, map.CubeWorld.SlotSize * 0.48 / step, map.CubeWorld.SlotSize * 0.48 / step, style.Natural(s.Biome));
            }
            foreach (var p in map.Placements)
            {
                if (Kinds.IsDecoration(p.Kind) && p.Kind != Kinds.Landmark) continue;
                Dot(px, size, (p.Position.X - ox) / step, ((side ? p.Position.Y : p.Position.Z) - oy) / step, p.Kind == Kinds.Boss ? 6 : 3, KindColor(p.Kind));
            }
            Dot(px, size, (map.Spawn.X - ox) / step, ((side ? map.Spawn.Y : map.Spawn.Z) - oy) / step, 6, new Color(0.3f, 0.9f, 1f));
            Dot(px, size, (map.Goal.X - ox) / step, ((side ? map.Goal.Y : map.Goal.Z) - oy) / step, 6, new Color(1f, 0.85f, 0.2f));
            t.SetPixels(px); t.Apply(false);
            return t;
        }

        public static Color KindColor(string kind)
        {
            switch (kind)
            {
                case Kinds.Enemy: return new Color(0.95f, 0.35f, 0.3f); case Kinds.Boss: return new Color(0.85f, 0.1f, 0.25f);
                case Kinds.Treasure: case Kinds.Key: return new Color(1f, 0.8f, 0.2f); case Kinds.Shop: case Kinds.Npc: return new Color(0.4f, 0.65f, 1f);
                case Kinds.Trap: return new Color(1f, 0.5f, 0.1f); case Kinds.Landmark: return Color.white; default: return new Color(0.7f, 0.5f, 1f);
            }
        }

        private static Color CellColor(MapData m, StylePalette s, int x, int y, Color bg)
        {
            float k = m.Grid.Level != null ? 1 + m.Grid.Level[m.Grid.Idx(x, y)] * 0.03f : 1; Color c;
            switch (m.Grid.At(x, y))
            {
                case CellType.Floor: c = s[Slot.Floor]; break; case CellType.Wall: c = s[Slot.Wall] * 0.55f; break; case CellType.Door: c = s[Slot.Gold]; break;
                case CellType.Hazard: c = s[Slot.GlowDanger]; break; case CellType.Water: c = s[Slot.Water]; break; case CellType.OneWay: case CellType.Ladder: c = s[Slot.Wood]; break;
                case CellType.Pillar: c = s[Slot.StoneDark]; break; default: return bg;
            }
            c *= k; c.a = 1; return c;
        }
        private static void Box(Color[] px, int n, double cx, double cy, double hx, double hy, Color c) { for (int y = Math.Max(0, (int)(cy - hy)); y < Math.Min(n, cy + hy); y++) for (int x = Math.Max(0, (int)(cx - hx)); x < Math.Min(n, cx + hx); x++) px[y * n + x] = c; }
        private static void Dot(Color[] px, int n, double cx, double cy, int r, Color c) { for (int y = -r - 1; y <= r + 1; y++) for (int x = -r - 1; x <= r + 1; x++) { int a = (int)cx + x, b = (int)cy + y, d = x * x + y * y; if (a < 0 || b < 0 || a >= n || b >= n || d > (r + 1) * (r + 1)) continue; px[b * n + a] = d <= r * r ? c : Color.black; } }
    }
}
