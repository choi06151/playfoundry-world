using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>Natural terrain: landform, erosion, rivers, landmarks, graded trails with bridges, biomes, vegetation.</summary>
    public sealed class TerrainGenerator : IMapGenerator
    {
        public const string GeneratorId = "terrain";
        private static readonly string[] Types = { MapTypes.Terrain };
        public string Id { get { return GeneratorId; } }
        public string Version { get { return "1.0"; } }
        IReadOnlyList<string> IMapGenerator.MapTypes { get { return Types; } }

        public MapData Generate(LevelSpec spec, long seed)
        {
            TerrainSpec t = spec.Terrain ?? new TerrainSpec();
            Check(t);
            MapData map = MapFactory.New(spec, seed, this);
            PlayerProfile player = map.Player;
            ulong s = unchecked((ulong)seed);
            var rng = new Rng(seed);
            int n = t.Resolution;
            var f = new TerrainField(n, t.SizeMeters / (n - 1), t.MaxHeight, t.SeaLevel);

            HeightmapGenerator.Fill(f, t.Preset, s, rng.Fork("axis"));
            double eroded = HydraulicErosion.Run(f, t.ErosionDroplets, rng.Fork("erosion"));
            FillPits(f);
            List<RiverPath> rivers = RiverCarver.Carve(f, t.RiverCount, t.Preset, s, rng.Fork("rivers"));
            if (rivers.Count < t.RiverCount) map.History.Add("terrain: only " + rivers.Count + " of " + t.RiverCount + " rivers found a course");

            var trails = new TrailBuilder(f, rivers, player.MaxSlopeDegrees, s);
            List<TrailStop> stops = ChooseStops(f, trails, t, rng.Fork("stops"));
            List<TrailLeg> legs = Connect(f, trails, stops);
            double plaza = Math.Max(4.5, player.CharacterRadius * 6);
            double graded = trails.Grade(stops, legs, Math.Max(1.6, player.CharacterRadius * 2.5), plaza);

            for (int i = 0; i < f.H.Length; i++) f.H[i] = Num.R(f.H[i], 3);
            double[] moisture = BiomeGenerator.Moisture(f, s);
            int[] biomes = BiomeGenerator.Classify(f, t.Preset, moisture, s);

            map.Terrain = new HeightField
            {
                Resolution = n, Spacing = f.Spacing, MaxHeight = t.MaxHeight, WaterLevel = t.SeaLevel, Origin = new Vec3(0, 0, 0),
                Heights = f.H, Biomes = biomes, BiomeNames = new List<string>(BiomeGenerator.Names), Trail = f.Trail, River = f.River
            };
            BuildGraph(map, f, trails, stops, legs);
            AddLandmarks(map, f, stops, legs);

            PerformanceBudget budget = spec.Performance != null ? spec.Performance.Budget : null;
            double area = t.SizeMeters * t.SizeMeters / 65536.0;
            int maxObjects = (int)Math.Min(5000 * Math.Max(1, area) * Math.Max(1, t.VegetationDensity), budget != null ? budget.MaxObjects * 0.6 : 12000);
            int maxBlocking = budget != null ? (int)(budget.MaxColliders * 0.7) : 6000;
            var clear = new List<Vec3>();
            for (int i = 0; i < stops.Count; i++) clear.Add(new Vec3(stops[i].X * f.Spacing, plaza + 1.5, stops[i].Z * f.Spacing));
            VegetationPlacer.Place(map, f, biomes, clear, t.VegetationDensity, maxObjects, maxBlocking, s, rng.Fork("vegetation"));

            Finish(map, f, rivers, trails, stops, eroded, graded);
            RequireReachable(map);
            return map;
        }

        /// <summary>Ridge noise and erosion can dig small holes below sea level far inland; only real water bodies stay.</summary>
        private static void FillPits(TerrainField f)
        {
            int n = f.N;
            var seen = new bool[n * n]; var cells = new List<int>();
            for (int i = 0; i < seen.Length; i++)
            {
                if (seen[i] || f.H[i] >= f.Sea + 0.3) continue;
                cells.Clear(); cells.Add(i); seen[i] = true;
                for (int k = 0; k < cells.Count; k++)
                    for (int d = 0; d < 4; d++)
                    {
                        int x = cells[k] % n + Dirs.X4[d], z = cells[k] / n + Dirs.Y4[d];
                        if (!f.In(x, z) || seen[z * n + x] || f.H[z * n + x] >= f.Sea + 0.3) continue;
                        seen[z * n + x] = true; cells.Add(z * n + x);
                    }
                if (cells.Count < n * n * 0.02) foreach (int c in cells) f.H[c] = f.Sea + 0.3 + (f.Sea + 0.3 - f.H[c]) * 0.05;
            }
        }

        private static void Check(TerrainSpec t)
        {
            int m = t.Resolution - 1;
            if (m < 64 || m > 1024 || (m & (m - 1)) != 0) throw new SpecException("terrain.resolution must be 65, 129, 257, 513 or 1025, got " + t.Resolution);
            if (!(t.SizeMeters >= 64)) throw new SpecException("terrain.size_meters must be at least 64");
            if (!(t.MaxHeight >= 10)) throw new SpecException("terrain.max_height must be at least 10");
            if (!(t.SeaLevel >= 2 && t.SeaLevel <= t.MaxHeight * 0.5)) throw new SpecException("terrain.sea_level must be between 2 and half of max_height");
            if (Array.IndexOf(HeightmapGenerator.Presets, t.Preset) < 0) throw new SpecException("Unknown terrain.preset '" + t.Preset + "'. Use one of: " + string.Join(", ", HeightmapGenerator.Presets));
            if (t.ErosionDroplets < 0 || t.RiverCount < 0 || t.LandmarkCount < 0 || t.VegetationDensity < 0) throw new SpecException("terrain counts and densities must not be negative");
        }

        private sealed class Spot { public int X, Z; public double Score, Visibility, Prominence; }

        private static List<TrailStop> ChooseStops(TerrainField f, TrailBuilder trails, TerrainSpec t, Rng rng)
        {
            int n = f.N;
            double sp = f.Spacing, size = (n - 1) * sp;
            int margin = Math.Max(4, (int)(size * 0.05 / sp)), stride = Math.Max(1, (int)Math.Round(4 / sp));
            double top = 0;
            foreach (double h in f.H) if (h > top) top = h;
            double relief = Math.Max(1, top - f.Sea);
            double[] around = f.BoxMean(f.H, Math.Max(2, (int)(14 / sp)));
            int[] banks = trails.Banks();
            var bankSize = new Dictionary<int, int>();
            foreach (int b in banks) if (b >= 0) { int c; bankSize.TryGetValue(b, out c); bankSize[b] = c + 1; }

            // Spawn: low, gentle ground on the far side of the high country, on a landmass worth exploring.
            int spawn = -1; double best = double.NegativeInfinity;
            for (int z = margin; z < n - margin; z += stride)
                for (int x = margin; x < n - margin; x += stride)
                {
                    int i = z * n + x;
                    if (!trails.IsOpen(i) || trails.RiverDistance(i) < 8 || f.H[i] < f.Sea + 0.7) continue;
                    if (bankSize[banks[i]] < n * n / 25) continue;
                    double p = (2.0 * x / (n - 1) - 1) * f.AxisX + (2.0 * z / (n - 1) - 1) * f.AxisZ;
                    double slope = Relief(f, x, z, (int)Math.Ceiling(5 / sp));
                    double score = -1.1 * (f.H[i] - f.Sea) / relief - 0.75 * p - 0.10 * slope + 0.12 * rng.Next();
                    if (score > best) { best = score; spawn = i; }
                }
            if (spawn < 0) throw new GenerationException("terrain: no dry, gentle place for the player start");
            double[] cost = trails.Search(spawn, -1, null);

            var spots = new List<Spot>();
            double maxCost = 1;
            for (int z = margin; z < n - margin; z += stride)
                for (int x = margin; x < n - margin; x += stride)
                {
                    int i = z * n + x;
                    if (double.IsInfinity(cost[i]) || trails.RiverDistance(i) < 8 || f.H[i] < f.Sea + 1) continue;
                    if (cost[i] > maxCost) maxCost = cost[i];
                    double prominence = Num.Clamp((f.H[i] - around[i]) / (0.10 * relief + 2), -1, 1.5);
                    spots.Add(new Spot { X = x, Z = z, Prominence = prominence, Score = prominence + 0.6 * (f.H[i] - f.Sea) / relief - 0.05 * Relief(f, x, z, (int)Math.Ceiling(4 / sp)) });
                }
            if (spots.Count < t.LandmarkCount + 1) throw new GenerationException("terrain: too little reachable land for " + t.LandmarkCount + " landmarks");
            // The viewshed is the expensive part: evaluate it for the most promising spots, tiled so every region is represented.
            var tiles = new List<Spot>();
            int tile = Math.Max(1, n / 12);
            var bestOf = new Spot[13 * 13 * 2];
            foreach (Spot q in spots)
            {
                int k = ((q.Z / tile) * 13 + q.X / tile) * 2;
                if (k + 1 >= bestOf.Length) continue;
                if (bestOf[k] == null || q.Score > bestOf[k].Score) { bestOf[k + 1] = bestOf[k]; bestOf[k] = q; }
                else if (bestOf[k + 1] == null || q.Score > bestOf[k + 1].Score) bestOf[k + 1] = q;
            }
            foreach (Spot q in bestOf)
            {
                if (q == null) continue;
                q.Visibility = LandmarkFinder.Visibility(f, q.X, q.Z, 9, 1.6, Math.Min(140, size * 0.5));
                q.Score = 1.6 * q.Visibility + 0.45 * q.Score;
                tiles.Add(q);
            }

            var stops = new List<TrailStop> { new TrailStop { Id = "start", Role = Roles.Start, X = spawn % n, Z = spawn / n } };
            Spot goal = Take(tiles, q => q.Score + 1.5 * cost[q.Z * n + q.X] / maxCost + 0.8 * (f.H[q.Z * n + q.X] - f.Sea) / relief, stops, size * 0.35, sp);
            if (goal == null) throw new GenerationException("terrain: no goal far enough from the start");
            stops.Add(Stop(goal, "goal", Roles.Goal, "ancient_beacon"));
            string[] kinds = { "ruined_tower", "standing_stones", "great_tree", "stone_arch", "obelisk", "old_shrine" };
            int shift = rng.Range(0, kinds.Length);
            for (int k = 0; k < t.LandmarkCount; k++)
            {
                // Make both banks of a river worth visiting.
                var visited = new HashSet<int>();
                foreach (TrailStop o in stops) visited.Add(banks[o.Cell(n)]);
                Spot q = null;
                for (double min = size * 0.24; q == null && min > 10; min *= 0.7)
                    q = Take(tiles, c => c.Score + (visited.Contains(banks[c.Z * n + c.X]) ? 0 : 0.8) + 0.9 * Math.Min(1, Gap(c, stops, sp) / (size * 0.4)), stops, min, sp);
                if (q == null) break;
                stops.Add(Stop(q, "landmark_" + (k + 1), Roles.Landmark, kinds[(shift + k) % kinds.Length]));
            }
            return stops;
        }

        private static TrailStop Stop(Spot s, string id, string role, string type)
        { return new TrailStop { Id = id, Role = role, Type = type, X = s.X, Z = s.Z, Visibility = s.Visibility, Prominence = s.Prominence }; }

        private static double Gap(Spot s, List<TrailStop> stops, double sp)
        {
            double g = double.PositiveInfinity;
            foreach (TrailStop o in stops) g = Math.Min(g, Math.Sqrt((double)(o.X - s.X) * (o.X - s.X) + (double)(o.Z - s.Z) * (o.Z - s.Z)) * sp);
            return g;
        }

        private static Spot Take(List<Spot> from, Func<Spot, double> score, List<TrailStop> stops, double minGap, double sp)
        {
            Spot best = null; double top = 0;
            foreach (Spot s in from)
            {
                if (Gap(s, stops, sp) < minGap) continue;
                double v = score(s);
                if (best == null || v > top) { best = s; top = v; }
            }
            return best;
        }

        /// <summary>Height range (m) in a small window.</summary>
        private static double Relief(TerrainField f, int x, int z, int r)
        {
            double lo = double.MaxValue, hi = double.MinValue;
            for (int dz = -r; dz <= r; dz += r) for (int dx = -r; dx <= r; dx += r) { double h = f.At(x + dx, z + dz); lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
            return hi - lo;
        }

        /// <summary>Critical chain start -> on-the-way landmarks -> goal; detours hang off it and close loops.</summary>
        private static List<TrailLeg> Connect(TerrainField f, TrailBuilder trails, List<TrailStop> stops)
        {
            int n = f.N, m = stops.Count;
            var d = new double[m][];
            for (int i = 0; i < m; i++)
            {
                double[] all = trails.Search(stops[i].Cell(n), -1, null);
                d[i] = new double[m];
                for (int j = 0; j < m; j++) d[i][j] = all[stops[j].Cell(n)];
            }
            var via = new List<int>(); var side = new List<int>();
            for (int i = 2; i < m; i++) ((d[0][i] + d[i][1]) / d[0][1] < 1.4 ? via : side).Add(i);
            if (via.Count == 0 && side.Count > 0)
            {
                int pick = side[0];
                foreach (int i in side) if (d[0][i] + d[i][1] < d[0][pick] + d[pick][1]) pick = i;
                side.Remove(pick); via.Add(pick);
            }
            via.Sort((a, b) => d[0][a] != d[0][b] ? d[0][a].CompareTo(d[0][b]) : a.CompareTo(b));
            var legs = new List<TrailLeg>();
            int last = 0;
            foreach (int v in via) { legs.Add(new TrailLeg { From = last, To = v, Critical = true }); last = v; }
            legs.Add(new TrailLeg { From = last, To = 1, Critical = true });
            var placed = new List<int> { 0 }; placed.AddRange(via); placed.Add(1);
            foreach (int v in side)
            {
                var near = new List<int>(placed);
                near.Sort((a, b) => d[a][v] != d[b][v] ? d[a][v].CompareTo(d[b][v]) : a.CompareTo(b));
                legs.Add(new TrailLeg { From = near[0], To = v });
                if (near.Count > 1 && d[near[1]][v] < 2.2 * d[near[0]][v] + 60) legs.Add(new TrailLeg { From = v, To = near[1], Loop = true });
                placed.Add(v);
            }
            foreach (TrailLeg l in legs)
                if (!trails.Route(l, stops)) throw new GenerationException("terrain: no trail from " + stops[l.From].Id + " to " + stops[l.To].Id);
            return legs;
        }

        private static void BuildGraph(MapData map, TerrainField f, TrailBuilder trails, List<TrailStop> stops, List<TrailLeg> legs)
        {
            int n = f.N;
            double sp = f.Spacing;
            HeightField hf = map.Terrain;
            Func<double, double, Vec3> at = (x, z) => new Vec3(x * sp, hf.Sample(x * sp, z * sp), z * sp).Rounded();
            var depth = new int[stops.Count];
            for (int i = 1; i < depth.Length; i++) depth[i] = int.MaxValue;
            for (int pass = 0; pass < stops.Count; pass++)
                foreach (TrailLeg l in legs)
                {
                    if (depth[l.From] != int.MaxValue) depth[l.To] = Math.Min(depth[l.To], depth[l.From] + 1);
                    if (depth[l.To] != int.MaxValue) depth[l.From] = Math.Min(depth[l.From], depth[l.To] + 1);
                }
            // Order: start, landmarks, goal.
            var order = new List<int> { 0 };
            for (int i = 2; i < stops.Count; i++) order.Add(i);
            order.Add(1);
            var toStart = trails.Search(stops[0].Cell(n), -1, null);
            var toGoal = trails.Search(stops[1].Cell(n), -1, null);
            foreach (int i in order)
            {
                TrailStop s = stops[i];
                double a = toStart[s.Cell(n)], b = toGoal[s.Cell(n)], progress = i == 0 ? 0 : i == 1 ? 1 : Num.R(a / (a + b), 3);
                bool critical = i < 2;
                foreach (TrailLeg l in legs) if (l.Critical && (l.From == i || l.To == i)) critical = true;
                map.Graph.Nodes.Add(new GraphNode
                {
                    Id = s.Id, Role = s.Role, Critical = critical, Depth = depth[i], Progress = progress, Intensity = Num.R(0.15 + 0.7 * progress, 3),
                    Center = at(s.X, s.Z), Area = Num.R(Math.PI * 4.5 * 4.5, 1),
                    Notes = i == 0 ? null : "visible from " + (int)Math.Round(s.Visibility * 100) + "% of the land around it"
                });
            }
            int e = 0;
            foreach (TrailLeg l in legs)
            {
                var path = new List<Vec3>();
                double sinceLast = 0;
                for (int i = 0; i < l.Line.Count; i++)
                {
                    Vec3 p = l.Line[i];
                    if (i > 0) sinceLast += Vec3.DistanceXZ(p, l.Line[i - 1]) * sp;
                    bool pinned = i == 0 || i == l.Line.Count - 1 || p.Y > 0;
                    if (!pinned && sinceLast < 2) continue;
                    path.Add(at(p.X, p.Z));
                    sinceLast = 0;
                }
                double len = 0;
                for (int i = 1; i < path.Count; i++) len += Vec3.Distance(path[i], path[i - 1]);
                map.Graph.Edges.Add(new GraphEdge
                {
                    Id = "trail_" + (++e), From = stops[l.From].Id, To = stops[l.To].Id, Kind = "corridor", Critical = l.Critical, Loop = l.Loop, Path = path, Length = Num.R(len, 2)
                });
            }
            map.Graph.CriticalPath.Add("start");
            foreach (TrailLeg l in legs) if (l.Critical) map.Graph.CriticalPath.Add(stops[l.To].Id);
            map.Spawn = map.Graph.Node("start").Center;
            map.Goal = map.Graph.Node("goal").Center;

            int k = 0;
            foreach (RiverCrossing c in trails.Crossings)
            {
                if (!c.Used) continue;
                double ax = c.A % n * sp, az = c.A / n * sp, bx = c.B % n * sp, bz = c.B / n * sp, dx = bx - ax, dz = bz - az;
                double span = Math.Sqrt(dx * dx + dz * dz), width = Math.Max(3, map.Player.CharacterRadius * 7);
                map.Graybox.Add(new GrayBox
                {
                    // Room carries the name; the deck lies 5 cm above both landings and overlaps them by 0.8 m.
                    Kind = "platform", Room = "bridge_" + (++k),
                    Center = new Vec3((ax + bx) / 2, c.Deck + 0.05 - 0.2, (az + bz) / 2).Rounded(),
                    Size = new Vec3(width, 0.4, span + 1.6).Rounded(),
                    Yaw = Num.R(Math.Atan2(dx, dz) * 180 / Math.PI, 3)
                });
            }
        }

        private static void AddLandmarks(MapData map, TerrainField f, List<TrailStop> stops, List<TrailLeg> legs)
        {
            var heights = new SortedDictionary<string, double[]>(StringComparer.Ordinal)
            {
                { "ancient_beacon", new[] { 1.5, 11.0 } }, { "ruined_tower", new[] { 1.5, 9.0 } }, { "standing_stones", new[] { 1.3, 4.5 } }, { "great_tree", new[] { 1.1, 14.0 } },
                { "stone_arch", new[] { 1.4, 6.0 } }, { "obelisk", new[] { 0.9, 8.0 } }, { "old_shrine", new[] { 1.4, 4.0 } }
            };
            for (int i = 1; i < stops.Count; i++)
            {
                TrailStop s = stops[i];
                // On the side of the plaza facing away from the arriving trails, so the centre and the way in stay free.
                double dx = 0, dz = 0;
                foreach (TrailLeg l in legs)
                {
                    if (l.From != i && l.To != i) continue;
                    Vec3 p = l.From == i ? l.Line[Math.Min(6, l.Line.Count - 1)] : l.Line[Math.Max(0, l.Line.Count - 7)];
                    double x = p.X - s.X, z = p.Z - s.Z, len = Math.Sqrt(x * x + z * z);
                    if (len > 0) { dx -= x / len; dz -= z / len; }
                }
                double m = Math.Sqrt(dx * dx + dz * dz);
                if (m < 0.2) { dx = f.AxisX; dz = f.AxisZ; m = 1; }
                double wx = s.X * f.Spacing + dx / m * 3.1, wz = s.Z * f.Spacing + dz / m * 3.1;
                Placement q = map.Place(Kinds.Landmark, s.Type, new Vec3(wx, map.Terrain.Sample(wx, wz), wz), Math.Atan2(-dx, -dz) * 180 / Math.PI, s.Id);
                q.Radius = heights[s.Type][0]; q.Height = heights[s.Type][1]; q.Blocks = true;
            }
        }

        private static void Finish(MapData map, TerrainField f, List<RiverPath> rivers, TrailBuilder trails, List<TrailStop> stops, double eroded, double graded)
        {
            int n = f.N;
            double size = (n - 1) * f.Spacing, lo = double.MaxValue, hi = 0;
            foreach (double h in f.H) { lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
            map.BoundsMin = new Vec3(0, 0, 0);
            map.BoundsMax = new Vec3(size, Num.R(hi + 16), size).Rounded();
            SortedDictionary<string, double> s = map.Stats;
            s["triangles_terrain"] = 2.0 * (n - 1) * (n - 1);
            s["erosion_moved_m3"] = Num.R(eroded, 1);
            s["trail_earthworks_m3"] = Num.R(graded, 1);
            s["height_min"] = Num.R(lo); s["height_max"] = Num.R(hi);
            s["river_count"] = rivers.Count; s["river_depth"] = RiverCarver.Depth;
            double rl = 0, tl = 0, steep = 0;
            foreach (RiverPath r in rivers) for (int i = 1; i < r.Points.Count; i++) rl += Vec3.DistanceXZ(r.Points[i], r.Points[i - 1]) * f.Spacing;
            foreach (GraphEdge e in map.Graph.Edges)
            {
                tl += e.Length;
                for (int i = 1; i < e.Path.Count; i++) steep = Math.Max(steep, Math.Abs(e.Path[i].Y - e.Path[i - 1].Y) / Math.Max(1e-6, Vec3.DistanceXZ(e.Path[i], e.Path[i - 1])));
            }
            s["river_length"] = Num.R(rl, 1); s["trail_length"] = Num.R(tl, 1);
            s["trail_max_slope_deg"] = Num.R(Math.Atan(steep) * 180 / Math.PI, 2);
            s["bridge_count"] = map.Graybox.Count;
            var share = new int[BiomeGenerator.Names.Length];
            foreach (int b in map.Terrain.Biomes) share[b]++;
            for (int b = 0; b < share.Length; b++) s["biome_share." + BiomeGenerator.Names[b]] = Num.R((double)share[b] / (n * n), 4);
            double vis = 0; int c = 0;
            for (int i = 1; i < stops.Count; i++) { vis += stops[i].Visibility; c++; }
            s["landmark_visibility_mean"] = Num.R(vis / Math.Max(1, c), 3);
            int veg = 0, props = 0;
            foreach (Placement p in map.Placements) { if (p.Kind == Kinds.Vegetation) veg++; else if (p.Kind == Kinds.Prop) props++; }
            s["vegetation_count"] = veg; s["prop_count"] = props;
        }

        private static void RequireReachable(MapData map)
        {
            var nav = new TerrainNav(map);
            int start = nav.Nearest(map.Spawn);
            if (start < 0) throw new GenerationException("terrain: start is not standable");
            bool[] seen = Pathfinder.Flood(nav, new[] { start }, null, true);
            int count = 0;
            foreach (bool b in seen) if (b) count++;
            foreach (GraphNode g in map.Graph.Nodes)
            {
                int t = nav.Nearest(g.Center);
                if (t < 0 || !seen[t]) throw new GenerationException("terrain: " + g.Id + " cannot be reached on foot");
            }
            map.Stats["nav_nodes_reachable"] = count;
        }
    }
}
