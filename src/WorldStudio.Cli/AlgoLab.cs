using System.Globalization;
using System.Text;
using Newtonsoft.Json.Linq;
using WorldStudio.Core;

namespace WorldStudio.Cli;

using Json = WorldStudio.Core.Json;

/// <summary>Runs one algorithm of the library on its own: picture or mesh plus a small measurement. For learning, tuning and regression checks.</summary>
public static class AlgoLab
{
    public static readonly string[] Names = ["perlin", "simplex", "cellular_automata", "bsp", "poisson", "delaunay", "mst", "voronoi", "graph_grammar", "wfc", "wang", "lsystem", "marching_cubes", "erosion", "puzzle"];

    public static JObject Run(string name, long seed, string outBase, string arg)
    {
        var rng = new Rng(seed); var info = new JObject { ["algorithm"] = name, ["seed"] = seed }; Raster r = null; const int S = 512;
        Raster Heat(Func<double, double, double> f) { var k = new Raster(S, S); for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) { double v = Math.Clamp(f(x, y), 0, 1); k.Set(x, y, v, v, v); } return k; }
        double[] Hue(int i) { double h = i * 0.618034 % 1 * 6; int c = (int)h; double f = h - c, q = 1 - f; var v = c switch { 0 => new[] { 1, f, 0.0 }, 1 => [q, 1, 0], 2 => [0.0, 1, f], 3 => [0.0, q, 1], 4 => [f, 0, 1], _ => [1, 0, q] }; return v.Select(k => 0.25 + 0.55 * k).ToArray(); }
        void Mesh(MeshData m) { WriteObj(outBase + ".obj", m); info["file"] = outBase + ".obj"; info["vertices"] = m.VertexCount; info["triangles"] = m.TriangleCount; }
        double[] white = [0.9, 0.9, 0.95], blue = [0.35, 0.6, 0.95], floor = [0.45, 0.5, 0.58], gold = [0.95, 0.75, 0.3];
        var pts = new List<Vec3>(); if (name is "delaunay" or "mst") for (int i = 0; i < 40; i++) pts.Add(new Vec3(rng.Range(20.0, S - 20), 0, rng.Range(20.0, S - 20)));
        switch (name)
        {
            case "perlin": { var n = NoiseStack.Perlin((ulong)seed, "lab", 128); r = Heat((x, y) => n.At01(x, y)); break; }
            case "simplex": { var n = NoiseStack.Simplex((ulong)seed, "lab", 128); r = Heat((x, y) => n.At01(x, y)); break; }
            case "cellular_automata": { var o = CellularAutomata.Run(96, 96, 0.455, 6, rng); r = Grid(96, 96, i => o[i] ? null : floor); var sizes = new List<int>(); CellularAutomata.Label(o.Select(k => !k).ToArray(), 96, 96, sizes); info["regions"] = sizes.Count; info["open_share"] = Math.Round(o.Count(k => !k) / (double)o.Length, 3); break; }
            case "bsp": { var l = BspTree.Split(new RectI(0, 0, 96, 96), 14, 12, rng); r = new Raster(S, S); double k = S / 96.0; for (int i = 0; i < l.Count; i++) r.Rect(l[i].X * k + 2, l[i].Y * k + 2, (l[i].X + l[i].W) * k - 2, (l[i].Y + l[i].H) * k - 2, Hue(i), 0.7); info["leaves"] = l.Count; break; }
            case "poisson": { var p = PoissonDisk.Sample(S, S, 16, rng); r = new Raster(S, S); foreach (var q in p) r.Disc(q.X, q.Z, 3, blue); double min = double.MaxValue; for (int i = 0; i < p.Count; i++) for (int j = i + 1; j < p.Count; j++) min = Math.Min(min, Vec3.DistanceXZ(p[i], p[j])); info["points"] = p.Count; info["closest_pair"] = Math.Round(min, 3); break; }
            case "delaunay" or "mst": { var x = pts.Select(p => p.X).ToList(); var y = pts.Select(p => p.Z).ToList(); var e = GraphAlgorithms.Delaunay(x, y); r = new Raster(S, S); foreach (var k in e) r.Line(x[k.A], y[k.A], x[k.B], y[k.B], 1.2, floor); info["edges"] = e.Count; if (name == "mst") { var t = GraphAlgorithms.MinimumSpanningTree(pts.Count, e); foreach (var k in t) r.Line(x[k.A], y[k.A], x[k.B], y[k.B], 3, gold); info["tree_edges"] = t.Count; info["tree_length"] = Math.Round(t.Sum(k => k.Length), 2); } foreach (var p in pts) r.Disc(p.X, p.Z, 4, white); break; }
            case "voronoi": { var o = VoronoiRegions.Build(128, 128, 24, rng, out var sites); r = Grid(128, 128, i => Hue(o[i])); foreach (var s in sites) r.Disc(s.X * 4, s.Z * 4, 4, white); var c = o.GroupBy(k => k).Select(g => g.Count()).ToList(); info["regions"] = c.Count; info["smallest"] = c.Min(); info["largest"] = c.Max(); break; }
            case "graph_grammar":
                {
                    var spec = new LevelSpec(); spec.PlayerProfile = new PlayerProfile(); var m = MissionGrammar.Generate(spec, rng); info["derivation"] = JArray.FromObject(m.Derivation); info["nodes"] = m.Nodes.Count; info["edges"] = m.Edges.Count;
                    var dot = new StringBuilder("graph mission {\n"); foreach (var n in m.Nodes) dot.Append($"  n{n.Index} [label=\"{n.Role}\"{(n.Critical ? ", penwidth=3" : "")}];\n"); foreach (var e in m.Edges) dot.Append($"  n{e.From} -- n{e.To} [label=\"{(e.Kind == "corridor" ? "" : e.Kind)}\"];\n"); File.WriteAllText(outBase + ".dot", dot.Append("}\n").ToString()); info["file"] = outBase + ".dot"; break;
                }
            case "wfc": { var set = TileSets.Get(arg ?? TileSets.Overworld); var m = WfcSolver.Solve(set, 24, 24, rng); r = new Raster(S, S); var names = set.Tiles.Select(t => t.Name).ToList(); for (int y = 0; y < 24; y++) for (int x = 0; x < 24; x++) r.Rect(x * 21, y * 21, x * 21 + 20, y * 21 + 20, Hue(names.IndexOf(m.At(x, y).Def.Name)), m.At(x, y).Walkable ? 0.9 : 0.4); info["attempts"] = m.Attempts; info["backtracks"] = m.Backtracks; break; }
            case "wang": { var t = WangTiler.Generate(32, 32, rng); r = new Raster(S, S); for (int i = 0; i < t.Length; i++) { double x = i % 32 * 16 + 8, y = i / 32 * 16 + 8; if ((t[i] & WangTiler.N) != 0) r.Line(x, y, x, y - 8, 3, gold); if ((t[i] & WangTiler.S) != 0) r.Line(x, y, x, y + 8, 3, gold); if ((t[i] & WangTiler.E) != 0) r.Line(x, y, x + 8, y, 3, gold); if ((t[i] & WangTiler.W) != 0) r.Line(x, y, x - 8, y, 3, gold); } info["edges_match"] = WangTiler.Matches(t, 32, 32); break; }
            case "lsystem": { var l = LSystem.Tree(arg ?? "oak").Grow(rng); Mesh(l.Mesh()); info["segments"] = l.Segments.Count; info["leaves"] = l.Leaves.Count; r = new Raster(S, S); double top = l.Segments.Max(g => g.B.Y), k = 440 / Math.Max(top, 1); foreach (var g in l.Segments) r.Line(256 + g.A.X * k, 490 - g.A.Y * k, 256 + g.B.X * k, 490 - g.B.Y * k, Math.Max(1, g.RadiusA * k * 2), [0.55, 0.4, 0.28]); foreach (var p in l.Leaves) r.Disc(256 + p.X * k, 490 - p.Y * k, 5, [0.35, 0.65, 0.35], 0.5); break; }
            case "marching_cubes":
                {
                    var v = new VoxelVolume(16, 2, 2, 2, 1, new Vec3(0, 0, 0), VoxelPalette.Names); var n = NoiseStack.Simplex((ulong)seed, "lab3d", 14); for (int y = 1; y < 31; y++) for (int z = 1; z < 31; z++) for (int x = 1; x < 31; x++) if (n.At(x, y, z) + (15 - y) / 14.0 > 0) v.Set(x, y, z, 1);
                    var all = new MeshData(); var parts = new List<MeshData>(); for (int c = 0; c < 8; c++) parts.Add(MarchingCubes.Build(v, c & 1, c >> 1 & 1, c >> 2)); int off = 0; all.Vertices = parts.SelectMany(p => p.Vertices).ToArray(); all.Normals = parts.SelectMany(p => p.Normals).ToArray(); all.Triangles = parts.SelectMany(p => { var t = p.Triangles.Select(i => i + off).ToArray(); off += p.VertexCount; return t; }).ToArray(); Mesh(all); break;
                }
            case "erosion": { var f = new TerrainField(257, 1, 60, 8); HeightmapGenerator.Fill(f, "mountain_river", (ulong)seed, rng); var before = (double[])f.H.Clone(); double moved = HydraulicErosion.Run(f, 60000, rng); r = Heat((x, y) => { int i = x < 256 ? 0 : 1; double fx = x % 256 * 1.0, fz = y / 2.0; double a = i == 0 ? f.Sample(before, fx, fz) : f.Sample(fx, fz), b = i == 0 ? f.Sample(before, fx + 1, fz + 1) : f.Sample(fx + 1, fz + 1); return 0.5 + (a - b) * 0.35; }); info["material_moved"] = Math.Round(moved, 1); info["note"] = "left: before, right: after"; break; }
            case "puzzle": { var p = PuzzleGenerator.Generate("puzzle", "room", arg ?? "lever_toggle", 0.6, rng); var a = PuzzleSolver.Analyse(p); info["puzzle"] = JObject.Parse(Json.WriteCompact(p)); info["reachable_states"] = a.ReachableStates; info["dead_states"] = a.DeadStates; break; }
            default: throw new UserException($"Unknown algorithm '{name}'. Options: {string.Join(", ", Names)}");
        }
        if (r != null) { File.WriteAllBytes(outBase + ".png", r.Png()); info["picture"] = outBase + ".png"; }
        return info;
        Raster Grid(int w, int h, Func<int, double[]> col) { var k = new Raster(S, S); double s = S / (double)w; for (int i = 0; i < w * h; i++) { var c = col(i); if (c != null) k.Rect(i % w * s, i / w * s, (i % w + 1) * s, (i / w + 1) * s, c); } return k; }
    }

    /// <summary>Wavefront OBJ, right-handed: Z and winding are flipped.</summary>
    public static void WriteObj(string path, MeshData m)
    {
        var b = new StringBuilder(); string F(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
        for (int i = 0; i < m.VertexCount; i++) b.Append($"v {F(m.Vertices[3 * i])} {F(m.Vertices[3 * i + 1])} {F(-m.Vertices[3 * i + 2])}\n"); for (int i = 0; i < m.VertexCount; i++) b.Append($"vn {F(m.Normals[3 * i])} {F(m.Normals[3 * i + 1])} {F(-m.Normals[3 * i + 2])}\n");
        for (int i = 0; i + 2 < m.Triangles.Length; i += 3) { int x = m.Triangles[i] + 1, y = m.Triangles[i + 2] + 1, z = m.Triangles[i + 1] + 1; b.Append($"f {x}//{x} {y}//{y} {z}//{z}\n"); } File.WriteAllText(path, b.ToString());
    }
}
