using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>
    /// Side-view platformer (plane "xy"): start pad, themed sections with rising difficulty, goal pad.
    /// Every distance is chosen from the safe jump reach of the player profile, and every section is then flown by
    /// <see cref="SideGridNav"/>: it must be passable for the profile reduced by reach_safety, and no place that the full profile can
    /// get to may be a dead end. Sections that fail are rebuilt from a derived seed with shorter jumps.
    /// Cells: Void = air, Wall = ground, OneWay, Ladder, Hazard (spikes).
    /// </summary>
    public sealed class Platformer2DGenerator : IMapGenerator
    {
        public string Id { get { return "platformer_2d"; } }
        public string Version { get { return "1.0.0"; } }
        public IReadOnlyList<string> MapTypes { get { return new[] { WorldStudio.Core.MapTypes.Platformer2D }; } }

        private const int SectionAttempts = 24;

        public MapData Generate(LevelSpec spec, long seed)
        {
            LayoutSpec layout = spec.Layout ?? new LayoutSpec();
            TilemapSpec ts = spec.Tilemap ?? new TilemapSpec();
            int sections = ts.Sections > 0 ? ts.Sections : 6;
            if (sections > 24) throw new SpecException("tilemap.sections must be 24 or less.");
            MapData map = MapFactory.New(spec, seed, this);
            PlayerProfile player = map.Player;

            // The grid has to resolve the jump: at least two cells of safe rise, or steps and platforms cannot vary.
            double cs = layout.CellSize > 0 ? layout.CellSize : 1;
            var reach = new Reach(player, cs);
            while (reach.Rise(false) < 2 && cs > 0.25) { cs /= 2; reach = new Reach(player, cs); }
            if (reach.Rise(false) < 1 || reach.Gap(0, false, false) < 1)
                throw new SpecException("A platformer needs a player who can jump: safe rise and gap are below one cell of " + Num.R(cs) + " m.");
            if (cs != layout.CellSize) map.History.Add("cell size reduced to " + Num.R(cs) + " m so that a safe jump rises " + reach.Rise(false) + " cells");

            Rng rng = new Rng(seed);
            double difficulty = spec.Gameplay != null ? Num.Clamp01(spec.Gameplay.Difficulty) : 0.5;
            double lengthScale = layout.Width > 0 ? Num.Clamp(layout.Width * layout.CellSize / (sections * 30.0), 0.6, 2.0) : 1;
            var b = new Builder(player, reach, (int)Math.Ceiling((sections * 80 * Math.Max(1, lengthScale) + 40) / cs), lengthScale);
            var safe = SideGridNav.SafeProfile(player);

            // start pad behind a cliff
            b.Cliff(b.M(1), b.M(5));
            int startX = b.X, startPad = b.M(6);
            b.Ground(startPad, b.Y);
            Cell spawn = new Cell(startX + b.M(2), b.Y);
            var info = new List<Section>();
            int baseY = b.Y;
            Rng plan = rng.Fork("plan");
            for (int i = 0; i < sections; i++)
            {
                string theme = PickTheme(plan, info, (b.Y - baseY) * cs, i, sections);
                double stretch = Num.Clamp(0.35 + 0.5 * (i + 1) / sections + 0.3 * (difficulty - 0.5), 0.25, 1);
                info.Add(BuildSection(b, rng.Fork("section", i), theme, stretch, safe, player, i, info.Exists(s => s.Spots.Count > 0)));
            }
            int goalX = b.X;
            b.Ground(b.M(6), b.Y);
            Cell goal = new Cell(goalX + b.M(4), b.Y);
            int goalEnd = b.X;
            b.Cliff(b.M(1), b.M(5));

            int dropY;
            GridData g = b.Finish(cs, out dropY);
            map.Grid = g;
            spawn.Y -= dropY; goal.Y -= dropY;
            map.BoundsMin = new Vec3(0, 0, 0);
            map.BoundsMax = new Vec3(g.Width * cs, g.Height * cs, 0).Rounded();
            map.Spawn = g.World(spawn.X, spawn.Y).Rounded();
            map.Goal = g.World(goal.X, goal.Y).Rounded();

            // The critical path is the main line, so it is searched without the optional platforms.
            var main = new GridData(g.Width, g.Height, cs) { Plane = "xy", Cells = (int[])g.Cells.Clone() };
            foreach (Cell c in b.UpperCells) main.Cells[main.Idx(c.X, c.Y - dropY)] = CellType.Void;
            var nav = new SideGridNav(main, safe);
            PathResult route = Pathfinder.AStar(nav, nav.NodeAt(spawn.X, spawn.Y), nav.NodeAt(goal.X, goal.Y));
            if (!route.Found) throw new GenerationException("platformer: the goal is not reachable within the safe reach.");
            Describe(map, info, nav, route, startX, startX + startPad, goalX, goalEnd, dropY);

            map.Place(Kinds.PlayerSpawn, "player_spawn", map.Spawn, 0, "start");
            for (int i = 0; i < info.Count; i++)
                map.Place(Kinds.Checkpoint, "checkpoint", g.World(info[i].Checkpoint.X, info[i].Checkpoint.Y - dropY), 0, info[i].Id);
            int coins = 0;
            foreach (Section s in info)
                for (int k = 0; k < s.Spots.Count; k++)
                {
                    bool last = k == s.Spots.Count - 1;
                    map.Place(last ? Kinds.Treasure : Kinds.Resource, last ? "gem" : "coin", g.World(s.Spots[k].X, s.Spots[k].Y - dropY), 0, s.Id + "_upper");
                    coins++;
                }
            map.Place(Kinds.Goal, "goal", map.Goal, 0, "goal");

            AutoTiler.Apply(g, ts.Tiling);
            int upper = 0, rebuilt = 0;
            foreach (Section s in info) { if (s.Spots.Count > 0) upper++; rebuilt += s.Attempt; }
            map.Stats["sections"] = info.Count;
            map.Stats["cell_size"] = Num.R(cs);
            map.Stats["length_m"] = Num.R(g.Width * cs);
            map.Stats["height_range_m"] = Num.R(b.HeightRange() * cs);
            map.Stats["critical_path_m"] = Num.R(route.Cost);
            map.Stats["required_jumps"] = b.Hops.Count;
            map.Stats["safe_gap_cells"] = reach.Gap(0, false, false);
            map.Stats["safe_rise_cells"] = reach.Rise(false);
            int gap = 0, rise = 0; double used = 0;
            foreach (Hop h in b.Hops)
            {
                gap = Math.Max(gap, h.Gap); rise = Math.Max(rise, h.Dy);
                used = Math.Max(used, Math.Max(h.Gap / (double)Math.Max(1, reach.Gap(h.Dy, h.Double, h.Dash)), h.Dy / (double)Math.Max(1, reach.Rise(h.Double))));
            }
            map.Stats["max_required_gap_cells"] = gap;
            map.Stats["max_required_rise_cells"] = rise;
            map.Stats["max_reach_used"] = Num.R(used);
            map.Stats["upper_routes"] = upper;
            map.Stats["collectibles"] = coins;
            map.Stats["sections_rebuilt"] = rebuilt;
            return map;
        }

        // ------------------------------------------------------------ planning

        private static readonly string[] Themes = { "gap_run", "floating_isles", "stair_climb", "descent", "hazard_hop", "tower", "cave" };

        private static string PickTheme(Rng rng, List<Section> done, double altitude, int index, int count)
        {
            var w = new double[] { 2, 1.6, 1.6, 0, 2, 1.6, 2 };
            if (altitude > 5) w[3] = altitude > 10 ? 8 : 2.5;
            if (altitude > 12) { w[2] = 0; w[5] = 0; }
            if (index == 0) { w[1] = 0; w[5] = 0; w[6] = 0; }
            bool climbed = done.Exists(s => s.Theme == "stair_climb" || s.Theme == "tower");
            // a level without a real change of height reads as a flat strip
            if (!climbed && index >= Math.Min(2, count - 1)) { w[2] = 20; w[5] = index == 0 ? 0 : 20; }
            for (int k = 1; k <= 2 && k <= done.Count; k++)
            {
                int t = Array.IndexOf(Themes, done[done.Count - k].Theme);
                w[t] *= k == 1 ? 0 : 0.15;
            }
            // prefer what the level has not shown yet
            foreach (Section s in done) w[Array.IndexOf(Themes, s.Theme)] *= 0.5;
            return Themes[rng.WeightedIndex(w)];
        }

        private sealed class Section
        {
            public string Id, Theme;
            public int X0, X1, Attempt;
            public double Stretch;
            public Cell Checkpoint;
            /// <summary>Collectible cells of the upper route, in order.</summary>
            public List<Cell> Spots = new List<Cell>();
            public string Technique = "jump";
        }

        private static Section BuildSection(Builder b, Rng rng, string theme, double stretch, PlayerProfile safe, PlayerProfile full, int index, bool anyUpper)
        {
            int x0 = b.X, y0 = b.Y, hops = b.Hops.Count;
            for (int attempt = 0; attempt < SectionAttempts; attempt++)
            {
                b.Rewind(x0, y0, hops);
                b.R = rng.Fork("try", attempt);
                b.S = Num.Clamp(stretch * (1 - 0.03 * attempt), 0.2, 1);
                var s = new Section { Id = "section_" + (index + 1), Theme = theme, X0 = x0, Stretch = stretch, Attempt = attempt };
                b.Ground(b.M(b.R.Range(4.0, 5.5)), y0);
                s.Checkpoint = new Cell(x0 + b.M(1.5), y0);
                switch (theme)
                {
                    case "gap_run": b.GapRun(); break;
                    case "floating_isles": b.FloatingIsles(); break;
                    case "stair_climb": b.StairClimb(); break;
                    case "descent": b.Descent(); break;
                    case "hazard_hop": b.HazardHop(); break;
                    case "tower": b.Tower(); break;
                    default: b.Cave(); break;
                }
                b.Ground(b.M(2.5), b.Y);
                s.X1 = b.X;
                for (int i = hops; i < b.Hops.Count; i++)
                {
                    if (b.Hops[i].Dash) s.Technique = "dash";
                    else if (b.Hops[i].Double && s.Technique == "jump") s.Technique = "double_jump";
                }
                if (!Passable(b, s, safe, full)) continue;
                // not everywhere: a second road over every section would stop being a discovery
                if (theme != "tower" && theme != "cave" && theme != "descent" && (!anyUpper || rng.Fork("upper").Chance(0.55)))
                {
                    List<Cell> spots = b.UpperRoute(x0 + b.M(1), s.X1 - b.M(1));
                    if (spots != null)
                    {
                        s.Spots = spots;
                        if (!Passable(b, s, safe, full)) { b.RemoveUpper(); s.Spots = new List<Cell>(); }
                    }
                }
                b.CommitUpper();
                return s;
            }
            throw new GenerationException("platformer: section " + (index + 1) + " (" + theme + ") could not be made passable in " + SectionAttempts + " attempts.");
        }

        private static bool Passable(Builder b, Section s, PlayerProfile safe, PlayerProfile full)
        {
            int dy;
            GridData g = b.Window(s.X0, s.X1, out dy);
            int edge = b.BodyCells + 1;
            var strict = new SideGridNav(g, safe);
            int a = strict.NodeAt(edge, s.Checkpoint.Y - dy), z = strict.NodeAt(g.Width - 1 - edge, b.Y - dy);
            if (a < 0 || z < 0 || !Pathfinder.Flood(strict, new[] { a }, null)[z]) return false;
            var free = new SideGridNav(g, full);
            a = free.NodeAt(edge, s.Checkpoint.Y - dy); z = free.NodeAt(g.Width - 1 - edge, b.Y - dy);
            bool[] seen = Pathfinder.Flood(free, new[] { a }, null), back = Pathfinder.FloodBackward(free, z, null);
            for (int i = 0; i < seen.Length; i++) if (seen[i] && !back[i]) return false; // a place without a way out
            foreach (Cell c in s.Spots)
            {
                int n = free.NodeAt(c.X - s.X0, c.Y - dy);
                if (n < 0 || !seen[n]) return false;
            }
            return true;
        }

        private static void Describe(MapData map, List<Section> info, SideGridNav nav, PathResult route, int startX, int startEnd, int goalX, int goalEnd, int dropY)
        {
            GridData g = map.Grid;
            LayoutGraph graph = map.Graph;
            Action<string, string, int, int, double, string> add = (id, role, x0, x1, intensity, notes) =>
            {
                int lo = g.Height, hi = 0;
                for (int x = x0; x < x1; x++)
                    for (int y = 0; y < g.Height; y++)
                    {
                        int c = g.At(x, y);
                        if (c == CellType.Wall && g.At(x, y + 1) != CellType.Wall) { lo = Math.Min(lo, y + 1); hi = Math.Max(hi, y + 1); }
                        if (c != CellType.Wall) g.Room[g.Idx(x, y)] = graph.Nodes.Count;
                    }
                hi = Math.Min(g.Height, hi + (int)Math.Ceiling(4 / g.CellSize));
                graph.Nodes.Add(new GraphNode { Id = id, Role = role, Critical = true, Rect = new RectI(x0, lo, x1 - x0, hi - lo), Intensity = Num.R(intensity), Notes = notes, Area = Num.R((x1 - x0) * (hi - lo) * g.CellSize * g.CellSize) });
                graph.CriticalPath.Add(id);
            };
            add("start", Roles.Start, startX, startEnd, 0, null);
            foreach (Section s in info) add(s.Id, Roles.Section, s.X0, s.X1, s.Stretch, s.Theme);
            add("goal", Roles.Goal, goalX, goalEnd, 0, null);

            // Node centres lie on the route itself, so the edges are pieces of a path that was actually simulated.
            var at = new int[graph.Nodes.Count];
            for (int i = 0; i < graph.Nodes.Count; i++)
            {
                RectI r = graph.Nodes[i].Rect;
                int first = -1, last = -1;
                for (int k = 0; k < route.Nodes.Count; k++)
                {
                    int x = nav.CellOf(route.Nodes[k]).X;
                    if (x < r.X || x >= r.Right) continue;
                    if (first < 0) first = k;
                    last = k;
                }
                at[i] = i == 0 ? 0 : i == graph.Nodes.Count - 1 ? route.Nodes.Count - 1 : (first + last) / 2;
                graph.Nodes[i].Center = nav.Position(route.Nodes[at[i]]).Rounded();
                graph.Nodes[i].Depth = i;
                graph.Nodes[i].Progress = Num.R((double)at[i] / (route.Nodes.Count - 1));
            }
            for (int i = 0; i + 1 < graph.Nodes.Count; i++)
            {
                var path = new List<Vec3>();
                for (int k = at[i]; k <= at[i + 1]; k++)
                    if (k == at[i] || k == at[i + 1] || route.Moves[k] != "walk" || route.Moves[k + 1] != "walk") path.Add(nav.Position(route.Nodes[k]).Rounded());
                double len = 0;
                for (int k = 1; k < path.Count; k++) len += Vec3.Distance(path[k - 1], path[k]);
                string kind = i < info.Count ? info[i].Technique : "jump";
                graph.Edges.Add(new GraphEdge { Id = "edge_" + graph.Edges.Count.ToString("00"), From = graph.Nodes[i].Id, To = graph.Nodes[i + 1].Id, Kind = kind, Critical = true, Path = path, Length = Num.R(len) });
            }

            // upper routes as optional side nodes that leave and rejoin the main line
            for (int i = 0; i < info.Count; i++)
            {
                Section s = info[i];
                if (s.Spots.Count == 0) continue;
                int x0 = int.MaxValue, x1 = -1, y0 = int.MaxValue, y1 = -1;
                var path = new List<Vec3>();
                foreach (Cell c in s.Spots)
                {
                    x0 = Math.Min(x0, c.X); x1 = Math.Max(x1, c.X); y0 = Math.Min(y0, c.Y - dropY); y1 = Math.Max(y1, c.Y - dropY);
                    path.Add(g.World(c.X, c.Y - dropY).Rounded());
                }
                GraphNode main = graph.Node(s.Id), next = graph.Nodes[i + 2];
                string id = s.Id + "_upper";
                graph.Nodes.Add(new GraphNode
                {
                    Id = id, Role = Roles.Explore, Depth = main.Depth + 1, Progress = main.Progress, Intensity = Num.R(Math.Min(1, main.Intensity + 0.1)), Notes = "upper route",
                    Rect = new RectI(x0, y0, x1 - x0 + 1, y1 - y0 + 1), Center = path[path.Count / 2], Area = Num.R((x1 - x0 + 1) * g.CellSize * g.CellSize)
                });
                double len = 0;
                for (int k = 1; k < path.Count; k++) len += Vec3.Distance(path[k - 1], path[k]);
                graph.Edges.Add(new GraphEdge { Id = "edge_" + graph.Edges.Count.ToString("00"), From = s.Id, To = id, Kind = "jump", Path = path, Length = Num.R(len) });
                graph.Edges.Add(new GraphEdge
                {
                    Id = "edge_" + graph.Edges.Count.ToString("00"), From = id, To = next.Id, Kind = "jump", Loop = true,
                    Path = new List<Vec3> { path[path.Count - 1], next.Center }, Length = Num.R(Vec3.Distance(path[path.Count - 1], next.Center))
                });
            }
        }

        // ------------------------------------------------------------ reach in cells

        private sealed class Reach
        {
            private readonly AbilityModel _a;
            private readonly double _cs, _s;
            public double CellSize { get { return _cs; } }
            public Reach(PlayerProfile p, double cs) { _a = new AbilityModel(p); _cs = cs; _s = p.ReachSafety; }
            public int Rise(bool dbl) { return (int)Math.Floor(_a.MaxHeight(dbl) * _s / _cs + 1e-6); }
            /// <summary>Largest safe gap between edges when landing dy cells higher; negative when too high.</summary>
            public int Gap(int dy, bool dbl, bool dash) { double g = _a.SafeGap(dy * _cs, dbl, dash); return g < 0 ? -1 : (int)Math.Floor(g / _cs + 1e-6); }
        }

        private struct Hop { public int Gap, Dy; public bool Double, Dash; }

        // ------------------------------------------------------------ level under construction

        private sealed class Builder
        {
            public Rng R;
            /// <summary>Fraction of the safe reach to use.</summary>
            public double S = 0.5;
            /// <summary>Next free column and current ground height (first air row).</summary>
            public int X, Y;
            public readonly List<Hop> Hops = new List<Hop>();
            /// <summary>Half the body in cells, rounded up; full body height in cells.</summary>
            public readonly int BodyCells, Tall;

            private readonly PlayerProfile _p;
            private readonly Reach _reach;
            private readonly double _cs, _length;
            private readonly int _w, _h;
            private readonly int[] _c, _base;
            private readonly List<int> _upper = new List<int>();
            private int _minTop, _maxTop;

            public Builder(PlayerProfile p, Reach reach, int width, double length)
            {
                _p = p; _reach = reach; _length = length;
                _cs = reach.CellSize;
                _w = width; _h = (int)Math.Ceiling(240 / _cs);
                _c = new int[_w * _h]; _base = new int[_w];
                Y = _h / 2; _minTop = _maxTop = Y;
                BodyCells = (int)Math.Ceiling(p.CharacterRadius / _cs);
                Tall = (int)Math.Ceiling(p.CharacterHeight / _cs - 1e-9);
            }

            /// <summary>Metres to cells, at least one.</summary>
            public int M(double metres) { return Math.Max(1, (int)Math.Floor(metres / _cs + 0.5)); }
            private int Count(int n) { return Math.Max(2, (int)Math.Floor(n * _length + 0.5)); }
            private int At(int x, int y) { return x < 0 || y < 0 || x >= _w || y >= _h ? CellType.Void : _c[y * _w + x]; }
            private void Put(int x, int y, int v)
            {
                if (x < 0 || y < 0 || x >= _w || y >= _h) throw new GenerationException("platformer: level grew beyond its canvas.");
                _c[y * _w + x] = v;
            }
            private void Box(int x, int y, int w, int h, int v) { for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) Put(i, j, v); }

            public void Rewind(int x, int y, int hops)
            {
                for (int j = 0; j < _h; j++) for (int i = x; i < Math.Min(_w, X + 1); i++) _c[j * _w + i] = CellType.Void;
                X = x; Y = y; Hops.RemoveRange(hops, Hops.Count - hops); _upper.Clear();
            }

            private int Depth { get { return M(3); } }

            /// <summary>Solid ground, open to the bottom of the world.</summary>
            public void Ground(int w, int top)
            {
                for (int i = 0; i < w; i++) { Column(X + i, top); }
                X += w; Y = top;
            }
            private void Column(int x, int top) { Box(x, top - 4 * Depth, 1, 4 * Depth, CellType.Wall); _base[x] = top; }

            public void Cliff(int w, int h)
            {
                for (int i = 0; i < w; i++) Column(X + i, Y + h);
                X += w;
            }

            /// <summary>Spiked pit below the lower of both lips.</summary>
            private void Pit(int w, int nextTop) { Pit(w, nextTop, Depth); }
            private void Pit(int w, int nextTop, int depth)
            {
                int floor = Math.Min(Y, nextTop) - depth;
                for (int i = 0; i < w; i++) { Column(X + i, floor); Put(X + i, floor, CellType.Hazard); }
                X += w;
            }

            private Hop Choose(int dy, bool special)
            {
                var h = new Hop { Dy = dy };
                if (dy > _reach.Rise(false)) h.Double = true;
                else if (special)
                {
                    bool dash = _p.DashInAir && _p.DashDistance > 0;
                    if (dash && (!_p.DoubleJump || R.Chance(0.5))) h.Dash = true;
                    else if (_p.DoubleJump) h.Double = true;
                }
                int max = Math.Max(1, _reach.Gap(dy, h.Double, h.Dash));
                int low = h.Double || h.Dash ? Math.Max(1, _reach.Gap(dy, false, false)) : 1;
                h.Gap = Num.Clamp((int)Math.Floor(max * (S + R.Range(-0.12, 0.06)) + 0.5), Math.Min(low, max), max);
                Hops.Add(h);
                return h;
            }

            /// <summary>Jumps that need the second jump or the dash appear once the basics have been used for a while.</summary>
            private bool Special() { return S > 0.5 && R.Chance(0.35); }

            private int Between(int lo, int hi) { return R.RangeInclusive(lo, Math.Max(lo, hi)); }

            // ---------------- themes

            /// <summary>Solid islands of different height over spiked pits.</summary>
            public void GapRun()
            {
                int n = Count(R.RangeInclusive(4, 5)), y0 = Y, rise = _reach.Rise(false);
                for (int i = 0; i < n; i++)
                {
                    int dy = R.Chance(0.5) ? Between(1, rise) : -Between(1, M(1.5));
                    if (Y + dy > y0 + M(3)) dy = -Between(1, M(2));
                    if (Y + dy < y0 - M(2.5)) dy = Between(1, rise);
                    Hop h = Choose(dy, Special());
                    Pit(h.Gap, Y + dy);
                    int w = M(Num.Lerp(5, 2.2, S) + R.Range(0.0, 1.5));
                    Ground(w, Y + dy);
                    if (w >= M(4) && R.Chance(0.5)) { Block(w); }
                }
            }

            /// <summary>A block on top of the ground just built, to climb over.</summary>
            private void Block(int groundWidth)
            {
                int h = Between(1, _reach.Rise(false)), w = M(1), x = X - groundWidth / 2 - w / 2;
                Box(x, Y, w, h, CellType.Wall);
                for (int i = 0; i < w; i++) _base[x + i] = Y + h;
            }

            /// <summary>One wide chasm crossed on thin platforms and floating blocks.</summary>
            public void FloatingIsles()
            {
                int n = Count(R.RangeInclusive(4, 6)), y0 = Y, y = Y, rise = _reach.Rise(false), start = X;
                int exit = y0 + R.RangeInclusive(-M(1.5), M(1.5));
                int bottom = Math.Min(y0, exit) - M(3) - Depth;
                double wave = R.Chance(0.5) ? 1 : -1;
                for (int i = 0; i < n; i++)
                {
                    int dy = wave > 0 ? Between(1, rise) : -Between(1, M(1.5));
                    if (R.Chance(0.6)) wave = -wave;
                    if (y + dy < y0 - M(2.5)) dy = Between(1, rise);
                    if (y + dy > y0 + M(4)) dy = -Between(1, M(1.5));
                    Hop h = Choose(dy, Special());
                    X += h.Gap; y += dy;
                    int w = M(Num.Lerp(3.2, 1.8, S) + R.Range(0.0, 1.0));
                    if (R.Chance(0.55)) Box(X, y - 1, w, 1, CellType.OneWay);
                    else { Box(X, y - M(1), w, M(1), CellType.Wall); if (w > 2 * M(0.5) + 1) Box(X + M(0.5), y - M(1.5), w - 2 * M(0.5), M(1.5) - M(1) + 1, CellType.Wall); }
                    X += w;
                }
                // the far lip must be in reach of the last platform
                int d = exit - y;
                if (d > rise) d = rise;
                Hop last = Choose(d, false);
                X += last.Gap; y += d;
                int end = X;
                for (int x = start; x < end; x++)
                {
                    Column(x, bottom); Put(x, bottom, CellType.Hazard);
                }
                Y = y;
            }

            /// <summary>Steps upwards, some of them behind a gap, some with spikes at the foot.</summary>
            public void StairClimb()
            {
                int target = Y + M(R.Range(6.0, 9.0) * Math.Min(1.4, _length)), rise = _reach.Rise(false);
                while (Y < target)
                {
                    int r = Between(Math.Max(1, rise - 1), rise);
                    double kind = R.Next();
                    int w = M(Num.Lerp(3.2, 1.8, S) + R.Range(0.0, 1.2));
                    if (kind < 0.45) { Hops.Add(new Hop { Gap = 0, Dy = r }); Ground(w, Y + r); }
                    else if (kind < 0.8) { Hop h = Choose(r, false); Pit(h.Gap, Y + r); Ground(w, Y + r); }
                    else { Hop h = Choose(0, false); Pit(Math.Max(1, h.Gap / 2), Y, 1); Ground(w, Y); }
                }
            }

            /// <summary>Drops with a run-up to the next obstacle; short enough to see the landing.</summary>
            public void Descent()
            {
                int target = Y - M(R.Range(7.0, 10.0) * Math.Min(1.4, _length));
                while (Y > target)
                {
                    int d = Between(M(1.5), M(3));
                    if (R.Chance(0.4)) { Hop h = Choose(-d, Special()); Pit(h.Gap, Y - d); }
                    Ground(M(R.Range(3.0, 4.5)), Y - d);
                    if (R.Chance(0.5)) { Hop h = Choose(0, false); Pit(Math.Max(1, h.Gap * 2 / 3), Y, 1); Ground(M(R.Range(2.0, 3.0)), Y); }
                }
            }

            /// <summary>Spike beds let into the ground, with blocks to use as stepping stones.</summary>
            public void HazardHop()
            {
                int n = Count(R.RangeInclusive(5, 6)), rise = _reach.Rise(false), y0 = Y;
                for (int i = 0; i < n; i++)
                {
                    Hop h = Choose(0, i > 1 && Special());
                    if (R.Chance(0.4))
                    {
                        // block, spikes, block: the bed is too long for one jump
                        int up = Between(1, rise);
                        Hop a = Choose(up, false);
                        Pit(a.Gap, Y, 1);
                        int w = M(R.Range(1.2, 2.0));
                        for (int k = 0; k < w; k++) Column(X + k, Y + up);
                        X += w;
                        Hop c = Choose(-up, false);
                        Pit(c.Gap, Y, 1);
                    }
                    else Pit(h.Gap, Y, 1);
                    int dy = R.Chance(0.35) ? 0 : R.Chance(0.5) ? Between(1, rise) : -Between(1, M(1));
                    if (Y + dy > y0 + M(3) || Y + dy < y0 - M(2.5)) dy = 0;
                    Ground(M(Num.Lerp(3.5, 1.8, S) + R.Range(0.0, 1.0)), Y);
                    if (dy != 0) { if (dy > 0) Hops.Add(new Hop { Gap = 0, Dy = dy }); Ground(M(R.Range(1.8, 3.2)), Y + dy); }
                }
            }

            /// <summary>Shaft with a doorway at the bottom left; thin platforms (and ladders for climbers) zigzag up to an exit on the right.</summary>
            public void Tower()
            {
                int rise = _reach.Rise(false), step = rise;
                bool dbl = _p.DoubleJump && S > 0.55;
                if (dbl) step = Math.Max(rise + 1, (int)Math.Floor(_reach.Rise(true) * 0.8));
                int wall = M(1), pw = M(R.Range(2.0, 2.8)), gap = Num.Clamp((int)Math.Floor(_reach.Gap(step, dbl, false) * Num.Lerp(0.3, 0.7, S) + 0.5), 1, M(4));
                int inner = Math.Max(2 * pw + gap, 2 * pw + 2 * BodyCells + 1), door = Tall + M(1);
                int levels = Math.Max(3, (int)Math.Ceiling(M(R.Range(10.0, 14.0) * Math.Min(1.3, _length)) / (double)step));
                int height = levels * step, floor = Y;
                Ground(M(1), floor);
                int wx = X;
                Ground(wall + inner, floor);
                int left = wx + wall, right = left + inner; // right = first column of the mass that carries the exit
                Box(wx, floor + door, wall, height + M(3) - door, CellType.Wall);
                bool atLeft = R.Chance(0.5);
                // the last platform sits across from the exit only when that jump is short enough
                bool lastLeft = inner - pw <= _reach.Gap(step, dbl, false);
                if (((levels - 2) % 2 == 0 ? atLeft : !atLeft) && !lastLeft) atLeft = !atLeft;
                int ladderAt = _p.CanClimb && levels >= 5 ? R.Range(1, levels - 3) : -1;
                for (int i = 1; i < levels; i++)
                {
                    bool l = (i % 2 == 1) == atLeft;
                    int shift = R.RangeInclusive(0, Math.Max(0, gap / 3));
                    int px = l ? left + shift : right - pw - shift, py = floor + i * step;
                    Box(px, py - 1, pw, 1, CellType.OneWay);
                    Hops.Add(new Hop { Gap = i == 1 ? 0 : gap, Dy = step, Double = dbl });
                    if (i != ladderAt) continue;
                    // two levels by ladder: same column, so the zigzag keeps its phase
                    int lx = px + pw / 2;
                    i += 2; py = floor + i * step;
                    Box(px, py - 1, pw, 1, CellType.OneWay);
                    Box(lx, floor + (i - 2) * step, 1, 2 * step, CellType.Ladder);
                }
                Hops.Add(new Hop { Gap = Math.Min(gap, inner - pw), Dy = step, Double = dbl });
                Ground(M(3), floor + height);
            }

            /// <summary>Tunnel under a hill: uneven floor, hanging rock, spikes where the ceiling leaves room to jump.</summary>
            public void Cave()
            {
                int n = Count(R.RangeInclusive(6, 7)), rise = _reach.Rise(false), jump = (int)Math.Ceiling(_p.JumpHeight / _cs), y0 = Y, x0 = X;
                Ground(M(1), Y);
                var floorTop = new List<int>(); // per column from x0: height the ceiling has to respect
                var clear = new List<int>();
                Action<int, int, int> note = (w, top, room) => { for (int i = 0; i < w; i++) { floorTop.Add(top); clear.Add(room); } };
                note(X - x0, Y, Tall + jump + 2);
                for (int i = 0; i < n; i++)
                {
                    int from = X, before = Y;
                    double kind = R.Next();
                    if (kind < 0.55)
                    {
                        Hop h = Choose(0, false);
                        int deep = R.Chance(0.5) ? 1 : M(1.5);
                        Pit(h.Gap, Y, deep);
                    }
                    else
                    {
                        int dy = R.Chance(0.5) ? Between(1, rise) : -Between(1, M(1.5));
                        if (Y + dy > y0 + M(3) || Y + dy < y0 - M(3)) dy = -dy > rise ? rise : -dy;
                        if (dy > 0) Hops.Add(new Hop { Gap = 0, Dy = dy });
                        Ground(M(R.Range(1.5, 2.5)), Y + dy);
                    }
                    note(X - from, Math.Max(before, Y), Tall + jump + 1);
                    from = X;
                    Ground(M(R.Range(2.5, 4.0)), Y);
                    // the middle of a stretch may be low: rock hangs down to just above the head
                    int lip = M(1), w0 = X - from;
                    note(Math.Min(lip, w0), Y, Tall + jump + 1);
                    if (w0 > 2 * lip) note(w0 - 2 * lip, Y, R.Chance(0.6) ? Tall + Between(1, 2) : Tall + jump);
                    if (w0 > lip) note(Math.Min(lip, w0 - lip), Y, Tall + jump + 1);
                }
                int len = floorTop.Count, hill = 0;
                for (int i = 0; i < len; i++) hill = Math.Max(hill, floorTop[i] + clear[i]);
                int thick = M(1.5), bump = 0, run = 0;
                for (int i = 0; i < len; i++)
                {
                    // roofline rises from both ends to a rounded top, in small terraces
                    int edge = Math.Min(i, len - 1 - i);
                    double t = Math.Min(1, edge / (double)M(6));
                    if (run-- <= 0) { bump = R.RangeInclusive(0, M(1)); run = M(R.Range(1.5, 3.5)); }
                    int low = floorTop[i] + clear[i], high = hill + thick + (int)Math.Floor(M(2.5) * t * (2 - t)) + (edge < M(1.5) ? 0 : bump);
                    Box(x0 + i, low, 1, high - low, CellType.Wall);
                }
            }

            // ---------------- optional upper route

            /// <summary>Thin platforms above the main line from <paramref name="from"/> to <paramref name="to"/>. Returns one spot per platform, or null.</summary>
            public List<Cell> UpperRoute(int from, int to)
            {
                _upper.Clear();
                int rise = _reach.Rise(false), top = _base[from], x = from + M(0.5);
                var spots = new List<Cell>();
                while (true)
                {
                    int w = M(R.Range(1.5, 2.6));
                    if (x + w > to) break;
                    int need = 0;
                    for (int i = x - 1; i <= x + w; i++) need = Math.Max(need, Surface(i));
                    need += Tall + 2;
                    int dy = need > top ? Math.Min(rise, need - top) : top > need + M(3) ? -Between(1, M(1.5)) : R.RangeInclusive(-1, Math.Min(1, rise));
                    if (top + dy < need && top + dy >= need - rise && spots.Count > 0) dy = Math.Min(rise, need - top);
                    int y = top + dy;
                    // the first steps may be low above the pad, later ones must leave the main line its headroom
                    int max = Math.Max(1, _reach.Gap(dy, false, false));
                    int gap = spots.Count == 0 ? 0 : Num.Clamp((int)Math.Floor(max * Math.Min(1, S + R.Range(-0.1, 0.15)) + 0.5), 1, max);
                    if (y < need && spots.Count > 0) gap = Math.Min(gap, M(1));
                    x += gap;
                    if (x + w > to) break;
                    bool ok = true;
                    for (int j = y - 1; j < y + Tall + 1 && ok; j++) for (int i = x; i < x + w && ok; i++) ok = At(i, j) == CellType.Void;
                    if (!ok) break;
                    for (int i = x; i < x + w; i++) { Put(i, y - 1, CellType.OneWay); _upper.Add((y - 1) * _w + i); }
                    spots.Add(new Cell(x + w / 2, y));
                    top = y; x += w;
                }
                if (spots.Count >= 4) return spots;
                RemoveUpper();
                return null;
            }

            private int Surface(int x)
            {
                for (int y = Math.Min(_h - 1, _base[Math.Min(x, _w - 1)] + M(16)); y > 0; y--)
                    if (At(x, y) != CellType.Void && !_upper.Contains(y * _w + x)) return y + 1;
                return 0;
            }

            public void RemoveUpper() { foreach (int i in _upper) _c[i] = CellType.Void; _upper.Clear(); }
            public void CommitUpper() { foreach (int i in _upper) UpperCells.Add(new Cell(i % _w, i / _w)); _upper.Clear(); }
            /// <summary>Platforms of all accepted upper routes.</summary>
            public readonly List<Cell> UpperCells = new List<Cell>();

            // ---------------- output

            private void Range(int x0, int x1, out int lo, out int hi)
            {
                lo = int.MaxValue; hi = 0;
                for (int x = x0; x < x1; x++)
                {
                    lo = Math.Min(lo, _base[x]);
                    for (int y = _h - 1; y >= _base[x]; y--) if (_c[y * _w + x] != CellType.Void) { hi = Math.Max(hi, y); break; }
                    hi = Math.Max(hi, _base[x]);
                }
            }

            /// <summary>Copy of some columns, with open sky above.</summary>
            public GridData Window(int x0, int x1, out int dropY)
            {
                int lo, hi;
                Range(x0, x1, out lo, out hi);
                dropY = lo - 2;
                var g = new GridData(x1 - x0, hi - dropY + M(5) + _reach.Rise(true), _cs) { Plane = "xy" };
                Copy(g, x0, dropY);
                return g;
            }

            private void Copy(GridData g, int x0, int y0)
            {
                for (int y = 0; y < g.Height; y++)
                    for (int x = 0; x < g.Width; x++)
                        g.Cells[g.Idx(x, y)] = y + y0 < _base[x0 + x] ? CellType.Wall : At(x0 + x, y + y0);
            }

            public GridData Finish(double cs, out int dropY)
            {
                int lo, hi;
                Range(0, X, out lo, out hi);
                _minTop = _h; _maxTop = 0;
                for (int x = M(1); x < X - M(1); x++) { if (At(x, _base[x]) == CellType.Hazard) continue; _minTop = Math.Min(_minTop, _base[x]); _maxTop = Math.Max(_maxTop, _base[x]); }
                dropY = lo - M(2);
                var g = new GridData(X, hi - dropY + M(5), cs) { Plane = "xy" };
                Copy(g, 0, dropY);
                return g;
            }

            /// <summary>Difference between the lowest and the highest main ground, cells.</summary>
            public int HeightRange() { return _maxTop - _minTop; }
        }
    }
}
