using System;

namespace WorldStudio.Core
{
    /// <summary>
    /// Particle based hydraulic erosion (sequential droplets, so the result does not depend on thread scheduling),
    /// followed by a light talus pass that removes single-sample spikes.
    /// </summary>
    public static class HydraulicErosion
    {
        public sealed class Settings
        {
            public int Lifetime = 40, Radius = 3;
            public double Inertia = 0.06, Capacity = 4.0, MinSlope = 0.012, Erode = 0.28, Deposit = 0.30, Evaporate = 0.02, Gravity = 4.0;
            /// <summary>Talus grade (rise over run) above which material slides.</summary>
            public double Talus = 1.35;
            public int TalusPasses = 6;
        }

        /// <summary>Returns the eroded volume in m³.</summary>
        public static double Run(TerrainField f, int droplets, Rng rng, Settings s = null)
        {
            s = s ?? new Settings();
            int n = f.N;
            double[] h = f.H;
            // Work in units of the reference relief so that parameters do not depend on map scale.
            double unit = f.Spacing * 60.0;
            for (int i = 0; i < h.Length; i++) h[i] /= unit;
            double sea = f.Sea / unit;

            int r = s.Radius, d = 2 * r + 1;
            var bdx = new int[d * d]; var bw = new double[d * d]; var bx = new int[d * d]; var bz = new int[d * d];
            int brush = 0; double total = 0;
            for (int z = -r; z <= r; z++)
                for (int x = -r; x <= r; x++)
                {
                    double w = r - Math.Sqrt(x * x + z * z);
                    if (w <= 0) continue;
                    bx[brush] = x; bz[brush] = z; bdx[brush] = z * n + x; bw[brush++] = w; total += w;
                }
            for (int i = 0; i < brush; i++) bw[i] /= total;

            double moved = 0;
            for (int it = 0; it < droplets; it++)
            {
                double px = rng.Next() * (n - 1.001), pz = rng.Next() * (n - 1.001);
                double dx = 0, dz = 0, speed = 1, water = 1, sediment = 0;
                for (int step = 0; step < s.Lifetime; step++)
                {
                    int cx = (int)px, cz = (int)pz, i = cz * n + cx;
                    double u = px - cx, v = pz - cz;
                    double h00 = h[i], h10 = h[i + 1], h01 = h[i + n], h11 = h[i + n + 1];
                    double gx = (h10 - h00) * (1 - v) + (h11 - h01) * v, gz = (h01 - h00) * (1 - u) + (h11 - h10) * u;
                    double height = h00 * (1 - u) * (1 - v) + h10 * u * (1 - v) + h01 * (1 - u) * v + h11 * u * v;
                    dx = dx * s.Inertia - gx * (1 - s.Inertia);
                    dz = dz * s.Inertia - gz * (1 - s.Inertia);
                    double len = Math.Sqrt(dx * dx + dz * dz);
                    if (len < 1e-12) break;
                    dx /= len; dz /= len;
                    px += dx; pz += dz;
                    if (px < 0 || pz < 0 || px >= n - 1.001 || pz >= n - 1.001) break;
                    int nx = (int)px, nz = (int)pz, j = nz * n + nx;
                    double u2 = px - nx, v2 = pz - nz;
                    double nh = h[j] * (1 - u2) * (1 - v2) + h[j + 1] * u2 * (1 - v2) + h[j + n] * (1 - u2) * v2 + h[j + n + 1] * u2 * v2;
                    double dh = nh - height;
                    double cap = Math.Max(-dh, s.MinSlope / 60.0) * speed * water * s.Capacity;
                    if (sediment > cap || dh > 0)
                    {
                        double dep = dh > 0 ? Math.Min(dh, sediment) : (sediment - cap) * s.Deposit;
                        sediment -= dep;
                        h[i] += dep * (1 - u) * (1 - v); h[i + 1] += dep * u * (1 - v);
                        h[i + n] += dep * (1 - u) * v; h[i + n + 1] += dep * u * v;
                    }
                    else
                    {
                        double e = Math.Min((cap - sediment) * s.Erode, -dh);
                        if (cx >= r && cz >= r && cx < n - r && cz < n - r)
                            for (int b = 0; b < brush; b++) h[i + bdx[b]] -= e * bw[b];
                        else
                            for (int b = 0; b < brush; b++)
                            {
                                int qx = cx + bx[b], qz = cz + bz[b];
                                if (qx >= 0 && qz >= 0 && qx < n && qz < n) h[qz * n + qx] -= e * bw[b];
                            }
                        sediment += e;
                        moved += e;
                    }
                    speed = Math.Sqrt(Math.Max(0.0001, speed * speed - dh * s.Gravity * 10));
                    water *= 1 - s.Evaporate;
                    if (nh < sea) break; // carried into the sea
                }
            }

            double max = f.MaxHeight;
            for (int i = 0; i < h.Length; i++) h[i] = Num.Clamp(h[i] * unit, 0, max);
            Talus(f, s);
            return moved * unit * f.Spacing * f.Spacing;
        }

        private static void Talus(TerrainField f, Settings s)
        {
            int n = f.N;
            double[] h = f.H, delta = new double[h.Length];
            for (int pass = 0; pass < s.TalusPasses; pass++)
            {
                Array.Clear(delta, 0, delta.Length);
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                    {
                        int i = z * n + x;
                        for (int k = 0; k < 4; k++)
                        {
                            int nx = x + Dirs.X4[k], nz = z + Dirs.Y4[k];
                            if (nx < 0 || nz < 0 || nx >= n || nz >= n) continue;
                            double over = h[i] - h[nz * n + nx] - s.Talus * f.Spacing;
                            if (over > 0) { delta[i] -= over * 0.2; delta[nz * n + nx] += over * 0.2; }
                        }
                    }
                for (int i = 0; i < h.Length; i++) h[i] = Num.Clamp(h[i] + delta[i], 0, f.MaxHeight);
            }
        }
    }
}
