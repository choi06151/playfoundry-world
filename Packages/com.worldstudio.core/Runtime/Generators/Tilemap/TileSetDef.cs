using System;
using System.Collections.Generic;
using System.Text;

namespace WorldStudio.Core
{
    /// <summary>
    /// Adjacency-based tile set for wave function collapse. Pure data: Templates/Tilemaps/{id}.json has the same content as the built-in.
    /// Two tiles may touch when the sockets of the shared edge are equal strings. Sockets of the N and S side are read left to right,
    /// those of E and W top to bottom. When a tile gives no sockets, the outermost cells of its pattern are used.
    /// </summary>
    public sealed class TileSetDef
    {
        public string Id { get; set; }
        public string Description { get; set; }
        /// <summary>Cells per tile side.</summary>
        public int TileSize { get; set; } = 1;
        /// <summary>Cells shared by neighbouring tiles (1 = the border row is common, so walls are one cell thick).</summary>
        public int Overlap { get; set; }
        /// <summary>Socket required along the outside of the map, or null.</summary>
        public string BorderSocket { get; set; }
        /// <summary>All open tiles must form one connected area.</summary>
        public bool Connected { get; set; } = true;
        /// <summary>0 = weights only. Above 0 a smooth random height field pulls each cell towards tiles of similar elevation, so regions form.</summary>
        public double Guidance { get; set; }
        /// <summary>Elevations of the pure terrains, ascending. The height field moves quickly between them, which keeps transition zones thin.</summary>
        public double[] Plateaus { get; set; }
        public int DefaultWidth { get; set; }
        public int DefaultHeight { get; set; }
        public List<TileDef> Tiles { get; set; } = new List<TileDef>();
    }

    public sealed class TileDef
    {
        public string Name { get; set; }
        public double Weight { get; set; } = 1;
        /// <summary>Adds the distinct quarter turns ("_r1" = 90 degrees clockwise).</summary>
        public bool Rotate { get; set; }
        /// <summary>room | corridor | solid | open: used to read rooms and links back from the result.</summary>
        public string Kind { get; set; } = "open";
        /// <summary>0..1, only used with <see cref="TileSetDef.Guidance"/>.</summary>
        public double Elevation { get; set; }
        /// <summary>Rows from top (north) to bottom. '#' wall, '.' floor, 'o' pillar, '^' hazard, '~' water, ' ' void.</summary>
        public List<string> Pattern { get; set; }
        /// <summary>N, E, S, W. Null = taken from the pattern.</summary>
        public string[] Sockets { get; set; }
    }

    /// <summary>A tile in one orientation.</summary>
    public sealed class TileVariant
    {
        public string Name;
        public TileDef Def;
        public int Turns;
        public double Weight;
        public string[] Pattern;
        /// <summary>N, E, S, W.</summary>
        public string[] Sockets;
        /// <summary>Whether the player can leave through each side: N, E, S, W.</summary>
        public bool[] Exits;
        public bool Walkable;

        public int CellAt(int col, int rowFromTop) { return TileSets.CellOf(Pattern[rowFromTop][col]); }
    }

    /// <summary>Built-in tile sets and compilation of definitions into oriented variants.</summary>
    public static class TileSets
    {
        public const string DungeonPaths = "dungeon_paths", Overworld = "overworld";
        public static IReadOnlyList<string> Ids { get { return new[] { DungeonPaths, Overworld }; } }

        /// <summary>A fresh copy of a built-in set. Null or empty id gives dungeon_paths.</summary>
        public static TileSetDef Get(string id)
        {
            if (string.IsNullOrEmpty(id) || id == DungeonPaths) return MakeDungeonPaths();
            if (id == Overworld) return MakeOverworld();
            throw new SpecException("Unknown tile set '" + id + "'. Built in: " + string.Join(", ", Ids) + ". Pass a TileSetDef to WfcTilemapGenerator for custom sets.");
        }

        internal static int CellOf(char c)
        {
            switch (c)
            {
                case '#': return CellType.Wall;
                case '.': return CellType.Floor;
                case 'o': return CellType.Pillar;
                case '^': return CellType.Hazard;
                case '~': return CellType.Water;
                case ' ': return CellType.Void;
                default: throw new SpecException("Unknown tile pattern character '" + c + "'.");
            }
        }

