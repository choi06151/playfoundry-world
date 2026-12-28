using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>Top-down tile map from a tile set by wave function collapse. spec.tilemap.tile_set picks the set, layout.width/height the size in cells.</summary>
    public sealed class WfcTilemapGenerator : IMapGenerator
    {
        private readonly TileSetDef _custom;

        public WfcTilemapGenerator() { }
        /// <summary>Uses this set instead of looking up spec.tilemap.tile_set.</summary>
        public WfcTilemapGenerator(TileSetDef tileSet) { _custom = tileSet; }

        public string Id { get { return "tilemap_wfc"; } }
        public string Version { get { return "1.0.0"; } }
        public IReadOnlyList<string> MapTypes { get { return new[] { MapTypeNames }; } }
        private const string MapTypeNames = WorldStudio.Core.MapTypes.TilemapWfc;

        public MapData Generate(LevelSpec spec, long seed)
        {
            TilemapSpec ts = spec.Tilemap ?? new TilemapSpec();
            TileSetDef set = _custom ?? TileSets.Get(ts.TileSet);
            LayoutSpec layout = spec.Layout ?? new LayoutSpec();
            int step = set.TileSize - set.Overlap, w = set.DefaultWidth, h = set.DefaultHeight;
            if (set.TileSize > 1 && layout.RoomCount > 0)
            {
                // about four tiles per room, 4:3
                h = Math.Max(4, (int)Math.Ceiling(Math.Sqrt(layout.RoomCount * 4 * 0.75)));
                w = Math.Max(5, (layout.RoomCount * 4 + h - 1) / h);
            }
            if (layout.Width > 0) w = (layout.Width - set.Overlap) / step;
            if (layout.Height > 0) h = (layout.Height - set.Overlap) / step;
            int min = set.TileSize > 1 ? 3 : 12;
            if (w < min || h < min) throw new SpecException("Tile set '" + set.Id + "' needs at least " + (min * step + set.Overlap) + " x " + (min * step + set.Overlap) + " cells.");
            if ((long)w * h > 40000) throw new SpecException("WFC map of " + w + "x" + h + " tiles is too large (limit 40000).");

            Rng rng = new Rng(seed);
            MapData map = null;
            WfcResult r = WfcSolver.Solve(set, w, h, rng, Math.Max(1, ts.MaxBacktracks), set.TileSize > 1 ? 60 : 12, candidate =>
            {
                map = Build(spec, seed, candidate, layout, ts);
                return map != null;
            });
            map.Stats["wfc_attempts"] = r.Attempts;
            map.Stats["wfc_backtracks"] = r.Backtracks;
            map.History.Add("tile set " + set.Id + ", " + w + "x" + h + " tiles, attempt " + r.Attempts + ", " + r.Backtracks + " backtracks");
            return map;
        }

        /// <summary>Null when the layout is too poor to play.</summary>
        private MapData Build(LevelSpec spec, long seed, WfcResult r, LayoutSpec layout, TilemapSpec ts)
        {
            TileSetDef set = r.Set;
            double cs = layout.CellSize > 0 ? layout.CellSize : 1;
            MapData map = MapFactory.New(spec, seed, this);
            GridData g = Compose(r, cs, set.TileSize == 1 || ts.Tiling == "wfc");
            map.Grid = g;
            map.BoundsMin = new Vec3(0, 0, 0);
            map.BoundsMax = new Vec3(g.Width * cs, set.TileSize > 1 ? layout.WallHeight : 0, g.Height * cs).Rounded();

            bool ok = set.TileSize > 1 ? RoomGraph(map, r, layout) : RegionGraph(map, r, layout);
            if (!ok) return null;
            Finish(map, spec);
            if (set.TileSize > 1)
            {
                Trim(g);
                if (ts.Tiling != "wfc") AutoTiler.Apply(g, ts.Tiling);
            }
            int open = 0;
            foreach (int c in g.Cells) if (CellType.IsOpen(c)) open++;
            map.Stats["cells"] = g.Cells.Length;
            map.Stats["open_cells"] = open;
            map.Stats["rooms"] = map.Graph.Nodes.Count;
            return map;
        }

        /// <summary>Writes the tiles into cells and, when asked, one visual tile per cell ("name", or "name:col_row" for tiles larger than a cell, row 0 = top).</summary>
        private static GridData Compose(WfcResult r, double cs, bool keepTiles)
        {
            int size = r.Set.TileSize, over = r.Set.Overlap, step = size - over;
            var g = new GridData(r.Width * step + over, r.Height * step + over, cs);
            var names = new TileNameTable();
            if (keepTiles) g.Tiles = new int[g.Cells.Length];
            for (int y = 0; y < g.Height; y++)
                for (int x = 0; x < g.Width; x++)
                {
                    int tx = Math.Min(x / step, r.Width - 1), ty = Math.Min(y / step, r.Height - 1);
                    TileVariant v = r.At(tx, ty);
                    int col = x - tx * step, row = size - 1 - (y - ty * step);
                    g.Cells[g.Idx(x, y)] = v.CellAt(col, row);
                    if (keepTiles) g.Tiles[g.Idx(x, y)] = names.Index(size == 1 ? v.Name : v.Name + ":" + col + "_" + row);
                }
            if (keepTiles) g.TileNames = names.Names;
            return g;
        }

        /// <summary>Wall that no open cell can see becomes void: less geometry, same collision.</summary>
        private static void Trim(GridData g)
        {
            var next = (int[])g.Cells.Clone();
            for (int y = 0; y < g.Height; y++)
                for (int x = 0; x < g.Width; x++)
                {
                    if (g.At(x, y) != CellType.Wall) continue;
                    bool needed = false;
                    for (int d = 0; d < 8 && !needed; d++)
                    {
                        int c = g.At(x + Dirs.X8[d], y + Dirs.Y8[d]);
                        needed = c != CellType.Wall && c != CellType.Void;
                    }
                    if (!needed) next[g.Idx(x, y)] = CellType.Void;
                }
            // Small voids inside a wall block would only be holes in the picture.
            var seen = new bool[next.Length];
            for (int i = 0; i < next.Length; i++)
            {
                if (seen[i] || next[i] != CellType.Void) continue;
                var area = new List<int> { i };
                seen[i] = true;
                for (int q = 0; q < area.Count; q++)
                    for (int s = 0; s < 4; s++)
                    {
                        int x = area[q] % g.Width + SideX[s], y = area[q] / g.Width + SideY[s];
                        if (!g.In(x, y) || seen[g.Idx(x, y)] || next[g.Idx(x, y)] != CellType.Void) continue;
                        seen[g.Idx(x, y)] = true;
                        area.Add(g.Idx(x, y));
                    }
                if (area.Count < 30) foreach (int j in area) next[j] = CellType.Wall;
            }
            g.Cells = next;
        }

        // ------------------------------------------------------------ rooms from multi-cell tiles

        private static readonly int[] SideX = { 0, 1, 0, -1 }, SideY = { 1, 0, -1, 0 };

        private static bool RoomGraph(MapData map, WfcResult r, LayoutSpec layout)
        {
            GridData g = map.Grid;
            int n = r.Width * r.Height, step = r.Set.TileSize - r.Set.Overlap, size = r.Set.TileSize;
            // Rooms: room tiles joined by an edge that is more than a doorway.
            var room = new int[n];
            for (int i = 0; i < n; i++) room[i] = -1;
            var members = new List<List<int>>();
            for (int i = 0; i < n; i++)
            {
                if (room[i] >= 0 || r.Variants[r.Tiles[i]].Def.Kind != "room") continue;
                var list = new List<int> { i };
                room[i] = members.Count;
                for (int q = 0; q < list.Count; q++)
                    for (int s = 0; s < 4; s++)
                    {
                        int j = Step(r, list[q], s);
                        if (j < 0 || room[j] >= 0 || r.Variants[r.Tiles[j]].Def.Kind != "room") continue;
                        int open = 0;
                        foreach (char c in r.Variants[r.Tiles[list[q]]].Sockets[s]) if (c == '.') open++;
                        if (open * 2 <= size) continue;
                        room[j] = members.Count; list.Add(j);
                    }
                members.Add(list);
            }
            int solid = 0;
            foreach (int t in r.Tiles) if (r.Variants[t].Def.Kind == "solid") solid++;
            int fits = layout.Width > 0 || layout.Height > 0 ? n / 4 : Math.Min(layout.RoomCount, n / 4); // a given size decides over the wished number
            if (members.Count < Math.Max(3, (fits * 2 + 2) / 3) || members.Count > Math.Max(6, fits * 3 / 2) || solid * 100 > n * 45) return false;

            for (int k = 0; k < members.Count; k++)
            {
                int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1, area = 0;
                double sx = 0, sy = 0;
                foreach (int t in members[k])
                    for (int y = t / r.Width * step; y < t / r.Width * step + size; y++)
                        for (int x = t % r.Width * step; x < t % r.Width * step + size; x++)
                        {
                            int c = g.At(x, y);
                            if (c == CellType.Wall || c == CellType.Void || g.Room[g.Idx(x, y)] >= 0) continue;
                            // the doorway row is shared with the neighbour; it belongs to the room only when the neighbour is the same room
                            if (OnOuterEdge(r, room, t, x - t % r.Width * step, y - t / r.Width * step)) continue;
                            g.Room[g.Idx(x, y)] = k;
                            x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y);
                            sx += x; sy += y; area++;
                        }
                Cell centre = ClearCell(g, k, sx / area, sy / area);
                map.Graph.Nodes.Add(new GraphNode
                {
                    Id = "room_" + k.ToString("00"), Role = Roles.Combat, Rect = new RectI(x0, y0, x1 - x0 + 1, y1 - y0 + 1),
                    Center = g.World(centre.X, centre.Y).Rounded(), Area = Num.R(area * g.CellSize * g.CellSize)
                });
            }

            // Links: grow all rooms through the corridors at once; two rooms are linked where their fronts meet.
            var owner = new int[n]; var from = new int[n]; var dist = new int[n];
            var queue = new List<int>();
            for (int i = 0; i < n; i++) { owner[i] = room[i]; from[i] = -1; if (room[i] >= 0) queue.Add(i); }
            for (int q = 0; q < queue.Count; q++)
                for (int s = 0; s < 4; s++)
                {
                    int i = queue[q], j = Step(r, i, s);
                    if (j < 0 || !r.Variants[r.Tiles[i]].Exits[s] || owner[j] >= 0) continue;
                    owner[j] = owner[i]; from[j] = i; dist[j] = dist[i] + 1; queue.Add(j);
                }
            var found = new List<int[]>(); // rooms a<b, tiles i j, length
            for (int i = 0; i < n; i++)
                for (int s = 0; s < 2; s++)
                {
                    int j = Step(r, i, s);
                    if (j < 0 || owner[i] < 0 || owner[j] < 0 || owner[i] == owner[j] || !r.Variants[r.Tiles[i]].Exits[s]) continue;
                    int a = owner[i] < owner[j] ? i : j, b = a == i ? j : i, len = dist[i] + dist[j] + 1;
                    int[] old = found.Find(f => f[0] == owner[a] && f[1] == owner[b]);
                    if (old == null) found.Add(new[] { owner[a], owner[b], a, b, len });
                    else if (len < old[4]) { old[2] = a; old[3] = b; old[4] = len; }
                }
            // Corridors that lead nowhere are fine as a detour, not as a maze of their own.
            var used = new bool[n];
            foreach (int[] f in found)
            {
                for (int i = f[2]; i >= 0; i = from[i]) used[i] = true;
                for (int i = f[3]; i >= 0; i = from[i]) used[i] = true;
            }
            int idle = 0;
            for (int i = 0; i < n; i++) if (r.Variants[r.Tiles[i]].Def.Kind == "corridor" && !used[i]) idle++;
            if (idle > 2) return false;

            foreach (int[] f in found)
            {
                var path = new List<int>();
                for (int i = f[2]; i >= 0; i = from[i]) path.Add(i);
                path.Reverse();
                for (int i = f[3]; i >= 0; i = from[i]) path.Add(i);
                var cells = new List<Vec3> { map.Graph.Nodes[f[0]].Center };
                for (int i = 0; i < path.Count; i++)
                {
                    if (room[path[i]] < 0) cells.Add(g.World(path[i] % r.Width * step + size / 2, path[i] / r.Width * step + size / 2).Rounded());
                    if (i + 1 < path.Count && (room[path[i]] < 0) != (room[path[i + 1]] < 0) || (i == 0 && path.Count == 2))
                    {
                        // doorway between a room and what follows
                        int dx = path[i + 1] % r.Width - path[i] % r.Width, dy = path[i + 1] / r.Width - path[i] / r.Width;
                        cells.Add(g.World(path[i] % r.Width * step + size / 2 + dx * (step / 2), path[i] / r.Width * step + size / 2 + dy * (step / 2)).Rounded());
                    }
                }
                cells.Add(map.Graph.Nodes[f[1]].Center);
                AddEdge(map, f[0], f[1], cells);
            }
            return PickEnds(map, (r.Width + r.Height) * step * 0.45 * g.CellSize);
        }

        private static int Step(WfcResult r, int i, int side)
        {
            int x = i % r.Width + SideX[side], y = i / r.Width + SideY[side];
            return x < 0 || y < 0 || x >= r.Width || y >= r.Height ? -1 : y * r.Width + x;
        }

        private static bool OnOuterEdge(WfcResult r, int[] room, int t, int lx, int ly)
        {
            int last = r.Set.TileSize - 1;
            int[] sides = { ly == last ? 0 : -1, lx == last ? 1 : -1, ly == 0 ? 2 : -1, lx == 0 ? 3 : -1 };
            foreach (int s in sides)
            {
                if (s < 0) continue;
                int j = Step(r, t, s);
                if (j < 0 || room[j] != room[t]) return true;
            }
            return false;
        }

        /// <summary>Floor cell of a room closest to a point, preferring cells with floor all around.</summary>
        private static Cell ClearCell(GridData g, int room, double px, double py)
        {
            Cell best = new Cell(-1, -1);
            double bd = double.MaxValue;
            for (int y = 0; y < g.Height; y++)
                for (int x = 0; x < g.Width; x++)
                {
                    if ((room >= 0 && g.Room[g.Idx(x, y)] != room) || g.At(x, y) != CellType.Floor) continue;
                    double d = (x - px) * (x - px) + (y - py) * (y - py);
                    for (int k = 0; k < 8; k++) if (g.At(x + Dirs.X8[k], y + Dirs.Y8[k]) != CellType.Floor) d += 1000;
                    if (d < bd) { bd = d; best = new Cell(x, y); }
                }
            return best;
        }

        // ------------------------------------------------------------ regions of a one-cell-per-tile map

        /// <summary>Points of interest spread over the walkable land by farthest-point sampling on walking distance, linked by the shortest paths.</summary>
        private static bool RegionGraph(MapData map, WfcResult r, LayoutSpec layout)
        {
            GridData g = map.Grid;
            int n = g.Cells.Length, open = 0;
            for (int i = 0; i < n; i++) if (CellType.IsOpen(g.Cells[i])) open++;
            if (open * 100 < n * 38) return false;
            Func<int, int> room = i => // how cramped a cell is: blocked cells within two steps
            {
                int c = 0;
                for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) if (!g.Open(i % g.Width + dx, i / g.Width + dy)) c++;
                return c;
            };
            var spacious = new bool[n];
            int first = -1;
            for (int i = 0; i < n; i++) { spacious[i] = g.Cells[i] == CellType.Floor && room(i) == 0; if (first < 0 && spacious[i]) first = i; }
            if (first < 0) return false;

            int start = Farthest(Walk(g, first, null), spacious), goal = Farthest(Walk(g, start, null), spacious);
            int[] fromStart = Walk(g, start, null);
            if (goal < 0 || fromStart[goal] < (g.Width + g.Height) / 2) return false;
            var points = new List<int> { start, goal };
            var near = new int[n];
            int[] fromGoal = Walk(g, goal, null);
            for (int i = 0; i < n; i++) near[i] = fromStart[i] < 0 ? -1 : Math.Min(fromStart[i], fromGoal[i]);
            int wanted = Math.Min(layout.RoomCount > 0 ? layout.RoomCount : 8, open / 90);
            while (points.Count < wanted)
            {
                int p = Farthest(near, spacious);
                if (p < 0 || near[p] < 9) break;
                points.Add(p);
                int[] d = Walk(g, p, null);
                for (int i = 0; i < n; i++) if (near[i] >= 0) near[i] = Math.Min(near[i], d[i]);
            }

            for (int k = 0; k < points.Count; k++)
            {
                int cx = points[k] % g.Width, cy = points[k] / g.Width, area = 0;
                for (int y = cy - 3; y <= cy + 3; y++)
                    for (int x = cx - 3; x <= cx + 3; x++)
                        if (g.Open(x, y) && g.Room[g.Idx(x, y)] < 0) { g.Room[g.Idx(x, y)] = k; area++; }
                int x0 = Math.Max(0, cx - 3), y0 = Math.Max(0, cy - 3);
                map.Graph.Nodes.Add(new GraphNode
                {
                    Id = "region_" + k.ToString("00"), Role = Roles.Explore, Center = g.World(cx, cy).Rounded(), Area = Num.R(area * g.CellSize * g.CellSize),
                    Rect = new RectI(x0, y0, Math.Min(g.Width, cx + 4) - x0, Math.Min(g.Height, cy + 4) - y0)
                });
            }

            // Voronoi fronts on walking distance, as for the rooms.
            var parent = new int[n];
            var owner = new int[n];
            int[] depth = Walk(g, -1, points, parent, owner);
            var found = new List<int[]>();
            for (int i = 0; i < n; i++)
                for (int s = 0; s < 2; s++)
                {
                    int x = i % g.Width + SideX[s], y = i / g.Width + SideY[s];
                    if (!g.In(x, y)) continue;
                    int j = g.Idx(x, y);
                    if (depth[i] < 0 || depth[j] < 0 || owner[i] == owner[j]) continue;
                    int a = owner[i] < owner[j] ? i : j, b = a == i ? j : i, len = depth[i] + depth[j] + 1;
                    int[] old = found.Find(f => f[0] == owner[a] && f[1] == owner[b]);
                    if (old == null) found.Add(new[] { owner[a], owner[b], a, b, len });
                    else if (len < old[4]) { old[2] = a; old[3] = b; old[4] = len; }
                }
            // Keep the spanning tree and a few short extra links; every Voronoi neighbour would be a triangulation, not a road net.
            found.Sort((p, q) => p[4] != q[4] ? p[4].CompareTo(q[4]) : p[0] != q[0] ? p[0].CompareTo(q[0]) : p[1].CompareTo(q[1]));
            int extra = Math.Max(0, layout.LoopCount);
            var set = new DisjointSet(points.Count);
            foreach (int[] f in found)
            {
                if (!set.Join(f[0], f[1]) && extra-- <= 0) continue;
                var cells = new List<Vec3>();
                var path = new List<int>();
                for (int i = f[2]; i >= 0; i = parent[i]) path.Add(i);
                path.Reverse();
                for (int i = f[3]; i >= 0; i = parent[i]) path.Add(i);
                for (int i = 0; i < path.Count; i++)
                    if (i == 0 || i == path.Count - 1 || path[i] - path[i - 1] != path[i + 1] - path[i]) cells.Add(g.World(path[i] % g.Width, path[i] / g.Width).Rounded());
                AddEdge(map, f[0], f[1], cells);
            }
            map.Graph.Nodes[0].Role = Roles.Start;
            map.Graph.Nodes[1].Role = Roles.Goal;
            return true;
        }

        private static int Farthest(int[] dist, bool[] allowed)
        {
            int best = -1;
            for (int i = 0; i < dist.Length; i++) if (allowed[i] && dist[i] >= 0 && (best < 0 || dist[i] > dist[best])) best = i;
            return best;
        }

        private static int[] Walk(GridData g, int source, List<int> sources, int[] parent = null, int[] owner = null)
        {
            var dist = new int[g.Cells.Length];
            for (int i = 0; i < dist.Length; i++) dist[i] = -1;
            var queue = new List<int>();
            if (sources == null) queue.Add(source); else queue.AddRange(sources);
            for (int i = 0; i < queue.Count; i++) { dist[queue[i]] = 0; if (parent != null) parent[queue[i]] = -1; if (owner != null) owner[queue[i]] = i; }
            for (int q = 0; q < queue.Count; q++)
            {
                int i = queue[q], back = parent != null && parent[i] >= 0 ? i - parent[i] : 0;
                for (int k = -1; k < 4; k++)
                {
                    // continue in the same direction first: fewer bends in the stored paths
                    int x = i % g.Width, y = i / g.Width;
                    if (k < 0) { if (back == 0) continue; if (back == 1) x++; else if (back == -1) x--; else if (back > 0) y++; else y--; }
                    else { x += SideX[k]; y += SideY[k]; }
                    if (!g.Open(x, y) || g.At(x, y) == CellType.Hazard) continue;
                    int j = g.Idx(x, y);
                    if (dist[j] >= 0) continue;
                    dist[j] = dist[i] + 1;
                    if (parent != null) parent[j] = i;
                    if (owner != null) owner[j] = owner[i];
                    queue.Add(j);
                }
            }
            return dist;
        }

        // ------------------------------------------------------------ graph helpers

        private static void AddEdge(MapData map, int a, int b, List<Vec3> path)
        {
            double len = 0;
            for (int i = 1; i < path.Count; i++) len += Vec3.Distance(path[i - 1], path[i]);
            map.Graph.Edges.Add(new GraphEdge
            {
                Id = "edge_" + map.Graph.Edges.Count.ToString("00"), From = map.Graph.Nodes[a].Id, To = map.Graph.Nodes[b].Id, Kind = "corridor", Path = path, Length = Num.R(len)
            });
        }

        private static double[] Distances(LayoutGraph graph, int source, int[] parentEdge)
        {
            int n = graph.Nodes.Count;
            var d = new double[n];
            for (int i = 0; i < n; i++) { d[i] = double.PositiveInfinity; if (parentEdge != null) parentEdge[i] = -1; }
            d[source] = 0;
            for (bool changed = true; changed;)
            {
                changed = false;
                for (int e = 0; e < graph.Edges.Count; e++)
                {
                    int a = Index(graph, graph.Edges[e].From), b = Index(graph, graph.Edges[e].To);
                    double l = Math.Max(0.01, graph.Edges[e].Length);
                    if (d[a] + l < d[b] - 1e-9) { d[b] = d[a] + l; if (parentEdge != null) parentEdge[b] = e; changed = true; }
                    if (d[b] + l < d[a] - 1e-9) { d[a] = d[b] + l; if (parentEdge != null) parentEdge[a] = e; changed = true; }
                }
            }
            return d;
        }

        private static int Index(LayoutGraph g, string id) { return g.Nodes.FindIndex(n => n.Id == id); }

        /// <summary>The two rooms with the longest shortest route become start and goal; the smaller one is the start.</summary>
        private static bool PickEnds(MapData map, double minDistance)
        {
            int n = map.Graph.Nodes.Count, bestA = -1, bestB = -1;
            double best = 0;
            for (int a = 0; a < n; a++)
            {
                double[] d = Distances(map.Graph, a, null);
                for (int b = 0; b < n; b++)
                {
                    if (double.IsPositiveInfinity(d[b])) return false;
                    if (b > a && d[b] > best + 1e-6) { best = d[b]; bestA = a; bestB = b; }
                }
            }
            if (bestA < 0 || best < minDistance) return false;
            if (map.Graph.Nodes[bestA].Area > map.Graph.Nodes[bestB].Area) { int t = bestA; bestA = bestB; bestB = t; }
            map.Graph.Nodes[bestA].Role = Roles.Start;
            map.Graph.Nodes[bestB].Role = Roles.Goal;
            return true;
        }

        /// <summary>Critical path, depth, progress, loop flags, simple roles, spawn and goal.</summary>
        private static void Finish(MapData map, LevelSpec spec)
        {
            LayoutGraph graph = map.Graph;
            int start = graph.Nodes.FindIndex(n => n.Role == Roles.Start), goal = graph.Nodes.FindIndex(n => n.Role == Roles.Goal);
            var via = new int[graph.Nodes.Count];
            double[] d = Distances(graph, start, via);
            for (int i = goal; ; )
            {
                graph.Nodes[i].Critical = true;
                graph.CriticalPath.Insert(0, graph.Nodes[i].Id);
                if (i == start) break;
                GraphEdge e = graph.Edges[via[i]];
                e.Critical = true;
                i = Index(graph, e.From == graph.Nodes[i].Id ? e.To : e.From);
            }
            for (int e = 0; e < graph.Edges.Count; e++) graph.Edges[e].Loop = Array.IndexOf(via, e) < 0;

            var depth = new int[graph.Nodes.Count];
            for (int i = 0; i < depth.Length; i++) depth[i] = i == start ? 0 : -1;
            for (int k = 0; k < depth.Length; k++)
                foreach (GraphEdge e in graph.Edges)
                {
                    int a = Index(graph, e.From), b = Index(graph, e.To);
                    if (depth[a] == k && depth[b] < 0) depth[b] = k + 1;
                    if (depth[b] == k && depth[a] < 0) depth[a] = k + 1;
                }
            double difficulty = spec.Gameplay != null ? Num.Clamp01(spec.Gameplay.Difficulty) : 0.5;
            bool treasure = false;
            for (int i = 0; i < graph.Nodes.Count; i++)
            {
                GraphNode n = graph.Nodes[i];
                n.Depth = depth[i];
                n.Progress = Num.R(Num.Clamp01(d[i] / d[goal]));
                n.Intensity = Num.R(i == start ? 0 : (0.25 + 0.75 * n.Progress) * (0.5 + 0.5 * difficulty));
                if (n.Role != Roles.Combat || n.Critical) continue;
                int links = 0;
                foreach (GraphEdge e in graph.EdgesOf(n.Id)) links++;
                n.Role = links == 1 && !treasure ? Roles.Treasure : Roles.Explore;
                treasure |= n.Role == Roles.Treasure;
            }
            map.Spawn = graph.Nodes[start].Center;
            map.Goal = graph.Nodes[goal].Center;
            map.Stats["critical_path_m"] = Num.R(d[goal]);
            map.Place(Kinds.PlayerSpawn, "player_spawn", map.Spawn, 0, graph.Nodes[start].Id);
            map.Place(Kinds.Goal, "goal", map.Goal, 0, graph.Nodes[goal].Id);
        }

        private sealed class DisjointSet
        {
            private readonly int[] _p;
            public DisjointSet(int n) { _p = new int[n]; for (int i = 0; i < n; i++) _p[i] = i; }
            private int Find(int i) { while (_p[i] != i) i = _p[i] = _p[_p[i]]; return i; }
            public bool Join(int a, int b) { a = Find(a); b = Find(b); if (a == b) return false; _p[b] = a; return true; }
        }
    }
}
