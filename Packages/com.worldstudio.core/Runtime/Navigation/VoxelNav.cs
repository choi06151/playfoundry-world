using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>
    /// Standable voxels of a voxel world. A node is an empty voxel with solid ground below and room for the character above, or the
    /// top voxel of shallow water. Climbing one voxel is "walk" when the step height allows it, else "jump"; dropping is one-way.
    /// </summary>
    public sealed class VoxelNav : INavGraph
    {
        /// <summary>Deepest water (voxels) in which the surface is considered swimmable.</summary>
        public const int MaxSwimDepth = 4;
        private readonly VoxelVolume _v;
        private readonly int[] _at; // voxel -> node + 1
        private readonly List<int> _voxel = new List<int>();
        private readonly List<bool> _swim = new List<bool>();
        private readonly int _clear, _up, _down, _side;
        private readonly double _size, _step;

        public VoxelNav(MapData map, double maxDropMetres = 4) : this(map, VoxelVolume.From(map.Voxels), maxDropMetres) { }

        /// <summary>Uses an already decoded volume.</summary>
        public VoxelNav(MapData map, VoxelVolume volume, double maxDropMetres = 4)
        {
            _v = volume; _size = _v.VoxelSize;
            PlayerProfile p = map.Player ?? new PlayerProfile();
            _step = p.StepHeight;
            _clear = Math.Max(1, (int)Math.Ceiling(p.CharacterHeight / _size - 1e-9));
            _up = Math.Max((int)Math.Floor(p.JumpHeight * 0.9 / _size + 1e-9), (int)Math.Floor(p.StepHeight / _size + 1e-9));
            _down = Math.Max(1, (int)Math.Floor(maxDropMetres / _size + 1e-9));
            _side = Math.Max(0, (int)Math.Ceiling(p.CharacterRadius / _size - 0.5 - 1e-9));
            var blocked = new bool[_v.Data.Length];
            foreach (Placement q in map.Placements) if (q.Blocks && q.Radius > 0) Block(blocked, q, p);
            _at = new int[_v.Data.Length];
            for (int y = 0; y < _v.SizeY; y++)
                for (int z = 0; z < _v.SizeZ; z++)
                    for (int x = 0; x < _v.SizeX; x++)
                    {
                        int i = _v.Index(x, y, z);
                        if (blocked[i]) continue;
                        bool swim = _v.Water(x, y, z);
                        if (swim)
                        {
                            if (_v.Water(x, y + 1, z)) continue;
                            int depth = 1;
                            while (depth <= MaxSwimDepth && _v.Water(x, y - depth, z)) depth++;
                            if (depth > MaxSwimDepth) continue;
                        }
                        else if (_v.Data[i] != 0 || !_v.Solid(x, y - 1, z)) continue;
                        if (!Free(x, y, z, 1, _clear)) continue;
                        _voxel.Add(i); _swim.Add(swim);
                        _at[i] = _voxel.Count;
                    }
        }

        public int Count { get { return _voxel.Count; } }

        /// <summary>No solid voxel from y+from (inclusive) to y+to (exclusive), for the whole width of the character.</summary>
        private bool Free(int x, int y, int z, int from, int to)
        {
            for (int k = from; k < to; k++)
                for (int b = -_side; b <= _side; b++)
                    for (int a = -_side; a <= _side; a++)
                        if (_v.Solid(x + a, y + k, z + b)) return false;
            return true;
        }

        private void Block(bool[] blocked, Placement q, PlayerProfile p)
        {
            double r = q.Radius + p.CharacterRadius, fx = (q.Position.X - _v.Origin.X) / _size, fz = (q.Position.Z - _v.Origin.Z) / _size, s = r / _size;
            int y0 = (int)Math.Floor((q.Position.Y - p.CharacterHeight - _v.Origin.Y) / _size) + 1, y1 = (int)Math.Floor((q.Position.Y + Math.Max(q.Height, 0.5) - _v.Origin.Y) / _size);
            for (int y = Math.Max(0, y0); y <= Math.Min(_v.SizeY - 1, y1); y++)
                for (int z = Math.Max(0, (int)(fz - s)); z <= Math.Min(_v.SizeZ - 1, (int)(fz + s)); z++)
                    for (int x = Math.Max(0, (int)(fx - s)); x <= Math.Min(_v.SizeX - 1, (int)(fx + s)); x++)
                        if ((x + 0.5 - fx) * (x + 0.5 - fx) + (z + 0.5 - fz) * (z + 0.5 - fz) < s * s) blocked[_v.Index(x, y, z)] = true;
        }

        private void Split(int voxel, out int x, out int y, out int z)
        {
            x = voxel % _v.SizeX; int r = voxel / _v.SizeX;
            z = r % _v.SizeZ; y = r / _v.SizeZ;
        }

        public Vec3 Position(int node)
        {
            int x, y, z; Split(_voxel[node], out x, out y, out z);
            return new Vec3(_v.Origin.X + (x + 0.5) * _size, _v.Origin.Y + y * _size, _v.Origin.Z + (z + 0.5) * _size);
        }

        /// <summary>Node in a voxel, or -1.</summary>
        public int NodeAt(int x, int y, int z) { return _v.In(x, y, z) ? _at[_v.Index(x, y, z)] - 1 : -1; }
        public bool IsWater(int node) { return _swim[node]; }

        public int Nearest(Vec3 p)
        {
            int cx = (int)Math.Floor((p.X - _v.Origin.X) / _size), cy = (int)Math.Floor((p.Y - _v.Origin.Y) / _size + 0.5), cz = (int)Math.Floor((p.Z - _v.Origin.Z) / _size);
            int r = Math.Max(3, (int)Math.Ceiling(3 / _size)), best = -1;
            double bd = double.PositiveInfinity;
            for (int y = cy - r; y <= cy + r; y++) for (int z = cz - r; z <= cz + r; z++) for (int x = cx - r; x <= cx + r; x++)
            {
                int n = NodeAt(x, y, z);
                if (n < 0) continue;
                double d = Vec3.Distance(p, Position(n));
                if (d < bd) { bd = d; best = n; }
            }
            return best;
        }

        public void Links(int node, List<NavLink> result)
        {
            result.Clear();
            int x, y, z; Split(_voxel[node], out x, out y, out z);
            for (int d = 0; d < 4; d++)
            {
                int nx = x + Dirs.X8[d], nz = z + Dirs.Y8[d];
                if (nx < 0 || nz < 0 || nx >= _v.SizeX || nz >= _v.SizeZ) continue;
                int q = NodeAt(nx, y, nz);
                if (q >= 0) { Flat(result, q, _size); continue; }
                if (_v.Solid(nx, y, nz))
                {
                    for (int k = 1; k <= _up; k++)
                    {
                        if (!Free(x, y + _clear - 1 + k, z, 0, 1)) break; // head room for the jump
                        q = NodeAt(nx, y + k, nz);
                        if (q < 0) continue;
                        double h = k * _size;
                        result.Add(new NavLink(q, _size + h, _swim[q] ? "swim" : h <= _step + 1e-9 ? "walk" : "jump"));
                        break;
                    }
                    continue;
                }
                if (!Free(nx, y, nz, 0, _clear)) continue;
                for (int k = 1; k <= _down; k++)
                {
                    if (y - k < 0 || _v.Solid(nx, y - k, nz)) break;
                    q = NodeAt(nx, y - k, nz);
                    if (q < 0) { if (_v.Water(nx, y - k, nz)) break; continue; }
                    double h = k * _size;
                    result.Add(new NavLink(q, _size + 0.5 * h + (_swim[q] ? 2 * _size : 0), _swim[q] ? "swim" : h <= _step + 1e-9 ? "walk" : "drop"));
                    break;
                }
            }
            for (int d = 4; d < 8; d++)
            {
                int nx = x + Dirs.X8[d], nz = z + Dirs.Y8[d], q = NodeAt(nx, y, nz);
                if (q >= 0 && NodeAt(nx, y, z) >= 0 && NodeAt(x, y, nz) >= 0) Flat(result, q, 1.4142135623730951 * _size);
            }
        }

        private void Flat(List<NavLink> result, int to, double d)
        { result.Add(new NavLink(to, _swim[to] ? d * 3 : d, _swim[to] ? "swim" : "walk")); }
    }
}
