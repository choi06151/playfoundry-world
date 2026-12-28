using System.Collections.Generic;
using UnityEngine;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    /// <summary>One leg of the test agent's route.</summary>
    public struct AgentWaypoint
    {
        public Vector3 Position;
        /// <summary>walk | jump (any air technique: the agent adds the second jump and the dash only when needed) | drop | climb</summary>
        public string Move;
        /// <summary>Jump from the previous waypoint itself instead of from the last solid ground on the way.</summary>
        public bool FromSource;
        public string Label;
        public AgentWaypoint(Vector3 p, string move, string label = null, bool fromSource = false) { Position = p; Move = move; Label = label; FromSource = fromSource; }
    }

    public static class AgentRoutes
    {
        /// <summary>Route over platform tops in course order. Each jump gets a run-up point on the platform it starts from.</summary>
        public static List<AgentWaypoint> FromPlatforms(MapData map)
        {
            var l = new List<AgentWaypoint>();
            var course = map.Platforms.FindAll(p => p.Kind != "optional");
            float r = (float)map.Player.CharacterRadius;
            for (int i = 1; i < course.Count; i++)
            {
                Platform a = course[i - 1], b = course[i];
                Vector3 edge = Clamp(b.Top.V(), a, 0), land = Clamp(edge, b, r + 0.15f); edge = Clamp(land, a, 0);
                Vector3 dir = land - edge; dir.y = 0;
                dir = dir.sqrMagnitude < 1e-4f ? (b.Top.V() - a.Top.V()).normalized : dir.normalized;
                float run = Mathf.Min(1.5f, (float)System.Math.Min(a.Size.X, a.Size.Z) * 0.6f);
                l.Add(new AgentWaypoint(Clamp(edge - dir * run, a, r * 0.5f), "walk", a.Id));
                l.Add(new AgentWaypoint(land, "jump", b.Id));
            }
            l.Add(new AgentWaypoint(map.Goal.V(), "walk", "goal"));
            return l;
        }

        private static Vector3 Clamp(Vector3 p, Platform q, float inset)
        {
            float hx = Mathf.Max(0, (float)q.Size.X / 2 - inset), hz = Mathf.Max(0, (float)q.Size.Z / 2 - inset); Vector3 c = q.Top.V();
            return new Vector3(Mathf.Clamp(p.x, c.x - hx, c.x + hx), c.y, Mathf.Clamp(p.z, c.z - hz, c.z + hz));
        }

        /// <summary>Corners of the NavMesh path, or null when the path is not complete.</summary>
        public static List<AgentWaypoint> FromNavMesh(Vector3 from, Vector3 to, out string status)
        {
            var c = NavBaker.Path(from, to);
            status = c.Status;
            if (!c.Complete) { if (c.StopsAt.HasValue) status += ", ends at " + c.StopsAt.Value; return null; }
            var l = new List<AgentWaypoint>();
            for (int i = 1; i < c.Corners.Length; i++) l.Add(new AgentWaypoint(c.Corners[i], "walk"));
            return l;
        }

        /// <summary>Shortest path over a top-down grid, corner cutting not allowed.</summary>
        public static List<AgentWaypoint> FromGrid(MapData map, Vec3 from, Vec3 to)
        {
            var g = map.Grid; Cell a = g.CellAt(from), b = g.CellAt(to);
            if (!g.In(a.X, a.Y) || !g.In(b.X, b.Y)) return null;
            int n = g.Width * g.Height; var prev = new int[n]; for (int i = 0; i < n; i++) prev[i] = -2;
            var q = new Queue<int>(); q.Enqueue(g.Idx(a.X, a.Y)); prev[g.Idx(a.X, a.Y)] = -1;
            int goal = g.Idx(b.X, b.Y);
            while (q.Count > 0 && prev[goal] == -2)
            {
                int c = q.Dequeue(), x = c % g.Width, y = c / g.Width;
                for (int d = 0; d < 8; d++)
                {
                    int nx = x + Dirs.X8[d], ny = y + Dirs.Y8[d];
                    if (!Free(g, nx, ny) || (d > 3 && (!Free(g, nx, y) || !Free(g, x, ny)))) continue;
                    int k = g.Idx(nx, ny);
                    if (prev[k] != -2) continue;
                    prev[k] = c; q.Enqueue(k);
                }
            }
            if (prev[goal] == -2) return null;
            var l = new List<AgentWaypoint>();
            for (int k = goal; prev[k] >= 0; k = prev[k]) l.Add(new AgentWaypoint(Conv.ToScene(map, g.World(k % g.Width, k / g.Width)), "walk"));
            l.Reverse();
            return l;
        }
        private static bool Free(GridData g, int x, int y) { int c = g.At(x, y); return c == CellType.Floor || c == CellType.Door; }

        /// <summary>Route from any core navigation graph (used for side-view maps). Gates are ignored; the agent handles doors itself.</summary>
        public static List<AgentWaypoint> FromNavGraph(MapData map, INavGraph g)
        {
            int s = g.Nearest(map.Spawn), t = g.Nearest(map.Goal);
            if (s < 0 || t < 0) return null;
            var cost = new double[g.Count]; var from = new int[g.Count]; var move = new string[g.Count]; var done = new bool[g.Count];
            for (int i = 0; i < cost.Length; i++) { cost[i] = double.MaxValue; from[i] = -1; }
            var open = new SortedSet<(double, int)>(); cost[s] = 0; open.Add((0, s));
            var links = new List<NavLink>();
            while (open.Count > 0)
            {
                var top = open.Min; open.Remove(top); int c = top.Item2;
                if (done[c]) continue;
                done[c] = true;
                if (c == t) break;
                g.Links(c, links);
                foreach (var l in links)
                {
                    double k = cost[c] + l.Cost;
                    if (k >= cost[l.To]) continue;
                    cost[l.To] = k; from[l.To] = c; move[l.To] = l.Move; open.Add((k, l.To));
                }
            }
            if (!done[t]) return null;
            var r = new List<AgentWaypoint>();
            for (int k = t; from[k] >= 0; k = from[k])
            {
                string m = move[k] == "walk" || move[k] == "drop" || move[k] == "climb" ? move[k] : "jump";
                r.Add(new AgentWaypoint(Conv.ToScene(map, g.Position(k)), m, move[k], true));
            }
            r.Reverse();
            return r;
        }
    }
}
