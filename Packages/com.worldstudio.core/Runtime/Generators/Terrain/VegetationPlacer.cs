using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>One object type that grows (or lies) in a biome. Plain data: replace or extend <see cref="Defaults"/> freely.</summary>
    public sealed class BiomeRule
    {
        /// <summary>A name of <see cref="BiomeGenerator.Names"/>, or "riverbank" (2-6 m from a river).</summary>
        public string Biome { get; set; }
        /// <summary>canopy = large objects with wide spacing, scrub = small ones that fill in between.</summary>
        public string Layer { get; set; } = "canopy";
        public string Type { get; set; }
        public string Kind { get; set; } = Kinds.Vegetation;
        /// <summary>Share of the densest possible packing in this layer, 0..1.</summary>
        public double Density { get; set; } = 0.1;
        /// <summary>0 = even spread, 1 = grows only in groves.</summary>
        public double Clustering { get; set; } = 0.5;
        public double MaxSlopeDegrees { get; set; } = 32;
        /// <summary>Collision radius and height at scale 1.</summary>
        public double Radius { get; set; } = 0.4;
        public double Height { get; set; } = 6;
        public bool Blocks { get; set; } = true;
        public double ScaleMin { get; set; } = 0.75;
        public double ScaleMax { get; set; } = 1.3;

        private static BiomeRule Tree(string biome, string type, double density, double cluster, double height, double slope = 34)
        { return new BiomeRule { Biome = biome, Type = type, Density = density, Clustering = cluster, Height = height, MaxSlopeDegrees = slope }; }
        private static BiomeRule Rock(string biome, double density)
        { return new BiomeRule { Biome = biome, Type = "boulder", Kind = Kinds.Prop, Density = density, Clustering = 0.6, Radius = 1.0, Height = 1.5, MaxSlopeDegrees = 42, ScaleMin = 0.6, ScaleMax = 1.9 }; }
        private static BiomeRule Scrub(string biome, string type, double density, double cluster, double height, string kind = Kinds.Vegetation)
        { return new BiomeRule { Biome = biome, Layer = "scrub", Type = type, Kind = kind, Density = density, Clustering = cluster, Radius = 0.35, Height = height, Blocks = false, MaxSlopeDegrees = 38 }; }

        public static List<BiomeRule> Defaults()
        {
            return new List<BiomeRule>
            {
                Tree("forest", "tree_oak", 0.40, 0.35, 8), Tree("forest", "tree_pine", 0.34, 0.45, 10, 40), Tree("forest", "tree_birch", 0.16, 0.7, 8), Rock("forest", 0.03),
                Tree("plains", "tree_oak", 0.05, 0.85, 8), Tree("plains", "tree_birch", 0.03, 0.9, 8), Rock("plains", 0.012),
                Tree("highland", "tree_pine", 0.16, 0.8, 9, 40), Rock("highland", 0.05),
                Tree("snow", "tree_pine_snow", 0.05, 0.9, 8, 36), Rock("snow", 0.035),
                Tree("rock", "tree_dead", 0.015, 0.5, 5, 42), Rock("rock", 0.07),
                Tree("beach", "tree_palm", 0.05, 0.7, 7, 20), Rock("beach", 0.015),
                Scrub("forest", "fern", 0.16, 0.6, 0.7), Scrub("forest", "bush", 0.10, 0.5, 1.2),
                new BiomeRule { Biome = "forest", Layer = "scrub", Type = "fallen_log", Kind = Kinds.Prop, Density = 0.015, Radius = 0.7, Height = 0.6, MaxSlopeDegrees = 20 },
                Scrub("plains", "grass_tuft", 0.17, 0.6, 0.6), Scrub("plains", "flower_patch", 0.07, 0.9, 0.4), Scrub("plains", "bush", 0.035, 0.7, 1.2),
                Scrub("highland", "heather", 0.13, 0.7, 0.4), Scrub("highland", "grass_tuft", 0.08, 0.5, 0.5),
                Scrub("rock", "rock_small", 0.09, 0.5, 0.5, Kinds.Prop), Scrub("beach", "rock_small", 0.03, 0.6, 0.5, Kinds.Prop), Scrub("beach", "beach_grass", 0.07, 0.8, 0.6),
                Scrub("riverbank", "reeds", 0.45, 0.6, 1.4), Scrub("riverbank", "rock_small", 0.10, 0.4, 0.5, Kinds.Prop)
            };
        }
    }

    /// <summary>Poisson-disk vegetation driven by biome rules, slope, grove noise and distance to trails, rivers and stops.</summary>
    public static class VegetationPlacer
    {
        private static readonly string[] Layers = { "canopy", "scrub" };
        private static readonly double[] Spacing = { 2.9, 2.5 };

        /// <param name="keepClear">X, Z in metres from the field's origin, Y = radius to leave empty.</param>
        /// <param name="maxObjects">Upper limit; the set is thinned evenly when it is exceeded.</param>
        public static void Place(MapData map, TerrainField f, int[] biomes, IList<Vec3> keepClear, double density, int maxObjects, int maxBlocking, ulong seed, Rng rng, List<BiomeRule> rules = null)
        {
            if (density <= 0) return;
            rules = rules ?? BiomeRule.Defaults();
            int n = f.N;
            double size = (n - 1) * f.Spacing;
            double[] trail = f.DistanceTo(f.Trail), river = f.DistanceTo(f.River);
            var grove = NoiseStack.Simplex(seed, "grove", 38, 3, 0.55);
            var solid = new List<Vec3>(); // blocking objects of earlier layers
            int counterVeg = Count(map, Kinds.Vegetation), counterProp = Count(map, Kinds.Prop);

            for (int layer = 0; layer < Layers.Length; layer++)
            {
                var byBiome = new List<BiomeRule>[BiomeGenerator.Names.Length + 1];
                for (int b = 0; b < byBiome.Length; b++)
                {
                    string name = b < BiomeGenerator.Names.Length ? BiomeGenerator.Names[b] : "riverbank";
                    byBiome[b] = rules.FindAll(r => r.Layer == Layers[layer] && r.Biome == name);
                }
                double[] weights = new double[rules.Count + 1];
                Func<double, double, double> total = (x, z) =>
                {
                    double sum = 0;
                    List<BiomeRule> l = At(f, biomes, byBiome, trail, river, keepClear, x, z);
                    if (l == null) return 0;
                    double g = grove.At01(x, z), slope = GradeAt(f, x, z);
                    foreach (BiomeRule r in l) sum += Share(r, g, slope);
                    return sum;
                };
                double minDist = Spacing[layer] / Math.Sqrt(Num.Clamp(density, 0.05, 4));
                var hash = new SolidGrid(solid, size, 4);
                double maxR = minDist * 4;
                List<Vec3> pts = PoissonDisk.SampleVariable(size, size, minDist, maxR, rng.Fork("points", layer),
                    (x, z) => { double d = total(x, z); return d <= 0 ? -1 : minDist / Math.Sqrt(Math.Min(1, d)); },
                    (x, z) => !hash.Hits(x, z, 0.9), layer == 0 ? (int)(maxObjects * 0.6) : Math.Max(0, maxObjects - map.Placements.Count));
                Rng pick = rng.Fork("pick", layer);
                foreach (Vec3 p in pts)
                {
                    List<BiomeRule> l = At(f, biomes, byBiome, trail, river, keepClear, p.X, p.Z);
                    double g = grove.At01(p.X, p.Z), slope = GradeAt(f, p.X, p.Z), sum = 0;
                    for (int i = 0; i < l.Count; i++) sum += weights[i] = Share(l[i], g, slope);
                    double roll = pick.Next() * sum, scale = pick.Next(), yaw = pick.Range(0.0, 360.0);
                    int c = 0;
                    while (c < l.Count - 1 && roll >= weights[c]) roll -= weights[c++];
                    BiomeRule rule = l[c];
                    if (rule.Blocks && solid.Count >= maxBlocking) continue;
                    scale = Num.R(Num.Lerp(rule.ScaleMin, rule.ScaleMax, scale), 2);
                    double radius = rule.Radius * scale;
                    // The object's own radius also has to stay clear of trail and water.
                    if (rule.Blocks && (trail[Near(f, p.X, p.Z)] * f.Spacing < 1.0 + radius || river[Near(f, p.X, p.Z)] * f.Spacing < 1.0 + radius)) continue;
                    bool veg = rule.Kind == Kinds.Vegetation;
                    map.Placements.Add(new Placement
                    {
                        Id = rule.Kind + "_" + (veg ? counterVeg++ : counterProp++).ToString("0000"),
                        Kind = rule.Kind, Type = rule.Type,
                        Position = new Vec3(map.Terrain.Origin.X + p.X, map.Terrain.Sample(map.Terrain.Origin.X + p.X, map.Terrain.Origin.Z + p.Z), map.Terrain.Origin.Z + p.Z).Rounded(),
                        Yaw = Num.R(yaw, 1), Scale = scale, Radius = Num.R(radius, 2), Height = Num.R(rule.Height * scale, 2), Blocks = rule.Blocks
                    });
                    if (rule.Blocks) solid.Add(new Vec3(p.X, radius, p.Z));
                }
            }
        }

        private static int Count(MapData map, string kind) { int c = 0; foreach (Placement p in map.Placements) if (p.Kind == kind) c++; return c; }
        private static int Near(TerrainField f, double x, double z) { return Math.Min(f.N - 1, (int)(z / f.Spacing + 0.5)) * f.N + Math.Min(f.N - 1, (int)(x / f.Spacing + 0.5)); }
        private static double GradeAt(TerrainField f, double x, double z) { int i = Near(f, x, z); return f.Grade(i % f.N, i / f.N); }

        private static List<BiomeRule> At(TerrainField f, int[] biomes, List<BiomeRule>[] byBiome, double[] trail, double[] river, IList<Vec3> clear, double x, double z)
        {
            int i = Near(f, x, z);
            if (trail[i] * f.Spacing < 1.3 || river[i] * f.Spacing < 1.3) return null;
            for (int k = 0; k < clear.Count; k++)
            {
                double dx = clear[k].X - x, dz = clear[k].Z - z;
                if (dx * dx + dz * dz < clear[k].Y * clear[k].Y) return null;
            }
            int b = biomes[i];
            if (b == BiomeGenerator.Sea) return null;
            if (river[i] * f.Spacing < 4.5 && byBiome[byBiome.Length - 1].Count > 0) b = byBiome.Length - 1;
            return byBiome[b].Count > 0 ? byBiome[b] : null;
        }

        private static double Share(BiomeRule r, double grove, double grade)
        {
            double max = Num.R(Math.Tan(r.MaxSlopeDegrees * Math.PI / 180), 6);
            if (grade >= max) return 0;
            double s = 1 - Num.SmoothStep(max * 0.75, max, grade);
            double g = Num.SmoothStep(0.35, 0.68, grove); // mean about one half
            return r.Density * s * Num.Lerp(1, 2.1 * g, r.Clustering);
        }

        private sealed class SolidGrid
        {
            private readonly List<Vec3>[] _cells; private readonly int _n; private readonly double _cell;
            public SolidGrid(List<Vec3> items, double size, double cell)
            {
                _cell = cell; _n = (int)(size / cell) + 1; _cells = new List<Vec3>[_n * _n];
                foreach (Vec3 v in items)
                {
                    int i = (int)(v.Z / cell) * _n + (int)(v.X / cell);
                    if (_cells[i] == null) _cells[i] = new List<Vec3>();
                    _cells[i].Add(v);
                }
            }
            public bool Hits(double x, double z, double gap)
            {
                int cx = (int)(x / _cell), cz = (int)(z / _cell);
                for (int b = Math.Max(0, cz - 1); b <= Math.Min(_n - 1, cz + 1); b++)
                    for (int a = Math.Max(0, cx - 1); a <= Math.Min(_n - 1, cx + 1); a++)
                    {
                        List<Vec3> l = _cells[b * _n + a];
                        if (l == null) continue;
                        foreach (Vec3 v in l) { double r = v.Y + gap; if ((v.X - x) * (v.X - x) + (v.Z - z) * (v.Z - z) < r * r) return true; }
                    }
                return false;
            }
        }
    }
}
