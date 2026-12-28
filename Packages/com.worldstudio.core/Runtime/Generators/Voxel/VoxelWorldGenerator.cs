using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>A walkable tunnel with an open ramp at the surface and a chamber at its end. Positions in voxels (feet level).</summary>
    public sealed class VoxelCave
    {
        public string Id;
        public Vec3 Entrance, Chamber;
        /// <summary>X, floor Y, Z per step.</summary>
        internal readonly List<Vec3> Path = new List<Vec3>();
        /// <summary>Steps that are cut open to the sky.</summary>
        internal int OpenSteps;
    }

    /// <summary>
    /// Every voxel is a pure function of (spec, seed, position): the constructor derives a small world plan (biome sites, cave
    /// routes, clearings) from the seed, after which any chunk can be generated alone, in any order, and equals the same chunk
    /// of the whole world. Trees are looked up from a hashed cell grid by every chunk they touch, so they have no seams.
    /// </summary>
    public sealed class VoxelWorldGenerator
    {
        private sealed class Site { public double X, Z; public int Biome; }
        private struct Tree { public int X, Y, Z, Height, Radius; public byte Kind; public uint Salt; } // Kind = leaves block, or Cactus

        /// <summary>Everything that only depends on x,z for a rectangle of columns.</summary>
        private sealed class Columns
        {
            public int X0, Z0, W, D;
            public double[] Surf, Over;
            public int[] Biome;
            public int I(int x, int z) { return (z - Z0) * W + x - X0; }
        }

        private const int TreeCell = 4, TreeReach = 4;
        private const double ChamberRadius = 6.5;
        /// <summary>Cave cross-section in voxels; grows when voxels are small so that a person still fits.</summary>
        private readonly double _tunnelR, _tunnelH, _chamberH;
        private readonly int _s, _nx, _ny, _nz, _sx, _sy, _sz, _sea;
        private readonly double _voxelSize, _caveDensity, _k;
        private readonly string _mesher;
        private readonly ulong _seed;
        private readonly List<VoxelBiome> _biomes = new List<VoxelBiome>();
        private readonly List<Site> _sites = new List<Site>();
        private readonly List<VoxelCave> _caves = new List<VoxelCave>();
        private readonly List<Vec3> _clearings = new List<Vec3>();
        private readonly NoiseStack _hills, _ridges, _lakes, _over, _caveA, _caveB, _mouth, _warpX, _warpZ, _grove, _ore, _oreKind;

        public IReadOnlyList<VoxelCave> Caves { get { return _caves; } }
        /// <summary>Tree-free gentle spots near biome centres: X, feet Y, Z in voxels.</summary>
        public IReadOnlyList<Vec3> Clearings { get { return _clearings; } }
        /// <summary>Solid ground removed by caves, in voxels; known after <see cref="Generate"/>.</summary>
        public int CaveVolume { get; private set; }
        public int TreeCount { get; private set; }

        public VoxelWorldGenerator(VoxelSpec spec, long seed)
        {
            Check(spec);
            _s = spec.ChunkSize; _nx = spec.ChunksX; _ny = spec.ChunksY; _nz = spec.ChunksZ;
            _sx = _s * _nx; _sy = _s * _ny; _sz = _s * _nz; _sea = spec.SeaLevel;
            _voxelSize = spec.VoxelSize; _tunnelR = Num.Clamp(1.5 / _voxelSize, 2.4, 4); _tunnelH = Num.Clamp(3.0 / _voxelSize + 0.4, 4.4, 9); _chamberH = _tunnelH + 2.6;
            _caveDensity = Num.Clamp01(spec.CaveDensity); _mesher = spec.Mesher;
            _seed = unchecked((ulong)seed);
            _k = Num.Clamp((_sy - _sea - 14) / 32.0, 0.3, 1.8);
            var names = spec.Biomes == null || spec.Biomes.Count == 0 ? new List<string> { "forest", "plains", "snow" } : spec.Biomes;
            foreach (string b in names) if (!_biomes.Exists(o => o.Name == b)) _biomes.Add(VoxelBiome.For(b));

            _hills = NoiseStack.Perlin(_seed, "v_hills", 44, 4, 0.45);
            _ridges = NoiseStack.Ridged(_seed, "v_ridges", 70, 3, 0.4);
            _lakes = NoiseStack.Simplex(_seed, "v_lakes", 52, 2);
            _over = NoiseStack.Simplex(_seed, "v_overhang", 20, 2);
            _caveA = NoiseStack.Simplex(_seed, "v_cave_a", 36, 1);
            _caveB = NoiseStack.Simplex(_seed, "v_cave_b", 36, 1);
            _mouth = NoiseStack.Simplex(_seed, "v_cave_mouth", 40, 1);
            _warpX = NoiseStack.Simplex(_seed, "v_warp_x", 38, 3);
            _warpZ = NoiseStack.Simplex(_seed, "v_warp_z", 38, 3);
            _grove = NoiseStack.Simplex(_seed, "v_grove", 30, 2);
            _ore = NoiseStack.Simplex(_seed, "v_ore", 7, 1);
            _oreKind = NoiseStack.Simplex(_seed, "v_ore_kind", 26, 1);

            var rng = new Rng(seed);
            PlanSites(rng.Fork("biomes"));
            PlanClearings();
            PlanCaves(rng.Fork("caves"));
        }

        private static void Check(VoxelSpec s)
        {
            if (s.ChunkSize < 8 || s.ChunkSize > 64) throw new SpecException("voxel.chunk_size must be 8..64");
            if (s.ChunksX < 1 || s.ChunksY < 1 || s.ChunksZ < 1) throw new SpecException("voxel chunk counts must be positive");
            if ((long)s.ChunkSize * s.ChunksX * s.ChunkSize * s.ChunksY * s.ChunkSize * s.ChunksZ > 64L * 1024 * 1024) throw new SpecException("voxel world is larger than 64M voxels");
            if (s.ChunkSize * s.ChunksX < 48 || s.ChunkSize * s.ChunksZ < 48) throw new SpecException("voxel world must be at least 48 voxels wide");
            if (s.SeaLevel < 8 || s.SeaLevel > s.ChunkSize * s.ChunksY - 24) throw new SpecException("voxel.sea_level must be at least 8 and leave 24 voxels above it");
            if (!(s.VoxelSize > 0)) throw new SpecException("voxel.voxel_size must be positive");
            if (s.Mesher != "greedy" && s.Mesher != "naive" && s.Mesher != "marching_cubes") throw new SpecException("voxel.mesher must be greedy, naive or marching_cubes");
        }

        // ---------------------------------------------------------------- plan

        private void PlanSites(Rng rng)
        {
            int count = Math.Max(_biomes.Count, (int)Math.Round((double)_sx * _sz / (40 * 40)));
            if (count < 2 * _biomes.Count && _sx * _sz >= 90 * 90) count = Math.Min(2 * _biomes.Count, 8 * _sx * _sz / (90 * 90));
            count = Math.Max(count, _biomes.Count);
            for (int i = 0; i < count; i++)
            {
                double bx = 0, bz = 0, best = -1; // best-candidate sampling spreads the sites
                for (int c = 0; c < 16; c++)
                {
                    double x = rng.Range(_sx * 0.10, _sx * 0.90), z = rng.Range(_sz * 0.10, _sz * 0.90), near = 1e9;
                    foreach (Site o in _sites) near = Math.Min(near, (o.X - x) * (o.X - x) + (o.Z - z) * (o.Z - z));
                    if (near > best) { best = near; bx = x; bz = z; }
                }
                _sites.Add(new Site { X = bx, Z = bz });
            }
            var bag = new List<int>();
            for (int i = 0; i < count; i++)
            {
                if (bag.Count == 0) { for (int b = 0; b < _biomes.Count; b++) bag.Add(b); rng.Shuffle(bag); }
                _sites[i].Biome = bag[bag.Count - 1];
                bag.RemoveAt(bag.Count - 1);
            }
        }

        private void PlanClearings()
        {
            foreach (Site s in _sites)
            {
                double best = double.PositiveInfinity; int bx = -1, bz = -1, by = 0;
                int cx = (int)s.X, cz = (int)s.Z;
                Columns c = MakeColumns(cx - 14, cz - 14, 29, 29, 0);
                for (int z = cz - 11; z <= cz + 11; z++)
                    for (int x = cx - 11; x <= cx + 11; x++)
                    {
                        if (x < 6 || z < 6 || x >= _sx - 6 || z >= _sz - 6) continue;
                        double lo = 1e9, hi = -1e9;
                        for (int dz = -3; dz <= 3; dz += 3) for (int dx = -3; dx <= 3; dx += 3) { double h = c.Surf[c.I(x + dx, z + dz)]; lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
                        if (lo < _sea + 1.5 || c.Biome[c.I(x, z)] != s.Biome) continue;
                        double score = hi - lo + 0.05 * (Math.Abs(x - s.X) + Math.Abs(z - s.Z));
                        if (score < best) { best = score; bx = x; bz = z; by = Top(c, x, z) + 1; }
                    }
                if (bx >= 0) _clearings.Add(new Vec3(bx, by, bz));
            }
        }

        private void PlanCaves(Rng rng)
        {
            int want = _caveDensity <= 0 ? 0 : 1 + (int)Math.Round(_caveDensity * 2 * Math.Max(0.5, _sx * _sz / 9216.0));
            Columns all = MakeColumns(0, 0, _sx, _sz, 0);
            for (int n = 0; n < want; n++)
            {
                VoxelCave best = null; double top = double.NegativeInfinity;
                for (int t = 0, valid = 0; t < 1500 && valid < 12; t++)
                {
                    double score;
                    VoxelCave c = TryCave(all, rng, out score);
                    if (c != null) valid++;
                    if (c != null && score > top) { top = score; best = c; }
                }
                if (best == null) break;
                best.Id = "cave_" + (_caves.Count + 1);
                _caves.Add(best);
            }
        }

        private VoxelCave TryCave(Columns all, Rng rng, out double score)
        {
            score = 0;
            double x = rng.Range(9.0, _sx - 9.0), z = rng.Range(9.0, _sz - 9.0), dx, dz, l;
            do { dx = rng.Range(-1.0, 1.0); dz = rng.Range(-1.0, 1.0); l = dx * dx + dz * dz; } while (l > 1 || l < 0.01);
            l = Math.Sqrt(l); dx /= l; dz /= l;
            if (dx * (_sx * 0.5 - x) + dz * (_sz * 0.5 - z) < 0) { dx = -dx; dz = -dz; } // lead inwards
            int ex = (int)x, ez = (int)z;
            double lo = 1e9, hi = -1e9;
            for (int b = -7; b <= 7; b++) for (int a = -7; a <= 7; a++)
            {
                double h = all.Surf[all.I(Num.Clamp(ex + a, 0, _sx - 1), Num.Clamp(ez + b, 0, _sz - 1))];
                lo = Math.Min(lo, h);
                if (Math.Abs(a) <= 2 && Math.Abs(b) <= 2) hi = Math.Max(hi, h);
            }
            if (lo < _sea + 2.5) return null; // no lake next to the ramp
            var c = new VoxelCave();
            double y = Top(all, ex, ez) + 1;
            foreach (Vec3 o in _clearings) if ((o.X - x) * (o.X - x) + (o.Z - z) * (o.Z - z) < 8 * 8) return null;
            c.Entrance = new Vec3(ex, y, ez);
            x = ex + 0.5; z = ez + 0.5;
            double turn = 0, bottom = rng.Range(5.0, Math.Max(6.0, _sea - 6.0));
            int steps = rng.Range(28, 54), flat = 0;
            bool roofed = false;
            c.Path.Add(new Vec3(x, y, z));
            for (int i = 0; i < steps; i++)
            {
                turn = Num.Clamp(turn + rng.Range(-0.05, 0.05), -0.13, 0.13);
                // Look eight steps ahead and bend away from lakes and the world border.
                foreach (double bend in new[] { turn, turn > 0 ? 0.15 : -0.15, turn > 0 ? -0.15 : 0.15 })
                {
                    double tx = dx - dz * bend * 4, tz = dz + dx * bend * 4, tl = Math.Sqrt(tx * tx + tz * tz) / 8;
                    double fx = x + tx / tl, fz = z + tz / tl;
                    if (fx < 11 || fz < 11 || fx > _sx - 11 || fz > _sz - 11 || NearWater(all, (int)fx, (int)fz, 6, y - 3 + _tunnelH)) continue;
                    turn = bend;
                    break;
                }
                // Small rotation without trigonometry, then renormalise.
                double rx = dx - dz * turn, rz = dz + dx * turn, len = Math.Sqrt(rx * rx + rz * rz);
                dx = rx / len; dz = rz / len;
                x += dx; z += dz;
                if (x < 9 || z < 9 || x > _sx - 9 || z > _sz - 9) return null;
                double ground = 1e9;
                for (int b = -3; b <= 3; b += 3) for (int a = -3; a <= 3; a += 3) ground = Math.Min(ground, all.Surf[all.I((int)x + a, (int)z + b)] - all.Over[all.I((int)x + a, (int)z + b)]);
                if (y - 0.42 > bottom && i < steps - 9) y -= 0.42; else flat++; // the chamber and its approach are level
                if (NearWater(all, (int)x, (int)z, i >= steps - 7 ? (int)ChamberRadius + 3 : (int)_tunnelR + 3, y + (i >= steps - 7 ? _chamberH : _tunnelH))) return null;
                double roof = ground - (y + _tunnelH);
                if (!roofed)
                {
                    c.OpenSteps = i + 1;
                    if (roof >= 1.5) roofed = true;
                    else if (i > 24) return null; // would become a trench
                }
                else if (roof < 1) return null;
                c.Path.Add(new Vec3(x, y, z));
            }
            if (!roofed) return null;
            double cover = 1e9;
            for (int b = -7; b <= 7; b += 7) for (int a = -7; a <= 7; a += 7) cover = Math.Min(cover, all.Surf[all.I(Num.Clamp((int)x + a, 0, _sx - 1), Num.Clamp((int)z + b, 0, _sz - 1))]);
            if (cover < y + _chamberH + 2) return null;
            foreach (VoxelCave o in _caves)
                foreach (Vec3 p in o.Path)
                    foreach (Vec3 q in c.Path) if (Vec3.DistanceXZ(p, q) < 10) return null;
            c.Chamber = new Vec3((int)x, Math.Floor(y), (int)z);
            // Entrances in slopes look like cave mouths, entrances on flat ground like pits.
            score = (hi - lo) * 0.3 - c.OpenSteps * 0.5 + (c.Entrance.Y - y) * 0.15 - flat * 0.03;
            return c;
        }

        /// <summary>True when <see cref="Carved"/> would refuse to cut here because a lake is above or beside.</summary>
        private bool NearWater(Columns all, int x, int z, int r, double top)
        {
            for (int b = -r; b <= r; b++)
                for (int a = -r; a <= r; a++)
                {
                    int i = all.I(Num.Clamp(x + a, 0, _sx - 1), Num.Clamp(z + b, 0, _sz - 1));
                    double low = all.Surf[i] - all.Over[i];
                    if (low <= _sea + 1 && low - 3 < top) return true;
                }
            return false;
        }

        // ---------------------------------------------------------------- column functions

        private Columns MakeColumns(int x0, int z0, int w, int d, int border)
        {
            var c = new Columns { X0 = x0 - border, Z0 = z0 - border, W = w + 2 * border, D = d + 2 * border };
            c.Surf = new double[c.W * c.D]; c.Over = new double[c.W * c.D]; c.Biome = new int[c.W * c.D];
            var dist = new double[_sites.Count];
            for (int z = c.Z0; z < c.Z0 + c.D; z++)
                for (int x = c.X0; x < c.X0 + c.W; x++)
                {
                    double wx = x + 9 * _warpX.At(x, z), wz = z + 9 * _warpZ.At(x, z), near = double.PositiveInfinity;
                    int home = 0;
                    for (int i = 0; i < dist.Length; i++)
                    {
                        double ax = _sites[i].X - wx, az = _sites[i].Z - wz;
                        dist[i] = Math.Sqrt(ax * ax + az * az);
                        if (dist[i] < near) { near = dist[i]; home = i; }
                    }
                    double bas = 0, hills = 0, ridges = 0, over = 0, lakes = 0, total = 0;
                    for (int i = 0; i < dist.Length; i++)
                    {
                        double k = 1 - (dist[i] - near) / 16;
                        if (k <= 0) continue;
                        k *= k;
                        VoxelBiome b = _biomes[_sites[i].Biome];
                        total += k; bas += k * b.Base; hills += k * b.Hills; ridges += k * b.Ridges; over += k * b.Overhang; lakes += k * b.Lakes;
                    }
                    double r = _ridges.At(x, z) * 0.5 + 0.5;
                    double h = (bas + hills * _hills.At(x, z) * 1.5 + ridges * r * r) / total;
                    h = _sea + (h > 0 ? h * _k : h);
                    double basin = Num.SmoothStep(0.10, 0.62, _lakes.At(x, z));
                    double bed = _sea - 1 - lakes / total * 0.55;
                    if (h > bed) h = Num.Lerp(h, bed, basin * Num.Clamp01(lakes / total / 4) * Num.Clamp01(1.7 - (h - _sea) / 9));
                    int n = c.I(x, z);
                    c.Over[n] = over / total * _k;
                    c.Surf[n] = Num.Clamp(h, 4, _sy - 9 - c.Over[n]);
                    c.Biome[n] = _sites[home].Biome;
                }
            return c;
        }

        /// <summary>Ground before caves are cut.</summary>
        private bool Ground(double surf, double over, int x, int y, int z)
        {
            double d = surf - y;
            if (d > over) return true;
            if (d <= -over) return false;
            return d + over * Num.Clamp(_over.At(x, y * 1.3, z), -1, 1) > 0;
        }

        private int Top(Columns c, int x, int z)
        {
            int i = c.I(x, z);
            int y = Math.Min(_sy - 1, (int)Math.Ceiling(c.Surf[i] + c.Over[i]));
            while (y > 0 && !Ground(c.Surf[i], c.Over[i], x, y, z)) y--;
            return y;
        }

        // ---------------------------------------------------------------- caves

        /// <summary>Lowest surface in the 5x5 neighbourhood: caves stay clear of anything that could be under water.</summary>
        private static double Shore(Columns c, int x, int z)
        {
            double m = double.PositiveInfinity;
            for (int b = -2; b <= 2; b++) for (int a = -2; a <= 2; a++) { int i = c.I(x + a, z + b); m = Math.Min(m, c.Surf[i] - c.Over[i]); }
            return m;
        }

        private struct Step { public double X, Y, Z, R, H; public bool Open; }

        private List<Step> StepsNear(int x0, int z0, int x1, int z1)
        {
            var l = new List<Step>();
            foreach (VoxelCave c in _caves)
            {
                for (int i = 0; i < c.Path.Count; i++)
                {
                    Vec3 p = c.Path[i];
                    if (p.X < x0 - 5 || p.Z < z0 - 5 || p.X > x1 + 5 || p.Z > z1 + 5) continue;
                    l.Add(new Step { X = p.X, Y = Math.Floor(p.Y), Z = p.Z, R = _tunnelR, H = _tunnelH, Open = i < c.OpenSteps });
                }
                Vec3 e = c.Path[c.Path.Count - 1];
                if (e.X >= x0 - 9 && e.Z >= z0 - 9 && e.X <= x1 + 9 && e.Z <= z1 + 9)
                    l.Add(new Step { X = e.X, Y = Math.Floor(e.Y), Z = e.Z, R = ChamberRadius, H = _chamberH });
            }
            return l;
        }

        /// <summary>1 = carved by a planned cave, -1 = its floor that nothing else may remove, 0 = unaffected.</summary>
        private static int Planned(List<Step> near, int x, int y, int z)
        {
            bool floor = false, carved = false; double lowest = double.PositiveInfinity;
            for (int i = 0; i < near.Count; i++)
            {
                Step s = near[i];
                double dx = x + 0.5 - s.X, dz = z + 0.5 - s.Z, d2 = dx * dx + dz * dz, keep = s.R + 1.6;
                if (d2 > keep * keep) continue;
                if (y < s.Y) { if (y >= s.Y - 3) floor = true; continue; }
                if (d2 > s.R * s.R) continue;
                double v = (y + 0.5 - s.Y) / s.H;
                if (s.Open || d2 / (s.R * s.R) + v * v <= 1) { carved = true; lowest = Math.Min(lowest, s.Y); }
            }
            return carved ? 1 : floor ? -1 : 0;
        }

        private bool Worm(double top, double shore, int x, int y, int z)
        {
            if (_caveDensity <= 0 || y < 4) return false;
            double mouth = _mouth.At(x, z);
            double roof = top - 4 + Num.SmoothStep(0.45, 0.6, mouth) * 6; // mostly hidden, open to the sky in a few places
            if (y > roof) return false;
            double t = 0.05 + 0.13 * _caveDensity;
            double a = _caveA.At(x, y * 1.7, z);
            if (a > t || a < -t) return false;
            double b = _caveB.At(x, y * 1.7, z);
            return a * a + b * b < t * t;
        }

        private bool Carved(Columns c, List<Step> near, double shore, int i, int x, int y, int z)
        {
            if (y < 2) return false;
            if (shore <= _sea + 1 && y <= _sea + 1 && y >= shore - 2) return false; // would let water in
            int p = Planned(near, x, y, z);
            return p == 1 || (p == 0 && Worm(c.Surf[i], shore, x, y, z));
        }

        // ---------------------------------------------------------------- trees

        private uint CellHash(int gx, int gz, string what)
        { return (uint)(Hash.Combine(Hash.Combine(_seed ^ Hash.Fnv64(what), (ulong)(uint)gx), (ulong)(uint)gz) >> 16); }

        private bool TreeCandidate(int gx, int gz, out int x, out int z, out uint rank)
        {
            uint h = CellHash(gx, gz, "tree_pos");
            x = gx * TreeCell + (int)(h % TreeCell); z = gz * TreeCell + (int)(h / 64 % TreeCell);
            rank = CellHash(gx, gz, "tree_rank");
            return x >= 3 && z >= 3 && x < _sx - 3 && z < _sz - 3;
        }

        private List<Tree> TreesNear(int x0, int z0, int w, int d)
        {
            var l = new List<Tree>();
            int gx0 = Math.Max(0, (x0 - TreeReach) / TreeCell - 1), gz0 = Math.Max(0, (z0 - TreeReach) / TreeCell - 1);
            int gx1 = (x0 + w + TreeReach) / TreeCell + 1, gz1 = (z0 + d + TreeReach) / TreeCell + 1;
            for (int gz = gz0; gz <= gz1; gz++)
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    int x, z; uint rank;
                    if (!TreeCandidate(gx, gz, out x, out z, out rank)) continue;
                    if (x < x0 - TreeReach || z < z0 - TreeReach || x >= x0 + w + TreeReach || z >= z0 + d + TreeReach) continue;
                    bool wins = true; // against closer than 3 voxels, by rank
                    for (int b = -1; b <= 1 && wins; b++)
                        for (int a = -1; a <= 1 && wins; a++)
                        {
                            int ox, oz; uint or;
                            if ((a == 0 && b == 0) || !TreeCandidate(gx + a, gz + b, out ox, out oz, out or)) continue;
                            if ((ox - x) * (ox - x) + (oz - z) * (oz - z) >= 9) continue;
                            if (or > rank || (or == rank && (b < 0 || (b == 0 && a < 0)))) wins = false;
                        }
                    if (!wins) continue;
                    bool clear = false;
                    foreach (Vec3 c in _clearings) if ((c.X - x) * (c.X - x) + (c.Z - z) * (c.Z - z) < 6.5 * 6.5) clear = true;
                    if (clear) continue;
                    Columns col = MakeColumns(x, z, 1, 1, 2);
                    int i = col.I(x, z);
                    VoxelBiome biome = _biomes[col.Biome[i]];
                    double grove = Num.SmoothStep(-0.55, 0.25, _grove.At(x, z));
                    uint roll = CellHash(gx, gz, "tree_roll");
                    if (roll / 4294967296.0 >= biome.Trees * (biome.Trees > 0.5 ? 0.35 + 0.65 * grove : grove)) continue;
                    int top = Top(col, x, z);
                    if (top <= _sea + 1 || top > _sy - 13) continue;
                    double slope = Math.Abs(col.Surf[col.I(x + 1, z)] - col.Surf[col.I(x - 1, z)]) + Math.Abs(col.Surf[col.I(x, z + 1)] - col.Surf[col.I(x, z - 1)]);
                    if (slope > 3) continue;
                    List<Step> near = StepsNear(x, z, x, z);
                    if (near.Exists(s => s.Open) || Carved(col, near, Shore(col, x, z), i, x, top, z)) continue;
                    uint salt = CellHash(gx, gz, "tree_shape");
                    var t = new Tree { X = x, Y = top + 1, Z = z, Salt = salt };
                    if (biome.Tree == "cactus") { t.Kind = VoxelPalette.Cactus; t.Height = 2 + (int)(salt % 2); }
                    else if (biome.Tree == "pine" || salt / 256 % 6 == 0) { t.Kind = VoxelPalette.PineLeaves; t.Height = 7 + (int)(salt % 4); t.Radius = 2 + (int)(salt / 16 % 2); }
                    else { t.Kind = VoxelPalette.Leaves; t.Height = 5 + (int)(salt % 3); t.Radius = 2 + (int)(salt / 16 % 3 == 0 ? 1 : 0); }
                    l.Add(t);
                }
            return l;
        }

        /// <summary>Block a tree contributes at a voxel, or 0.</summary>
        private static byte TreeBlock(ref Tree t, int x, int y, int z)
        {
            int dx = x - t.X, dz = z - t.Z, dy = y - t.Y;
            if (dy < 0) return 0;
            if (dx == 0 && dz == 0 && dy < t.Height) return t.Kind == VoxelPalette.Cactus ? VoxelPalette.Cactus : VoxelPalette.Log;
            if (t.Kind == VoxelPalette.Cactus) return 0;
            int d2 = dx * dx + dz * dz;
            bool ragged = (Hash.Combine(t.Salt, (ulong)(uint)(dx + 8 + 32 * (dz + 8) + 1024 * dy)) & 3) == 0;
            if (t.Kind == VoxelPalette.PineLeaves)
            {
                int fromTop = t.Height + 1 - dy; // 0 = tip
                if (fromTop < 0 || dy < 3) return 0;
                if (fromTop <= 1) return d2 <= fromTop ? t.Kind : (byte)0;
                // Tiers: wide and narrow rings alternate, wider towards the ground.
                int r = Math.Min(t.Radius, 1 + fromTop / 4) + (fromTop % 2 == 0 ? 0 : -1);
                if (r < 1) r = 1;
                return d2 <= r * r + (ragged ? 0 : 1) ? t.Kind : (byte)0;
            }
            int cy = dy - (t.Height - 1);
            int q = d2 + (cy < 0 ? cy * cy * 2 : cy * cy), lim = t.Radius * t.Radius + 1;
            if (cy < -2) return 0;
            return q < lim || (q <= lim + 1 && !ragged) ? t.Kind : (byte)0;
        }

        // ---------------------------------------------------------------- voxels

        /// <summary>Raw voxels of a box of columns [x0, x0+w) x [y0, y0+h) x [z0, z0+d) in x, z, y order.</summary>
        private byte[] Fill(int x0, int y0, int z0, int w, int h, int d, ref int caveVolume, ref int treeCount)
        {
            var o = new byte[w * h * d];
            Columns c = MakeColumns(x0, z0, w, d, 2);
            List<Step> near = StepsNear(x0, z0, x0 + w, z0 + d);
            const int Look = 5;
            var ground = new bool[h + Look];
            for (int z = z0; z < z0 + d; z++)
                for (int x = x0; x < x0 + w; x++)
                {
                    int i = c.I(x, z);
                    double surf = c.Surf[i], over = c.Over[i], shore = Shore(c, x, z);
                    VoxelBiome biome = _biomes[c.Biome[i]];
                    double slope = Math.Abs(c.Surf[c.I(x + 1, z)] - c.Surf[c.I(x - 1, z)]) + Math.Abs(c.Surf[c.I(x, z + 1)] - c.Surf[c.I(x, z - 1)]);
                    for (int k = 0; k < ground.Length; k++) ground[k] = y0 + k < _sy && Ground(surf, over, x, y0 + k, z);
                    for (int k = 0; k < h; k++)
                    {
                        int y = y0 + k, at = x - x0 + w * (z - z0 + d * k);
                        if (y == 0) { o[at] = VoxelPalette.Bedrock; continue; }
                        if (!ground[k])
                        {
                            if (y <= _sea) o[at] = y == _sea && biome.Top == VoxelPalette.Snow ? VoxelPalette.Ice : VoxelPalette.Water;
                            continue;
                        }
                        if (Carved(c, near, shore, i, x, y, z)) { caveVolume++; continue; }
                        int depth = 1;
                        while (depth < Look && ground[k + depth]) depth++;
                        o[at] = Block(biome, x, y, z, depth - 1, slope);
                    }
                }
            foreach (Tree t0 in TreesNear(x0, z0, w, d))
            {
                Tree t = t0;
                if (t.X >= x0 && t.Z >= z0 && t.X < x0 + w && t.Z < z0 + d && t.Y >= y0 && t.Y < y0 + h) treeCount++;
                int r = t.Kind == VoxelPalette.Cactus ? 0 : TreeReach;
                for (int y = Math.Max(y0, t.Y); y < Math.Min(y0 + h, t.Y + t.Height + TreeReach); y++)
                    for (int z = Math.Max(z0, t.Z - r); z <= Math.Min(z0 + d - 1, t.Z + r); z++)
                        for (int x = Math.Max(x0, t.X - r); x <= Math.Min(x0 + w - 1, t.X + r); x++)
                        {
                            byte b = TreeBlock(ref t, x, y, z);
                            if (b == 0) continue;
                            int at = x - x0 + w * (z - z0 + d * (y - y0));
                            byte old = o[at];
                            // Order independent: trunks beat leaves, the higher leaf id beats the lower one, nothing replaces ground.
                            bool trunk = b == VoxelPalette.Log || b == VoxelPalette.Cactus, oldLeaf = old == VoxelPalette.Leaves || old == VoxelPalette.PineLeaves;
                            if (old == 0 || (oldLeaf && (trunk || b > old))) o[at] = b;
                        }
            }
            return o;
        }

        private byte Block(VoxelBiome biome, int x, int y, int z, int depth, double slope)
        {
            if (depth <= 3)
            {
                bool cold = biome.Top == VoxelPalette.Snow;
                if (y < _sea && depth <= 2) return biome.Filler == VoxelPalette.Mud ? VoxelPalette.Mud : cold ? VoxelPalette.Gravel : VoxelPalette.Sand;
                if (y <= _sea + 1 && !cold && biome.Filler != VoxelPalette.Mud && biome.Top != VoxelPalette.Stone) return VoxelPalette.Sand;
                if (slope > 4.2) return VoxelPalette.Stone;
                if (depth == 0) return biome.Top == VoxelPalette.Stone && y > _sea + 27 * _k ? VoxelPalette.Snow : biome.Top;
                if (cold && depth == 1) return VoxelPalette.Snow;
                return biome.Filler;
            }
            if (_ore.At(x, y, z) > 0.74)
            {
                double kind = _oreKind.At(x, y, z);
                if (y < _sea * 0.6 && kind > 0.35) return VoxelPalette.GoldOre;
                return kind > -0.1 && y < _sea + 8 ? VoxelPalette.IronOre : VoxelPalette.CoalOre;
            }
            return VoxelPalette.Stone;
        }

        /// <summary>Raw voxels of one chunk in x, z, y order.</summary>
        public byte[] GenerateVoxels(int cx, int cy, int cz)
        {
            int a = 0, b = 0;
            return Fill(cx * _s, cy * _s, cz * _s, _s, _s, _s, ref a, ref b);
        }

        public VoxelChunk GenerateChunk(int cx, int cy, int cz)
        { return new VoxelChunk { X = cx, Y = cy, Z = cz, Rle = VoxelVolume.Encode(GenerateVoxels(cx, cy, cz)) }; }

        /// <summary>The whole world, generated in columns of chunks (same voxels as <see cref="GenerateChunk"/>, less repeated work).</summary>
        public VoxelData Generate()
        {
            VoxelVolume v;
            return Generate(out v);
        }

        public VoxelData Generate(out VoxelVolume volume)
        {
            var data = new VoxelData
            {
                ChunkSize = _s, ChunksX = _nx, ChunksY = _ny, ChunksZ = _nz, VoxelSize = _voxelSize, Origin = new Vec3(0, 0, 0), SeaLevel = _sea,
                Palette = new List<string>(VoxelPalette.Names), Mesher = _mesher, BiomeNames = new List<string>()
            };
            foreach (VoxelBiome b in _biomes) data.BiomeNames.Add(b.Name);
            volume = new VoxelVolume(_s, _nx, _ny, _nz, _voxelSize, data.Origin, data.Palette);
            int caves = 0, trees = 0;
            for (int cz = 0; cz < _nz; cz++)
                for (int cx = 0; cx < _nx; cx++)
                {
                    byte[] col = Fill(cx * _s, 0, cz * _s, _s, _sy, _s, ref caves, ref trees);
                    for (int y = 0; y < _sy; y++)
                        for (int z = 0; z < _s; z++)
                            Array.Copy(col, _s * (z + _s * y), volume.Data, volume.Index(cx * _s, y, cz * _s + z), _s);
                }
            for (int cy = 0; cy < _ny; cy++) for (int cz = 0; cz < _nz; cz++) for (int cx = 0; cx < _nx; cx++)
                data.Chunks.Add(new VoxelChunk { X = cx, Y = cy, Z = cz, Rle = VoxelVolume.Encode(volume.ReadChunk(cx, cy, cz)) });
            data.ColumnBiome = MakeColumns(0, 0, _sx, _sz, 0).Biome;
            CaveVolume = caves; TreeCount = trees;
            return data;
        }
    }
}
