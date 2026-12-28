using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>
    /// Blue-noise point sets by dart throwing on an acceleration grid. Compared with Bridson's front propagation this
    /// also fills areas separated by zero-density barriers and has no direction bias.
    /// Points are returned as Vec3 with X = x, Z = y (map plane) and Y = the exclusion radius the point was accepted with.
    /// </summary>
    public static class PoissonDisk
    {
        private const int Passes = 14;

        /// <summary>
        /// Points in [0,w)x[0,h) no closer than <paramref name="minDist"/>. The optional density (0..1) thins the set:
        /// spacing grows as 1/sqrt(density) and nothing is placed where it is 0.
        /// </summary>
        public static List<Vec3> Sample(double w, double h, double minDist, Rng rng, Func<double, double, double> densityOrNull = null, int maxPoints = int.MaxValue)
        {
            if (densityOrNull == null) return SampleVariable(w, h, minDist, minDist, rng, null, null, maxPoints);
            double maxR = minDist * 4;
            return SampleVariable(w, h, minDist, maxR, rng,
                (x, y) =>
                {
                    double d = densityOrNull(x, y);
                    return d <= 0 ? -1 : minDist / Math.Sqrt(Math.Min(1, d));
                }, null, maxPoints);
        }

        /// <summary>
        /// Variable radius version. <paramref name="radius"/> returns the wanted spacing at a position (clamped to
        /// minRadius..maxRadius, negative = no point here); two points are at least max(rA, rB) apart.
        /// Where the wanted spacing exceeds maxRadius the acceptance probability drops accordingly.
        /// <paramref name="accept"/> is an optional extra test (e.g. against other objects).
        /// </summary>
        public static List<Vec3> SampleVariable(double w, double h, double minRadius, double maxRadius, Rng rng,
            Func<double, double, double> radius, Func<double, double, bool> accept = null, int maxPoints = int.MaxValue)
        {
            var points = new List<Vec3>();
            if (w <= 0 || h <= 0 || minRadius <= 0 || maxPoints <= 0) return points;
            if (maxRadius < minRadius) maxRadius = minRadius;
            double cell = minRadius / 1.4142135623730951; // at most one point per cell
            int nx = Math.Max(1, (int)Math.Ceiling(w / cell)), ny = Math.Max(1, (int)Math.Ceiling(h / cell));
            var grid = new int[nx * ny]; // point index + 1
            var order = new int[nx * ny];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            rng.Shuffle(order);
            for (int pass = 0; pass < Passes; pass++)
            {
                foreach (int c in order)
                {
                    if (grid[c] != 0) continue;
                    int cx = c % nx, cy = c / nx;
                    double x = (cx + rng.Next()) * cell, y = (cy + rng.Next()) * cell, coin = rng.Next();
                    if (x >= w || y >= h) continue;
                    double r = radius == null ? minRadius : radius(x, y);
                    if (r < 0) continue;
                    if (r > maxRadius)
                    {
                        double keep = maxRadius / r;
                        if (coin * Passes > keep * keep) continue;
                        r = maxRadius;
                    }
                    if (r < minRadius) r = minRadius;
                    if (accept != null && !accept(x, y)) continue;
                    // A neighbour may demand up to maxRadius, so look that far.
                    int reach = (int)Math.Ceiling(maxRadius / cell);
                    if (!Free(points, grid, nx, ny, cx, cy, reach, x, y, r)) continue;
                    points.Add(new Vec3(x, r, y));
                    grid[c] = points.Count;
                }
            }
            if (points.Count > maxPoints)
            {
                // Thin evenly instead of cutting off one region.
                rng.Shuffle(points);
                points.RemoveRange(maxPoints, points.Count - maxPoints);
            }
            return points;
        }

        private static bool Free(List<Vec3> pts, int[] grid, int nx, int ny, int cx, int cy, int reach, double x, double y, double r)
        {
            int x0 = Math.Max(0, cx - reach), x1 = Math.Min(nx - 1, cx + reach), y0 = Math.Max(0, cy - reach), y1 = Math.Min(ny - 1, cy + reach);
            for (int gy = y0; gy <= y1; gy++)
                for (int gx = x0; gx <= x1; gx++)
                {
                    int g = grid[gy * nx + gx];
                    if (g == 0) continue;
                    Vec3 p = pts[g - 1];
                    double need = Math.Max(r, p.Y), dx = p.X - x, dy = p.Z - y;
                    if (dx * dx + dy * dy < need * need) return false;
                }
            return true;
        }
    }
}
