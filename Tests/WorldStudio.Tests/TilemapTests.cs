using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using WorldStudio.Core;
using Xunit;
using Xunit.Abstractions;

namespace WorldStudio.Tests
{
    using Json = WorldStudio.Core.Json;

    public class TilemapTests
    {
        private readonly ITestOutputHelper _out;
        public TilemapTests(ITestOutputHelper output) { _out = output; }

        private static LevelSpec Wfc(string set, string tiling = "autotile")
        {
            return new LevelSpec { MapType = MapTypes.TilemapWfc, Tilemap = new TilemapSpec { TileSet = set, Tiling = tiling } };
        }

        private static LevelSpec Platformer(PlayerProfile p = null, int sections = 6)
        {
            return new LevelSpec { MapType = MapTypes.Platformer2D, PlayerProfile = p, Tilemap = new TilemapSpec { Sections = sections } };
        }

        public static PlayerProfile Profile(string name)
        {
            switch (name)
            {
                case "weak": return new PlayerProfile { Name = name, JumpHeight = 1.2, MovementSpeed = 4 };
                case "double": return new PlayerProfile { Name = name, DoubleJump = true };
                case "dash": return new PlayerProfile { Name = name, DashDistance = 4, CanClimb = true };
                default: return new PlayerProfile();
            }
        }

        // ------------------------------------------------------------ WFC

        [Theory]
        [InlineData("dungeon_paths")]
        [InlineData("overworld")]
        public void Wfc_IsDeterministic_AndSeedsDiffer(string set)
        {
            var g = new WfcTilemapGenerator();
            var hashes = new HashSet<string>();
            for (int seed = 1; seed <= 4; seed++)
            {
                string h = g.Generate(Wfc(set), seed).ContentHash();
                Assert.Equal(h, new WfcTilemapGenerator().Generate(Wfc(set), seed).ContentHash());
                Assert.True(hashes.Add(h));
            }
        }

        /// <summary>Corner terrains NE, SE, SW, NW read from the published tile name only.</summary>
        private static int[] Corners(string name)
        {
            string[] order = { "water", "sand", "grass", "forest" };
            string[] p = name.Split('_');
            int a = Array.IndexOf(order, p[0]);
            Assert.True(a >= 0, name);
            int mask;
            if (p.Length < 3 || !int.TryParse(p[2], out mask)) return new[] { a, a, a, a };
            Assert.Equal(order[a + 1], p[1]);
            return Enumerable.Range(0, 4).Select(i => a + ((mask >> i) & 1)).ToArray();
        }