        public static List<TileVariant> Compile(TileSetDef set)
        {
            if (set.TileSize < 1 || set.Overlap < 0 || set.Overlap >= Math.Max(2, set.TileSize)) throw new SpecException("Tile set '" + set.Id + "': bad tile_size / overlap.");
            var result = new List<TileVariant>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (TileDef def in set.Tiles)
            {
                if (def.Pattern == null || def.Pattern.Count != set.TileSize || def.Pattern.Exists(r => r == null || r.Length != set.TileSize))
                    throw new SpecException("Tile '" + def.Name + "' of set '" + set.Id + "' needs a " + set.TileSize + "x" + set.TileSize + " pattern.");
                if (def.Sockets != null && def.Sockets.Length != 4) throw new SpecException("Tile '" + def.Name + "' needs 4 sockets (N, E, S, W).");
                if (!names.Add(def.Name)) throw new SpecException("Duplicate tile '" + def.Name + "' in set '" + set.Id + "'.");
                if (!(def.Weight > 0)) continue;
                var turns = new List<TileVariant>();
                string[] rows = def.Pattern.ToArray(), sockets = def.Sockets ?? EdgesOf(rows);
                for (int t = 0; t < (def.Rotate ? 4 : 1); t++)
                {
                    if (t > 0) { rows = Turn(rows); sockets = TurnSockets(sockets); }
                    string key = string.Join("|", rows) + "/" + string.Join("|", sockets);
                    if (turns.Exists(v => string.Join("|", v.Pattern) + "/" + string.Join("|", v.Sockets) == key)) continue;
                    turns.Add(new TileVariant { Name = t == 0 ? def.Name : def.Name + "_r" + t, Def = def, Turns = t, Pattern = rows, Sockets = sockets });
                }
                foreach (TileVariant v in turns)
                {
                    v.Weight = def.Weight / turns.Count;
                    string[] edges = EdgesOf(v.Pattern);
                    v.Exits = new bool[4];
                    for (int s = 0; s < 4; s++) v.Exits[s] = HasOpen(edges[s]);
                    foreach (string r in v.Pattern) v.Walkable |= HasOpen(r);
                    result.Add(v);
                }
            }
            if (result.Count == 0) throw new SpecException("Tile set '" + set.Id + "' has no tiles.");
            return result;
        }

        private static bool HasOpen(string cells)
        {
            foreach (char c in cells) if (CellType.IsOpen(CellOf(c))) return true;
            return false;
        }

        private static string[] EdgesOf(string[] rows)
        {
            int n = rows.Length;
            var e = new StringBuilder(); var w = new StringBuilder();
            foreach (string r in rows) { e.Append(r[n - 1]); w.Append(r[0]); }
            return new[] { rows[0], e.ToString(), rows[n - 1], w.ToString() };
        }

        private static string[] Turn(string[] rows)
        {
            int n = rows.Length;
            var o = new string[n];
            for (int r = 0; r < n; r++)
            {
                var sb = new StringBuilder(n);
                for (int c = 0; c < n; c++) sb.Append(rows[n - 1 - c][r]);
                o[r] = sb.ToString();
            }
            return o;
        }

        /// <summary>Clockwise: W becomes N (bottom-to-top reads left-to-right), N becomes E, E becomes S (reversed), S becomes W.</summary>
        private static string[] TurnSockets(string[] s) { return new[] { Reverse(s[3]), s[0], Reverse(s[1]), s[2] }; }
        private static string Reverse(string s) { char[] a = s.ToCharArray(); Array.Reverse(a); return new string(a); }

        private static TileDef T(string name, double weight, string kind, bool rotate, params string[] rows)
        {
            return new TileDef { Name = name, Weight = weight, Kind = kind, Rotate = rotate, Pattern = new List<string>(rows) };
        }

