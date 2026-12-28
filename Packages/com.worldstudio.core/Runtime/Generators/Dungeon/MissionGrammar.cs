using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldStudio.Core
{
    public sealed class MissionNode
    {
        public int Index;
        public string Id;
        public string Role;
        public bool Critical;
        /// <summary>Number of locks that must be opened to get here.</summary>
        public int Zone;
        public int Parent = -1;
        public int Width, Height;
        public string Notes;
    }

    public sealed class MissionEdge
    {
        public int From, To;
        public string Kind = "corridor";
        public string Requires;
        public bool Critical, Loop;
    }

    public sealed class Mission
    {
        public List<MissionNode> Nodes = new List<MissionNode>();
        public List<MissionEdge> Edges = new List<MissionEdge>();
        public List<int> Critical = new List<int>();
        /// <summary>Which node holds each key, in lock order.</summary>
        public List<int> KeyNodes = new List<int>();
        public List<string> Derivation = new List<string>();
        public MissionNode Add(string role, int parent, bool critical)
        {
            var n = new MissionNode { Index = Nodes.Count, Role = role, Parent = parent, Critical = critical, Zone = parent >= 0 ? Nodes[parent].Zone : 0 };
            n.Id = "room_" + n.Index.ToString("00");
            Nodes.Add(n);
            return n;
        }
        public MissionEdge Link(int a, int b, string kind = "corridor")
        {
            var e = new MissionEdge { From = a, To = b, Kind = kind };
            Edges.Add(e);
            return e;
        }
        public MissionEdge EdgeTo(int child) { return Edges.Find(e => e.To == child && !e.Loop); }
        public int Degree(int n) { return Edges.Count(e => e.From == n || e.To == n); }
    }

    /// <summary>
    /// Graph grammar for lock-and-key missions. Axiom START -> BOSS, rewritten by: extend-critical, alternate-beats, lock+key,
    /// branch, secret, extend-branch, loop. Every rule keeps two invariants: a key lies in a zone reachable before its lock,
    /// and no loop joins two different zones, so solvability holds by construction (and is still verified later on the real map).
    /// </summary>
    public static class MissionGrammar
    {
        private const int MaxDegree = 4;

        public static Mission Generate(LevelSpec spec, Rng rng)
        {
            var l = spec.Layout;
            var m = new Mission();
            bool boss = l.BossRoomCount > 0;
            if (l.BossRoomCount > 1) throw new SpecException("layout.boss_room_count supports 0 or 1 for this generator.");
            int fixedRooms = l.SecretRoomCount;
            int crit = l.CriticalPathLength > 0 ? l.CriticalPathLength : Math.Max(4, (int)Math.Round((l.RoomCount - fixedRooms) * 0.55));
            int branchRooms = l.RoomCount - crit - l.SecretRoomCount;
            if (crit < 3) throw new SpecException("layout.critical_path_length must be at least 3 (start, one room, goal).");
            if (branchRooms < 0) throw new SpecException("layout.room_count (" + l.RoomCount + ") is smaller than critical path (" + crit + ") + secret rooms (" + l.SecretRoomCount + ").");
            int locks = Math.Min(l.LockCount, Math.Max(0, crit - 3));
            int needBranches = locks + l.ShopCount + l.TreasureRoomCount;
            if (branchRooms < needBranches)
                throw new SpecException("layout needs " + needBranches + " side rooms (keys " + locks + ", shops " + l.ShopCount + ", treasure " + l.TreasureRoomCount +
                    ") but only " + branchRooms + " remain. Raise room_count or lower critical_path_length.");

            // axiom + extend-critical
            m.Add(Roles.Start, -1, true); m.Critical.Add(0);
            for (int i = 1; i < crit; i++)
            {
                var n = m.Add(Beat(i, crit, boss, spec, rng), i - 1, true);
                m.Critical.Add(n.Index);
                m.Link(i - 1, n.Index).Critical = true;
            }
            m.Derivation.Add("extend-critical x" + (crit - 2) + ": " + string.Join(">", m.Critical.Select(i => m.Nodes[i].Role)));

            // lock rule: spread over the critical path, never before room 2 so that a key can be found first
            for (int k = 0; k < locks; k++)
            {
                double t = (k + 1.0) / (locks + 1.0);
                int at = Num.Clamp((int)Math.Round(t * (crit - 1)) + rng.Range(0, 2), 2 + k, crit - 1);
                while (at < crit && m.EdgeTo(m.Critical[at]).Requires != null) at++;
                if (at >= crit) break;
                var e = m.EdgeTo(m.Critical[at]);
                e.Kind = "locked"; e.Requires = "key_" + k.ToString("00");
                m.Derivation.Add("lock " + e.Requires + " before " + m.Nodes[m.Critical[at]].Id);
            }
            // locks may have been created out of order; zones and key names follow the path
            int zone = 0;
            foreach (int c in m.Critical)
            {
                var e = m.EdgeTo(c);
                if (e != null && e.Requires != null) { e.Requires = "key_" + zone.ToString("00"); zone++; }
                m.Nodes[c].Zone = zone;
            }
            locks = zone;

            // key branches
            for (int k = 0; k < locks; k++)
            {
                var hosts = m.Critical.Where(c => m.Nodes[c].Zone == k && Hostable(m, c, crit)).ToList();
                if (hosts.Count == 0) hosts = m.Critical.Where(c => m.Nodes[c].Zone <= k && m.Nodes[c].Role != Roles.Boss && m.Degree(c) < MaxDegree).ToList();
                var n = m.Add(Roles.Key, rng.Pick(hosts), false);
                m.Link(n.Parent, n.Index);
                m.KeyNodes.Add(n.Index);
                m.Derivation.Add("key branch key_" + k.ToString("00") + " at " + m.Nodes[n.Parent].Id);
            }

            // branch rule
            int left = branchRooms - locks;
            var tips = new List<int>();
            int branches = Math.Max(l.BranchCount - locks, 0);
            int specials = l.ShopCount + l.TreasureRoomCount;
            branches = Math.Max(branches, Math.Min(left, specials));
            branches = Math.Min(branches, left);
            for (int b = 0; b < branches; b++)
            {
                var hosts = m.Critical.Where(c => Hostable(m, c, crit)).ToList();
                if (hosts.Count == 0) hosts = m.Nodes.Where(n => n.Role != Roles.Boss && n.Role != Roles.Start && m.Degree(n.Index) < MaxDegree).Select(n => n.Index).ToList();
                // prefer hosts that have no branch yet
                int minDeg = hosts.Min(h => m.Degree(h));
                hosts = hosts.Where(h => m.Degree(h) == minDeg).ToList();
                var nb = m.Add(Roles.Explore, rng.Pick(hosts), false);
                m.Link(nb.Parent, nb.Index);
                tips.Add(nb.Index); left--;
            }
            // extend-branch rule
            while (left > 0)
            {
                int host;
                if (tips.Count > 0) { int i = rng.Range(0, tips.Count); host = tips[i]; var ext = m.Add(Roles.Combat, host, false); m.Link(host, ext.Index); tips[i] = ext.Index; }
                else
                {
                    var hosts = m.Nodes.Where(n => n.Role != Roles.Boss && m.Degree(n.Index) < MaxDegree).Select(n => n.Index).ToList();
                    host = rng.Pick(hosts); var ext = m.Add(Roles.Combat, host, false); m.Link(host, ext.Index); tips.Add(ext.Index);
                }
                left--;
            }
            // reward goes to the end of the branches: the deeper the detour, the better the prize
            var order = tips.OrderByDescending(t => DepthBelowCritical(m, t)).ThenBy(t => t).ToList();
            var free = new List<int>(order);
            for (int i = 0; i < l.TreasureRoomCount && free.Count > 0; i++) { m.Nodes[free[0]].Role = Roles.Treasure; free.RemoveAt(0); }
            for (int i = 0; i < l.ShopCount; i++)
            {
                // a shop belongs in the second half where the player has currency
                int pick = free.OrderBy(t => Math.Abs(CriticalRank(m, t) - 0.6)).ThenBy(t => t).DefaultIfEmpty(-1).First();
                if (pick < 0) pick = m.Nodes.Where(n => !n.Critical && (n.Role == Roles.Combat || n.Role == Roles.Explore)).Select(n => n.Index).DefaultIfEmpty(-1).First();
                if (pick < 0) throw new SpecException("No side room left for a shop.");
                m.Nodes[pick].Role = Roles.Shop; free.Remove(pick);
            }
            // remaining side rooms alternate against their parent
            foreach (var n in m.Nodes.Where(n => !n.Critical && (n.Role == Roles.Combat || n.Role == Roles.Explore)))
                n.Role = Opposite(m.Nodes[n.Parent].Role, spec);
            m.Derivation.Add("branches: " + string.Join(", ", m.Nodes.Where(n => !n.Critical).Select(n => n.Id + "=" + n.Role)));

            // secret rule
            for (int s = 0; s < l.SecretRoomCount; s++)
            {
                var hosts = m.Nodes.Where(n => n.Role != Roles.Boss && n.Role != Roles.Secret && n.Role != Roles.Start && m.Degree(n.Index) < MaxDegree).ToList();
                var unused = hosts.Where(h => !m.Edges.Any(e => e.From == h.Index && e.Kind == "secret")).ToList();
                var host = rng.Pick(unused.Count > 0 ? unused : hosts);
                var n = m.Add(Roles.Secret, host.Index, false);
                m.Link(host.Index, n.Index, "secret");
            }
            Size(m, spec, rng);
            return m;
        }

        /// <summary>Explicit rooms and links from an AI-directed spec.</summary>
        public static Mission FromDirected(LevelSpec spec, Rng rng)
        {
            var d = spec.Directed;
            var m = new Mission();
            var ids = new Dictionary<string, int>();
            foreach (var r in d.Rooms)
            {
                if (string.IsNullOrEmpty(r.Id) || ids.ContainsKey(r.Id)) throw new SpecException("directed.rooms: ids must be present and unique ('" + r.Id + "').");
                var n = m.Add(r.Role, -1, r.Critical);
                n.Id = r.Id; n.Notes = r.Notes; n.Width = r.Width; n.Height = r.Height;
                ids[r.Id] = n.Index;
            }
            int start = m.Nodes.FindIndex(n => n.Role == Roles.Start);
            int goal = m.Nodes.FindIndex(n => n.Role == Roles.Boss);
            if (goal < 0) goal = m.Nodes.FindIndex(n => n.Role == Roles.Goal);
            if (start < 0 || goal < 0) throw new SpecException("directed.rooms needs one room with role start and one with role boss or goal.");
            var pending = new List<DirectedLink>(d.Links);
            foreach (var k in pending)
                if (!ids.ContainsKey(k.From ?? "") || !ids.ContainsKey(k.To ?? "")) throw new SpecException("directed.links: unknown room in '" + k.From + "' -> '" + k.To + "'.");
            // breadth-first orientation so that each room gets a parent; extra links become loops
            var placed = new HashSet<int> { start };
            bool progress = true;
            int locks = 0;
            while (progress)
            {
                progress = false;
                for (int i = 0; i < pending.Count; i++)
                {
                    var k = pending[i];
                    int a = ids[k.From], b = ids[k.To];
                    if (!placed.Contains(a) && !placed.Contains(b)) continue;
                    bool loop = placed.Contains(a) && placed.Contains(b);
                    if (!placed.Contains(a)) { int t = a; a = b; b = t; }
                    var e = m.Link(a, b, k.Kind);
                    e.Loop = loop;
                    if (!loop) { m.Nodes[b].Parent = a; placed.Add(b); }
                    if (k.Kind == "locked")
                    {
                        if (string.IsNullOrEmpty(k.KeyRoom) || !ids.ContainsKey(k.KeyRoom)) throw new SpecException("directed.links: locked link '" + k.From + "' -> '" + k.To + "' needs key_room.");
                        e.Requires = "key_" + locks.ToString("00"); locks++;
                        m.KeyNodes.Add(ids[k.KeyRoom]);
                    }
                    pending.RemoveAt(i); i--;
                    progress = true;
                }
            }
            if (placed.Count != m.Nodes.Count)
                throw new SpecException("directed: rooms not connected to start: " + string.Join(", ", m.Nodes.Where(n => !placed.Contains(n.Index)).Select(n => n.Id)));
            var chain = new List<int>();
            for (int c = goal; c >= 0; c = m.Nodes[c].Parent) chain.Add(c);
            chain.Reverse();
            m.Critical = chain;
            foreach (int c in chain) m.Nodes[c].Critical = true;
            for (int i = 1; i < chain.Count; i++) m.EdgeTo(chain[i]).Critical = true;
            Size(m, spec, rng);
            m.Derivation.Add("directed layout: " + m.Nodes.Count + " rooms, " + m.Edges.Count + " links");
            return m;
        }

        private static bool Hostable(Mission m, int c, int crit)
        {
            var n = m.Nodes[c];
            return n.Role != Roles.Boss && n.Role != Roles.Start && n.Role != Roles.Goal && m.Degree(c) < MaxDegree;
        }

        /// <summary>Alternating tension and release along the critical path; a rest room always precedes the boss.</summary>
        private static string Beat(int i, int crit, bool boss, LevelSpec spec, Rng rng)
        {
            if (i == crit - 1) return boss ? Roles.Boss : Roles.Goal;
            if (i == crit - 2 && boss && crit >= 5) return Roles.Rest;
            if (!spec.Gameplay.CombatEnabled) return spec.Gameplay.PuzzleEnabled && i % 3 == 2 ? Roles.Puzzle : Roles.Explore;
            if (i == crit - 3 && crit >= 7) return Roles.Elite;
            if (i % 2 == 1) return Roles.Combat;
            if (spec.Gameplay.PuzzleEnabled && i == 2) return Roles.Puzzle;
            return spec.Gameplay.ExplorationEnabled ? Roles.Explore : Roles.Combat;
        }

        private static string Opposite(string parentRole, LevelSpec spec)
        {
            if (!spec.Gameplay.CombatEnabled) return Roles.Explore;
            bool parentFights = parentRole == Roles.Combat || parentRole == Roles.Elite;
            return parentFights && spec.Gameplay.ExplorationEnabled ? Roles.Explore : Roles.Combat;
        }

        private static int DepthBelowCritical(Mission m, int n) { int d = 0; while (n >= 0 && !m.Nodes[n].Critical) { n = m.Nodes[n].Parent; d++; } return d; }
        private static double CriticalRank(Mission m, int n)
        {
            while (n >= 0 && !m.Nodes[n].Critical) n = m.Nodes[n].Parent;
            return m.Critical.IndexOf(n) / (double)Math.Max(1, m.Critical.Count - 1);
        }

        private static void Size(Mission m, LevelSpec spec, Rng rng)
        {
            foreach (var n in m.Nodes)
            {
                int lo, hi;
                RoomSizing.For(n.Role, spec, out lo, out hi);
                if (n.Width <= 0) n.Width = rng.RangeInclusive(lo, hi);
                if (n.Height <= 0) n.Height = Num.Clamp((int)Math.Round(n.Width * rng.Range(0.75, 1.3)), lo, hi);
            }
        }
    }

    /// <summary>Room dimensions in cells, derived from how far this player moves rather than fixed numbers.</summary>
    public static class RoomSizing
    {
        /// <summary>Side of a comfortable fight: room for two dashes (or a second and a half of running) past a mid-room enemy.</summary>
        public static double CombatSide(PlayerProfile p) { return Num.Clamp(Math.Max(2 * p.DashDistance + 4, 1.5 * p.MovementSpeed + 4), 9, 22); }

        public static void For(string role, LevelSpec spec, out int min, out int max)
        {
            double c = CombatSide(spec.PlayerProfile ?? new PlayerProfile()) / spec.Layout.CellSize;
            double a, b;
            switch (role)
            {
                case Roles.Boss: a = c * 1.7; b = c * 2.0; break;
                case Roles.Elite: a = c * 1.2; b = c * 1.45; break;
                case Roles.Combat: a = c; b = c * 1.35; break;
                case Roles.Puzzle: a = c * 0.85; b = c * 1.1; break;
                case Roles.Explore: a = c * 0.7; b = c * 1.2; break;
                default: a = c * 0.6; b = c * 0.8; break;
            }
            min = Math.Max(5, (int)Math.Ceiling(a));
            max = Math.Max(min, (int)Math.Ceiling(b));
            if (spec.Layout.RoomMin > 0 && role != Roles.Boss) { min = Math.Max(3, spec.Layout.RoomMin); max = Math.Max(min, max); }
            if (spec.Layout.RoomMax > 0) { max = Math.Max(3, role == Roles.Boss ? (int)(spec.Layout.RoomMax * 1.5) : spec.Layout.RoomMax); min = Math.Min(min, max); }
        }
    }
}
