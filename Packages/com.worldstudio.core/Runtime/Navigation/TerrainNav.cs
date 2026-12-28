using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>
    /// Walkability of a height field: one node per sample plus nodes on bridge decks (graybox "platform" boxes).
    /// Not standable: slopes above the player's limit, water deeper than half the character's height, samples inside blocking placements.
    /// Node id of sample (x,z) is z * resolution + x; deck nodes follow.
    /// </summary>
    public sealed class TerrainNav : INavGraph
    {
        private readonly HeightField _f;
        private readonly int _n, _total;
        private readonly double _tan, _step;
        private readonly bool[] _stand;
        private readonly bool[] _wade;
        private readonly List<Vec3> _deck = new List<Vec3>();
        private readonly List<List<NavLink>> _deckLinks = new List<List<NavLink>>();
        private readonly Dictionary<int, List<NavLink>> _toDeck = new Dictionary<int, List<NavLink>>(); // looked up only, never enumerated

        public TerrainNav(MapData map)
        {
            if (map.Terrain == null) throw new ArgumentException("map has no terrain");
            _f = map.Terrain; _n = _f.Resolution; _total = _n * _n;
            PlayerProfile p = map.Player ?? new PlayerProfile();
            _tan = Num.R(Math.Tan(Num.Clamp(p.MaxSlopeDegrees, 1, 85) * Math.PI / 180));
            _step = p.StepHeight;
            double wade = p.CharacterHeight * 0.5, river;
            if (map.Stats == null || !map.Stats.TryGetValue("river_depth", out river)) river = RiverCarver.Depth;
            _stand = new bool[_total]; _wade = new bool[_total];
            for (int z = 0; z < _n; z++)
                for (int x = 0; x < _n; x++)
                {
                    int i = z * _n + x;
                    double depth = _f.WaterLevel - _f.Heights[i];
                    if (_f.River != null && _f.River[i] != 0) depth = Math.Max(depth, river);
                    if (depth > wade) continue;
                    _wade[i] = depth > 0.1;
                    if (_f.Trail == null || _f.Trail[i] == 0)
                    {
                        double dx = (_f.At(x + 1, z) - _f.At(x - 1, z)) / (2 * _f.Spacing), dz = (_f.At(x, z + 1) - _f.At(x, z - 1)) / (2 * _f.Spacing);
                        if (dx * dx + dz * dz > _tan * _tan) continue;
                    }
                    _stand[i] = true;
                }
            foreach (GrayBox b in map.Graybox) Box(b, p, b.Kind == "platform" || b.Kind == "floor");
            foreach (Placement q in map.Placements) if (q.Blocks) Block(q.Position, q.Radius + p.CharacterRadius, q.Height, p.CharacterHeight);
            LinkDecks();
        }

        public int Count { get { return _total + _deck.Count; } }
        public bool Standable(int node) { return node >= 0 && node < Count && (node >= _total || _stand[node]); }

        public Vec3 Position(int node)
        {
            if (node >= _total) return _deck[node - _total];
            return new Vec3(_f.Origin.X + node % _n * _f.Spacing, _f.Origin.Y + _f.Heights[node], _f.Origin.Z + node / _n * _f.Spacing);
        }

        public int Nearest(Vec3 p)
        {
            const double Range = 4;
            int best = -1; double bd = double.PositiveInfinity;
            for (int i = 0; i < _deck.Count; i++) Try(p, _total + i, ref best, ref bd, Range);
            int cx = (int)Math.Round((p.X - _f.Origin.X) / _f.Spacing), cz = (int)Math.Round((p.Z - _f.Origin.Z) / _f.Spacing), r = (int)Math.Ceiling(Range / _f.Spacing);
            for (int z = Math.Max(0, cz - r); z <= Math.Min(_n - 1, cz + r); z++)
                for (int x = Math.Max(0, cx - r); x <= Math.Min(_n - 1, cx + r); x++)
                    if (_stand[z * _n + x]) Try(p, z * _n + x, ref best, ref bd, Range);
            return best;
        }

        private void Try(Vec3 p, int node, ref int best, ref double bd, double range)
        {
            Vec3 q = Position(node);
            double xz = Vec3.DistanceXZ(p, q), d = xz + 0.5 * Math.Abs(p.Y - q.Y); // callers may not know the exact ground height
            if (xz <= range && d < bd) { bd = d; best = node; }
        }

        public void Links(int node, List<NavLink> result)
        {
            result.Clear();
            if (node >= _total) { result.AddRange(_deckLinks[node - _total]); return; }
            if (!_stand[node]) return;
            int cx = node % _n, cz = node / _n;
            for (int d = 0; d < 8; d++)
            {
                int x = cx + Dirs.X8[d], z = cz + Dirs.Y8[d];
                if (x < 0 || z < 0 || x >= _n || z >= _n) continue;
                int q = z * _n + x;
                if (!_stand[q]) continue;
                if (d >= 4 && (!_stand[cz * _n + x] || !_stand[z * _n + cx])) continue; // no corner cutting past trees and cliffs
                double run = (d < 4 ? 1 : 1.4142135623730951) * _f.Spacing, dh = _f.Heights[q] - _f.Heights[node], g = Math.Abs(dh) / run;
                if (g > _tan && Math.Abs(dh) > _step) continue;
                result.Add(new NavLink(q, Math.Sqrt(run * run + dh * dh) * (1 + 0.5 * g) * (_wade[q] ? 2 : 1)));
            }
            List<NavLink> up;
            if (_toDeck.TryGetValue(node, out up)) result.AddRange(up);
        }

        private void Block(Vec3 c, double r, double height, double body)
        {
            double fx = (c.X - _f.Origin.X) / _f.Spacing, fz = (c.Z - _f.Origin.Z) / _f.Spacing, s = r / _f.Spacing;
            for (int z = Math.Max(0, (int)Math.Ceiling(fz - s)); z <= Math.Min(_n - 1, (int)Math.Floor(fz + s)); z++)
                for (int x = Math.Max(0, (int)Math.Ceiling(fx - s)); x <= Math.Min(_n - 1, (int)Math.Floor(fx + s)); x++)
                {
                    if ((x - fx) * (x - fx) + (z - fz) * (z - fz) > s * s) continue;
                    double y = _f.Origin.Y + _f.Heights[z * _n + x];
                    if (height > 0 && (c.Y + height < y + _step || c.Y > y + body)) continue;
                    _stand[z * _n + x] = false;
                }
        }

        private void Box(GrayBox b, PlayerProfile p, bool deck)
        {
            double rad = b.Yaw * Math.PI / 180, sin = Num.R(Math.Sin(rad), 6), cos = Num.R(Math.Cos(rad), 6);
            double top = b.Center.Y + b.Size.Y / 2, bottom = b.Center.Y - b.Size.Y / 2, hx = b.Size.X / 2, hz = b.Size.Z / 2;
            double reach = Math.Sqrt(hx * hx + hz * hz) + p.CharacterRadius;
            int x0 = Math.Max(0, (int)((b.Center.X - reach - _f.Origin.X) / _f.Spacing)), x1 = Math.Min(_n - 1, (int)((b.Center.X + reach - _f.Origin.X) / _f.Spacing) + 1);
            int z0 = Math.Max(0, (int)((b.Center.Z - reach - _f.Origin.Z) / _f.Spacing)), z1 = Math.Min(_n - 1, (int)((b.Center.Z + reach - _f.Origin.Z) / _f.Spacing) + 1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    double dx = _f.Origin.X + x * _f.Spacing - b.Center.X, dz = _f.Origin.Z + z * _f.Spacing - b.Center.Z;
                    double lx = dx * cos - dz * sin, lz = dx * sin + dz * cos;
                    if (Math.Abs(lx) > hx + p.CharacterRadius || Math.Abs(lz) > hz + p.CharacterRadius) continue;
                    double y = _f.Origin.Y + _f.Heights[z * _n + x];
                    if (y < top - _step && y > bottom - p.CharacterHeight) _stand[z * _n + x] = false;
                }
            if (!deck || Math.Min(b.Size.X, b.Size.Z) < 2 * p.CharacterRadius) return;
            bool alongZ = b.Size.Z >= b.Size.X;
            double len = (alongZ ? b.Size.Z : b.Size.X) - 2 * Math.Min(0.5, p.CharacterRadius);
            int count = Math.Max(2, (int)Math.Ceiling(len) + 1), first = _deck.Count;
            for (int i = 0; i < count; i++)
            {
                double t = -len / 2 + len * i / (count - 1), lx = alongZ ? 0 : t, lz = alongZ ? t : 0;
                _deck.Add(new Vec3(b.Center.X + lx * cos + lz * sin, top, b.Center.Z - lx * sin + lz * cos).Rounded());
                _deckLinks.Add(new List<NavLink>());
                if (i > 0)
                {
                    double d = len / (count - 1);
                    _deckLinks[first + i].Add(new NavLink(_total + first + i - 1, d));
                    _deckLinks[first + i - 1].Add(new NavLink(_total + first + i, d));
                }
            }
        }

        private void LinkDecks()
        {
            double range = 1.6 * _f.Spacing;
            for (int i = 0; i < _deck.Count; i++)
            {
                Vec3 p = _deck[i];
                int cx = (int)Math.Round((p.X - _f.Origin.X) / _f.Spacing), cz = (int)Math.Round((p.Z - _f.Origin.Z) / _f.Spacing);
                for (int z = Math.Max(0, cz - 2); z <= Math.Min(_n - 1, cz + 2); z++)
                    for (int x = Math.Max(0, cx - 2); x <= Math.Min(_n - 1, cx + 2); x++)
                    {
                        int q = z * _n + x;
                        if (!_stand[q]) continue;
                        Vec3 w = Position(q);
                        double d = Vec3.DistanceXZ(p, w);
                        if (d > range || Math.Abs(w.Y - p.Y) > _step) continue;
                        double cost = Math.Max(0.1, Vec3.Distance(p, w));
                        _deckLinks[i].Add(new NavLink(q, cost));
                        List<NavLink> l;
                        if (!_toDeck.TryGetValue(q, out l)) _toDeck[q] = l = new List<NavLink>();
                        l.Add(new NavLink(_total + i, cost));
                    }
            }
        }
    }
}
