using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>Scores places by how far they can be seen from and how much they stand out.</summary>
    public static class LandmarkFinder
    {
        private static readonly int[][] Rays = MakeRays();

        private static int[][] MakeRays()
        {
            var l = new List<int[]>(); // perimeter of a square: 48 directions without trigonometry
            for (int t = -6; t < 6; t++) { l.Add(new[] { t, -6 }); l.Add(new[] { 6, t }); l.Add(new[] { -t, 6 }); l.Add(new[] { -6, -t }); }
            return l.ToArray();
        }

        /// <summary>
        /// Viewshed of an object of <paramref name="objectHeight"/> metres standing at a sample: the share of the land within
        /// <paramref name="radius"/> metres from which its top is visible to a character with the given eye height.
        /// </summary>
        public static double Visibility(TerrainField f, int cx, int cz, double objectHeight, double eye, double radius)
        {
            double top = f.At(cx, cz) + objectHeight, stride = 2;
            double seen = 0, total = 0;
            foreach (int[] r in Rays)
            {
                double len = Math.Sqrt(r[0] * r[0] + r[1] * r[1]), dx = r[0] / len * stride, dz = r[1] / len * stride;
                double horizon = double.NegativeInfinity, x = cx, z = cz;
                int steps = (int)(radius / (f.Spacing * stride));
                for (int k = 1; k <= steps; k++)
                {
                    x += dx; z += dz;
                    if (x < 0 || z < 0 || x > f.N - 1 || z > f.N - 1) break;
                    double h = Math.Max(f.Sea, f.At((int)(x + 0.5), (int)(z + 0.5))), d = k * stride * f.Spacing;
                    double w = k; // area grows with distance
                    total += w;
                    if ((h + eye - top) / d >= horizon) seen += w;
                    double g = (h - top) / d;
                    if (g > horizon) horizon = g;
                }
            }
            return total > 0 ? seen / total : 0;
        }
    }
}