        private static TileSetDef MakeDungeonPaths()
        {
            const string W9 = "#########", D9 = "###...###", R9 = "#.......#", F9 = "#........", O9 = ".........";
            var set = new TileSetDef
            {
                Id = DungeonPaths, TileSize = 9, Overlap = 1, BorderSocket = W9, Connected = true, DefaultWidth = 8, DefaultHeight = 6,
                Description = "Corridors three cells wide, single-tile chambers and multi-tile halls. Edge profiles act as Wang sockets."
            };
            List<TileDef> t = set.Tiles;
            t.Add(T("solid", 3.5, "solid", false, W9, W9, W9, W9, W9, W9, W9, W9, W9));
            // corridors
            t.Add(T("corridor", 5, "corridor", true, D9, D9, D9, D9, D9, D9, D9, D9, D9));
            t.Add(T("corridor_niche", 1.2, "corridor", true, D9, D9, D9, "##....###", "##....###", "##....###", D9, D9, D9));
            t.Add(T("corridor_bend", 5, "corridor", true, D9, D9, D9, "###......", "###......", "###......", W9, W9, W9));
            t.Add(T("corridor_tee", 1.6, "corridor", true, W9, W9, W9, O9, O9, O9, D9, D9, D9));
            t.Add(T("corridor_cross", 0.3, "corridor", false, D9, D9, D9, O9, O9, O9, D9, D9, D9));
            // chambers: one tile, one to four doorways
            t.Add(T("chamber_end", 3, "room", true, D9, R9, R9, R9, R9, R9, R9, R9, W9));
            t.Add(T("chamber_through", 1.6, "room", true, D9, R9, "#.o...o.#", R9, R9, R9, "#.o...o.#", R9, D9));
            t.Add(T("chamber_bend", 1.6, "room", true, D9, "##......#", "#.......#", "#........", "#........", "#........", R9, R9, W9));
            t.Add(T("chamber_tee", 1, "room", true, W9, R9, R9, O9, "....o....", O9, R9, R9, D9));
            t.Add(T("chamber_cross", 0.3, "room", false, D9, "##.....##", R9, O9, "....o....", O9, R9, "##.....##", D9));
            t.Add(T("chamber_pit", 1, "room", true, D9, R9, R9, "#..^^^..#", "#..^^^..#", "#..^^^..#", R9, R9, D9));
            // halls: corner, wall and centre pieces that join along open edges
            t.Add(T("hall_corner", 6, "room", true, W9, F9, F9, F9, F9, F9, F9, F9, F9));
            t.Add(T("hall_corner_door", 2, "room", true, D9, F9, F9, F9, F9, F9, F9, F9, F9));
            t.Add(T("hall_wall", 2, "room", true, W9, O9, O9, O9, O9, O9, O9, O9, O9));
            t.Add(T("hall_wall_door", 3, "room", true, D9, O9, O9, O9, O9, O9, O9, O9, O9));
            t.Add(T("hall_floor", 0.4, "room", false, O9, O9, O9, O9, O9, O9, O9, O9, O9));
            t.Add(T("hall_pillars", 1, "room", false, O9, O9, "..o...o..", O9, O9, O9, "..o...o..", O9, O9));
            t.Add(T("hall_inner_corner", 0.4, "room", true, "........#", O9, O9, O9, O9, O9, O9, O9, O9));
            return set;
        }

        private static TileSetDef MakeOverworld()
        {
            var set = new TileSetDef
            {
                Id = Overworld, TileSize = 1, Overlap = 0, BorderSocket = "WW", Connected = true, Guidance = 1, DefaultWidth = 56, DefaultHeight = 42,
                Description = "Island with water, sand, grass and forest. Corner-based tiles: a socket names the terrain at both ends of the edge. " +
                              "Transition masks list the corners of the higher terrain: NE=1, SE=2, SW=4, NW=8."
            };
            string[] names = { "water", "sand", "grass", "forest" };
            double[] level = { 0.22, 0.42, 0.62, 0.92 };
            set.Plateaus = (double[])level.Clone();
            const string letters = "WSGF";
            Action<string, double, char, double, string> pure = (n, w, l, elevation, cell) =>
            {
                string s = "" + l + l;
                set.Tiles.Add(new TileDef { Name = n, Weight = w, Kind = cell == "." ? "open" : "solid", Elevation = elevation, Pattern = new List<string> { cell }, Sockets = new[] { s, s, s, s } });
            };
            pure("water", 40, 'W', level[0], "~");
            pure("water_reeds", 1.5, 'W', level[0], "~");
            pure("sand", 14, 'S', level[1], ".");
            pure("sand_shells", 1, 'S', level[1], ".");
            pure("grass", 40, 'G', level[2], ".");
            pure("grass_flowers", 4, 'G', level[2], ".");
            pure("grass_tufts", 6, 'G', level[2], ".");
            pure("grass_rock", 0.5, 'G', level[2], "o");
            pure("forest", 40, 'F', level[3], "#");
            pure("forest_tall", 8, 'F', level[3], "#");
            for (int a = 0; a < 3; a++)
                for (int m = 1; m < 15; m++)
                {
                    // corner terrain: higher where the bit is set
                    char ne = letters[a + (m & 1)], se = letters[a + ((m >> 1) & 1)], sw = letters[a + ((m >> 2) & 1)], nw = letters[a + ((m >> 3) & 1)];
                    int high = (m & 1) + ((m >> 1) & 1) + ((m >> 2) & 1) + ((m >> 3) & 1);
                    bool saddle = m == 5 || m == 10;
                    string cell = a == 0 ? (high <= 2 ? "~" : ".") : a == 2 ? (high >= 3 ? "#" : ".") : ".";
                    set.Tiles.Add(new TileDef
                    {
                        Name = names[a] + "_" + names[a + 1] + "_" + m, Weight = saddle ? 0.05 : high == 2 ? 4 : 0.8, Kind = cell == "." ? "open" : "solid",
                        Elevation = Num.R(Num.Lerp(level[a], level[a + 1], high / 4.0)), Pattern = new List<string> { cell },
                        Sockets = new[] { "" + nw + ne, "" + ne + se, "" + sw + se, "" + nw + sw }
                    });
                }
            return set;
        }
    }
}
