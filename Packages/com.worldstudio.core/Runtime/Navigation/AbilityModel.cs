using System;
using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>
    /// Closed-form jump reach of a player profile. "static_estimate" evidence: ignores acceleration ramps, coyote time and corner
    /// correction. <see cref="MovementSim"/> gives simulated evidence, the Unity play-mode agent gives engine-measured evidence.
    /// </summary>
    public sealed class AbilityModel
    {
        private readonly PlayerProfile _p;
        public AbilityModel(PlayerProfile p) { _p = p; }
        /// <summary>Discrete integration loses a little height; assume a 50 Hz controller.</summary>
        private const double Dt = 0.02;

        private double RiseTime(double h) { return Math.Sqrt(2 * h / _p.Gravity); }
        public double MaxHeight(bool dbl) { double h = _p.JumpHeight * (1 - Dt / Math.Max(Dt * 2, RiseTime(_p.JumpHeight))); return dbl ? h + _p.SecondJumpHeight() * (1 - Dt / Math.Max(Dt * 2, RiseTime(_p.SecondJumpHeight()))) : h; }

        /// <summary>Seconds from take-off to landing at relative height dy, or -1 when too high.</summary>
        public double AirTime(double dy, bool dbl)
        {
            double apex = MaxHeight(dbl);
            if (dy > apex) return -1;
            double t = RiseTime(_p.JumpHeight) + (dbl ? RiseTime(_p.SecondJumpHeight()) : 0);
            return t + Math.Sqrt(2 * (apex - dy) / _p.Gravity);
        }

        /// <summary>Horizontal edge-to-edge distance coverable while ending dy higher (negative = lower). No safety margin.</summary>
        public double MaxGap(double dy, bool dbl, bool dash)
        {
            double t = AirTime(dy, dbl);
            if (t < 0) return -1;
            double air = _p.MovementSpeed * (0.5 + 0.5 * Num.Clamp01(_p.AirControl + (_p.Acceleration >= 20 ? 0.5 : 0)));
            double d = air * t;
            // gravity is suspended during a dash in most action controllers, so the dash adds its length on top
            if (dash && _p.DashDistance > 0 && _p.DashInAir) d += _p.DashDistance;
            return d;
        }

        public double SafeGap(double dy, bool dbl, bool dash)
        {
            double s = _p.ReachSafety;
            if (dy > MaxHeight(dbl) * s) return -1;
            double m = MaxGap(dy, dbl, dash);
            return m < 0 ? -1 : m * s;
        }

        /// <summary>Simplest technique that covers the jump inside the safety margin, or null.</summary>
        public string Technique(double gap, double dy)
        {
            if (gap <= 0.05 && Math.Abs(dy) <= _p.StepHeight) return "walk";
            if (gap <= SafeGap(dy, false, false)) return "jump";
            if (_p.DoubleJump && gap <= SafeGap(dy, true, false)) return "double_jump";
            if (_p.DashDistance > 0 && _p.DashInAir && gap <= SafeGap(dy, false, true)) return "dash_jump";
            if (_p.DoubleJump && _p.DashDistance > 0 && _p.DashInAir && gap <= SafeGap(dy, true, true)) return "double_dash_jump";
            return null;
        }

        /// <summary>Largest gap any combination of abilities could cross, for barriers that must hold.</summary>
        public double AbsoluteGap(double dy) { return Math.Max(Math.Max(MaxGap(dy, false, false), MaxGap(dy, _p.DoubleJump, false)), MaxGap(dy, _p.DoubleJump, _p.DashDistance > 0)); }
    }

    /// <summary>Fixed-step kinematic controller: the same integration order as a typical CharacterController script (semi-implicit Euler).</summary>
    public sealed class MovementSim
    {
        public readonly PlayerProfile P; public readonly double Dt;
        public Vec3 Pos; public Vec3 Vel; public bool Grounded; public int JumpsUsed; public double DashLeft, DashCd; private Vec3 _dashDir;
        public MovementSim(PlayerProfile p, Vec3 pos, double dt = 0.02) { P = p; Pos = pos; Dt = dt; Grounded = true; }

        /// <summary>wish = desired horizontal direction (length 0..1). ground(x,z,yBefore) returns the surface height below or NaN.</summary>
        public void Step(Vec3 wish, bool jump, bool dash, Func<double, double, double, double> ground)
        {
            DashCd = Math.Max(0, DashCd - Dt);
            if (dash && DashCd <= 0 && P.DashDistance > 0 && (Grounded || P.DashInAir) && wish.LengthXZ() > 0.1)
            {
                double l = wish.LengthXZ(); _dashDir = new Vec3(wish.X / l, 0, wish.Z / l); DashLeft = P.DashDuration; DashCd = P.DashCooldown;
            }
            if (jump)
            {
                if (Grounded) { Vel.Y = Math.Sqrt(2 * P.Gravity * P.JumpHeight); JumpsUsed = 1; Grounded = false; }
                else if (P.DoubleJump && JumpsUsed < 2) { Vel.Y = Math.Sqrt(2 * P.Gravity * P.SecondJumpHeight()); JumpsUsed = 2; }
            }
            double vx, vz;
            if (DashLeft > 1e-9)
            {
                double use = Math.Min(DashLeft, Dt); DashLeft -= Dt;
                vx = _dashDir.X * P.DashSpeed() * use / Dt; vz = _dashDir.Z * P.DashSpeed() * use / Dt; Vel.Y = 0;
                Pos.X += vx * Dt; Pos.Z += vz * Dt;
                if (Grounded) Snap(ground);
                return;
            }
            double acc = P.Acceleration * (Grounded ? 1 : P.AirControl) * Dt;
            double tx = wish.X * P.MovementSpeed - Vel.X, tz = wish.Z * P.MovementSpeed - Vel.Z, tl = Math.Sqrt(tx * tx + tz * tz);
            if (tl > acc && tl > 0) { tx *= acc / tl; tz *= acc / tl; }
            Vel.X += tx; Vel.Z += tz;
            if (!Grounded) Vel.Y -= P.Gravity * Dt;
            double before = Pos.Y;
            Pos.X += Vel.X * Dt; Pos.Z += Vel.Z * Dt;
            if (Grounded) { Snap(ground); return; }
            Pos.Y += Vel.Y * Dt;
            if (Vel.Y <= 0)
            {
                double gy = ground(Pos.X, Pos.Z, before);
                if (!double.IsNaN(gy) && Pos.Y <= gy && before >= gy - 0.05) { Pos.Y = gy; Vel.Y = 0; Grounded = true; JumpsUsed = 0; }
            }
        }

        private void Snap(Func<double, double, double, double> ground)
        {
            double gy = ground(Pos.X, Pos.Z, Pos.Y + P.StepHeight);
            if (double.IsNaN(gy) || gy < Pos.Y - P.StepHeight) { Grounded = false; JumpsUsed = 1; Vel.Y = 0; }
            else Pos.Y = gy;
        }
    }
}
