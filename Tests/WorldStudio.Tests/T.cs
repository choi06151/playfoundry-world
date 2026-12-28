using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WorldStudio.Cli;
using WorldStudio.Core;

namespace WorldStudio.Tests
{
    /// <summary>Shared helpers. The checks here are written independently of the studio's own validators.</summary>
    internal static class T
    {
        private static string Root()
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent) if (File.Exists(Path.Combine(d.FullName, "STUDIO_MANIFEST.json"))) return d.FullName;
            throw new DirectoryNotFoundException("studio root");
        }
        public static readonly string StudioRoot = Root();
        public static Studio Studio() { return Cli.Studio.Open(StudioRoot); }
        public static LevelSpec Spec(string template, long? seed = null) { var s = SpecLoader.FromFile(Studio(), Path.Combine(StudioRoot, "Templates", "Specs", template + ".json")); if (seed != null) s.Seed = seed.Value; return s; }
        public static MapData Gray(string template, long seed) { var s = Spec(template, seed); return StudioPipeline.GenerateGraybox(s, seed, 0); }
        public static MapData Decorated(LevelSpec s) { var m = StudioPipeline.GenerateGraybox(s, s.Seed, 0); EnvironmentStage.Apply(m, s, s.Seed); return m; }
        public static string TempDir() { var d = Path.Combine(Path.GetTempPath(), "wstest_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

        /// <summary>Plain 4-neighbour flood over open cells, passing locked doors only with the key. Does not know clearance or props.</summary>
        public static HashSet<int> Flood(MapData m, ISet<string> keys)
        {
            var g = m.Grid; var doors = g.Doors.Where(d => d.Requires != null).ToDictionary(d => d.Y * g.Width + d.X, d => d.Requires);
            var c = g.CellAt(m.Spawn); var seen = new HashSet<int> { c.Y * g.Width + c.X }; var q = new Queue<int>(seen);
            while (q.Count > 0)
            {
                int i = q.Dequeue(), x = i % g.Width, y = i / g.Width;
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= g.Width || ny >= g.Height) continue; int j = ny * g.Width + nx;
                    if (!CellType.IsOpen(g.Cells[j]) || seen.Contains(j)) continue; if (doors.TryGetValue(j, out var need) && !keys.Contains(need)) continue; seen.Add(j); q.Enqueue(j);
                }
            }
            return seen;
        }
        /// <summary>Collects keys until nothing changes.</summary>
        public static HashSet<int> FloodWithKeys(MapData m)
        {
            var keys = new HashSet<string>();
            while (true)
            {
                var f = Flood(m, keys); int before = keys.Count;
                foreach (var p in m.Placements.Where(p => p.Kind == Kinds.Key)) { var c = m.Grid.CellAt(p.Position); if (f.Contains(c.Y * m.Grid.Width + c.X)) keys.Add(p.Ref); }
                foreach (var z in m.Puzzles) if (z.Actions.All(a => { var p = m.Placements.First(k => k.Id == a.Placement); var c = m.Grid.CellAt(p.Position); return f.Contains(c.Y * m.Grid.Width + c.X); })) keys.Add(z.Id);
                if (keys.Count == before) return f;
            }
        }
        public static int CellIndex(MapData m, Vec3 p) { var c = m.Grid.CellAt(p); return c.Y * m.Grid.Width + c.X; }
    }
}
