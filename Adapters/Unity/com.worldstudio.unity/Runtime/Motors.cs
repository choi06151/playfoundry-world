using System.Collections.Generic;
using UnityEngine;

namespace WorldStudio.UnityAdapter
{
    /// <summary>What the test agent needs from a character body.</summary>
    public interface ICharacterMotor
    {
        Vector3 Feet { get; }
        bool Grounded { get; }
        bool HitSide { get; }
        bool HitHead { get; }
        /// <summary>Moves with collisions. airborne = jumping or falling: no step-up allowed.</summary>
        void Move(Vector3 delta, bool airborne, bool dropThrough);
        void Teleport(Vector3 feet);
        /// <summary>Is there ground within depth below this point?</summary>
        bool GroundAt(Vector3 feet, float depth);
    }

    /// <summary>A real CharacterController.</summary>
    public sealed class CharacterControllerMotor : ICharacterMotor
    {
        private readonly CharacterController _c; private readonly float _step;
        private CollisionFlags _f;
        public CharacterControllerMotor(GameObject host, WorldStudio.Core.PlayerProfile p)
        {
            _c = host.GetComponent<CharacterController>();
            if (_c == null) _c = host.AddComponent<CharacterController>();
            _c.radius = (float)p.CharacterRadius; _c.height = Mathf.Max((float)p.CharacterHeight, _c.radius * 2);
            _c.skinWidth = Mathf.Max(0.01f, _c.radius * 0.1f);
            _c.center = new Vector3(0, _c.height / 2 + _c.skinWidth, 0);
            _c.slopeLimit = (float)p.MaxSlopeDegrees; _step = Mathf.Min((float)p.StepHeight, _c.height * 0.9f); _c.stepOffset = _step;
            _c.minMoveDistance = 0;
        }
        public Vector3 Feet { get { return _c.transform.position; } }
        public bool Grounded { get { return (_f & CollisionFlags.Below) != 0; } }
        public bool HitSide { get { return (_f & CollisionFlags.Sides) != 0; } }
        public bool HitHead { get { return (_f & CollisionFlags.Above) != 0; } }
        public void Move(Vector3 d, bool airborne, bool dropThrough) { _c.stepOffset = airborne ? 0 : _step; _f = _c.Move(d); }
        public void Teleport(Vector3 feet) { _c.enabled = false; _c.transform.position = feet; _c.enabled = true; _f = CollisionFlags.None; Physics.SyncTransforms(); }
        public bool GroundAt(Vector3 feet, float depth)
        {
            foreach (var h in Physics.RaycastAll(feet + Vector3.up * 0.3f, Vector3.down, depth + 0.3f, ~0, QueryTriggerInteraction.Ignore)) if (h.collider != _c) return true;
            return false;
        }
    }

    /// <summary>Kinematic 2D body on Physics2D casts: box in side view, circle in top-down view. One-way platforms use PlatformEffector2D colliders.</summary>
    public sealed class Motor2D : ICharacterMotor
    {
        private const float Skin = 0.01f;
        private readonly Transform _t; private readonly bool _top; private readonly float _r, _h, _step;
        private readonly RaycastHit2D[] _hits = new RaycastHit2D[16];
        private ContactFilter2D _filter = new ContactFilter2D { useTriggers = false };
        public int HazardHits; private bool _inHazard;
        public Motor2D(GameObject host, WorldStudio.Core.PlayerProfile p, bool topDown) { _t = host.transform; _top = topDown; _r = (float)p.CharacterRadius - 0.02f; _h = (float)p.CharacterHeight - 0.02f; _step = (float)p.StepHeight; }
        public Vector3 Feet { get { return _t.position; } }
        public bool Grounded { get; private set; }
        public bool HitSide { get; private set; }
        public bool HitHead { get; private set; }
        public void Teleport(Vector3 feet) { _t.position = feet; Grounded = _top; Physics2D.SyncTransforms(); }

        private Vector2 Center(Vector3 f) { return _top ? new Vector2(f.x, f.y) : new Vector2(f.x, f.y + _h / 2 + Skin); }

        private float Cast(Vector3 from, Vector2 dir, float dist, bool dropThrough, bool requireAbove)
        {
            int n = _top ? Physics2D.CircleCast(Center(from), _r, dir, _filter, _hits, dist + Skin) : Physics2D.BoxCast(Center(from), new Vector2(_r * 2, _h), 0, dir, _filter, _hits, dist + Skin);
            float best = dist;
            for (int i = 0; i < n; i++)
            {
                var h = _hits[i];
                if (h.collider.usedByEffector || h.collider.GetComponent<PlatformEffector2D>() != null)
                    if (dropThrough || dir.y >= 0 || h.point.y > from.y + Skin * 2 || h.normal.y < 0.5f || h.distance <= 0) continue;
                if (Vector2.Dot(h.normal, dir) >= -0.01f) continue;
                best = Mathf.Min(best, Mathf.Max(0, h.distance - Skin));
            }
            return best;
        }

        public void Move(Vector3 d, bool airborne, bool dropThrough)
        {
            HitSide = HitHead = false;
            Vector3 p = _t.position;
            if (Mathf.Abs(d.x) > 0)
            {
                float m = Cast(p, new Vector2(Mathf.Sign(d.x), 0), Mathf.Abs(d.x), dropThrough, false);
                if (m < Mathf.Abs(d.x) - 1e-4f) HitSide = true;
                p.x += Mathf.Sign(d.x) * m;
            }
            if (Mathf.Abs(d.y) > 0)
            {
                float m = Cast(p, new Vector2(0, Mathf.Sign(d.y)), Mathf.Abs(d.y), dropThrough, true);
                bool hit = m < Mathf.Abs(d.y) - 1e-4f;
                if (_top) HitSide |= hit; else if (d.y > 0) HitHead = hit;
                Grounded = _top || (d.y < 0 && hit);
                p.y += Mathf.Sign(d.y) * m;
            }
            _t.position = p;
            var c = Physics2D.OverlapBoxAll(Center(p), _top ? Vector2.one * _r * 0.8f : new Vector2(_r * 1.2f, _h * 0.8f), 0);
            bool hz = false; foreach (var o in c) hz |= o.isTrigger && o.gameObject.name == "Hazards";
            if (hz && !_inHazard) HazardHits++;
            _inHazard = hz;
        }

        public bool GroundAt(Vector3 feet, float depth)
        {
            if (_top) return true;
            var h = Physics2D.Raycast(new Vector2(feet.x, feet.y + 0.2f), Vector2.down, _filter, _hits, depth + 0.2f);
            return h > 0;
        }
    }
}
