namespace WorldStudio.Core
{
    /// <summary>What the player character can do. Every size/reach decision in generation and validation derives from this.</summary>
    public sealed class PlayerProfile
    {
        public string Name { get; set; } = "default";
        public double MovementSpeed { get; set; } = 6.0;
        public double Acceleration { get; set; } = 60.0;
        public double CharacterRadius { get; set; } = 0.4;
        public double CharacterHeight { get; set; } = 1.8;
        public double JumpHeight { get; set; } = 2.0;
        /// <summary>Positive magnitude, m/s².</summary>
        public double Gravity { get; set; } = 25.0;
        /// <summary>0 = no steering in the air, 1 = full ground speed immediately.</summary>
        public double AirControl { get; set; } = 1.0;
        public bool DoubleJump { get; set; }
        /// <summary>Apex gained by the second jump. 0 means "same as jump_height".</summary>
        public double DoubleJumpHeight { get; set; }
        public bool WallJump { get; set; }
        public double DashDistance { get; set; }
        public double DashDuration { get; set; } = 0.2;
        public double DashCooldown { get; set; } = 1.0;
        public bool DashInAir { get; set; } = true;
        /// <summary>Invulnerable part of the dash in seconds (0 = none).</summary>
        public double DashInvulnerability { get; set; } = 0.15;
        public bool CanClimb { get; set; }
        public double MaxSlopeDegrees { get; set; } = 45.0;
        public double StepHeight { get; set; } = 0.35;
        public double AttackRange { get; set; } = 2.0;
        public double MaxHealth { get; set; } = 100.0;
        public double DamagePerSecond { get; set; } = 25.0;
        /// <summary>Fraction of theoretical jump reach that a required jump may use.</summary>
        public double ReachSafety { get; set; } = 0.85;
        /// <summary>Where these numbers came from: "assumed" or e.g. "measured:PlayerController.cs". Copied into reports.</summary>
        public string Source { get; set; } = "assumed";

        public double SecondJumpHeight() { return DoubleJumpHeight > 0 ? DoubleJumpHeight : JumpHeight; }
        public double DashSpeed() { return DashDuration > 0 ? DashDistance / DashDuration : 0; }
    }

    public sealed class CameraProfile
    {
        /// <summary>quarter_view | top_down | third_person | first_person | side_view</summary>
        public string Type { get; set; } = "quarter_view";
        public double PitchDegrees { get; set; } = 50;
        public double YawDegrees { get; set; } = 45;
        public double Distance { get; set; } = 16;
        public double FovDegrees { get; set; } = 45;
        public bool Collision { get; set; }
    }
}
