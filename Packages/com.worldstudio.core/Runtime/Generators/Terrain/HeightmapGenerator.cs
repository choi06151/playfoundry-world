using System;

namespace WorldStudio.Core
{
    /// <summary>Base landform per preset, before erosion.</summary>
    public static class HeightmapGenerator
    {
        public static readonly string[] Presets = { "mountain_river", "island", "plains", "forest_hills" };

        public static void Fill(TerrainField f, string preset, ulong seed, Rng rng)
        {
            // Random unit vector without trigonometry.
            double ax, az, l2;
            do { ax = rng.Range(-1.0, 1.0); az = rng.Range(-1.0, 1.0); l2 = ax * ax + az * az; } while (l2 > 1 || l2 < 0.05);
            double l = Math.Sqrt(l2);
            f.AxisX = ax / l; f.AxisZ = az / l;

            int n = f.N;
            double size = (n - 1) * f.Spacing, half = size / 2;
            double wave = Math.Min(size * 0.42, 220);
            var hills = NoiseStack.Perlin(seed, "hills", wave * 0.8, 5, 0.45);
            var ridge = NoiseStack.Ridged(seed, "ridge", wave * 1.15, 5, 0.42).Warped(seed, "ridge_warp", wave * 0.7, wave * 0.16);
            var bend = NoiseStack.Simplex(seed, "bend", size * 0.6, 3);
            var broad = NoiseStack.Simplex(seed, "broad", wave * 1.1, 2);
            double s = f.Sea / f.MaxHeight;
            double peakX = f.AxisX * 0.22, peakZ = f.AxisZ * 0.22;

            double hi = double.MinValue;
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    double wx = x * f.Spacing, wz = z * f.Spacing;
                    double u = (wx - half) / half, v = (wz - half) / half;
                    double p = u * f.AxisX + v * f.AxisZ + 0.22 * bend.At(wx, wz);
                    double hill = hills.At(wx, wz), rid = Num.Clamp01(ridge.At(wx, wz) * 0.5 + 0.5), br = broad.At(wx, wz);
                    double h;
                    switch (preset)
                    {
                        case "island":
                        {
                            double r = Math.Sqrt(u * u + v * v) + 0.20 * bend.At(wx, wz) + 0.05 * hill;
                            double land = 1 - Num.SmoothStep(0.50, 0.98, r);
                            double du = u - peakX, dv = v - peakZ;
                            double peak = 1 - Num.SmoothStep(0.02, 0.62, Math.Sqrt(du * du + dv * dv) + 0.12 * br);
                            h = (s * 0.15) * (1 - land) + land * (s + 0.055 + 0.09 * (hill * 0.5 + 0.5)) + land * peak * (0.24 + 0.62 * rid);
                            break;
                        }
                        case "plains":
                        {
                            // Long swells, a few distinct hills that act as landmarks, shallow tilt that gives the river a direction.
                            double knoll = Num.SmoothStep(0.30, 0.78, br);
                            h = s + 0.055 + 0.05 * (p * 0.5 + 0.5) + 0.075 * (hill * 0.5 + 0.5) + knoll * (0.11 + 0.10 * rid);
                            h -= Num.SmoothStep(0.86, 1.25, -p) * 0.16;
                            break;
                        }
                        case "forest_hills":
                        {
                            double roll = Num.SmoothStep(-0.75, 0.85, br + 0.35 * hill);
                            h = s + 0.05 + 0.12 * (p * 0.5 + 0.5) + roll * (0.30 + 0.16 * rid);
                            h -= Num.SmoothStep(0.86, 1.25, -p) * 0.22;
                            break;
                        }
                        default: // mountain_river
                        {
                            double m = Num.SmoothStep(-0.30, 0.95, p);
                            double foot = Num.SmoothStep(-0.75, 0.25, p);
                            h = s + 0.045 + foot * 0.08 * (hill * 0.5 + 0.5) + foot * 0.05 * Math.Max(0, br) + m * (0.20 + 0.66 * rid);
                            h -= Num.SmoothStep(0.62, 1.12, -p) * (0.16 + s * 0.4);
                            break;
                        }
                    }
                    f.H[z * n + x] = h;
                    if (h > hi) hi = h;
                }

            // Use the requested relief: presets have a characteristic share of max_height that their summit reaches.
            double share = preset == "plains" ? 0.42 : preset == "forest_hills" ? 0.66 : 0.97;
            double k = hi > s + 1e-6 ? (share - s) / (hi - s) : 1;
            for (int i = 0; i < f.H.Length; i++)
            {
                double h = f.H[i];
                if (h > s) h = s + (h - s) * k; // keeps the coastline where it is
                f.H[i] = Num.Clamp01(h) * f.MaxHeight;
            }
        }
    }
}
