using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>One rule of a Unity RuleTile (or any engine's equivalent).</summary>
    public sealed class RuleTileRule
    {
        public string Tile { get; set; }
        /// <summary>8 entries clockwise from north: N, NE, E, SE, S, SW, W, NW. 0 any, 1 same, 2 not same. North is +y of the grid.</summary>
        public int[] Neighbors { get; set; }
    }

    /// <summary>
    /// Resolves <see cref="GridData.Tiles"/> from <see cref="GridData.Cells"/>.
    /// Masks are 8-bit, clockwise from north: N=1, NE=2, E=4, SE=8, S=16, SW=32, W=64, NW=128, north = +y.
    /// A corner bit only counts when both edges next to it are set, which leaves 47 distinct "blob" shapes.
    /// Tile names:
    ///   wall_blob_{mask}        neighbours that are also wall (Void and the outside count as wall in top-down maps, as air in side view)
    ///   floor_0..3              floor with floor all around, deterministic variation by position
    ///   floor_edge_{mask}       floor touching a non-floor cell; mask = neighbours that are walkable
    ///   door_h / door_v         door in a horizontal wall (walk north-south) / in a vertical wall (walk east-west)
    ///   water_blob_{mask}, hazard_0..1, pillar, ladder, ladder_top, oneway_l|m|r|single
    /// Style "wang" uses the 16 edge-only masks (N=1, E=2, S=4, W=8) as wall_wang_{mask}; "plain" uses wall / floor.
    /// </summary>
    public static class AutoTiler
    {
        public const int N = 1, NE = 2, E = 4, SE = 8, S = 16, SW = 32, W = 64, NW = 128;
        /// <summary>Neighbour offsets in mask bit order.</summary>
        public static readonly int[] DX = { 0, 1, 1, 1, 0, -1, -1, -1 };
        public static readonly int[] DY = { 1, 1, 0, -1, -1, -1, 0, 1 };

        private static readonly int[] _blobMasks = MakeBlobMasks();
        /// <summary>The 47 reduced masks in ascending order.</summary>
        public static IReadOnlyList<int> BlobMasks { get { return _blobMasks; } }

        /// <summary>Drops corner bits whose two adjacent edges are not both set.</summary>
        public static int Reduce(int mask)
        {
            if ((mask & (N | E)) != (N | E)) mask &= ~NE;
            if ((mask & (S | E)) != (S | E)) mask &= ~SE;
            if ((mask & (S | W)) != (S | W)) mask &= ~SW;
            if ((mask & (N | W)) != (N | W)) mask &= ~NW;
            return mask;
        }

        private static int[] MakeBlobMasks()
        {
            var l = new List<int>();
            for (int m = 0; m < 256; m++) if (Reduce(m) == m) l.Add(m);
            return l.ToArray();
        }

        /// <summary>Reduced mask of the neighbours of (x,y) for which <paramref name="same"/> holds. The predicate also gets coordinates outside the grid.</summary>
        public static int BlobMask(int x, int y, Func<int, int, bool> same)
        {
            int m = 0;
            for (int i = 0; i < 8; i++) if (same(x + DX[i], y + DY[i])) m |= 1 << i;
            return Reduce(m);
        }

        /// <param name="style">"wang", "plain", anything else (including null, "autotile" and "wfc") = blob.</param>
        public static void Apply(GridData grid, string style)
        {
            bool side = grid.Plane == "xy", wang = style == "wang", plain = style == "plain";
            Func<int, int, bool> wall = (x, y) =>
            {
                if (!grid.In(x, y)) return !side || x < 0 || x >= grid.Width || y < 0;
                int c = grid.At(x, y);
                return c == CellType.Wall || (!side && c == CellType.Void);
            };
            Func<int, int, bool> floor = (x, y) =>
            {
                int c = grid.At(x, y);
                return CellType.IsOpen(c) || c == CellType.OneWay || c == CellType.Ladder;
            };
            Func<int, int, bool> water = (x, y) => !grid.In(x, y) || grid.At(x, y) == CellType.Water;

            var names = new TileNameTable();
            var tiles = new int[grid.Width * grid.Height];
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                {
                    string name = null;
                    int h = (int)(Hash.Combine((ulong)(uint)x, (ulong)(uint)y) % 100);
                    switch (grid.Cells[grid.Idx(x, y)])
                    {
                        case CellType.Wall:
                            name = plain ? "wall" : wang ? "wall_wang_" + WangTiler.EdgeMask(x, y, wall) : "wall_blob_" + BlobMask(x, y, wall);
                            break;
                        case CellType.Floor:
                            int f = plain || wang ? 255 : BlobMask(x, y, floor);
                            name = plain ? "floor" : f != 255 ? "floor_edge_" + f : "floor_" + (h < 70 ? 0 : h < 85 ? 1 : h < 95 ? 2 : 3);
                            break;
                        case CellType.Door:
                            // The passage runs along the axis that is open on both sides; walls on E and W mean a horizontal wall.
                            bool ew = wall(x - 1, y) || wall(x + 1, y), ns = wall(x, y - 1) || wall(x, y + 1);
                            if (ew == ns) { ew = !(floor(x - 1, y) && floor(x + 1, y)) || (floor(x, y - 1) && floor(x, y + 1)); }
                            name = ew ? "door_h" : "door_v";
                            break;
                        case CellType.Hazard: name = "hazard_" + (h & 1); break;
                        case CellType.Water: name = plain ? "water" : wang ? "water_wang_" + WangTiler.EdgeMask(x, y, water) : "water_blob_" + BlobMask(x, y, water); break;
                        case CellType.Pillar: name = "pillar"; break;
                        case CellType.Ladder: name = grid.At(x, y + 1) == CellType.Ladder ? "ladder" : "ladder_top"; break;
                        case CellType.OneWay:
                            bool l = grid.At(x - 1, y) == CellType.OneWay, r = grid.At(x + 1, y) == CellType.OneWay;
                            name = l && r ? "oneway_m" : l ? "oneway_r" : r ? "oneway_l" : "oneway_single";
                            break;
                    }
                    tiles[grid.Idx(x, y)] = name == null ? -1 : names.Index(name);
                }
            grid.Tiles = tiles;
            grid.TileNames = names.Names;
        }

        /// <summary>
        /// The 47 mutually exclusive rules that reproduce <c>{prefix}{mask}</c> in an engine-side rule tile.
        /// Prefixes used by <see cref="Apply"/>: "wall_blob_", "floor_edge_" (mask 255 is replaced by floor_0..3 there), "water_blob_".
        /// </summary>
        public static List<RuleTileRule> RuleTile(string prefix = "wall_blob_")
        {
            var rules = new List<RuleTileRule>();
            // Most specific first, which is also how rule tiles are normally ordered.
            for (int i = _blobMasks.Length - 1; i >= 0; i--)
            {
                int m = _blobMasks[i];
                var n = new int[8];
                for (int b = 0; b < 8; b++)
                {
                    bool corner = (b & 1) == 1;
                    bool counts = !corner || ((m & (1 << (b - 1))) != 0 && (m & (1 << ((b + 1) & 7))) != 0);
                    n[b] = !counts ? 0 : (m & (1 << b)) != 0 ? 1 : 2;
                }
                rules.Add(new RuleTileRule { Tile = prefix + m, Neighbors = n });
            }
            return rules;
        }
    }

    /// <summary>Collects tile names in first-use order.</summary>
    internal sealed class TileNameTable
    {
        public readonly List<string> Names = new List<string>();
        private readonly Dictionary<string, int> _index = new Dictionary<string, int>(StringComparer.Ordinal);
        public int Index(string name)
        {
            int i;
            if (_index.TryGetValue(name, out i)) return i;
            i = Names.Count;
            Names.Add(name); _index.Add(name, i);
            return i;
        }
    }
}
