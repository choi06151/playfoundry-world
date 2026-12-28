using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    /// <summary>
    /// Platform course grown jump by jump. Each gap is a chosen fraction ("stretch") of what the player's abilities allow for the
    /// intended technique, so difficulty is a ratio and the same spec works for any character.
    /// </summary>
    public sealed class ParkourGenerator : IMapGenerator
    {
        public string Id { get { return "parkour"; } }
        public string Version { get { return "1.0"; } }
        public IReadOnlyList<string> MapTypes { get { return new[] { WorldStudio.Core.MapTypes.Parkour }; } }

        public MapData Generate(LevelSpec spec, long seed)
        {
            var s = spec.Parkour ?? new ParkourSpec(); var p = spec.PlayerProfile ?? new PlayerProfile();
            if (s.SectionCount < 1 || s.PlatformsPerSection < 2) throw new SpecException("parkour needs section_count >= 1 and platforms_per_section >= 2.");
            if (s.EndStretch > 1 || s.StartStretch <= 0 || s.StartStretch > s.EndStretch) throw new SpecException("parkour stretch must satisfy 0 < start_stretch <= end_stretch <= 1.");
            var root = new Rng(seed);
            for (int attempt = 0; attempt < 60; attempt++)
            {
                var map = Try(spec, s, p, seed, root.Fork("attempt", attempt));
                if (map == null) continue;
                map.History.Add("parkour attempt " + attempt + ", " + map.Platforms.Count + " platforms");
                return map;
            }
            throw new GenerationException("parkour: no collision-free course in 60 attempts (seed " + seed + ").");
        }

        /// <summary>Techniques introduced one per section, then mixed: teach, practise, combine.</summary>
        private static List<string> Techniques(PlayerProfile p, ParkourSpec s, int section, int count)
        {
            var all = new List<string> { "jump" };
            if (p.DoubleJump && s.UseDoubleJump) all.Add("double_jump");
            if (p.DashDistance > 0 && p.DashInAir && s.UseDash) all.Add("dash_jump");
            if (all.Contains("double_jump") && all.Contains("dash_jump")) all.Add("double_dash_jump");
            if (section < all.Count && section < count - 1) return section == 0 ? new List<string> { "jump" } : new List<string> { all[section], all[section], "jump" };
            return all;
        }

        private MapData Try(LevelSpec spec, ParkourSpec s, PlayerProfile p, long seed, Rng rng)
        {
            var map = MapFactory.New(spec, seed, this);
            map.Platforms = new List<Platform>();
            var ab = new AbilityModel(p);
            double cell = p.CharacterRadius * 2;
            double heading = rng.Range(0, 4) * 90;
            var start = new Platform { Id = "platform_000", Top = new Vec3(0, 0, 0), Size = new Vec3(6, 1, 6), Kind = "start" };
            map.Platforms.Add(start);
            Node(map, "section_00", Roles.Start, start, "Safe start: the first jump and the direction of the climb are visible from here.");
            int total = s.SectionCount * s.PlatformsPerSection, made = 0;
            for (int sec = 0; sec < s.SectionCount; sec++)
            {
                var tech = Techniques(p, s, sec, s.SectionCount);
                double turn = rng.Chance(0.5) ? 1 : -1;
                var used = new SortedSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < s.PlatformsPerSection; i++)
                {
                    bool cp = i == s.PlatformsPerSection - 1, last = cp && sec == s.SectionCount - 1;
                    double prog = made / (double)Math.Max(1, total - 1);
                    // difficulty rises overall and dips right after each checkpoint
                    double local = i / (double)Math.Max(1, s.PlatformsPerSection - 1);
                    double stretch = Num.Lerp(s.StartStretch, s.EndStretch, Num.Clamp01(prog * 0.8 + local * 0.3 - 0.1));
                    var prev = map.Platforms[map.Platforms.Count - 1];
                    Platform next = null;
                    for (int t = 0; t < 40 && next == null; t++)
                    {
                        string q = cp ? tech[0] : rng.Pick(tech);
                        bool dbl = q == "double_jump" || q == "double_dash_jump", dash = q == "dash_jump" || q == "double_dash_jump";
                        double top = ab.MaxHeight(dbl) * p.ReachSafety;
                        double dy = rng.Chance(0.2) ? -rng.Range(0.3, 1.5) : rng.Range(0.1, 0.75) * top * (0.5 + stretch * 0.5);
                        double safe = ab.SafeGap(dy, dbl, dash);
                        if (safe < 0) continue;
                        double gap = safe * stretch * rng.Range(0.92, 1.0);
                        if (dbl || dash)
                        {
                            // make the ability matter: beyond what a plain jump covers, otherwise the section teaches nothing
                            double plain = ab.SafeGap(dy, false, false);
                            if (plain >= 0) gap = Math.Max(gap, Math.Min(plain * 1.05, safe * 0.98));
                        }
                        double w = cp ? 5 : Num.Clamp(Num.Lerp(4.0, 1.8, prog) + rng.Range(-0.3, 0.3), cell * 1.8, 5);
                        double d = cp ? 5 : Num.Clamp(Num.Lerp(4.0, 1.8, prog) + rng.Range(-0.3, 0.3), cell * 1.8, 5);
                        double ang = heading + turn * rng.Range(5, 40) + (t > 20 ? rng.Range(-90, 90) : 0);
                        double rad = ang * Math.PI / 180, ux = Num.R(Math.Cos(rad)), uz = Num.R(Math.Sin(rad));
                        var cand = new Platform { Id = "platform_" + map.Platforms.Count.ToString("000"), Size = new Vec3(w, cp ? 1 : 0.6, d).Rounded(), Kind = last ? "goal" : cp ? "checkpoint" : "static", Section = sec, Technique = q };
                        double dist = 0;
                        for (int it = 0; it < 400; it++)
                        {
                            dist += 0.05;
                            cand.Top = new Vec3(prev.Top.X + ux * dist, prev.Top.Y + dy, prev.Top.Z + uz * dist);
                            if (PlatformNav.Gap(prev, cand) >= gap) break;
                        }
                        cand.Top = cand.Top.Rounded();
                        if (!Clear(map.Platforms, cand, p, ab)) continue;
                        // the formula ignores acceleration and overshoot; the controller simulation has the last word
                        if (JumpSimulator.SuccessRate(p, prev, cand, q) < 0.75) continue;
                        next = cand; heading = ang; used.Add(q);
                    }
                    if (next == null) return null;
                    map.Platforms.Add(next); made++;
                    if (cp)
                    {
                        string nid = "section_" + (sec + 1).ToString("00");
                        Node(map, nid, last ? Roles.Goal : Roles.Section, next, "Section " + (sec + 1) + ": " + string.Join(" + ", used));
                        string from = "section_" + sec.ToString("00");
                        var path = map.Platforms.Skip(sec * s.PlatformsPerSection).Select(k => k.Top).ToList(); double len = 0;
                        for (int k = 1; k < path.Count; k++) len += Vec3.Distance(path[k - 1], path[k]);
                        map.Graph.Edges.Add(new GraphEdge { Id = "edge_" + sec.ToString("00"), From = from, To = nid, Kind = tech[0] == "dash_jump" ? "dash" : tech[0], Critical = true, Path = path, Length = Num.R(len) });
                    }
                }
            }
            map.Graph.CriticalPath = map.Graph.Nodes.Select(n => n.Id).ToList();
            foreach (var n in map.Graph.Nodes) n.Critical = true;
            GraphUtil.FillDepth(map);
            map.Spawn = start.Top; map.Goal = map.Platforms[map.Platforms.Count - 1].Top;
            GrayboxBuilder.FromPlatforms(map); GrayboxBuilder.Bounds(map);
            for (int i = 1; i < map.Platforms.Count; i++)
                map.Stats["jump." + i.ToString("000") + ".stretch"] = Num.R(PlatformNav.Gap(map.Platforms[i - 1], map.Platforms[i]) / Math.Max(0.01, Safe(ab, map.Platforms[i], map.Platforms[i].Top.Y - map.Platforms[i - 1].Top.Y)));
            return map;
        }

        public static double Safe(AbilityModel ab, Platform to, double dy)
        {
            string t = to.Technique ?? "jump";
            return ab.SafeGap(dy, t.StartsWith("double"), t.Contains("dash"));
        }

        private static bool Clear(List<Platform> all, Platform c, PlayerProfile p, AbilityModel ab)
        {
            double head = p.CharacterHeight + ab.MaxHeight(p.DoubleJump) + 0.5;
            for (int i = 0; i < all.Count; i++)
            {
                var o = all[i]; double gap = PlatformNav.Gap(o, c), dy = c.Top.Y - o.Top.Y;
                bool prev = i == all.Count - 1;
                if (prev) { if (gap <= 0.3) return false; continue; }
                if (gap < 1.5 && Math.Abs(dy) < head) return false;             // no head bumps or overlaps
                if (i < all.Count - 2 && ab.Technique(gap, dy) != null) return false; // no shortcut past two or more jumps
            }
            return true;
        }

        private static void Node(MapData m, string id, string role, Platform p, string notes)
        {
            m.Graph.Nodes.Add(new GraphNode { Id = id, Role = role, Center = p.Top, Area = Num.R(p.Size.X * p.Size.Z), Notes = notes });
        }
    }
}
