using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>
    /// Side-view (<c>plane = "xy"</c>) navigation. Nodes are cells in which the player can stand (or hang on a ladder);
    /// air moves are found by flying the player's box through the grid with a small fixed time step, so walls, ceilings,
    /// one-way platforms and hazards all matter. Links are computed on first use and cached.
    /// Node order is row-major, link order is fixed: results are identical on every runtime.
    /// Link cost: metres (air time times ground speed) plus a small penalty per extra technique.
    /// Not modelled: wall jump, variable jump height, moving platforms.
    /// </summary>
    public sealed class SideGridNav : INavGraph
    {
        /// <summary>Deadly part of a hazard cell: spikes do not fill their cell.</summary>
        public const double HazardInset = 0.15, HazardHeight = 0.7;
        private const double Dt = 1.0 / 60.0, Skin = 1e-3, MaxAir = 6.0;

        private readonly GridData _g;
        private readonly double _cs, _r, _h, _speed, _accel, _airAccel, _gravity, _v1, _v2, _dashSpeed, _dashTime;
        private readonly bool _double, _dash, _climb;
        private readonly double _step;
        private readonly int[] _nodeOf;
        private readonly List<int> _cellOf = new List<int>();
        private readonly NavLink[][] _links;

        public SideGridNav(MapData map) : this(map.Grid, map.Player) { }

        public SideGridNav(GridData grid, PlayerProfile p)
        {
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            if (grid.Plane != "xy") throw new ArgumentException("SideGridNav needs a grid with plane \"xy\".");
            _g = grid; _cs = grid.CellSize;
            _r = Math.Max(0.05, p.CharacterRadius - Skin); _h = Math.Max(0.1, p.CharacterHeight - Skin);
            _speed = Math.Max(0.1, p.MovementSpeed); _accel = Math.Max(0.1, p.Acceleration);
            _airAccel = _accel * Num.Clamp01(p.AirControl);
            _gravity = Math.Max(0.1, p.Gravity);
            _v1 = Math.Sqrt(2 * _gravity * Math.Max(0, p.JumpHeight));
            _double = p.DoubleJump; _v2 = Math.Sqrt(2 * _gravity * Math.Max(0, p.SecondJumpHeight()));
            _dash = p.DashInAir && p.DashDistance > 0 && p.DashDuration > 0;
            _dashSpeed = p.DashSpeed(); _dashTime = p.DashDuration;
            _climb = p.CanClimb; _step = p.StepHeight;

            _nodeOf = new int[grid.Width * grid.Height];
            for (int y = 0; y < grid.Height; y++)
                for (int x = 0; x < grid.Width; x++)
                {
                    int i = grid.Idx(x, y);
                    _nodeOf[i] = -1;
                    if (!Standable(x, y) && !OnLadder(x, y)) continue;
                    _nodeOf[i] = _cellOf.Count;
                    _cellOf.Add(i);
                }
            _links = new NavLink[_cellOf.Count][];
        }

        /// <summary>The same character with <see cref="PlayerProfile.ReachSafety"/> applied to jump heights, speed and dash.
        /// A route that exists for this profile never asks the real player for more than the safe reach.</summary>
        public static PlayerProfile SafeProfile(PlayerProfile p)
        {
            double s = Num.Clamp(p.ReachSafety, 0.1, 1.0);
            return new PlayerProfile
            {
                Name = p.Name + "_safe", MovementSpeed = p.MovementSpeed * s, Acceleration = p.Acceleration, CharacterRadius = p.CharacterRadius,
                CharacterHeight = p.CharacterHeight, JumpHeight = p.JumpHeight * s, Gravity = p.Gravity, AirControl = p.AirControl, DoubleJump = p.DoubleJump,
                DoubleJumpHeight = p.DoubleJump ? p.SecondJumpHeight() * s : 0, WallJump = p.WallJump, DashDistance = p.DashDistance * s,
                DashDuration = p.DashDuration, DashCooldown = p.DashCooldown, DashInAir = p.DashInAir, DashInvulnerability = p.DashInvulnerability,
                CanClimb = p.CanClimb, MaxSlopeDegrees = p.MaxSlopeDegrees, StepHeight = p.StepHeight, AttackRange = p.AttackRange,
                MaxHealth = p.MaxHealth, DamagePerSecond = p.DamagePerSecond, ReachSafety = 1.0, Source = p.Source
            };
        }

        public int Count { get { return _cellOf.Count; } }

        public Cell CellOf(int node) { return new Cell(_cellOf[node] % _g.Width, _cellOf[node] / _g.Width); }

        /// <summary>Node standing in a cell, or -1.</summary>
        public int NodeAt(int x, int y) { return _g.In(x, y) ? _nodeOf[_g.Idx(x, y)] : -1; }

        public Vec3 Position(int node) { Cell c = CellOf(node); return _g.World(c.X, c.Y); }

        public int Nearest(Vec3 p)
        {
            int best = -1;
            double bd = Math.Max(3.0, 3 * _cs);
            bd *= bd;
            for (int i = 0; i < _cellOf.Count; i++)
            {
                Vec3 q = Position(i);
                double dx = q.X - p.X, dy = q.Y - p.Y, d = dx * dx + dy * dy;
                if (d < bd - 1e-9) { bd = d; best = i; }
            }
            return best;
        }

        public void Links(int node, List<NavLink> result)
        {
            result.Clear();
            NavLink[] l = _links[node];
            if (l == null)
            {
                // Parallel callers may compute the same array twice; the content is identical, so the last write is harmless.
                l = Compute(node);
                System.Threading.Volatile.Write(ref _links[node], l);
            }
            result.AddRange(l);
        }

        // ---------------------------------------------------------------- grid queries (local metres: origin at the grid corner)

        /// <summary>The level's sides are walls, above it is open sky.</summary>
        private bool Solid(int x, int y)
        {
            if (x < 0 || x >= _g.Width) return true;
            if (y < 0 || y >= _g.Height) return false;
            int c = _g.Cells[y * _g.Width + x];
            return c == CellType.Wall || c == CellType.Pillar;
        }

        /// <summary>Holds the player from above but lets them pass from below: one-way platforms and the top rung of a ladder.</summary>
        private bool Thin(int x, int y)
        {
            int c = _g.At(x, y);
            return c == CellType.OneWay || (c == CellType.Ladder && _g.At(x, y + 1) != CellType.Ladder);
        }

        private bool Standable(int x, int y)
        {
            if (y < 1 || Solid(x, y) || !(Solid(x, y - 1) || Thin(x, y - 1))) return false;
            double px = (x + 0.5) * _cs, py = y * _cs;
            return !HitsSolid(px, py) && !HitsHazard(px, py);
        }

        private bool OnLadder(int x, int y)
        {
            return _climb && _g.At(x, y) == CellType.Ladder && !HitsHazard((x + 0.5) * _cs, y * _cs);
        }

        private int C(double v) { return (int)Math.Floor(v / _cs); }

        private bool HitsSolid(double px, double py)
        {
            int x1 = C(px + _r), y1 = C(py + _h);
            for (int y = C(py + Skin); y <= y1; y++)
                for (int x = C(px - _r); x <= x1; x++)
                    if (Solid(x, y)) return true;
            return false;
        }

        private bool HitsHazard(double px, double py)
        {
            int x1 = C(px + _r), y1 = C(py + _h);
            for (int y = C(py); y <= y1; y++)
                for (int x = C(px - _r); x <= x1; x++)
                {
                    int c = _g.At(x, y);
                    if (c != CellType.Hazard && c != CellType.Water) continue;
                    if (px + _r > (x + HazardInset) * _cs && px - _r < (x + 1 - HazardInset) * _cs && py < (y + HazardHeight) * _cs) return true;
                }
            return false;
        }

        // ---------------------------------------------------------------- links

        private sealed class LinkSet
        {
            public readonly List<NavLink> Links = new List<NavLink>();
            private readonly List<int> _rank = new List<int>();

            /// <summary>One link per target: the simplest technique wins, then the cheapest.</summary>
            public void Add(int to, double cost, string move, int rank)
            {
                cost = Num.R(cost);
                for (int i = 0; i < Links.Count; i++)
                {
                    if (Links[i].To != to) continue;
                    if (rank < _rank[i] || (rank == _rank[i] && cost < Links[i].Cost)) { Links[i] = new NavLink(to, cost, move); _rank[i] = rank; }
                    return;
                }
                Links.Add(new NavLink(to, cost, move)); _rank.Add(rank);
            }
        }

        private static readonly double[] JumpSpeeds = { 1.0, 0.6, 0.3 };
        private static readonly double[] DropSpeeds = { 1.0, 0.4, 0.15 };

        private NavLink[] Compute(int node)
        {
            var set = new LinkSet();
            Cell c = CellOf(node);
            bool stands = Standable(c.X, c.Y);

            for (int d = -1; d <= 1; d += 2)
            {
                int n = NodeAt(c.X + d, c.Y);
                if (n >= 0 && (stands || Standable(c.X + d, c.Y))) set.Add(n, _cs, "walk", 0);
                if (stands && _cs <= _step + 1e-9)
                {
                    int up = NodeAt(c.X + d, c.Y + 1), down = NodeAt(c.X + d, c.Y - 1);
                    if (up >= 0 && Standable(c.X + d, c.Y + 1)) set.Add(up, 1.5 * _cs, "walk", 0);
                    if (down >= 0 && Standable(c.X + d, c.Y - 1)) set.Add(down, 1.5 * _cs, "walk", 0);
                }
            }
            if (_climb)
            {
                int up = NodeAt(c.X, c.Y + 1), down = NodeAt(c.X, c.Y - 1);
                if (up >= 0 && _g.At(c.X, c.Y) == CellType.Ladder) set.Add(up, 2 * _cs, "climb", 1);
                if (down >= 0 && _g.At(c.X, c.Y - 1) == CellType.Ladder) set.Add(down, 2 * _cs, "climb", 1);
            }

            double cx = (c.X + 0.5) * _cs, cy = c.Y * _cs;
            if (!stands || !Solid(c.X, c.Y - 1)) Fly(set, node, cx, cy - 2 * Skin, 0, 0, Plan.Fall, 0); // let go of the ladder / drop through the platform
            if (!stands) return set.Links.ToArray();

            if (_v1 > 0)
            {
                Fly(set, node, cx, cy, 0, 0, Plan.Single, 0);
                if (_double) Fly(set, node, cx, cy, 0, 0, Plan.DoubleApex, 0);
            }
            for (int d = -1; d <= 1; d += 2)
            {
                int run = 0;
                while (run < 6 && Standable(c.X - d * (run + 1), c.Y)) run++;
                double top = Math.Min(_speed, Math.Sqrt(2 * _accel * (run + 0.5) * _cs));
                bool edge = !Standable(c.X + d, c.Y) && !Solid(c.X + d, c.Y) && !HitsSolid(cx + d * 0.5 * _cs, cy);
                double ex = cx + d * 0.5 * _cs;
                if (edge)
                    foreach (double f in DropSpeeds) Fly(set, node, cx, cy, d, f * top, Plan.Fall, 0);
                if (_v1 <= 0) continue;
                foreach (double f in JumpSpeeds)
                {
                    double v = f * top;
                    Jumps(set, node, cx, cy, d, v, f >= 1);
                    if (edge && f >= 1) Jumps(set, node, ex, cy, d, v, true);
                }
                // out and back around the edge of a platform overhead
                Fly(set, node, cx, cy, d, 0.6 * top, Plan.Single, -d);
                if (_double) Fly(set, node, cx, cy, d, 0.6 * top, Plan.DoubleApex, -d);
            }
            return set.Links.ToArray();
        }

        private enum Plan { Fall, Single, DoubleApex, DoubleLate, DashApex, DashLate, DoubleDash }

        private void Jumps(LinkSet set, int node, double px, double py, int d, double v, bool full)
        {
            Fly(set, node, px, py, d, v, Plan.Single, 0);
            if (_double)
            {
                Fly(set, node, px, py, d, v, Plan.DoubleApex, 0);
                if (full) Fly(set, node, px, py, d, v, Plan.DoubleLate, 0);
            }
            if (_dash && full)
            {
                Fly(set, node, px, py, d, v, Plan.DashApex, 0);
                Fly(set, node, px, py, d, v, Plan.DashLate, 0);
                if (_double) Fly(set, node, px, py, d, v, Plan.DoubleDash, 0);
            }
        }

        /// <summary>Flies one input plan until the box lands, dies or leaves the level. <paramref name="turn"/>: direction held after the last apex (0 = keep).</summary>
        private void Fly(LinkSet set, int node, double px, double py, int dir, double vx0, Plan plan, int turn)
        {
            double startY = py, vx = dir * vx0, want = dir * vx0, vy = plan == Plan.Fall ? 0 : _v1, dashLeft = 0, t = 0;
            bool second = plan == Plan.DoubleApex || plan == Plan.DoubleLate || plan == Plan.DoubleDash;
            bool dash = plan == Plan.DashApex || plan == Plan.DashLate || plan == Plan.DoubleDash;
            bool late = plan == Plan.DoubleLate || plan == Plan.DashLate;
            while (t < MaxAir)
            {
                t += Dt;
                if (vy <= 0 && plan != Plan.Fall)
                {
                    bool trigger = !late || py + vy * Dt <= startY;
                    if (second) { if (trigger) { vy = _v2; second = false; } }
                    else if (dash) { if (trigger) { dash = false; dashLeft = _dashTime; } }
                    else if (turn != 0) { want = turn * _speed * 0.6; turn = 0; }
                }
                double dx, dy;
                if (dashLeft > 0)
                {
                    double use = Math.Min(Dt, dashLeft);
                    dashLeft -= Dt;
                    dx = dir * _dashSpeed * use; dy = 0; vy = 0; vx = want;
                }
                else
                {
                    double dv = want - vx, lim = _airAccel * Dt;
                    vx += dv > lim ? lim : dv < -lim ? -lim : dv;
                    dx = vx * Dt;
                    dy = vy * Dt - 0.5 * _gravity * Dt * Dt;
                    vy -= _gravity * Dt;
                }
                int parts = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy)) / (0.4 * _cs)));
                dx /= parts; dy /= parts;
                for (int k = 0; k < parts; k++)
                {
                    if (dx != 0)
                    {
                        if (HitsSolid(px + dx, py)) { vx = 0; dx = 0; dashLeft = 0; }
                        else px += dx;
                    }
                    if (dy > 0)
                    {
                        if (HitsSolid(px, py + dy)) { vy = 0; dy = 0; }
                        else py += dy;
                    }
                    else if (dy < 0)
                    {
                        double ny = py + dy;
                        int row = C(ny);
                        double top = (row + 1) * _cs;
                        if (py >= top - 1e-9 && Lands(px, row))
                        {
                            if (HitsHazard(px, top)) return;
                            Land(set, node, px, row + 1, t, plan);
                            return;
                        }
                        py = ny;
                        if (py < 0) return;
                    }
                    if (HitsHazard(px, py)) return;
                }
            }
        }

        private bool Lands(double px, int row)
        {
            int x1 = C(px + _r);
            for (int x = C(px - _r); x <= x1; x++) if (Solid(x, row) || Thin(x, row)) return true;
            return false;
        }

        private void Land(LinkSet set, int node, double px, int row, double time, Plan plan)
        {
            // The box may rest on an edge or against a wall; use the closest column in which the character can stand.
            int cx = C(px), reach = (int)Math.Ceiling(_r / _cs) + 1, to = -1;
            double best = _r + 0.5 * _cs + 1e-9;
            for (int x = cx - reach; x <= cx + reach; x++)
            {
                int n = NodeAt(x, row);
                if (n < 0 || !Standable(x, row)) continue;
                double d = Math.Abs((x + 0.5) * _cs - px);
                if (d < best - 1e-9) { best = d; to = n; }
            }
            if (to < 0 || to == node) return;
            // never below the straight distance, which keeps the A* heuristic admissible for dashes
            double cost = Math.Max(time * _speed, Math.Abs(Position(to).X - Position(node).X) + 0.01);
            switch (plan)
            {
                case Plan.Fall: set.Add(to, cost, "drop", 1); break;
                case Plan.Single: set.Add(to, cost + 0.5, "jump", 2); break;
                case Plan.DoubleApex: case Plan.DoubleLate: set.Add(to, cost + 1.5, "double_jump", 3); break;
                default: set.Add(to, cost + 2.5, "dash_jump", 4); break;
            }
        }
    }
}
