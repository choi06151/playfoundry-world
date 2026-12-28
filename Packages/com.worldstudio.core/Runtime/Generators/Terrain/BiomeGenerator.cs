using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>Classifies samples from height, slope and moisture into coherent regions.</summary>
    public static class BiomeGenerator
    {
        public const int Sea = 0, Beach = 1, Plains = 2, Forest = 3, Highland = 4, Rock = 5, Snow = 6, River = 7;
        public static readonly string[] Names = { "sea", "beach", "plains", "forest", "highland", "rock", "snow", "river" };

        /// <summary>0..1: noise plus proximity to water.</summary>
        public static double[] Moisture(TerrainField f, ulong seed)
        {
            int n = f.N;
            double size = (n - 1) * f.Spacing;
            var noise = NoiseStack.Simplex(seed, "moisture", Math.Min(size * 0.38, 190), 3, 0.42);
            double[] river = f.DistanceTo(f.River);
            var m = new double[n * n];
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int i = z * n + x;
                    double near = 1 - Num.SmoothStep(6, 60, river[i] * f.Spacing);
                    m[i] = Num.Clamp01(0.5 + 0.62 * noise.At(x * f.Spacing, z * f.Spacing) + 0.16 * near);
                }
            return m;
        }

        public static int[] Classify(TerrainField f, string preset, double[] moisture, ulong seed)
        {
            int n = f.N;
            double top = 0;
            foreach (double h in f.H) if (h > top) top = h;
            double relief = Math.Max(1, top - f.Sea);
            var border = NoiseStack.Perlin(seed, "biome_border", 42, 3);
            double[] mean = f.BoxMean(f.H, Math.Max(1, (int)Math.Round(1.5 / f.Spacing)));
            double forestAt = preset == "forest_hills" ? 0.34 : preset == "plains" ? 0.60 : 0.47;
            bool alpine = f.MaxHeight >= 35 && (preset == "mountain_river" || preset == "island");
            double snowAt = preset == "island" ? 1.1 : 0.70;
            var wet = new int[n * n];
            for (int i = 0; i < wet.Length; i++) wet[i] = f.H[i] < f.Sea ? 1 : 0;
            double[] shore = f.DistanceTo(wet);
            var b = new int[n * n];
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int i = z * n + x;
                    double h = f.H[i], w = border.At(x * f.Spacing, z * f.Spacing);
                    if (f.River[i] != 0) { b[i] = River; continue; }
                    if (h < f.Sea) { b[i] = Sea; continue; }
                    double gx = (mean[z * n + Math.Min(n - 1, x + 1)] - mean[z * n + Math.Max(0, x - 1)]) / (2 * f.Spacing);
                    double gz = (mean[Math.Min(n - 1, z + 1) * n + x] - mean[Math.Max(0, z - 1) * n + x]) / (2 * f.Spacing);
                    double grade = Math.Sqrt(gx * gx + gz * gz), e = (h - f.Sea) / relief;
                    if (h < f.Sea + 1.3 + 0.7 * w && grade < 0.45 && shore[i] * f.Spacing < 22 + 14 * w) b[i] = Beach;
                    else if (alpine && e + 0.07 * w > snowAt && grade < 1.05) b[i] = Snow;
                    else if (grade > 0.80 + 0.12 * w) b[i] = Rock;
                    else if (alpine && e + 0.10 * w > 0.50) b[i] = Highland;
                    else if (moisture[i] + 0.10 * w > forestAt) b[i] = Forest;
                    else b[i] = Plains;
                }
            // Majority filter: removes specks while water keeps its exact outline.
            for (int pass = 0; pass < 3; pass++)
            {
                var o = (int[])b.Clone();
                var votes = new int[Names.Length];
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                    {
                        int i = z * n + x;
                        if (b[i] == River || b[i] == Sea) continue;
                        Array.Clear(votes, 0, votes.Length);
                        for (int dz = -2; dz <= 2; dz++)
                            for (int dx = -2; dx <= 2; dx++)
                                if (f.In(x + dx, z + dz)) votes[b[(z + dz) * n + x + dx]]++;
                        votes[River] = votes[Sea] = 0;
                        int best = b[i];
                        for (int k = 0; k < votes.Length; k++) if (votes[k] > votes[best]) best = k;
                        o[i] = best;
                    }
                b = o;
            }
            return b;
        }
    }
}
