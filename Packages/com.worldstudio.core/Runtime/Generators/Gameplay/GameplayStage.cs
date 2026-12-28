using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    public static class DefaultEnemies
    {
        public static List<EnemyArchetype> List()
        {
            return new List<EnemyArchetype>
            {
                new EnemyArchetype { Id = "grunt", Role = "melee", Threat = 1, Health = 50, DamagePerSecond = 5, AttackRange = 1.8, Speed = 3.6 },
                new EnemyArchetype { Id = "swarmling", Role = "swarm", Threat = 0.5, Health = 18, DamagePerSecond = 3, AttackRange = 1.2, Speed = 4.8, Radius = 0.3 },
                new EnemyArchetype { Id = "archer", Role = "ranged", Threat = 1.4, Health = 35, DamagePerSecond = 6, AttackRange = 11, Speed = 3.0, SightRange = 14, MinProgress = 0.15 },
                new EnemyArchetype { Id = "lancer", Role = "charger", Threat = 1.9, Health = 70, DamagePerSecond = 8, AttackRange = 6, Speed = 3.4, Radius = 0.5, MinProgress = 0.3 },
                new EnemyArchetype { Id = "brute", Role = "tank", Threat = 3.2, Health = 170, DamagePerSecond = 10, AttackRange = 2.6, Speed = 2.4, Radius = 0.7, MinProgress = 0.45 }
            };
        }
    }

    /// <summary>Fills rooms with content: spawn, encounters, rewards, checkpoints, puzzles, traps, exit.</summary>
    public static class GameplayStage
    {
        public static void Apply(MapData map, LevelSpec spec, long seed)
        {
            var rng = new Rng(seed).Fork("gameplay");
            map.Placements.RemoveAll(p => p.Kind == Kinds.PlayerSpawn && p.Type == "player_start");
            FillIntensity(map, spec);
            if (map.Placements.All(p => p.Kind != Kinds.PlayerSpawn)) { var s = map.Place(Kinds.PlayerSpawn, "player_start", map.Spawn, 0, map.Graph.Nodes.Count > 0 ? map.Graph.CriticalPath.FirstOrDefault() ?? map.Graph.Nodes[0].Id : null); s.Radius = map.Player.CharacterRadius; s.Height = map.Player.CharacterHeight; }
            // side-view levels, jump courses and special topologies place their own beats; they only need spawn and goal here
            bool open = map.Terrain != null || map.Voxels != null;
            if (map.CubeWorld != null) { Goal(map); CubeRewards(map); return; }
            if (map.Platforms != null) { Courses(map); return; }
            if (map.Grid != null && map.Grid.Plane == "xy") { Goal(map); return; }

            var spots = new SpotFinder(map, NavFactory.For(map));
            var enemies = (spec.Gameplay.Enemies ?? DefaultEnemies.List()).OrderBy(e => e.Threat).ThenBy(e => e.Id, StringComparer.Ordinal).ToList();
            if (spec.Gameplay.CombatEnabled && enemies.Count == 0) throw new SpecException("gameplay.enemies is empty but combat_enabled is true.");
            int puzzles = 0;
            var order = map.Graph.Nodes.OrderBy(n => n.Depth).ThenBy(n => n.Id, StringComparer.Ordinal).ToList();
            foreach (var n in order)
            {
                var r = rng.Fork(n.Id);
                switch (n.Role)
                {
                    case Roles.Combat: if (spec.Gameplay.CombatEnabled) Fight(map, spec, spots, n, enemies, "combat", r); break;
                    case Roles.Elite: Fight(map, spec, spots, n, enemies, "elite", r); Reward(map, spots, n, "chest_elite", 2 + n.Progress * 2, r); break;
                    case Roles.Boss: BossFight(map, spec, spots, n, r); break;
                    case Roles.Treasure: Reward(map, spots, n, "chest_treasure", 2 + n.Progress * 2, r); Resources(map, spots, n, 2, r); break;
                    case Roles.Secret: Reward(map, spots, n, "chest_secret", 3 + n.Progress * 2, r); break;
                    case Roles.Shop: Put(map, spots, n, Kinds.Shop, "merchant_stall", 1.2, 1.4, true, r, p => -Vec3.DistanceXZ(p, n.Center)); Put(map, spots, n, Kinds.Npc, "merchant", 0.4, 1.8, false, r, p => -Vec3.DistanceXZ(p, n.Center)); break;
                    case Roles.Rest: Put(map, spots, n, Kinds.Checkpoint, "bonfire", 0.6, 0.8, false, r, p => -Vec3.DistanceXZ(p, n.Center)); Resources(map, spots, n, 2, r); break;
                    case Roles.Puzzle: Puzzle(map, spec, spots, n, puzzles++, r); break;
                    case Roles.Landmark:
                        if (spec.Gameplay.CombatEnabled && open) Fight(map, spec, spots, n, enemies, "combat", r);
                        Reward(map, spots, n, "chest_landmark", 1.5 + n.Progress * 2, r);
                        break;
                    case Roles.Explore:
                        Resources(map, spots, n, r.RangeInclusive(1, 2), r);
                        if (!n.Critical) Reward(map, spots, n, "chest_small", 1 + n.Progress * 1.5, r);
                        if (spec.Gameplay.Difficulty >= 0.3) Traps(map, spec, spots, n, r);
                        break;
                }
            }
            if (map.MapType == MapTypes.BossArena || map.MapType == MapTypes.CombatArena)
            {
                var v = map.Graph.First(Roles.Start);
                Put(map, spots, v, Kinds.Checkpoint, "bonfire", 0.6, 0.8, false, rng.Fork("cp"), p => Vec3.DistanceXZ(p, map.Spawn));
                Reward(map, spots, map.Graph.First(Roles.Goal), "chest_boss", 5, rng.Fork("reward"));
            }
            Checkpoints(map, spots, rng.Fork("checkpoints"));
            var bossRoom = map.Graph.First(Roles.Boss);
            if (bossRoom != null && map.Graph.CriticalPath.LastOrDefault() == bossRoom.Id)
            {
                // the way out appears behind the boss, away from the entrance
                var doors = spots.DoorsOf(bossRoom);
                var g = Put(map, spots, bossRoom, Kinds.Goal, "exit_portal", 0.8, 2.2, false, rng.Fork("exit"), p => doors.Count == 0 ? 0 : doors.Min(d => Vec3.DistanceXZ(d, p)), 1);
                if (g != null) map.Goal = g.Position;
            }
            Goal(map);
            map.Stats["gameplay.enemies"] = map.Placements.Count(p => p.Kind == Kinds.Enemy);
            map.Stats["gameplay.rewards"] = map.Placements.Count(p => p.Kind == Kinds.Treasure);
        }

        /// <summary>Target intensity per room. "wave" rises overall, with a dip after every peak.</summary>
        /// <summary>Dead-end slots pay off with a reward; an intersection far from both ends becomes a rest point.</summary>
        private static void CubeRewards(MapData map)
        {
            var ends = map.CubeWorld.Slots.Where(s => s.Linked != null && s.Linked.Sum() == 1 && map.Graph.Node(s.Id) != null && !map.Graph.Node(s.Id).Critical).OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
            foreach (var s in ends) { var p = map.Place(Kinds.Treasure, "chest_treasure", map.Graph.Node(s.Id).Center, 0, s.Id); p.Radius = 0.5; p.Height = 0.8; map.Graph.Node(s.Id).Role = Roles.Treasure; }
            map.History.Add("cube world: " + ends.Count + " dead-end slots got a reward");
        }

        public static void FillIntensity(MapData map, LevelSpec spec)
        {
            double d = spec.Gameplay.Difficulty;
            foreach (var n in map.Graph.Nodes)
            {
                double b;
                switch (n.Role)
                {
                    case Roles.Boss: b = 1; break;
                    case Roles.Elite: b = 0.8; break;
                    case Roles.Combat: b = spec.Gameplay.DifficultyCurve == "flat" ? 0.55 : 0.4 + 0.35 * n.Progress; break;
                    case Roles.Landmark: b = 0.35 + 0.3 * n.Progress; break;
                    case Roles.Section: b = 0.3 + 0.6 * n.Progress; break;
                    case Roles.Puzzle: b = 0.35; break;
                    case Roles.Explore: b = 0.2; break;
                    default: b = 0.05; break;
                }
                if (spec.Gameplay.DifficultyCurve == "wave" && n.Role == Roles.Combat && n.Depth % 4 == 3) b *= 0.85;
                n.Intensity = Num.R(Num.Clamp01(b * (0.7 + 0.6 * d)));
            }
        }

        private static Placement Put(MapData map, SpotFinder s, GraphNode n, string kind, string type, double radius, double height, bool blocks, Rng r, Func<Vec3, double> score, double gap = 1.5)
        {
            var doors = s.DoorsOf(n);
            int i = s.Best(n, radius + (blocks ? map.Player.CharacterRadius * 2 + 0.1 : 0), gap + radius, r, p => score(p) - (doors.Any(d => Vec3.DistanceXZ(d, p) < 2.5) ? 50 : 0));
            if (i < 0) i = s.Best(n, 0, 0.8, r, score);
            if (i < 0) { map.History.Add("no room for " + type + " in " + n.Id); return null; }
            var pos = s.Nav.Position(i);
            double yaw = doors.Count > 0 ? Yaw(doors[0] - pos) : r.Range(0, 360);
            var q = map.Place(kind, type, pos, yaw, n.Id); q.Radius = radius; q.Height = height; q.Blocks = blocks;
            return q;
        }

        /// <summary>Heading in degrees (0 = +Z, clockwise), snapped to 45 to stay identical on every runtime.</summary>
        public static double Yaw(Vec3 d)
        {
            double ax = Math.Abs(d.X), az = Math.Abs(d.Z);
            if (ax < 1e-6 && az < 1e-6) return 0;
            bool diag = Math.Min(ax, az) > 0.4142 * Math.Max(ax, az);
            if (diag) return d.X > 0 ? (d.Z > 0 ? 45 : 135) : (d.Z > 0 ? 315 : 225);
            return ax > az ? (d.X > 0 ? 90 : 270) : (d.Z > 0 ? 0 : 180);
        }

        private static void Reward(MapData map, SpotFinder s, GraphNode n, string type, double tier, Rng r)
        {
            var doors = s.DoorsOf(n);
            // far from the entrance, against a wall: the player crosses the room to earn it
            var q = Put(map, s, n, Kinds.Treasure, type, 0.6, 0.7, false, r, p => (doors.Count == 0 ? 0 : doors.Min(d => Vec3.DistanceXZ(d, p))) - Math.Min(4, NearestSpot(s, p)) * 0.8);
            if (q != null) q.Params = new SortedDictionary<string, double>(StringComparer.Ordinal) { { "tier", Num.R(Math.Min(5, tier), 1) } };
        }
        private static double NearestSpot(SpotFinder s, Vec3 p) { int i = s.Nav.Nearest(p); return i < 0 ? 0 : Math.Min(99, s.Clearance(i)); }

        private static void Resources(MapData map, SpotFinder s, GraphNode n, int count, Rng r)
        {
            for (int k = 0; k < count; k++)
                Put(map, s, n, Kinds.Resource, r.Chance(0.5) ? "herb" : "ore", 0.3, 0.5, false, r, p => r.Next() * 3);
        }

        private static void Traps(MapData map, LevelSpec spec, SpotFinder s, GraphNode n, Rng r)
        {
            int count = n.Area < 60 ? 1 : 2; var doors = s.DoorsOf(n);
            for (int k = 0; k < count; k++)
            {
                // beside the line between doors, never filling it: a trap must be avoidable on foot
                var q = Put(map, s, n, Kinds.Trap, r.Chance(0.5) ? "spike_plate" : "dart_wall", 0.8, 0.1, false, r, p => -Math.Abs(Vec3.DistanceXZ(p, n.Center) - 3), 2.0);
                if (q != null) q.Params = new SortedDictionary<string, double>(StringComparer.Ordinal) { { "damage", Num.R(5 + 15 * spec.Gameplay.Difficulty * (0.5 + n.Progress), 1) } };
            }
        }

        private static void Fight(MapData map, LevelSpec spec, SpotFinder s, GraphNode n, List<EnemyArchetype> pool, string kind, Rng r)
        {
            double refArea = Math.Pow(RoomSizing.CombatSide(map.Player), 2);
            double area = map.Terrain != null || map.Voxels != null ? refArea : n.Area;
            double budget = (1.5 + 8 * n.Intensity) * (kind == "elite" ? 1.25 : 1) * Num.Clamp(area / refArea, 0.7, 1.4);
            var allowed = pool.Where(e => e.MinProgress <= n.Progress + 1e-9).ToList();
            if (allowed.Count == 0) allowed.Add(pool[0]);
            // at most three kinds at once keeps the fight readable
            var kinds = new List<EnemyArchetype>(); var bag = new List<EnemyArchetype>(allowed);
            if (kind == "elite") { kinds.Add(allowed[allowed.Count - 1]); bag.Remove(kinds[0]); }
            while (kinds.Count < 3 && bag.Count > 0) { var e = r.Pick(bag); bag.Remove(e); kinds.Add(e); }
            int cap = Math.Max(2, Math.Min(12, (int)(area / 12)));
            var enc = new Encounter { Id = "encounter_" + map.Encounters.Count.ToString("00"), Room = n.Id, Kind = kind, ThreatBudget = Num.R(budget), LocksDoors = kind == "elite" };
            var doors = s.DoorsOf(n); Vec3 entry = doors.Count > 0 ? doors[0] : map.Terrain != null || map.Voxels != null ? map.Spawn : n.Center;
            var crit = map.Graph.EdgesOf(n.Id).FirstOrDefault(e => e.Critical && e.To == n.Id);
            double safe = Math.Min(Math.Max(5, map.Player.MovementSpeed * 0.9), Math.Sqrt(Math.Max(1, area)) * 0.5);
            double threat = 0, health = 0; int tries = 0;
            while (enc.Enemies.Count < cap && tries++ < 40)
            {
                var fit = kinds.Where(e => threat + e.Threat <= budget + 0.25).ToList();
                if (fit.Count == 0) break;
                var e = enc.Enemies.Count == 0 && kind == "elite" && fit.Contains(kinds[0]) ? kinds[0] : fit[r.WeightedIndex(fit.Select(k => k.Role == "tank" ? 0.5 : 1.0).ToList())];
                Func<Vec3, double> score = p =>
                {
                    double d = doors.Count == 0 ? Vec3.DistanceXZ(p, entry) : doors.Min(k => Vec3.DistanceXZ(k, p));
                    if (Vec3.Distance(p, map.Spawn) < 7) return -1000;
                    if (d < safe) return -100 + d;
                    double c = Vec3.DistanceXZ(p, n.Center);
                    switch (e.Role) { case "ranged": return Math.Min(d, e.AttackRange) + 0.4 * c; case "tank": return -c; case "charger": return Math.Min(d, 9); default: return -0.35 * c; }
                };
                int at = s.Best(n, e.Radius + 0.1, 1.6 + e.Radius, r, score, 3);
                if (at < 0) break;
                Vec3 pos = s.Nav.Position(at); if (Vec3.Distance(pos, map.Spawn) < 7) break; // no room away from the player's start
                var q = map.Place(Kinds.Enemy, e.Id, pos, Yaw(entry - pos), n.Id);
                q.Radius = e.Radius; q.Height = e.Role == "tank" ? 2.4 : 1.7; q.Ref = enc.Id;
                q.Params = new SortedDictionary<string, double>(StringComparer.Ordinal) { { "threat", e.Threat }, { "health", e.Health }, { "dps", e.DamagePerSecond }, { "attack_range", e.AttackRange }, { "speed", e.Speed }, { "sight", e.SightRange } };
                enc.Enemies.Add(q.Id); threat += e.Threat; health += e.Health;
            }
            if (enc.Enemies.Count == 0) { map.History.Add("no enemies fit in " + n.Id); return; }
            enc.Threat = Num.R(threat);
            enc.EstimatedSeconds = Num.R(3 + health / Math.Max(1, map.Player.DamagePerSecond) / 0.55, 1);
            map.Encounters.Add(enc);
        }

        private static void BossFight(MapData map, LevelSpec spec, SpotFinder s, GraphNode n, Rng r)
        {
            if (!spec.Gameplay.CombatEnabled) return;
            var a = spec.Arena ?? new ArenaSpec(); var attacks = a.Attacks != null && a.Attacks.Count > 0 ? a.Attacks : ArenaGenerator.DefaultAttacks();
            bool own = map.MapType != MapTypes.BossArena;
            // inside a dungeon the room is what it is: trim the boss to the space instead of shipping an undodgeable fight
            double inner = map.Grid != null ? Math.Min(n.Rect.W, n.Rect.H) * map.Grid.CellSize / 2 : 20;
            var q = Put(map, s, n, Kinds.Boss, "boss", a.BossRadius, a.BossRadius * 2.4, false, r, p => -Vec3.DistanceXZ(p, n.Center) * 2, 1);
            if (q == null) return;
            var enc = new Encounter { Id = "encounter_boss", Room = n.Id, Kind = "boss", EndCondition = "boss_defeated", LocksDoors = true, Threat = 10, ThreatBudget = 10 };
            enc.Attacks = attacks.Select(k => new BossAttack { Id = k.Id, Shape = k.Shape, Size = k.Size, TelegraphSeconds = k.TelegraphSeconds, ActiveSeconds = k.ActiveSeconds, Damage = k.Damage, RecoverSeconds = k.RecoverSeconds,
                Range = own && (k.Shape == "circle" || k.Shape == "cone") ? Num.R(Math.Min(k.Range, inner * 0.6), 2) : own ? Num.R(Math.Min(k.Range, inner * 2), 2) : k.Range }).ToList();
            q.Ref = enc.Id; q.Params = new SortedDictionary<string, double>(StringComparer.Ordinal) { { "health", a.BossHealth }, { "speed", a.BossSpeed }, { "threat", 10 } };
            enc.Enemies.Add(q.Id); enc.EstimatedSeconds = Num.R(5 + a.BossHealth / Math.Max(1, map.Player.DamagePerSecond) / 0.6, 1);
            map.Encounters.Add(enc);
            if (map.Grid != null) foreach (var d in map.Grid.Doors) if (d.Kind == "door" && map.Graph.EdgesOf(n.Id).Any(e => e.Id == d.Edge) && n.Rect.Inflate(2).Contains(d.X, d.Y)) d.Kind = "gate";
        }

        private static void Puzzle(MapData map, LevelSpec spec, SpotFinder s, GraphNode n, int index, Rng r)
        {
            var p = PuzzleGenerator.Generate("puzzle_" + index.ToString("00"), n.Id, PuzzleGenerator.Types[(index + r.Range(0, 3)) % 3], spec.Gameplay.Difficulty, r.Fork("logic"));
            var byIndex = new Dictionary<string, Placement>();
            foreach (var a in p.Actions)
            {
                string key = a.Id.Replace("_wrong", ""); Placement q;
                if (!byIndex.TryGetValue(key, out q))
                {
                    q = Put(map, s, n, Kinds.Puzzle, p.Type == "sequence" ? "rune_plate" : p.Type == "key_chain" ? "seal_stone" : "lever", 0.4, 1.0, false, r, v => r.Next() * 4 - 0.2 * Vec3.DistanceXZ(v, n.Center), 2.2);
                    if (q == null) throw new GenerationException("Room " + n.Id + " is too small for its puzzle.");
                    q.Ref = p.Id; byIndex[key] = q;
                }
                a.Placement = q.Id;
            }
            // gate the way onward when that is a real barrier, otherwise guard a chest
            var next = map.Graph.EdgesOf(n.Id).FirstOrDefault(e => e.From == n.Id && e.Critical && e.Requires == null && e.Kind == "corridor");
            if (next != null && map.Grid != null && n.Critical)
            {
                next.Requires = p.Id; next.Kind = "locked";
                var changed = map.Grid.Doors.Where(d => d.Edge == next.Id && n.Rect.Inflate(2).Contains(d.X, d.Y)).ToList();
                foreach (var d in changed) { d.Kind = "locked"; d.Requires = p.Id; }
                var nav = new GridNav(map, map.Player.CharacterRadius);
                var all = new HashSet<string>(map.Grid.Doors.Where(d => d.Requires != null && d.Requires != p.Id).Select(d => d.Requires));
                bool barrier = changed.Count > 0 && !Pathfinder.AStar(nav, nav.Nearest(map.Spawn), nav.Nearest(map.Graph.Node(next.To).Center), all).Found;
                if (barrier) { p.Unlocks = next.Id; GrayboxBuilder.FromGrid(map, WallHeight(map, spec)); }
                else { next.Requires = null; next.Kind = "corridor"; foreach (var d in changed) { d.Kind = "door"; d.Requires = null; } }
            }
            if (p.Unlocks == null)
            {
                Reward(map, s, n, "chest_puzzle", 2.5 + n.Progress * 2, r);
                var c = map.Placements[map.Placements.Count - 1]; if (c.Kind == Kinds.Treasure) { c.Ref = p.Id; p.Unlocks = c.Id; }
            }
            map.Puzzles.Add(p);
        }

        public static double WallHeight(MapData map, LevelSpec spec)
        {
            foreach (var b in map.Graybox) if (b.Kind == "pillar") return Num.R(b.Size.Y - GrayboxBuilder.FloorThickness);
            return spec.Layout.WallHeight;
        }

        /// <summary>No more than four critical beats between checkpoints, and one shortly before the boss.</summary>
        private static void Checkpoints(MapData map, SpotFinder s, Rng r)
        {
            var cp = map.Graph.CriticalPath; int since = 0;
            for (int i = 1; i < cp.Count; i++)
            {
                since++;
                if (map.Placements.Any(p => p.Kind == Kinds.Checkpoint && p.Room == cp[i])) { since = 0; continue; }
                var n = map.Graph.Node(cp[i]);
                bool quiet = n.Role == Roles.Explore || n.Role == Roles.Puzzle || n.Role == Roles.Landmark;
                if ((since >= 3 && quiet) || since >= 5 && n.Role != Roles.Boss) { Put(map, s, n, Kinds.Checkpoint, "bonfire", 0.6, 0.8, false, r.Fork(n.Id), p => -Vec3.DistanceXZ(p, n.Center)); since = 0; }
            }
        }

        private static void Courses(MapData map)
        {
            foreach (var p in map.Platforms)
                if (p.Kind == "checkpoint") { var c = map.Place(Kinds.Checkpoint, "checkpoint_flag", p.Top, 0, "section_" + (p.Section + 1).ToString("00")); c.Radius = 0.5; c.Height = 2; }
            Goal(map);
        }

        private static void Goal(MapData map)
        {
            if (map.Placements.Any(p => p.Kind == Kinds.Goal)) return;
            var g = map.Place(Kinds.Goal, map.MapType == MapTypes.Dungeon || map.MapType == MapTypes.TilemapDungeon ? "exit_portal" : "goal", map.Goal, 0, map.Graph.CriticalPath.LastOrDefault());
            g.Radius = 0.8; g.Height = 2;
        }
    }
}
