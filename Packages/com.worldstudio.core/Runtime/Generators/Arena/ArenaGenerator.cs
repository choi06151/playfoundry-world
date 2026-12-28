using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    /// <summary>
    /// Boss and combat arenas. The size comes from the fight: boss radius + longest close attack + one dash + player radius,
    /// so there is always somewhere to dodge to. Shapes: rectangle, circle, cathedral (nave, aisles, apse).
    /// </summary>
    public sealed class ArenaGenerator : IMapGenerator
    {
        public string Id { get { return "arena"; } }
        public string Version { get { return "1.0"; } }
        public IReadOnlyList<string> MapTypes { get { return new[] { WorldStudio.Core.MapTypes.BossArena, WorldStudio.Core.MapTypes.CombatArena }; } }

        public static List<BossAttack> DefaultAttacks()
        {
            return new List<BossAttack>
            {
                new BossAttack { Id = "slam", Shape = "circle", Range = 5.0, TelegraphSeconds = 0.9, Damage = 25, RecoverSeconds = 1.2 },
                new BossAttack { Id = "cleave", Shape = "cone", Range = 6.0, Size = 110, TelegraphSeconds = 0.7, Damage = 20, RecoverSeconds = 0.9 },
                new BossAttack { Id = "charge", Shape = "line", Range = 16.0, Size = 3.0, TelegraphSeconds = 0.8, ActiveSeconds = 0.6, Damage = 30, RecoverSeconds = 1.6 },
                new BossAttack { Id = "nova", Shape = "ring", Range = 12.0, Size = 4.0, TelegraphSeconds = 1.3, Damage = 25, RecoverSeconds = 1.8 }
            };
        }

        /// <summary>Inner half-width that leaves a dash of space behind the longest close-range attack.</summary>
        public static double RequiredRadius(PlayerProfile p, ArenaSpec a)
        {
            double reach = 0;
            foreach (var k in a.Attacks) if (k.Shape == "circle" || k.Shape == "cone") reach = Math.Max(reach, k.Range);
            return a.BossRadius + reach + Math.Max(p.DashDistance, p.MovementSpeed * 0.5) + p.CharacterRadius + 1;
        }

        public MapData Generate(LevelSpec spec, long seed)
        {
            var rng = new Rng(seed);
            var a = Json.Read<ArenaSpec>(Json.WriteCompact(spec.Arena ?? new ArenaSpec()));
            if (a.Attacks == null || a.Attacks.Count == 0) a.Attacks = DefaultAttacks();
            bool boss = spec.MapType == WorldStudio.Core.MapTypes.BossArena;
            var map = MapFactory.New(spec, seed, this);
            double cs = spec.Layout.CellSize;
            double req = RequiredRadius(map.Player, a);
            int half = (int)Math.Ceiling(req / cs) + rng.Range(0, 2);
            bool cathedral = a.Shape == "cathedral", circle = a.Shape == "circle";
            int aw = 2 * half + 1 + (cathedral ? 4 : 0);              // aisles outside the colonnade
            int al = cathedral ? (int)Math.Round(aw * 1.35) : circle ? aw : (int)Math.Round(aw * rng.Range(1.0, 1.25));
            if (spec.Layout.Width > 0) aw = Math.Max(aw, spec.Layout.Width | 1);
            int apse = cathedral ? aw / 3 : 0;
            int cw = Math.Max(3, DungeonAssembler.CorridorWidth(spec));
            int vest = Math.Max(9, cw + 4) | 1, hall = 6;
            const int M = 3;
            int W = aw + 2 * M, H = M + vest + hall + al + apse + hall + vest + M;
            var g = new GridData(W, H, cs) { Level = new int[W * H] };
            g.LevelStep = Math.Min(0.25, Math.Max(0.05, Math.Floor(map.Player.StepHeight * 20) / 20));
            int cx = W / 2;
            int y0 = M, y1 = y0 + vest, y2 = y1 + hall, y3 = y2 + al, y4 = y3 + apse, y5 = y4 + hall;

            // sunken arena: the player descends into it, which frames the boss on entry
            int sink = Math.Min(3, hall - 2);
            Rect(g, new RectI(cx - vest / 2, y0, vest, vest), 0, sink);
            Rect(g, new RectI(cx - cw / 2, y1, cw, hall), -1, 0);
            for (int i = 0; i < hall; i++) for (int x = cx - cw / 2; x < cx - cw / 2 + cw; x++) g.Level[g.Idx(x, y1 + i)] = Math.Max(0, sink - i);
            for (int y = y2; y < y4; y++) for (int x = M; x < M + aw; x++)
            {
                bool open;
                double dx = (x - cx) / (double)half, dyC = (y - (y2 + al / 2.0)) / (al / 2.0);
                if (circle) open = dx * dx + dyC * dyC <= 1.02;
                else if (y < y3) open = !cathedral || Math.Abs(x - cx) <= aw / 2;
                else { double ax = (x - cx) / (aw * 0.42), ay = (y - y3 + 1) / (double)apse; open = ax * ax + ay * ay <= 1.0; }
                if (!open) continue;
                int k = g.Idx(x, y); g.Cells[k] = CellType.Floor; g.Room[k] = 1;
            }
            // exit stays shut until the encounter ends
            Rect(g, new RectI(cx - cw / 2, y4 - 1, cw, hall + 1), -1, 0);
            Rect(g, new RectI(cx - vest / 2, y5, vest, vest), 2, 0);
            for (int x = cx - cw / 2; x < cx - cw / 2 + cw; x++)
            {
                g.Cells[g.Idx(x, y2 - 1)] = CellType.Door; g.Doors.Add(new DoorCell { X = x, Y = y2 - 1, Edge = "edge_00", Kind = "gate" });
                g.Cells[g.Idx(x, y4)] = CellType.Door; g.Doors.Add(new DoorCell { X = x, Y = y4, Edge = "edge_01", Kind = "gate" });
            }

            // colonnade: spacing lets the boss pass (2r * 1.2) and gives the player line-of-sight breaks
            int spacing = Math.Max((int)Math.Ceiling(a.BossRadius * 2 * 1.2 / cs) + 2, 5);
            int psize = 2;
            int broken = 0, pillars = 0;
            if (a.PillarCount > 0)
            {
                int per = Math.Max(1, Math.Min(a.PillarCount / 2, (al - 6) / spacing));
                double step = (al - 6) / (double)per;
                for (int i = 0; i < per; i++) for (int side = -1; side <= 1; side += 2)
                {
                    int py = y2 + 3 + (int)Math.Round(step * (i + 0.5)) - 1;
                    int off = cathedral ? aw / 2 - 5 : (int)(half * 0.55);
                    int px = side < 0 ? cx - off - psize + 1 : cx + off;
                    if (circle && ((px - cx) * (px - cx) + Math.Pow(py - (y2 + al / 2.0), 2)) > half * half * 0.6) continue;
                    // ruined look without randomly breaking cover symmetry: at most one third fall
                    if (cathedral && broken < per * 2 / 3 && rng.Chance(0.25)) { broken++; map.Place(Kinds.Prop, "pillar_broken", g.World(px, py) + new Vec3(cs / 2, 0, cs / 2), rng.Range(0.0, 360.0), "arena").Radius = 0.9; Last(map).Height = 0.8; Last(map).Blocks = true; pillars++; continue; }
                    for (int dy = 0; dy < psize; dy++) for (int dx = 0; dx < psize; dx++) if (g.At(px + dx, py + dy) == CellType.Floor) g.Cells[g.Idx(px + dx, py + dy)] = CellType.Pillar;
                    pillars++;
                }
            }
            DungeonAssembler.Walls(g);
            map.Grid = g;

            var arenaRect = new RectI(M, y2, aw, al + apse);
            Vec3 spawn = g.World(cx, y0 + 2), bossPos = g.World(cx, y2 + (int)(al * 0.62)), exit = g.World(cx, y5 + vest / 2);
            Node(map, "vestibule", Roles.Start, new RectI(cx - vest / 2, y0, vest, vest), spawn, "Quiet entry. The descending steps and the gate frame the boss before the fight starts.");
            Node(map, "arena", boss ? Roles.Boss : Roles.Combat, arenaRect, bossPos, cathedral ? "Ruined nave: colonnade as cover, open centre for dashing, apse as the visual anchor behind the boss." : "Open centre with cover on the flanks.");
            Node(map, "reliquary", Roles.Goal, new RectI(cx - vest / 2, y5, vest, vest), exit, "Release after the fight: reward and exit.");
            foreach (var n in map.Graph.Nodes) n.Critical = true;
            map.Graph.Edges.Add(Edge("edge_00", "vestibule", "arena", g.World(cx, y1), g.World(cx, y2), hall * cs));
            map.Graph.Edges.Add(Edge("edge_01", "arena", "reliquary", g.World(cx, y4), g.World(cx, y5), hall * cs));
            map.Graph.CriticalPath = new List<string> { "vestibule", "arena", "reliquary" };
            GraphUtil.FillDepth(map);
            map.Spawn = spawn.Rounded(); map.Goal = exit.Rounded();
            GrayboxBuilder.FromGrid(map, Math.Max(spec.Layout.WallHeight, cathedral ? 7 : 4));
            GrayboxBuilder.Bounds(map);
            map.Stats["arena.required_radius"] = Num.R(req);
            map.Stats["arena.half_width"] = Num.R(half * cs);
            map.Stats["arena.length"] = Num.R((al + apse) * cs);
            map.Stats["arena.pillars"] = pillars;
            map.Stats["arena.pillars_broken"] = broken;
            map.Stats["arena.boss_radius"] = a.BossRadius;
            map.History.Add("arena " + a.Shape + ": half width " + half * cs + " m from boss radius " + a.BossRadius + " + reach + dash (required " + Num.R(req, 2) + " m), " + pillars + " pillars (" + broken + " broken)");
            return map;
        }

        private static Placement Last(MapData m) { return m.Placements[m.Placements.Count - 1]; }
        private static void Rect(GridData g, RectI r, int room, int level)
        {
            for (int y = r.Y; y < r.Top; y++) for (int x = r.X; x < r.Right; x++) { int k = g.Idx(x, y); if (g.Cells[k] == CellType.Void) { g.Cells[k] = CellType.Floor; g.Room[k] = room; g.Level[k] = level; } }
        }
        private static void Node(MapData m, string id, string role, RectI r, Vec3 c, string notes)
        {
            double area = 0; int idx = m.Graph.Nodes.Count; for (int i = 0; i < m.Grid.Room.Length; i++) if (m.Grid.Room[i] == idx) area += m.Grid.CellSize * m.Grid.CellSize;
            m.Graph.Nodes.Add(new GraphNode { Id = id, Role = role, Rect = r, Center = c.Rounded(), Area = Num.R(area), Notes = notes });
        }
        private static GraphEdge Edge(string id, string a, string b, Vec3 p, Vec3 q, double len) { return new GraphEdge { Id = id, From = a, To = b, Kind = "door", Critical = true, Path = new List<Vec3> { p.Rounded(), q.Rounded() }, Length = Num.R(len) }; }
    }

    /// <summary>Can the player leave each attack's danger zone in time, from every position? Evaluated with and without dash.</summary>
    public static class DodgeAnalysis
    {
        public const double ReactionSeconds = 0.35;
        public sealed class Result { public string Attack; public double WithDash, WithoutDash; public int Samples; public Vec3 Worst; public bool HasWorst; }

        public static bool Hit(BossAttack a, double bossRadius, Vec3 boss, Vec3 aim, Vec3 p, double pr)
        {
            double dx = p.X - boss.X, dz = p.Z - boss.Z, d = Math.Sqrt(dx * dx + dz * dz);
            switch (a.Shape)
            {
                case "ring": return d + pr > a.Size && d - pr < a.Range;
                case "cone":
                {
                    if (d - pr > a.Range + bossRadius) return false;
                    if (d < bossRadius + pr) return true;
                    double al = Math.Max(1e-6, aim.LengthXZ()), dot = (dx * aim.X + dz * aim.Z) / (al * d);
                    double ang = Math.Acos(Num.Clamp(dot, -1, 1)) * 180 / Math.PI;
                    return ang - Math.Asin(Num.Clamp01(pr / d)) * 180 / Math.PI < a.Size / 2;
                }
                case "line":
                {
                    double al = Math.Max(1e-6, aim.LengthXZ()), ux = aim.X / al, uz = aim.Z / al;
                    double f = dx * ux + dz * uz, s = Math.Abs(dx * uz - dz * ux);
                    return f > -bossRadius - pr && f < a.Range + pr && s < a.Size / 2 + pr;
                }
                default: return d - pr < a.Range + bossRadius;
            }
        }

        public static List<Result> Run(MapData map, string room, List<BossAttack> attacks, double bossRadius)
        {
            var g = map.Grid; var p = map.Player; int idx = map.Graph.Nodes.FindIndex(n => n.Id == room);
            var nav = new GridNav(map, p.CharacterRadius);
            var bossNav = new GridNav(map, bossRadius);
            var players = new List<int>(); var bosses = new List<int>();
            for (int i = 0; i < g.Room.Length; i++)
            {
                if (g.Room[i] != idx) continue; int x = i % g.Width, y = i / g.Width;
                if (nav.Walk[i] && (x + y) % 2 == 0) players.Add(i);
                if (bossNav.Walk[i] && x % 6 == 0 && y % 6 == 0) bosses.Add(i);
            }
            var res = new List<Result>();
            foreach (var a in attacks)
            {
                var r = new Result { Attack = a.Id }; int ok = 0, okNo = 0; double worst = 1e9;
                double t = Math.Max(0, a.TelegraphSeconds - ReactionSeconds);
                double run = p.MovementSpeed * t, dash = p.DashDistance > 0 ? p.DashDistance + p.MovementSpeed * Math.Max(0, t - p.DashDuration) : run;
                // the invulnerable part of a dash also carries the player through the active frames
                bool iframe = p.DashDistance > 0 && p.DashInvulnerability >= a.ActiveSeconds && a.TelegraphSeconds > ReactionSeconds;
                foreach (int b in bosses)
                {
                    Vec3 bp = nav.Position(b);
                    foreach (int c in players)
                    {
                        Vec3 pp = nav.Position(c); Vec3 aim = pp - bp;
                        if (Vec3.DistanceXZ(pp, bp) < bossRadius + p.CharacterRadius) continue;
                        if (!Hit(a, bossRadius, bp, aim, pp, p.CharacterRadius)) continue;
                        r.Samples++;
                        double need = Escape(nav, g, a, bossRadius, bp, aim, pp, p.CharacterRadius, Math.Max(run, dash));
                        if (need <= run) okNo++;
                        if (need <= dash || iframe) ok++;
                        else if (dash - need < worst) { worst = dash - need; r.Worst = pp; r.HasWorst = true; }
                    }
                }
                r.WithDash = r.Samples == 0 ? 1 : Num.R(ok / (double)r.Samples); r.WithoutDash = r.Samples == 0 ? 1 : Num.R(okNo / (double)r.Samples);
                res.Add(r);
            }
            return res;
        }

        /// <summary>Shortest straight run that leaves the zone, or +inf.</summary>
        private static double Escape(GridNav nav, GridData g, BossAttack a, double br, Vec3 boss, Vec3 aim, Vec3 p, double pr, double max)
        {
            double best = 1e9;
            for (int k = 0; k < 16; k++)
            {
                double ang = k * Math.PI / 8, ux = Math.Cos(ang), uz = Math.Sin(ang);
                for (double s = 0.5; s <= max && s < best; s += 0.5)
                {
                    var q = new Vec3(p.X + ux * s, p.Y, p.Z + uz * s); Cell c = g.CellAt(q);
                    if (!g.In(c.X, c.Y) || !nav.Walk[g.Idx(c.X, c.Y)]) break;
                    if (!Hit(a, br, boss, aim, q, pr)) { best = s; break; }
                }
            }
            return best;
        }
    }
}