        [Fact]
        public void Overworld_EveryNeighbourAgreesOnItsCorners()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                GridData g = new WfcTilemapGenerator().Generate(Wfc("overworld"), seed).Grid;
                int[][] c = g.Tiles.Select(t => Corners(g.TileNames[t])).ToArray();
                for (int y = 0; y < g.Height; y++)
                    for (int x = 0; x < g.Width; x++)
                    {
                        int[] me = c[g.Idx(x, y)];
                        if (x + 1 < g.Width) { int[] e = c[g.Idx(x + 1, y)]; Assert.True(me[0] == e[3] && me[1] == e[2], "seed " + seed + " east of " + x + "," + y); }
                        if (y + 1 < g.Height) { int[] n = c[g.Idx(x, y + 1)]; Assert.True(me[3] == n[2] && me[0] == n[1], "seed " + seed + " north of " + x + "," + y); }
                        if (x == 0) Assert.True(me[2] == 0 && me[3] == 0);
                        if (y == 0) Assert.True(me[1] == 0 && me[2] == 0);
                    }
            }
        }

        [Fact]
        public void DungeonPaths_EveryNeighbourAgreesOnItsEdgeProfile()
        {
            TileSetDef set = TileSets.Get("dungeon_paths");
            for (int seed = 0; seed < 20; seed++)
            {
                GridData g = new WfcTilemapGenerator().Generate(Wfc("dungeon_paths", "wfc"), seed).Grid;
                int w = (g.Width - 1) / 8, h = (g.Height - 1) / 8;
                var tile = new char[w * h][,]; // [col, row from top]
                for (int i = 0; i < tile.Length; i++)
                {
                    string name = g.TileNames[g.Tiles[g.Idx(i % w * 8 + 4, i / w * 8 + 4)]];
                    Assert.EndsWith(":4_4", name);
                    name = name.Substring(0, name.IndexOf(':'));
                    int turns = 0;
                    if (name.Length > 3 && name[name.Length - 3] == '_' && name[name.Length - 2] == 'r') { turns = name[name.Length - 1] - '0'; name = name.Substring(0, name.Length - 3); }
                    TileDef def = set.Tiles.Single(t => t.Name == name);
                    var p = new char[9, 9];
                    for (int r = 0; r < 9; r++) for (int c = 0; c < 9; c++) p[c, r] = def.Pattern[r][c];
                    for (int t = 0; t < turns; t++)
                    {
                        var q = new char[9, 9];
                        for (int r = 0; r < 9; r++) for (int c = 0; c < 9; c++) q[8 - r, c] = p[c, r]; // clockwise
                        p = q;
                    }
                    tile[i] = p;
                }
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        for (int k = 0; k < 9; k++)
                        {
                            char[,] me = tile[y * w + x];
                            if (x + 1 < w) Assert.Equal(me[8, k], tile[y * w + x + 1][0, k]); else Assert.Equal('#', me[8, k]);
                            if (y + 1 < h) Assert.Equal(me[k, 0], tile[(y + 1) * w + x][k, 8]); else Assert.Equal('#', me[k, 0]);
                            if (x == 0) Assert.Equal('#', me[0, k]);
                            if (y == 0) Assert.Equal('#', me[k, 8]);
                        }
            }
        }

        [Theory]
        [InlineData("dungeon_paths")]
        [InlineData("overworld")]
        public void Wfc_StartReachesGoal_AndAllOpenCellsAreConnected(string set)
        {
            var times = new List<double>();
            for (int seed = 0; seed < 20; seed++)
            {
                var sw = Stopwatch.StartNew();
                MapData m = new WfcTilemapGenerator().Generate(Wfc(set), seed);
                times.Add(sw.Elapsed.TotalMilliseconds);
                GridData g = m.Grid;
                Cell s = g.CellAt(m.Spawn), e = g.CellAt(m.Goal);
                int[] d = Walk(g, s, false);
                Assert.Equal(CellType.Floor, g.At(s.X, s.Y));
                Assert.True(d[g.Idx(e.X, e.Y)] >= (g.Width + g.Height) / 3, set + " " + seed + ": goal at distance " + d[g.Idx(e.X, e.Y)]);
                int[] any = Walk(g, s, true);
                for (int i = 0; i < any.Length; i++) if (CellType.IsOpen(g.Cells[i])) Assert.True(any[i] >= 0, set + " " + seed + ": island at " + i % g.Width + "," + i / g.Width);

                Assert.Single(m.Graph.Nodes, n => n.Role == Roles.Start);
                Assert.Single(m.Graph.Nodes, n => n.Role == Roles.Goal);
                Assert.Equal(m.Graph.First(Roles.Start).Id, m.Graph.CriticalPath.First());
                Assert.Equal(m.Graph.First(Roles.Goal).Id, m.Graph.CriticalPath.Last());
                foreach (GraphNode n in m.Graph.Nodes)
                {
                    Cell c = g.CellAt(n.Center);
                    Assert.Equal(CellType.Floor, g.At(c.X, c.Y));
                    Assert.True(d[g.Idx(c.X, c.Y)] >= 0, set + " " + seed + " " + n.Id);
                }
                Assert.Equal(g.Cells.Length, g.Tiles.Length);
                for (int i = 0; i < g.Tiles.Length; i++) Assert.True(g.Cells[i] == CellType.Void || g.Tiles[i] >= 0 && g.Tiles[i] < g.TileNames.Count);
            }
            times.Sort();
            _out.WriteLine(set + ": median " + times[10].ToString("0") + " ms, worst " + times[19].ToString("0") + " ms");
            Assert.True(times[10] < 6000);
        }

        private static int[] Walk(GridData g, Cell from, bool throughHazard)
        {
            int[] d = Enumerable.Repeat(-1, g.Cells.Length).ToArray();
            var q = new Queue<Cell>();
            d[g.Idx(from.X, from.Y)] = 0; q.Enqueue(from);
            while (q.Count > 0)
            {
                Cell c = q.Dequeue();
                for (int k = 0; k < 4; k++)
                {
                    int x = c.X + Dirs.X4[k], y = c.Y + Dirs.Y4[k];
                    if (!g.Open(x, y) || d[g.Idx(x, y)] >= 0 || (!throughHazard && g.At(x, y) == CellType.Hazard)) continue;
                    d[g.Idx(x, y)] = d[g.Idx(c.X, c.Y)] + 1; q.Enqueue(new Cell(x, y));
                }
            }
            return d;
        }

        [Fact]
        public void Wfc_ErrorsAreReported()
        {
            Assert.Throws<SpecException>(() => new WfcTilemapGenerator().Generate(Wfc("nope"), 1));
            var small = Wfc("dungeon_paths"); small.Layout.Width = 10;
            Assert.Throws<SpecException>(() => new WfcTilemapGenerator().Generate(small, 1));
            // A tile that fits nothing next to itself can never fill a map.
            var broken = new TileSetDef { Id = "broken", DefaultWidth = 12, DefaultHeight = 12, Connected = false };
            broken.Tiles.Add(new TileDef { Name = "x", Pattern = new List<string> { "." }, Sockets = new[] { "a", "b", "c", "d" } });
            broken.Tiles.Add(new TileDef { Name = "y", Pattern = new List<string> { "." }, Sockets = new[] { "a", "b", "c", "e" } });
            var ex = Assert.ThrowsAny<GenerationException>(() => new WfcTilemapGenerator(broken).Generate(Wfc(null), 1));
            Assert.Contains("failed after", ex.Message);
        }

        [Fact]
        public void TemplateFiles_MatchBuiltIns()
        {
            foreach (string id in TileSets.Ids)
            {
                string file = Path.Combine(Root(), "Templates", "Tilemaps", id + ".json");
                Assert.Equal(Json.Write(TileSets.Get(id)), File.ReadAllText(file).Replace("\r\n", "\n").TrimEnd('\n'));
                var custom = Json.ReadStrict<TileSetDef>(File.ReadAllText(file));
                Assert.Equal(new WfcTilemapGenerator().Generate(Wfc(id), 5).ContentHash(), new WfcTilemapGenerator(custom).Generate(Wfc(id), 5).ContentHash());
            }
        }

        private static string Root([CallerFilePath] string me = null) { return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(me), "..", "..")); }

        // ------------------------------------------------------------ autotiling

        /// <summary>Rows from top to bottom.</summary>
        private static GridData Grid(string plane, double cs, params string[] rows)
        {
            var g = new GridData(rows[0].Length, rows.Length, cs) { Plane = plane };
            for (int y = 0; y < g.Height; y++)
                for (int x = 0; x < g.Width; x++)
                    g.Cells[g.Idx(x, y)] = " .#+^~=Ho".IndexOf(rows[g.Height - 1 - y][x]);
            return g;
        }

        private static string Tile(GridData g, int x, int y) { int t = g.Tiles[g.Idx(x, y)]; return t < 0 ? null : g.TileNames[t]; }

        [Fact]
        public void AutoTiler_HandMadeRoom()
        {
            GridData g = Grid("xz", 1,
                "#######",
                "#.....#",
                "#..#..#",
                "#.....#",
                "###+###",
                "  #.#  ");
            AutoTiler.Apply(g, null);
            Assert.Equal("wall_blob_0", Tile(g, 3, 3));                                   // free-standing block
            Assert.Equal("floor_edge_" + (4 + 8 + 16), Tile(g, 1, 4));                    // floor in the top left corner: E, SE, S
            Assert.Equal("wall_blob_" + (255 - 8), Tile(g, 0, 5));                        // room corner: all but SE
            Assert.Equal("wall_blob_" + (255 - 8 - 16 - 32), Tile(g, 3, 5));              // top wall: open to the south
            Assert.Equal("wall_blob_" + (1 + 64 + 128 + 16 + 32) , Tile(g, 0, 3));        // left wall: open to the east
            Assert.Equal("door_h", Tile(g, 3, 1));
            Assert.Null(Tile(g, 0, 0));
            Assert.StartsWith("floor_edge_", Tile(g, 3, 0));
            GridData v = Grid("xz", 1, "###", ".+.", "###");
            AutoTiler.Apply(v, "autotile");
            Assert.Equal("door_v", Tile(v, 1, 1));
            GridData w = Grid("xz", 1, "...", ".##", ".#.");
            AutoTiler.Apply(w, "wang");
            Assert.Equal("wall_wang_" + (2 + 4), Tile(w, 1, 1));
            GridData open = Grid("xz", 1, ".....", ".....", ".....", ".....", ".....");
            AutoTiler.Apply(open, "blob");
            Assert.Matches("^floor_[0-3]$", Tile(open, 2, 2));
        }

        [Fact]
        public void AutoTiler_SideView()
        {
            GridData g = Grid("xy", 1,
                "     ",
                " === ",
                "  H  ",
                "  H  ",
                "##^##");
            AutoTiler.Apply(g, null);
            Assert.Equal("oneway_l", Tile(g, 1, 3));
            Assert.Equal("oneway_m", Tile(g, 2, 3));
            Assert.Equal("oneway_r", Tile(g, 3, 3));
            Assert.Equal("ladder_top", Tile(g, 2, 2));
            Assert.Equal("ladder", Tile(g, 2, 1));
            Assert.StartsWith("hazard_", Tile(g, 2, 0));
            Assert.Null(Tile(g, 0, 4));
            Assert.Equal("wall_blob_" + (4 + 8 + 16 + 32 + 64), Tile(g, 0, 0)); // the level continues sideways and down, air above
        }

        [Fact]
        public void RuleTile_HasExactlyOneMatchForEveryNeighbourhood()
        {
            List<RuleTileRule> rules = AutoTiler.RuleTile();
            Assert.Equal(47, rules.Count);
            Assert.Equal(47, rules.Select(r => r.Tile).Distinct().Count());
            for (int m = 0; m < 256; m++)
            {
                var hits = rules.Where(r => Enumerable.Range(0, 8).All(b => r.Neighbors[b] == 0 || (r.Neighbors[b] == 1) == ((m >> b & 1) == 1))).ToList();
                Assert.Single(hits);
                int mask = m;
                string expected = "wall_blob_" + AutoTiler.BlobMask(0, 0, (x, y) => { for (int b = 0; b < 8; b++) if (AutoTiler.DX[b] == x && AutoTiler.DY[b] == y) return (mask >> b & 1) == 1; return false; });
                Assert.Equal(expected, hits[0].Tile);
            }
        }

        [Fact]
        public void Wang_EdgesMatch()
        {
            for (int seed = 0; seed < 10; seed++)
            {
                int[] t = WangTiler.Generate(31, 17, new Rng((long)seed), 0.5, 0);
                for (int y = 0; y < 17; y++)
                    for (int x = 0; x < 31; x++)
                    {
                        int c = t[y * 31 + x];
                        Assert.InRange(c, 0, 15);
                        if (x < 30) Assert.Equal((c >> 1) & 1, (t[y * 31 + x + 1] >> 3) & 1); else Assert.Equal(0, c & 2);
                        if (y < 16) Assert.Equal(c & 1, (t[(y + 1) * 31 + x] >> 2) & 1); else Assert.Equal(0, c & 1);
                        if (x == 0) Assert.Equal(0, c & 8);
                    }
                Assert.Equal(16, t.Distinct().Count());
                Assert.True(WangTiler.Matches(t, 31, 17));
                t[40] ^= 2;
                Assert.False(WangTiler.Matches(t, 31, 17));
            }
        }

        // ------------------------------------------------------------ side-view navigation

        private static bool Reaches(GridData g, PlayerProfile p, int x0, int y0, int x1, int y1)
        {
            var nav = new SideGridNav(g, p);
            int a = nav.NodeAt(x0, y0), b = nav.NodeAt(x1, y1);
            Assert.True(a >= 0 && b >= 0, "test points must be standable");
            return Pathfinder.Flood(nav, new[] { a }, null)[b];
        }

        private static GridData GapGrid(int gap, int dy = 0)
        {
            int w = 16 + gap;
            var g = new GridData(w, 14, 1) { Plane = "xy" };
            for (int x = 0; x < 8; x++) for (int y = 0; y < 4; y++) g.Cells[g.Idx(x, y)] = CellType.Wall;
            for (int x = 8 + gap; x < w; x++) for (int y = 0; y < 4 + dy; y++) g.Cells[g.Idx(x, y)] = CellType.Wall;
            return g;
        }

        [Fact]
        public void Nav_FindsPossibleAndImpossibleGaps()
        {
            // default profile: 0.8 s in the air at 6 m/s = 4.8 m plus the width of the body
            PlayerProfile p = new PlayerProfile();
            Assert.True(Reaches(GapGrid(4), p, 2, 4, 21 - 3, 4));
            Assert.False(Reaches(GapGrid(6), p, 2, 4, 20, 4));
            Assert.False(Reaches(GapGrid(20), p, 2, 4, 34, 4));
            Assert.True(Reaches(GapGrid(7), Profile("double"), 2, 4, 21, 4));
            Assert.True(Reaches(GapGrid(8), Profile("dash"), 2, 4, 22, 4));
            Assert.False(Reaches(GapGrid(20), Profile("double"), 2, 4, 34, 4));
            Assert.False(Reaches(GapGrid(20), Profile("dash"), 2, 4, 34, 4));
            Assert.True(Reaches(GapGrid(1, 1), p, 2, 4, 15, 5));
            Assert.False(Reaches(GapGrid(1, 3), p, 2, 4, 15, 7));
            Assert.True(Reaches(GapGrid(1, 3), Profile("double"), 2, 4, 15, 7));
        }

        [Fact]
        public void Nav_HazardsCeilingsOneWaysAndLadders()
        {
            PlayerProfile p = new PlayerProfile();
            GridData spikes = Grid("xy", 1, "            ", "            ", "            ", "            ", "            ", "#####^^#####", "############");
            Assert.True(Reaches(spikes, p, 1, 2, 10, 2));
            Assert.Equal(-1, new SideGridNav(spikes, p).NodeAt(5, 1)); // nobody stands in spikes
            GridData longBed = Grid("xy", 1, "                 ", "                 ", "                 ", "                 ", "####^^^^^^^^^####", "#################");
            Assert.False(Reaches(longBed, p, 1, 2, 15, 2));
            // the same bed under a low ceiling cannot be jumped
            GridData low = Grid("xy", 1, "############", "############", "            ", "            ", "####^^^^####", "############");
            Assert.False(Reaches(low, p, 1, 2, 10, 2));

            GridData ladder = Grid("xy", 1,
                "          ",
                "          ",
                "          ",
                "    =H====",
                "     H    ",
                "     H    ",
                "     H    ",
                "     H    ",
                "##########");
            Assert.False(Reaches(ladder, p, 1, 1, 8, 6));
            Assert.True(Reaches(ladder, Profile("dash"), 1, 1, 8, 6));
            // dropping through a one-way platform works, a solid one blocks
            Assert.True(Reaches(ladder, p, 8, 6, 1, 1));
            GridData step = Grid("xy", 1, "      ", "      ", "      ", "==    ", "      ", "######");
            Assert.True(Reaches(step, new PlayerProfile { JumpHeight = 2.2 }, 1, 1, 1, 3)); // up through it
        }

        // ------------------------------------------------------------ platformer

        [Fact]
        public void Platformer_IsDeterministic_AndSeedsDiffer()
        {
            var hashes = new HashSet<string>();
            for (int seed = 1; seed <= 5; seed++)
            {
                string h = new Platformer2DGenerator().Generate(Platformer(), seed).ContentHash();
                Assert.Equal(h, new Platformer2DGenerator().Generate(Platformer(), seed).ContentHash());
                Assert.True(hashes.Add(h));
            }
        }

        [Theory]
        [InlineData("default")]
        [InlineData("weak")]
        [InlineData("double")]
        [InlineData("dash")]
        public void Platformer_GoalIsReachableWithinTheSafeReach(string profile)
        {
            var times = new List<double>();
            double usedMax = 0;
            var themes = new SortedDictionary<string, int>(StringComparer.Ordinal);
            for (int seed = 0; seed < 20; seed++)
            {
                PlayerProfile p = Profile(profile);
                var sw = Stopwatch.StartNew();
                MapData m = new Platformer2DGenerator().Generate(Platformer(p), seed);
                times.Add(sw.Elapsed.TotalMilliseconds);
                string at = profile + " seed " + seed;
                Assert.Equal("xy", m.Grid.Plane);

                // the main line alone: take away the platforms that carry collectibles
                GridData g = m.Clone().Grid;
                foreach (Placement q in m.Placements.Where(q => q.Kind == Kinds.Resource || q.Kind == Kinds.Treasure))
                {
                    Cell c = g.CellAt(q.Position);
                    Assert.Equal(CellType.OneWay, g.At(c.X, c.Y - 1));
                    for (int d = -1; d <= 1; d += 2)
                        for (int x = c.X + (d < 0 ? -1 : 0); g.At(x, c.Y - 1) == CellType.OneWay; x += d) g.Cells[g.Idx(x, c.Y - 1)] = CellType.Void;
                }
                var safe = new SideGridNav(g, SideGridNav.SafeProfile(p));
                PathResult r = Pathfinder.AStar(safe, safe.Nearest(m.Spawn), safe.Nearest(m.Goal));
                Assert.True(r.Found, at + ": main line not passable with the safe profile");

                // the same claim from geometry alone: every spike pit between two lips is no wider than the closed-form safe gap
                AssertPitsWithinReach(g, p, at);

                // full profile on the real map: every spot can be reached and nothing reachable is a trap
                var nav = new SideGridNav(m);
                int s = nav.Nearest(m.Spawn), e = nav.Nearest(m.Goal);
                Assert.True(Vec3.Distance(nav.Position(s), m.Spawn) < 1e-3 && Vec3.Distance(nav.Position(e), m.Goal) < 1e-3, at);
                bool[] seen = Pathfinder.Flood(nav, new[] { s }, null), back = Pathfinder.FloodBackward(nav, e, null);
                Assert.True(seen[e], at);
                for (int i = 0; i < nav.Count; i++) Assert.True(!seen[i] || back[i], at + ": trap at " + nav.Position(i));
                foreach (Placement q in m.Placements) { int n = nav.Nearest(q.Position); Assert.True(n >= 0 && seen[n] && Vec3.Distance(nav.Position(n), q.Position) < 1e-3, at + ": " + q.Id); }

                Assert.Equal(6, m.Graph.Nodes.Count(n => n.Role == Roles.Section));
                Assert.Equal(6, m.Placements.Count(q => q.Kind == Kinds.Checkpoint));
                Assert.True(m.Stats["max_reach_used"] <= 1, at + ": uses " + m.Stats["max_reach_used"] + " of the safe reach");
                usedMax = Math.Max(usedMax, m.Stats["max_reach_used"]);
                Assert.True(m.Stats["height_range_m"] >= 5, at + ": flat, " + m.Stats["height_range_m"]);
                double[] rising = m.Graph.Nodes.Where(n => n.Role == Roles.Section).Select(n => n.Intensity).ToArray();
                for (int i = 1; i < rising.Length; i++) Assert.True(rising[i] >= rising[i - 1]);
                string[] names = m.Graph.Nodes.Where(n => n.Role == Roles.Section).Select(n => n.Notes).ToArray();
                Assert.True(names.Distinct().Count() >= 3, at);
                foreach (string n in names) { int k; themes.TryGetValue(n, out k); themes[n] = k + 1; }
            }
            times.Sort();
            _out.WriteLine(profile + ": median " + times[10].ToString("0") + " ms, worst " + times[19].ToString("0") + " ms; reach used up to " + usedMax + "; " + string.Join(", ", themes.Select(t => t.Key + " " + t.Value)));
            Assert.True(times[10] < 8000);
        }

        private static void AssertPitsWithinReach(GridData g, PlayerProfile p, string at)
        {
            var ability = new AbilityModel(p);
            Func<int, int> top = x => { int y = g.Height - 1; while (y >= 0 && g.At(x, y) == CellType.Void) y--; return y + 1; };
            int pits = 0;
            for (int x = 1; x < g.Width - 1; x++)
            {
                if (g.At(x, top(x) - 1) != CellType.Hazard) continue;
                int x0 = x;
                while (g.At(x, top(x) - 1) == CellType.Hazard) x++;
                int width = x - x0, dy = top(x) - top(x0 - 1);
                // under a cave roof or a floating block the lips are not visible from above
                bool open = Enumerable.Range(x0 - 1, width + 2).All(i => g.At(i, top(i) - 1) != CellType.OneWay && (i == x0 - 1 || i == x || top(i) <= Math.Min(top(x), top(x0 - 1))));
                if (!open || Math.Abs(dy) * g.CellSize > 6) continue;
                pits++;
                double best = Math.Max(ability.SafeGap(dy * g.CellSize, false, false), Math.Max(p.DoubleJump ? ability.SafeGap(dy * g.CellSize, true, false) : -1, p.DashDistance > 0 ? ability.SafeGap(dy * g.CellSize, false, true) : -1));
                Assert.True(width * g.CellSize <= best + 1e-6, at + ": pit of " + width * g.CellSize + " m at column " + x0 + ", rise " + dy * g.CellSize + ", safe " + best);
            }
            Assert.True(pits > 0, at + ": no pit was measured");
        }

        [Fact]
        public void Platformer_BlockedMapIsDetected()
        {
            MapData m = new Platformer2DGenerator().Generate(Platformer(), 3);
            GridData g = m.Grid;
            int cut = g.CellAt(m.Goal).X - 12; // a trench far wider than any jump, just before the goal
            for (int x = cut - 60; x < cut; x++) for (int y = 0; y < g.Height; y++) g.Cells[g.Idx(x, y)] = CellType.Void;
            var nav = new SideGridNav(m);
            Assert.False(Pathfinder.Flood(nav, new[] { nav.Nearest(m.Spawn) }, null)[nav.Nearest(m.Goal)]);
        }

        [Fact]
        public void Platformer_RejectsPlayersWhoCannotJump()
        {
            Assert.Throws<SpecException>(() => new Platformer2DGenerator().Generate(Platformer(new PlayerProfile { JumpHeight = 0.1 }), 1));
        }

        [Fact]
        public void Platformer_SectionCountsAndDifficultyExtremes()
        {
            foreach (int n in new[] { 1, 2, 12 })
                foreach (double d in new[] { 0.0, 1.0 })
                {
                    LevelSpec s = Platformer(null, n);
                    s.Gameplay.Difficulty = d;
                    MapData m = new Platformer2DGenerator().Generate(s, 7);
                    Assert.Equal(n, m.Graph.Nodes.Count(x => x.Role == Roles.Section));
                }
        }
    }
}
