using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>
    /// Working state while a terrain is built. Heights in metres above origin.y; coordinates in samples.
    /// Only + - * / and sqrt touch the heights: Math.Sin/Pow/Exp come from the C runtime and may differ in the last bit
    /// between .NET and Mono, which erosion would amplify.
    /// </summary>
    public sealed class TerrainField
    {
        public readonly int N;
        public readonly double Spacing, MaxHeight, Sea;
        public double[] H;
        public readonly int[] River;
        /// <summary>Water surface at river samples, else NaN.</summary>
        public readonly double[] RiverSurface;
        /// <summary>Banks must not be cut below this (keeps rivers inside their bed).</summary>
        public readonly double[] MinHeight;
        public readonly int[] Trail;
        /// <summary>Unit vector pointing from the lowland to the high side of the map.</summary>
        public double AxisX, AxisZ;

        public TerrainField(int n, double spacing, double maxHeight, double sea)
        {
            N = n; Spacing = spacing; MaxHeight = maxHeight; Sea = sea;
            H = new double[n * n];
            River = new int[n * n];
            Trail = new int[n * n];
            RiverSurface = new double[n * n];
            MinHeight = new double[n * n];
            for (int i = 0; i < n * n; i++) { RiverSurface[i] = double.NaN; MinHeight[i] = double.NegativeInfinity; }
        }

        public bool In(int x, int z) { return x >= 0 && z >= 0 && x < N && z < N; }
        public double At(int x, int z) { return H[Num.Clamp(z, 0, N - 1) * N + Num.Clamp(x, 0, N - 1)]; }

        public double Sample(double fx, double fz) { return Sample(H, fx, fz); }
        public double Sample(double[] a, double fx, double fz)
        {
            fx = Num.Clamp(fx, 0, N - 1.0001); fz = Num.Clamp(fz, 0, N - 1.0001);
            int x = (int)fx, z = (int)fz;
            double tx = fx - x, tz = fz - z;
            int i = z * N + x;
            return Num.Lerp(Num.Lerp(a[i], a[i + 1], tx), Num.Lerp(a[i + N], a[i + N + 1], tx), tz);
        }

        /// <summary>Gradient magnitude (rise over run).</summary>
        public double Grade(int x, int z)
        {
            double dx = (At(x + 1, z) - At(x - 1, z)) / (2 * Spacing), dz = (At(x, z + 1) - At(x, z - 1)) / (2 * Spacing);
            return Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>Chamfer distance (samples) to cells where mask != 0.</summary>
        public double[] DistanceTo(int[] mask)
        {
            const double D = 1.4142135623730951;
            int n = N;
            var d = new double[n * n];
            for (int i = 0; i < d.Length; i++) d[i] = mask[i] != 0 ? 0 : 1e9;
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int i = z * n + x; double v = d[i];
                    if (x > 0) v = Math.Min(v, d[i - 1] + 1);
                    if (z > 0)
                    {
                        v = Math.Min(v, d[i - n] + 1);
                        if (x > 0) v = Math.Min(v, d[i - n - 1] + D);
                        if (x < n - 1) v = Math.Min(v, d[i - n + 1] + D);
                    }
                    d[i] = v;
                }
            for (int z = n - 1; z >= 0; z--)
                for (int x = n - 1; x >= 0; x--)
                {
                    int i = z * n + x; double v = d[i];
                    if (x < n - 1) v = Math.Min(v, d[i + 1] + 1);
                    if (z < n - 1)
                    {
                        v = Math.Min(v, d[i + n] + 1);
                        if (x > 0) v = Math.Min(v, d[i + n - 1] + D);
                        if (x < n - 1) v = Math.Min(v, d[i + n + 1] + D);
                    }
                    d[i] = v;
                }
            return d;
        }

        /// <summary>Mean over a (2r+1)² window, clamped at the border.</summary>
        public double[] BoxMean(double[] a, int r)
        {
            int n = N;
            var sum = new double[(n + 1) * (n + 1)];
            for (int z = 0; z < n; z++)
            {
                double row = 0;
                for (int x = 0; x < n; x++) { row += a[z * n + x]; sum[(z + 1) * (n + 1) + x + 1] = sum[z * (n + 1) + x + 1] + row; }
            }
            var o = new double[n * n];
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int x0 = Math.Max(0, x - r), x1 = Math.Min(n, x + r + 1), z0 = Math.Max(0, z - r), z1 = Math.Min(n, z + r + 1);
                    o[z * n + x] = (sum[z1 * (n + 1) + x1] - sum[z0 * (n + 1) + x1] - sum[z1 * (n + 1) + x0] + sum[z0 * (n + 1) + x0]) / ((x1 - x0) * (z1 - z0));
                }
            return o;
        }
    }
}
