using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>Map generator for voxel worlds: builds the world, then picks start, goal, landmarks and caves that the player can really reach.</summary>
    public sealed class VoxelGenerator : IMapGenerator
    {
        public const string GeneratorId = "voxel";
        private static readonly string[] Types = { MapTypes.Voxel };
        public string Id { get { return GeneratorId; } }
        public string Version { get { return "1.0"; } }
        IReadOnlyList<string> IMapGenerator.MapTypes { get { return Types; } }

        private sealed class Poi { public string Id, Role, Biome, Notes; public int Node; public VoxelCave Cave; }

        public MapData Generate(LevelSpec spec, long seed)
        {
            VoxelSpec vs = spec.Voxel ?? new VoxelSpec();
            MapData map = MapFactory.New(spec, seed, this);
            PlayerProfile player = map.Player;
            if (vs.VoxelSize > player.StepHeight + 1e-9 && vs.VoxelSize > player.JumpHeight * 0.9)
                throw new SpecException("voxel.voxel_size " + vs.VoxelSize + " cannot be climbed: the player steps " + player.StepHeight + " m and jumps " + player.JumpHeight + " m");
            var world = new VoxelWorldGenerator(vs, seed);
            VoxelVolume volume;
            map.Voxels = world.Generate(out volume);
            double size = vs.VoxelSize;
            map.BoundsMin = new Vec3(0, 0, 0);
            map.BoundsMax = new Vec3(volume.SizeX * size, volume.SizeY * size, volume.SizeZ * size).Rounded();

            var nav = new VoxelNav(map, volume);
            List<Poi> pois = PickPois(map, world, volume, nav, vs);
            nav = FillTraps(map, volume, nav, pois);
            BuildGraph(map, nav, pois);
            Decorate(map, volume, nav, pois, size);
            Measure(map, world, volume);
            return map;
        }

        /// <summary>
        /// Raises the floor of pits that can be entered but not left. Works from the deepest layer up, so a pit only gets as shallow as needed.
        /// Node ids change with the volume, hence the points of interest are looked up again.
        /// </summary>
        private static VoxelNav FillTraps(MapData map, VoxelVolume v, VoxelNav nav, List<Poi> pois)
        {
            int filled = 0, sx = v.SizeX, sz = v.SizeZ; double size = v.VoxelSize;
            for (int round = 0; round < 40; round++)
            {
                var fall = new VoxelNav(map, v, 1e6); bool[] seen = Pathfinder.Flood(fall, new[] { pois[0].Node }, null, true), back = Pathfinder.FloodBackward(nav, pois[0].Node, null, true);
                var done = new bool[nav.Count]; var links = new List<NavLink>(); var fill = new List<int>();
                for (int n = 0; n < nav.Count; n++)
                {
                    if (!seen[n] || back[n] || done[n]) continue;
                    var comp = new List<int> { n }; done[n] = true; int low = int.MaxValue;
                    for (int i = 0; i < comp.Count; i++)
                    {
                        low = Math.Min(low, (int)Math.Round((nav.Position(comp[i]).Y - v.Origin.Y) / size));
                        fall.Links(comp[i], links); foreach (NavLink l in links) if (seen[l.To] && !back[l.To] && !done[l.To]) { done[l.To] = true; comp.Add(l.To); }
                    }
                    foreach (int c in comp) if ((int)Math.Round((nav.Position(c).Y - v.Origin.Y) / size) == low) fill.Add(c);
                }
                if (fill.Count == 0) { if (filled > 0) map.History.Add("voxel: raised " + filled + " floor voxels in pits that could not be left"); break; }
                if (round == 39) throw new GenerationException("voxel: pits remain that cannot be left");
                foreach (int c in fill)
                {
                    Vec3 q = nav.Position(c); int x = (int)((q.X - v.Origin.X) / size), y = (int)Math.Round((q.Y - v.Origin.Y) / size), z = (int)((q.Z - v.Origin.Z) / size);
                    int below = v.Get(x, y - 1, z); v.Set(x, y, z, v.IsSolidId(below) ? below : VoxelPalette.Gravel); filled++;
                }
                var spots = pois.ConvertAll(k => nav.Position(k.Node)); nav = new VoxelNav(map, v);
                for (int i = 0; i < pois.Count; i++) { pois[i].Node = nav.Nearest(spots[i]); if (pois[i].Node < 0) throw new GenerationException("voxel: a place was lost while filling pits"); }
            }
            if (filled > 0) foreach (VoxelChunk c in map.Voxels.Chunks) c.Rle = VoxelVolume.Encode(v.ReadChunk(c.X, c.Y, c.Z));
            return nav;
        }

        private static int BiomeAt(MapData map, VoxelVolume v, Vec3 p)
        {
            int x = Num.Clamp((int)(p.X / v.VoxelSize), 0, v.SizeX - 1), z = Num.Clamp((int)(p.Z / v.VoxelSize), 0, v.SizeZ - 1);
            return map.Voxels.ColumnBiome[z * v.SizeX + x];
        }

        private static int NodeNear(VoxelNav nav, Vec3 voxel)
        {
            // Cave floors slope, so the planned feet level can be a voxel or two above the real floor.
            for (int k = 0; k <= 3; k++) { int n = nav.NodeAt((int)voxel.X, (int)voxel.Y - k, (int)voxel.Z); if (n >= 0) return n; }
            return -1;
        }

        private static List<Poi> PickPois(MapData map, VoxelWorldGenerator world, VoxelVolume v, VoxelNav nav, VoxelSpec spec)
        {
            double size = v.VoxelSize;
            var spots = new List<int>();
            foreach (Vec3 c in world.Clearings) { int n = NodeNear(nav, c); if (n >= 0 && !nav.IsWater(n)) spots.Add(n); }
            if (spots.Count < 2) throw new GenerationException("voxel: fewer than two open places on dry land");
            bool cavesWanted = world.Caves.Count > 0;
            if (spec.CaveDensity > 0 && !cavesWanted) throw new GenerationException("voxel: no room for a cave in this landscape");

            var back = new List<bool[]>(); // from each chamber, so that nobody can get stuck in a cave
            foreach (VoxelCave c in world.Caves) { int n = NodeNear(nav, c.Chamber); back.Add(n < 0 ? new bool[nav.Count] : Pathfinder.Flood(nav, new[] { n }, null, true)); }

            // Start where most other places are reachable and can also be left again; earlier (lower) spots win ties.
            int start = -1, goal = -1; double best = double.NegativeInfinity;
            var reach = new bool[spots.Count][];
            for (int i = 0; i < spots.Count; i++) reach[i] = Pathfinder.Flood(nav, new[] { spots[i] }, null, true);
            for (int i = 0; i < spots.Count; i++)
            {
                int caves = 0, places = 0;
                for (int c = 0; c < world.Caves.Count; c++) if (back[c][spots[i]] && CaveReached(nav, reach[i], world.Caves[c])) caves++;
                for (int j = 0; j < spots.Count; j++) if (j != i && reach[i][spots[j]] && reach[j][spots[i]]) places++;
                if (places == 0 || (cavesWanted && caves == 0)) continue;
                double score = 3 * Math.Min(1, caves) + places - 0.04 * nav.Position(spots[i]).Y / size;
                if (score > best) { best = score; start = i; }
            }
            if (start < 0) throw new GenerationException("voxel: no start from which another biome" + (cavesWanted ? " and a cave" : "") + " can be reached");
            best = double.NegativeInfinity;
            for (int j = 0; j < spots.Count; j++)
            {
                if (j == start || !reach[start][spots[j]] || !reach[j][spots[start]]) continue;
                PathResult r = Pathfinder.AStar(nav, spots[start], spots[j], null, true);
                double score = r.Cost / size + (BiomeAt(map, v, nav.Position(spots[j])) != BiomeAt(map, v, nav.Position(spots[start])) ? 60 : 0);
                if (score > best) { best = score; goal = j; }
            }

            Func<int, string> biome = n => map.Voxels.BiomeNames[BiomeAt(map, v, nav.Position(n))];
            var pois = new List<Poi> { new Poi { Id = "start", Role = Roles.Start, Node = spots[start], Biome = biome(spots[start]) } };
            int k = 0;
            for (int j = 0; j < spots.Count; j++)
                if (j != start && j != goal && k < 4 && reach[start][spots[j]] && reach[j][spots[start]])
                    pois.Add(new Poi { Id = "landmark_" + (++k), Role = Roles.Landmark, Node = spots[j], Biome = biome(spots[j]) });
            for (int i = 0; i < world.Caves.Count; i++)
            {
                VoxelCave c = world.Caves[i];
                if (!back[i][spots[start]] || !CaveReached(nav, reach[start], c)) { map.History.Add("voxel: " + c.Id + " is not reachable on foot and is not part of the layout"); continue; }
                pois.Add(new Poi { Id = c.Id, Role = Roles.Explore, Node = NodeNear(nav, c.Chamber), Biome = biome(NodeNear(nav, c.Chamber)), Cave = c, Notes = "cave chamber, entrance at the surface" });
            }
            pois.Add(new Poi { Id = "goal", Role = Roles.Goal, Node = spots[goal], Biome = biome(spots[goal]) });
            return pois;
        }

        private static bool CaveReached(VoxelNav nav, bool[] seen, VoxelCave c)
        {
            int a = NodeNear(nav, c.Entrance), b = NodeNear(nav, c.Chamber);
            return a >= 0 && b >= 0 && seen[a] && seen[b];
        }

        private static void BuildGraph(MapData map, VoxelNav nav, List<Poi> pois)
        {
            int m = pois.Count, goal = m - 1;
            var path = new PathResult[m, m];
            for (int i = 0; i < m; i++) for (int j = 0; j < m; j++) if (i != j) path[i, j] = Pathfinder.AStar(nav, pois[i].Node, pois[j].Node, null, true);
            Func<int, int, double> cost = (a, b) => path[a, b].Found ? path[a, b].Cost : double.PositiveInfinity;
            // Landmarks that lie on the way become part of the critical path.
            var via = new List<int>();
            for (int i = 1; i < goal; i++) if (pois[i].Cave == null && (cost(0, i) + cost(i, goal)) / cost(0, goal) < 1.35) via.Add(i);
            via.Sort((a, b) => cost(0, a) != cost(0, b) ? cost(0, a).CompareTo(cost(0, b)) : a.CompareTo(b));
            if (via.Count > 2) via.RemoveRange(2, via.Count - 2);
            var chain = new List<int> { 0 }; chain.AddRange(via); chain.Add(goal);
            var legs = new List<int[]>(); // from, to, critical, loop
            for (int i = 1; i < chain.Count; i++) legs.Add(new[] { chain[i - 1], chain[i], 1, 0 });
            var placed = new List<int>(chain);
            for (int i = 1; i < goal; i++)
            {
                if (chain.Contains(i)) continue;
                var near = placed.FindAll(a => pois[a].Cave == null);
                near.Sort((a, b) => cost(a, i) != cost(b, i) ? cost(a, i).CompareTo(cost(b, i)) : a.CompareTo(b));
                legs.Add(new[] { near[0], i, 0, 0 });
                if (pois[i].Cave == null && near.Count > 1 && cost(i, near[1]) < 2 * cost(near[0], i) + 40) legs.Add(new[] { i, near[1], 0, 1 });
                placed.Add(i);
            }
            var depth = new int[m];
            for (int i = 1; i < m; i++) depth[i] = 1000;
            for (int pass = 0; pass < m; pass++)
                foreach (int[] l in legs) { depth[l[1]] = Math.Min(depth[l[1]], depth[l[0]] + 1); depth[l[0]] = Math.Min(depth[l[0]], depth[l[1]] + 1); }
            for (int i = 0; i < m; i++)
            {
                double p = i == 0 ? 0 : i == goal ? 1 : Num.R(cost(0, i) / (cost(0, i) + cost(i, goal)), 3);
                map.Graph.Nodes.Add(new GraphNode
                {
                    Id = pois[i].Id, Role = pois[i].Role, Critical = chain.Contains(i), Depth = depth[i], Progress = p, Intensity = Num.R(0.15 + 0.7 * p, 3),
                    Center = nav.Position(pois[i].Node).Rounded(), Area = pois[i].Cave == null ? 36 : 120, Notes = (pois[i].Notes == null ? "" : pois[i].Notes + "; ") + "biome: " + pois[i].Biome
                });
            }
            int e = 0;
            foreach (int[] l in legs)
            {
                PathResult r = path[l[0], l[1]];
                var pts = new List<Vec3>(); double len = 0; int jumps = 0;
                for (int i = 0; i < r.Nodes.Count; i++)
                {
                    Vec3 p = nav.Position(r.Nodes[i]).Rounded();
                    if (i > 0) len += Vec3.Distance(p, nav.Position(r.Nodes[i - 1]));
                    if (r.Moves[i] == "jump") jumps++;
                    // Drop the middle of straight, evenly sloped runs.
                    int c = pts.Count;
                    if (c >= 2 && Vec3.Distance((p - pts[c - 1]) * (1 / Math.Max(1e-9, Vec3.Distance(p, pts[c - 1]))), (pts[c - 1] - pts[c - 2]) * (1 / Math.Max(1e-9, Vec3.Distance(pts[c - 1], pts[c - 2])))) < 1e-6) pts[c - 1] = p;
                    else pts.Add(p);
                }
                map.Graph.Edges.Add(new GraphEdge { Id = "path_" + (++e), From = pois[l[0]].Id, To = pois[l[1]].Id, Kind = "corridor", Critical = l[2] == 1, Loop = l[3] == 1, Path = pts, Length = Num.R(len, 2) });
            }
            foreach (int i in chain) map.Graph.CriticalPath.Add(pois[i].Id);
            map.Spawn = nav.Position(pois[0].Node).Rounded();
            map.Goal = nav.Position(pois[goal].Node).Rounded();
            map.Stats["critical_path_cost"] = Num.R(cost(0, goal), 2);
        }

        private static void Decorate(MapData map, VoxelVolume v, VoxelNav nav, List<Poi> pois, double size)
        {
            var onPath = new HashSet<int>();
            foreach (GraphEdge e in map.Graph.Edges)
                for (int i = 1; i < e.Path.Count; i++)
                {
                    int k = Math.Max(1, (int)Math.Ceiling(Vec3.DistanceXZ(e.Path[i - 1], e.Path[i]) / size));
                    for (int t = 0; t <= k; t++) { int n = nav.Nearest(e.Path[i - 1] + (e.Path[i] - e.Path[i - 1]) * ((double)t / k)); if (n >= 0) onPath.Add(n); }
                }
            string[] types = { "obelisk", "stone_arch", "ruined_tower", "standing_stones" };
            int used = 0;
            foreach (Poi p in pois)
            {
                Vec3 c = nav.Position(p.Node);
                if (p.Cave != null)
                {
                    Placement q = map.Place(Kinds.Prop, "cave_entrance", nav.Position(NodeNear(nav, p.Cave.Entrance)), 0, p.Id);
                    q.Radius = Num.R(2.4 * size, 2); q.Height = Num.R(4 * size, 2); // marks a carved opening: never blocks
                    continue;
                }
                if (p.Role == Roles.Start) continue;
                // Beside the centre, on a voxel no route uses and whose surroundings stay passable.
                int cx = (int)Math.Floor(c.X / size), cy = (int)Math.Round(c.Y / size), cz = (int)Math.Floor(c.Z / size), at = -1;
                for (int pass = 0; pass < 2 && at < 0; pass++) // second pass: uneven ground, only the routes must stay free
                    for (int ring = 2; ring <= 4 && at < 0; ring++)
                        for (int dz = -ring; dz <= ring && at < 0; dz++)
                            for (int dx = -ring; dx <= ring && at < 0; dx++)
                            {
                                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
                                bool ok = true; int spot = -1;
                                for (int b = -1; b <= 1 && ok; b++) for (int a = -1; a <= 1 && ok; a++)
                                {
                                    int n = -1;
                                    for (int up = 0; up < (pass == 0 ? 1 : 5) && n < 0; up++) n = nav.NodeAt(cx + dx + a, cy + (up % 2 == 0 ? up / 2 : -(up + 1) / 2), cz + dz + b);
                                    if (a == 0 && b == 0) spot = n;
                                    ok = n >= 0 ? !onPath.Contains(n) && n != p.Node && !nav.IsWater(n) : pass == 1 && (a != 0 || b != 0);
                                }
                                if (ok) at = spot;
                            }
                string type = p.Role == Roles.Goal ? "ancient_beacon" : types[used++ % types.Length];
                Placement m = map.Place(Kinds.Landmark, type, at >= 0 ? nav.Position(at) : c, 0, p.Id);
                m.Radius = 0.7; m.Height = p.Role == Roles.Goal ? 9 : 6; m.Blocks = at >= 0;
            }
            var check = new VoxelNav(map, v);
            bool[] seen = Pathfinder.Flood(check, new[] { check.Nearest(map.Spawn) }, null, true);
            foreach (GraphNode g in map.Graph.Nodes)
            {
                int n = check.Nearest(g.Center);
                if (n >= 0 && seen[n]) continue;
                foreach (Placement q in map.Placements) if (q.Kind == Kinds.Landmark) q.Blocks = false;
                map.History.Add("voxel: landmarks made non-blocking because one cut off " + g.Id);
                break;
            }
            int reached = 0;
            foreach (bool b in seen) if (b) reached++;
            map.Stats["nav_nodes"] = check.Count; map.Stats["nav_nodes_reachable"] = reached;
        }

        private static void Measure(MapData map, VoxelWorldGenerator world, VoxelVolume v)
        {
            SortedDictionary<string, double> s = map.Stats;
            VoxelData d = map.Voxels;
            int greedy = 0, water = 0, cubes = 0, filled = 0;
            for (int cy = 0; cy < d.ChunksY; cy++) for (int cz = 0; cz < d.ChunksZ; cz++) for (int cx = 0; cx < d.ChunksX; cx++)
            {
                int g = VoxelMesher.Greedy(v, cx, cy, cz).TriangleCount;
                greedy += g;
                water += VoxelMesher.Greedy(v, cx, cy, cz, VoxelLayer.Water).TriangleCount;
                if (d.Mesher == "marching_cubes") { int t = MarchingCubes.Build(v, cx, cy, cz).TriangleCount; cubes += t; if (t > 0) filled++; }
                else if (g > 0) filled++;
            }
            int naive = 2 * VoxelMesher.CountFaces(v), naiveWater = 2 * VoxelMesher.CountFaces(v, VoxelLayer.Water);
            s["triangles_greedy"] = greedy; s["triangles_naive"] = naive; s["triangles_water"] = water;
            s["greedy_reduction"] = Num.R(1 - (double)greedy / Math.Max(1, naive), 4);
            if (d.Mesher == "marching_cubes") s["triangles_marching_cubes"] = cubes;
            s["triangles_total"] = d.Mesher == "marching_cubes" ? cubes + water : d.Mesher == "naive" ? naive + naiveWater : greedy + water;
            s["chunk_count"] = d.Chunks.Count; s["chunk_meshes"] = filled;
            s["cave_volume_m3"] = Num.R(world.CaveVolume * v.VoxelSize * v.VoxelSize * v.VoxelSize, 2);
            s["cave_count"] = world.Caves.Count; s["tree_count"] = world.TreeCount;
            var share = new int[d.BiomeNames.Count];
            foreach (int b in d.ColumnBiome) share[b]++;
            for (int b = 0; b < share.Length; b++) s["biome_share." + d.BiomeNames[b]] = Num.R((double)share[b] / d.ColumnBiome.Length, 4);
            int solid = 0, wet = 0;
            foreach (byte b in v.Data) if (b == VoxelPalette.Water) wet++; else if (b != 0) solid++;
            s["voxels_solid"] = solid; s["voxels_water"] = wet;
            int rle = 0;
            foreach (VoxelChunk c in d.Chunks) rle += c.Rle.Length;
            s["rle_values"] = rle;
        }
    }
}
