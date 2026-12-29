using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    /// <summary>
    /// Decoration after the graybox is approved: landmarks, story vignettes, wall/corner/floor props and lights. Blocking props stay off
    /// the walking lanes between doors, so decoration cannot invalidate navigation (this is still re-verified by QA).
    /// </summary>
    public static class EnvironmentStage
    {
        public static void Apply(MapData map, LevelSpec spec, long seed)
        {
            var rng = new Rng(seed).Fork("environment"); var style = Styles.Resolve(spec);
            Clear(map);
            if (map.Grid != null && map.Grid.Plane == "xz") { Rooms(map, spec, style, rng.Fork("props")); KeepOpen(map); }
            else if (map.Terrain != null || map.Voxels != null) OpenLandmarks(map, style, rng.Fork("landmarks"));
            Lighting(map, spec, style, rng.Fork("lights"));
            if (map.CubeWorld != null) CubeTopology.ApplyEnvironment(map);
            map.Stats["environment.props"] = map.Placements.Count(p => p.Kind == Kinds.Prop || p.Kind == Kinds.Landmark || p.Kind == Kinds.Decal);
            map.Stats["environment.vegetation"] = map.Placements.Count(p => p.Kind == Kinds.Vegetation);
            map.Look = Looks.Resolve(spec, style);
            if (map.Look != null) { Looks.Light(map.Look, map.Lighting); map.History.Add("look " + map.Look.Id); }
            map.History.Add("environment style " + style.Id + ", " + map.Stats["environment.props"] + " props, " + map.Lighting.Lights.Count + " lights");
        }

        /// <summary>Takes away solid props that cut off a place or an object that was reachable before decoration.</summary>
        private static void KeepOpen(MapData map)
        {
            double r = map.Player.CharacterRadius; var bare = new GridNav(map, r, false); int start = bare.Nearest(map.Spawn); if (start < 0) return;
            var free = Pathfinder.Flood(bare, new[] { start }, null, true); int removed = 0;
            for (int round = 0; round < 20; round++)
            {
                var nav = new GridNav(map, r); int s = nav.Nearest(map.Spawn); var now = Pathfinder.Flood(nav, new[] { s }, null, true); var cut = new HashSet<Placement>();
                var goals = map.Graph.Nodes.Select(n => n.Center).Concat(map.Placements.Where(p => !Kinds.IsDecoration(p.Kind)).Select(p => p.Position)).Concat(new[] { map.Goal }).ToList();
                foreach (var g in goals)
                {
                    int b = bare.Nearest(g); if (b < 0 || !free[b]) continue; int n = nav.Nearest(g); if (n >= 0 && now[n]) continue;
                    var path = Pathfinder.AStar(bare, start, b, null, true); if (!path.Found) continue;
                    foreach (var p in map.Placements) if (p.Blocks && p.Ref == "env" && path.Nodes.Any(i => Vec3.DistanceXZ(bare.Position(i), p.Position) < p.Radius + r + 0.05)) cut.Add(p);
                    if (cut.Count > 0) break; // one opening often frees several places
                }
                if (cut.Count == 0) break; removed += cut.Count; map.Placements.RemoveAll(cut.Contains);
            }
            if (removed > 0) map.History.Add("environment: removed " + removed + " solid props that closed a passage");
        }

        /// <summary>Removes only what this stage added (its placements carry ref "env").</summary>
        public static void Clear(MapData map) { map.Placements.RemoveAll(p => p.Ref == "env"); map.Lighting = null; map.Look = null; }

        private static Placement Env(MapData map, string kind, string type, Vec3 p, double yaw, string room, double r, double h, bool blocks, double scale)
        {
            var q = map.Place(kind, type, p, yaw, room); q.Radius = Num.R(r * scale, 3); q.Height = Num.R(h * scale, 3); q.Blocks = blocks; q.Scale = Num.R(scale, 3); q.Ref = "env"; return q;
        }

        /// <summary>Cells that must stay free: straight walking lanes between every pair of doors of a room and its content.</summary>
        public static bool[] Lanes(MapData map, GridNav nav, SpotFinder spots, double halfWidth)
        {
            var g = map.Grid; var mask = new bool[g.Cells.Length]; int n = (int)Math.Ceiling(halfWidth / g.CellSize);
            Action<int> stamp = i =>
            {
                int x = i % g.Width, y = i / g.Width;
                for (int dy = -n; dy <= n; dy++) for (int dx = -n; dx <= n; dx++) if (g.In(x + dx, y + dy) && dx * dx + dy * dy <= n * n + 1) mask[g.Idx(x + dx, y + dy)] = true;
            };
            foreach (var room in map.Graph.Nodes)
            {
                var pts = spots.DoorsOf(room).Select(d => nav.Nearest(d)).Where(i => i >= 0).ToList();
                foreach (var p in map.Placements) if (p.Room == room.Id && !Kinds.IsDecoration(p.Kind) && p.Kind != Kinds.Enemy && p.Kind != Kinds.Trap) { int i = nav.Nearest(p.Position); if (i >= 0) pts.Add(i); }
                for (int k = 1; k < pts.Count; k++) { var path = Pathfinder.AStar(nav, pts[0], pts[k], null, true); if (path.Found && path.Nodes.Count < 200) foreach (int i in path.Nodes) stamp(i); }
                foreach (int i in pts) stamp(i);
            }
            foreach (var d in g.Doors) stamp(g.Idx(d.X, d.Y));
            return mask;
        }

        private static void Rooms(MapData map, LevelSpec spec, StyleProfile style, Rng rng)
        {
            var g = map.Grid; var nav = new GridNav(map, map.Player.CharacterRadius); var spots = new SpotFinder(map, nav);
            var lane = Lanes(map, nav, spots, Math.Max(1.2, map.Player.CharacterRadius * 3));
            // landmarks: the biggest calm critical rooms and the boss room get a unique silhouette for orientation
            int marks = 0, want = Math.Max(1, map.Graph.CriticalPath.Count / 4);
            var special = map.Graph.Nodes.Where(n => n.Role == Roles.Boss || ((n.Role == Roles.Explore || n.Role == Roles.Rest) && n.Critical)).OrderBy(n => n.Role == Roles.Boss ? 0 : 1).ThenByDescending(n => n.Area).ThenBy(n => n.Id, StringComparer.Ordinal).ToList();
            foreach (var n in special)
            {
                if (marks >= want + 1) break;
                var doors = spots.DoorsOf(n); bool boss = n.Role == Roles.Boss;
                int best = -1; double bs = -1e9;
                foreach (int i in spots.Spots(n))
                {
                    if (lane[i] || !Free(map, nav.Position(i), 1.2)) continue;
                    double c = spots.Clearance(i); if (c < 0.9 || (boss && c > 2.5)) continue;
                    // visible straight from the entrance, on the far side
                    double s = doors.Count == 0 ? 0 : Vec3.DistanceXZ(doors[0], nav.Position(i)) + (Sight(g, doors[0], nav.Position(i)) ? 8 : 0);
                    if (s > bs) { bs = s; best = i; }
                }
                if (best < 0) continue;
                var p = nav.Position(best);
                string type = boss ? "altar_grand" : marks % 2 == 0 ? style.LandmarkProp : "obelisk";
                var q = Env(map, Kinds.Landmark, type, p, doors.Count > 0 ? GameplayStage.Yaw(doors[0] - p) : 0, n.Id, 0.9, boss ? 3 : 4.5, true, 1);
                q.Notes = "Landmark: visible from the entrance of " + n.Id + " for orientation."; marks++;
            }
            var usedV = new HashSet<string>();
            foreach (var n in map.Graph.Nodes)
            {
                var r = rng.Fork(n.Id);
                var v = style.Vignettes.Where(k => k.Roles.Contains(n.Role) && !usedV.Contains(k.Id)).ToList();
                if (v.Count > 0 && (n.Role != Roles.Combat || r.Chance(0.5))) { var pick = r.Pick(v); if (Stage(map, g, nav, spots, lane, n, pick, r)) usedV.Add(pick.Id); }
                Scatter(map, spec, style, g, nav, spots, lane, n, r);
            }
        }

        private static bool Free(MapData map, Vec3 p, double r)
        {
            foreach (var q in map.Placements) if (Math.Abs(q.Position.X - p.X) < 6 && Math.Abs(q.Position.Z - p.Z) < 6 && Vec3.DistanceXZ(q.Position, p) < r + Math.Max(0.3, q.Radius)) return false;
            return true;
        }

        /// <summary>Straight line over cells without walls.</summary>
        public static bool Sight(GridData g, Vec3 a, Vec3 b)
        {
            double d = Vec3.DistanceXZ(a, b); int n = (int)Math.Ceiling(d / (g.CellSize * 0.5));
            for (int i = 1; i < n; i++) { var c = g.CellAt(a + (b - a) * (i / (double)n)); if (!g.Open(c.X, c.Y)) return false; }
            return true;
        }

        private static bool Stage(MapData map, GridData g, GridNav nav, SpotFinder spots, bool[] lane, GraphNode n, Vignette v, Rng r)
        {
            int best = -1; double bs = -1e9;
            foreach (int i in spots.Spots(n))
            {
                double noise = r.Next() * 2; double c = spots.Clearance(i);
                if (lane[i] || c < v.FocusRadius + 0.2 || c > 3.2 || !Free(map, nav.Position(i), v.FocusRadius + 0.6)) continue;
                double s = -Math.Abs(c - 1.6) * 2 + noise; if (s > bs) { bs = s; best = i; }
            }
            if (best < 0) return false;
            var p = nav.Position(best); var f = Env(map, Kinds.Prop, v.Focus, p, r.Range(0, 8) * 45, n.Id, v.FocusRadius, v.FocusHeight, true, 1); f.Notes = "vignette " + v.Id + ": " + v.Story;
            if (n.Notes == null) n.Notes = v.Story;
            double start = r.Range(0, 8);
            for (int k = 0; k < v.Satellites.Count; k++)
                for (int t = 0; t < 8; t++)
                {
                    int d = (int)(start + k * 3 + t) % 8; double dist = v.FocusRadius + r.Range(0.7, 1.3), len = d % 2 == 0 ? dist : dist * 0.7071;
                    double[] ux = { 1, 1, 0, -1, -1, -1, 0, 1 }, uz = { 0, 1, 1, 1, 0, -1, -1, -1 };
                    var q = p + new Vec3(ux[d] * len, 0, uz[d] * len); var c = g.CellAt(q);
                    if (!g.In(c.X, c.Y) || !nav.Walk[g.Idx(c.X, c.Y)] || g.FloorY(c.X, c.Y) != p.Y || !Free(map, q, 0.25)) continue;
                    Env(map, Kinds.Prop, v.Satellites[k], q, r.Range(0, 360), n.Id, 0.25, 0.4, false, r.Range(0.9, 1.1)); break;
                }
            return true;
        }

        private static void Scatter(MapData map, LevelSpec spec, StyleProfile style, GridData g, GridNav nav, SpotFinder spots, bool[] lane, GraphNode n, Rng r)
        {
            var rules = style.Props.Where(p => p.Roles == null || p.Roles.Contains(n.Role)).ToList();
            if (rules.Count == 0) return;
            bool fight = n.Role == Roles.Combat || n.Role == Roles.Elite || n.Role == Roles.Boss;
            int want = (int)Math.Round(n.Area / 100 * style.PropsPer100m2 * spec.Environment.PropDensity * (fight ? 0.8 : 1.2));
            // keep at least 80% of a fight room's floor open
            double blockBudget = n.Area * (fight ? 0.05 : 0.12);
            var cells = new List<int>(spots.Spots(n)); r.Shuffle(cells);
            var count = new Dictionary<string, int>(); int placed = 0;
            foreach (int i in cells)
            {
                if (placed >= want) break;
                int x = i % g.Width, y = i / g.Width, walls = 0; int wd = -1;
                for (int d = 0; d < 4; d++) { int c = g.At(x + Dirs.X4[d], y + Dirs.Y4[d]); if (c == CellType.Wall || c == CellType.Pillar) { walls++; wd = d; } }
                string anchor = walls >= 2 ? "corner" : walls == 1 ? "wall" : "floor";
                var fit = rules.Where(p => p.Anchor == anchor || (anchor == "corner" && p.Anchor == "wall")).ToList();
                if (fit.Count == 0) continue;
                // weight decays with use: variety inside a room
                int k = r.WeightedIndex(fit.Select(p => { int u; count.TryGetValue(p.Type, out u); return p.Weight / (1 + 1.5 * u); }).ToList());
                var rule = fit[k]; double scale = r.Range(rule.ScaleMin, rule.ScaleMax), rad = rule.Radius * scale, yaw, jx = r.Range(-0.2, 0.2), jz = r.Range(-0.2, 0.2);
                if (rule.Blocks && (lane[i] || blockBudget < Math.PI * rad * rad)) continue;
                var pos = nav.Position(i);
                if (wd >= 0)
                {
                    // back against the wall, facing the room
                    double push = Math.Max(0, g.CellSize * 0.5 - Math.Min(rad, g.CellSize * 0.5)) * 0.9; bool alongX = Dirs.Y4[wd] != 0;
                    pos += new Vec3(Dirs.X4[wd] * push + (alongX ? jx : 0), 0, Dirs.Y4[wd] * push + (alongX ? 0 : jz)); yaw = GameplayStage.Yaw(new Vec3(-Dirs.X4[wd], 0, -Dirs.Y4[wd]));
                }
                else { pos += new Vec3(jx, 0, jz); yaw = r.Range(0, 360); }
                bool near = false;
                foreach (var q in map.Placements) if (q.Type == rule.Type && q.Room == n.Id && Vec3.DistanceXZ(q.Position, pos) < rule.MinSpacing) { near = true; break; }
                if (near || !Free(map, pos, rad + 0.15)) continue;
                Env(map, rule.Height < 0.1 ? Kinds.Decal : rule.Kind, rule.Type, pos, yaw, n.Id, rule.Radius, rule.Height, rule.Blocks, scale);
                int cu; count.TryGetValue(rule.Type, out cu); count[rule.Type] = cu + 1; placed++;
                if (rule.Blocks) blockBudget -= Math.PI * rad * rad;
            }
        }

        private static void OpenLandmarks(MapData map, StyleProfile style, Rng rng)
        {
            var nav = NavFactory.For(map); int k = 0; string[] types = { style.LandmarkProp, "obelisk", "watchtower_ruin", "ancient_tree", "arch_ruin" };
            foreach (var n in map.Graph.Nodes)
            {
                if (n.Role != Roles.Landmark || map.Placements.Any(p => p.Kind == Kinds.Landmark && Vec3.DistanceXZ(p.Position, n.Center) < 8)) continue;
                int c = nav.Nearest(n.Center); if (c < 0) continue;
                // beside the trail end, not on it
                var links = new List<NavLink>(); int cur = c; Vec3 o = nav.Position(c); int dir = rng.Range(0, 4);
                for (int s = 0; s < 4; s++) { nav.Links(cur, links); int b = -1; double bd = -1e9; foreach (var l in links) { var q = nav.Position(l.To) - o; double d = q.X * Dirs.X4[dir] + q.Z * Dirs.Y4[dir]; if (l.Move == "walk" && d > bd) { bd = d; b = l.To; } } if (b < 0) break; cur = b; }
                var pos = nav.Position(cur); if (!Free(map, pos, 1.5) || Vec3.DistanceXZ(pos, o) < 2) continue;
                var p2 = Env(map, Kinds.Landmark, types[k++ % types.Length], pos, GameplayStage.Yaw(o - pos), n.Id, 1.2, 6, true, 1); p2.Notes = "Landmark at " + n.Id;
            }
        }

        private static void Lighting(MapData map, LevelSpec spec, StyleProfile s, Rng rng)
        {
            string time = spec.Environment.TimeOfDay ?? s.TimeOfDay, weather = spec.Environment.Weather ?? s.Weather;
            var l = new LightingSetup { TimeOfDay = time, Weather = weather, AmbientColor = (double[])s.Ambient.Clone(), SunColor = (double[])s.Sun.Clone(), SunIntensity = s.SunIntensity, SunPitch = 50, SunYaw = 330, FogColor = (double[])s.Fog.Clone(), FogDensity = s.FogDensity, Exposure = s.Exposure, Bloom = s.Bloom, Vignette = s.Vignette, Saturation = s.Saturation, Contrast = s.Contrast };
            switch (time)
            {
                case "dawn": l.SunPitch = 12; Tint(l.SunColor, 1, 0.72, 0.52); break;
                case "dusk": l.SunPitch = 9; Tint(l.SunColor, 1, 0.58, 0.38); Tint(l.AmbientColor, 0.85, 0.8, 1); break;
                case "night": l.SunPitch = 40; l.SunIntensity *= 0.25; Tint(l.SunColor, 0.6, 0.75, 1); Tint(l.AmbientColor, 0.45, 0.5, 0.7); l.Exposure += 0.3; break;
                case "interior": l.SunPitch = 62; break;
                case "day": break;
                default: throw new SpecException("environment.time_of_day '" + time + "' is not one of dawn, day, dusk, night, interior.");
            }
            double fog;
            switch (weather) { case "clear": fog = 1; break; case "mist": fog = 1.6; break; case "rain": fog = 1.8; break; case "snow": fog = 2; break; case "ash": fog = 2.4; break; default: throw new SpecException("environment.weather '" + weather + "' is not one of clear, rain, snow, ash, mist."); }
            if (spec.Environment.Weather != null) l.FogDensity = Num.R(l.FogDensity * fog, 5);
            for (int i = 0; i < 3; i++) { l.SunColor[i] = Num.R(l.SunColor[i]); l.AmbientColor[i] = Num.R(l.AmbientColor[i]); }
            map.Lighting = l;
            if (map.CubeWorld != null) return;
            int budget = spec.Performance.Budget != null ? spec.Performance.Budget.MaxRealtimeLights : 48;
            // priority: objectives first, then the critical path, then fill
            foreach (var p in map.Placements.Where(p => p.Kind == Kinds.Landmark || p.Kind == Kinds.Boss || p.Kind == Kinds.Treasure || p.Kind == Kinds.Checkpoint || p.Kind == Kinds.Shop || p.Kind == Kinds.Goal || p.Kind == Kinds.Key).OrderBy(p => Rank(p.Kind)).ThenBy(p => p.Id, StringComparer.Ordinal).ToList())
            {
                if (l.Lights.Count >= budget) break;
                string purpose = p.Kind == Kinds.Landmark || p.Kind == Kinds.Goal ? "landmark" : p.Kind == Kinds.Boss ? "danger" : p.Kind == Kinds.Treasure || p.Kind == Kinds.Key ? "reward" : "path";
                double[] col = purpose == "landmark" ? s.LandmarkLight : purpose == "danger" ? s.DangerLight : purpose == "reward" ? s.RewardLight : s.PathLight;
                l.Lights.Add(new LightDef { Id = "light_" + l.Lights.Count.ToString("000"), Purpose = purpose, Position = (p.Position + new Vec3(0, p.Kind == Kinds.Landmark || p.Kind == Kinds.Boss ? 3.5 : 1.6, 0)).Rounded(), Color = col, Intensity = purpose == "landmark" ? 4 : purpose == "danger" ? 5 : 2.2, Range = p.Kind == Kinds.Landmark || p.Kind == Kinds.Boss ? 14 : 7, Shadows = p.Kind == Kinds.Boss, Room = p.Room });
            }
            if (map.Grid == null || map.Grid.Plane == "xy") return;
            var g = map.Grid;
            // torches on walls: denser along the critical path so the eye follows light
            foreach (bool critical in new[] { true, false })
                foreach (var n in map.Graph.Nodes.Where(n => n.Critical == critical))
                {
                    int idx = map.Graph.Nodes.IndexOf(n), want = Math.Max(1, (int)Math.Round(n.Area / (critical ? 70 : 130))); if (n.Role == Roles.Secret) want = 0;
                    var cells = new List<int>(); for (int i = 0; i < g.Room.Length; i++) if (g.Room[i] == idx && g.Cells[i] == CellType.Floor) cells.Add(i);
                    rng.Fork(n.Id).Shuffle(cells); var mine = new List<Vec3>();
                    foreach (int i in cells)
                    {
                        if (mine.Count >= want || l.Lights.Count >= budget) break;
                        int x = i % g.Width, y = i / g.Width, wd = -1;
                        for (int d = 0; d < 4; d++) if (g.At(x + Dirs.X4[d], y + Dirs.Y4[d]) == CellType.Wall) wd = d;
                        if (wd < 0) continue;
                        var p = g.World(x, y) + new Vec3(Dirs.X4[wd] * 0.42 * g.CellSize, 1.9, Dirs.Y4[wd] * 0.42 * g.CellSize);
                        if (mine.Any(q => Vec3.DistanceXZ(p, q) < 5) || map.Placements.Any(q => q.Height > 1.5 && Vec3.DistanceXZ(p, q.Position) < 0.9)) continue;
                        mine.Add(p);
                        Env(map, Kinds.Light, s.PathLightProp, p, GameplayStage.Yaw(new Vec3(-Dirs.X4[wd], 0, -Dirs.Y4[wd])), n.Id, 0.15, 0.6, false, 1);
                        l.Lights.Add(new LightDef { Id = "light_" + l.Lights.Count.ToString("000"), Purpose = critical ? "path" : "ambient", Position = (p + new Vec3(-Dirs.X4[wd] * 0.3, 0.3, -Dirs.Y4[wd] * 0.3)).Rounded(), Color = s.PathLight, Intensity = critical ? 2.6 : 1.7, Range = critical ? 10 : 8, Room = n.Id });
                    }
                }
        }

        private static int Rank(string k) { return k == Kinds.Boss ? 0 : k == Kinds.Landmark ? 1 : k == Kinds.Goal ? 2 : k == Kinds.Checkpoint ? 3 : 4; }
        private static void Tint(double[] c, double r, double g, double b) { c[0] *= r; c[1] *= g; c[2] *= b; }
    }
}
