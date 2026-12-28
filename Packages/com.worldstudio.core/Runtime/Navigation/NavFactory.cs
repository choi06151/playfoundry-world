using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    public static class NavFactory
    {
        /// <summary>The navigation graph of a map for its own player, or for an agent of another radius on grid maps.</summary>
        public static INavGraph For(MapData map, double radius = -1, bool secretsClosed = false)
        {
            if (map.CubeWorld != null) return Topologies.For(map.MapType).Nav(map);
            if (map.Voxels != null) return new VoxelNav(map);
            if (map.Terrain != null) return new TerrainNav(map);
            if (map.Grid != null) return map.Grid.Plane == "xy" ? (INavGraph)new SideGridNav(map) : new GridNav(map, radius < 0 ? map.Player.CharacterRadius : radius, true, secretsClosed);
            if (map.Platforms != null) return new PlatformNav(map);
            throw new SpecException("Map has no navigable representation.");
        }
    }

    /// <summary>Finds standing room for content. Works on any map kind; on grids it also knows walls, doors and clearance.</summary>
    public sealed class SpotFinder
    {
        public readonly MapData Map; public readonly INavGraph Nav; private readonly GridNav _grid;
        private readonly Dictionary<string, List<int>> _cache = new Dictionary<string, List<int>>();
        public SpotFinder(MapData map, INavGraph nav) { Map = map; Nav = nav; _grid = nav as GridNav; }

        public List<int> Spots(GraphNode room, double radius = 14)
        {
            List<int> l;
            if (_cache.TryGetValue(room.Id, out l)) return l;
            l = new List<int>();
            if (_grid != null)
            {
                int idx = Map.Graph.Nodes.IndexOf(room);
                for (int i = 0; i < _grid.Walk.Length; i++) if (_grid.Walk[i] && Map.Grid.Room[i] == idx) l.Add(i);
            }
            else
            {
                // walkable surroundings, so that content is never placed across a cliff or on another platform's side
                int s = Nav.Nearest(room.Center);
                if (s >= 0)
                {
                    var seen = new HashSet<int> { s }; var q = new Queue<int>(); q.Enqueue(s); var links = new List<NavLink>();
                    while (q.Count > 0 && l.Count < 6000)
                    {
                        int c = q.Dequeue(); l.Add(c); Nav.Links(c, links);
                        foreach (var k in links) if (k.Move == "walk" && Vec3.Distance(Nav.Position(k.To), room.Center) <= radius && seen.Add(k.To)) q.Enqueue(k.To);
                    }
                    l.Sort();
                }
            }
            _cache[room.Id] = l;
            return l;
        }

        /// <summary>Metres from the nearest wall (large when unknown).</summary>
        public double Clearance(int node) { return _grid != null ? _grid.Clearance[node] * Map.Grid.CellSize : 99; }

        public List<Vec3> DoorsOf(GraphNode room)
        {
            var res = new List<Vec3>();
            if (Map.Grid == null || Map.Grid.Plane == "xy") return res;
            foreach (var e in Map.Graph.EdgesOf(room.Id))
            {
                double bx = 0, by = 0, bz = 0; int n = 0;
                foreach (var d in Map.Grid.Doors)
                {
                    if (d.Edge != e.Id) continue;
                    var p = Map.Grid.World(d.X, d.Y);
                    if (!room.Rect.Inflate(2).Contains(d.X, d.Y)) continue;
                    bx += p.X; by += p.Y; bz += p.Z; n++;
                }
                if (n > 0) res.Add(new Vec3(bx / n, by / n, bz / n));
            }
            return res;
        }

        /// <summary>Best-scoring spot at least minGap from existing content. Returns -1 if none.</summary>
        public int Best(GraphNode room, double agentRadius, double minGap, Rng rng, Func<Vec3, double> score, double noise = 1)
        {
            int best = -1; double bs = double.MinValue;
            foreach (int i in Spots(room))
            {
                if (Clearance(i) < agentRadius) continue;
                Vec3 p = Nav.Position(i);
                double jitter = rng.Next() * noise; // always consumed, so rejections do not shift later draws
                bool ok = true;
                foreach (var q in Map.Placements)
                    if (!(q.Kind == Kinds.Vegetation && !q.Blocks) && Vec3.Distance(q.Position, p) < minGap + (q.Blocks ? q.Radius : 0)) { ok = false; break; }
                if (!ok) continue;
                double s = score(p) + jitter;
                if (s > bs) { bs = s; best = i; }
            }
            return best;
        }
    }
}
