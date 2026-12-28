using System;
using System.Collections.Generic;
using UnityEngine;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    /// <summary>
    /// Drives a character with the map's PlayerProfile from spawn to goal through real engine collision and records what happened.
    /// Follows a NavMesh path (3D levels), platform tops (parkour), a grid path (top-down 2D) or a supplied route.
    /// Advance it with Step(dt), or let Update do it.
    /// </summary>
    public sealed class WorldStudioTestAgent : MonoBehaviour
    {
        public sealed class Report
        {
            public bool Reached { get; set; }
            /// <summary>Empty when reached: why the run ended.</summary>
            public string Failure { get; set; }
            public string Controller { get; set; }
            public string RouteSource { get; set; }
            public double Seconds { get; set; }
            public double DistanceTravelled { get; set; }
            public double RouteLength { get; set; }
            public int Waypoints { get; set; }
            public int WaypointsReached { get; set; }
            public int StuckCount { get; set; }
            public int FallCount { get; set; }
            public int Jumps { get; set; }
            public int DoubleJumps { get; set; }
            public int Dashes { get; set; }
            /// <summary>Jumps to get over a ledge that blocked walking.</summary>
            public int Hops { get; set; }
            public int HazardHits { get; set; }
            public double MaxDrop { get; set; }
            public double FinalDistanceToGoal { get; set; }
            public List<string> KeysCollected { get; set; } = new List<string>();
            public List<string> DoorsOpened { get; set; } = new List<string>();
            /// <summary>Doors whose key or puzzle does not exist as a placement; opened anyway.</summary>
            public List<string> DoorsForced { get; set; } = new List<string>();
            public List<string> FellAt { get; set; } = new List<string>();
            /// <summary>Seconds and position, twice a second: [t, x, y, z].</summary>
            public List<double[]> Trace { get; set; } = new List<double[]>();
        }

        public Report Result { get; private set; }
        public bool Finished { get; private set; }
        public bool autoUpdate = true;
        public float maxSeconds = 900;
        public int maxStuck = 12, maxFallsPerJump = 3;

        private MapData _map; private PlayerProfile _p; private ICharacterMotor _m;
        private bool _top, _side, _is2D;
        private List<AgentWaypoint> _route; private int _i;
        private Vector3 _vel, _checkpoint, _source; private bool _air, _dbl, _dashed; private float _dashLeft, _dashCd, _airTime; private Vector3 _dashDir;
        private float _probe, _nextTrace, _airStartY; private Vector3 _probePos; private int _fallsHere, _repath;
        private readonly HashSet<string> _keys = new HashSet<string>(); private WorldStudioDoor[] _doors; private List<WorldStudioMarker> _keyItems = new List<WorldStudioMarker>();
        private WorldStudioMarker _keyTarget; private Vector3 _goal; private bool _custom;

        /// <param name="route">Null = choose from the map type.</param>
        public void Begin(MapData map, GameObject levelRoot, List<AgentWaypoint> route = null)
        {
            _map = map; _p = map.Player; _is2D = Conv.Is2D(map); _side = _is2D && map.Grid.Plane == "xy"; _top = _is2D && !_side;
            Result = new Report(); Finished = false; _custom = route != null;
            _doors = levelRoot.GetComponentsInChildren<WorldStudioDoor>(true);
            foreach (var k in levelRoot.GetComponentsInChildren<WorldStudioMarker>(true)) if (k.kind == Kinds.Key) _keyItems.Add(k);
            _goal = Conv.ToScene(map, map.Goal);
            _m = _is2D ? (ICharacterMotor)new Motor2D(gameObject, _p, _top) : new CharacterControllerMotor(gameObject, _p);
            Result.Controller = _is2D ? "Physics2D kinematic casts" : "UnityEngine.CharacterController";
            Vector3 spawn = Conv.ToScene(map, map.Spawn);
            _m.Teleport(spawn + (_top ? Vector3.zero : Vector3.up * 0.05f));
            _checkpoint = _source = spawn; _air = !_top;
            if (map.CubeWorld != null) { End("not_applicable: CharacterController cannot walk on faces with a different up axis"); return; }
            if (route != null) { _route = route; Result.RouteSource = "supplied"; }
            else if (!Plan()) return;
            Measure();
        }

        private void Measure() { Result.Waypoints = _route.Count; if (Result.RouteLength > 0) return; Vector3 a = _m.Feet; foreach (var w in _route) { Result.RouteLength += Vector3.Distance(a, w.Position); a = w.Position; } }

        /// <summary>Plans to the goal, or first to the key of the first locked door on the way.</summary>
        private bool Plan()
        {
            _i = 0; _keyTarget = null;
            if (_map.Platforms != null && _map.Platforms.Count > 1 && !_is2D) { _route = AgentRoutes.FromPlatforms(_map); Result.RouteSource = "platform_tops"; return true; }
            if (_side)
            {
                var ng = WorldStudioHooks.NavGraph != null ? WorldStudioHooks.NavGraph(_map) : null;
                if (ng == null) { End("not_applicable: side-view maps need a supplied route or WorldStudioHooks.NavGraph"); return false; }
                _route = AgentRoutes.FromNavGraph(_map, ng); Result.RouteSource = "core_nav_graph";
                if (_route == null) { End("no route in the navigation graph"); return false; }
                return true;
            }
            Vector3 target = _goal; string status;
            var wanted = new HashSet<WorldStudioMarker>();
            for (int guard = 0; guard < 10; guard++)
            {
                _route = Route(target, out status);
                if (_route == null) { End("no complete path to " + (_keyTarget == null ? "goal" : _keyTarget.id) + ": " + status); return false; }
                WorldStudioDoor d = FirstLocked(_route);
                if (d == null) return true;
                var key = _keyItems.Find(k => k.id == d.requires || k.type == d.requires || k.reference == d.requires || k.reference == d.edge);
                if (key == null) { _keys.Add(d.requires); if (!Result.DoorsForced.Contains(d.edge)) Result.DoorsForced.Add(d.edge); continue; }
                if (!wanted.Add(key)) { End("key " + key.id + " is behind the door it opens"); return false; }
                _keyTarget = key; target = key.transform.position;
            }
            End("too many nested locks"); return false;
        }

        private List<AgentWaypoint> Route(Vector3 to, out string status)
        {
            if (_top)
            {
                Result.RouteSource = "grid_path"; status = "no grid path";
                return AgentRoutes.FromGrid(_map, FromTop(_m.Feet), FromTop(to));
            }
            Result.RouteSource = "navmesh";
            return AgentRoutes.FromNavMesh(_m.Feet, to, out status);
        }
        private Vec3 FromTop(Vector3 s) { return new Vec3(s.x, _map.Grid.Origin.Y, s.y); }

        private WorldStudioDoor FirstLocked(List<AgentWaypoint> route)
        {
            Vector3 a = _m.Feet;
            foreach (var w in route)
            {
                WorldStudioDoor best = null; float bd = float.MaxValue;
                foreach (var d in _doors)
                {
                    if (d == null || d.IsOpen || string.IsNullOrEmpty(d.requires) || _keys.Contains(d.requires)) continue;
                    var r = d.GetComponent<Renderer>(); if (r == null) continue;
                    var b = r.bounds; b.Expand(_is2D ? new Vector3(0, 0, 100) : new Vector3(0.3f, 4, 0.3f));
                    Vector3 dir = w.Position - a; float len = dir.magnitude, t;
                    if (len < 1e-3f) continue;
                    if ((b.Contains(a) || (b.IntersectRay(new Ray(a, dir / len), out t) && t <= len)) && Vector3.Distance(a, b.center) < bd) { best = d; bd = Vector3.Distance(a, b.center); }
                }
                if (best != null) return best;
                a = w.Position;
            }
            return null;
        }

        private void Update() { if (autoUpdate && !Finished && _m != null) Step(Time.deltaTime); }

        private Vector3 Flat(Vector3 v) { return _top ? new Vector3(v.x, v.y, 0) : _side ? new Vector3(v.x, 0, 0) : new Vector3(v.x, 0, v.z); }

        public void Step(float dt)
        {
            if (Finished || dt <= 0) return;
            Result.Seconds += dt;
            if (Result.Seconds > maxSeconds) { End("timeout"); return; }
            if (Result.Seconds >= _nextTrace) { var f = _m.Feet; Result.Trace.Add(new[] { Num.R(Result.Seconds, 2), Num.R(f.x, 2), Num.R(f.y, 2), Num.R(f.z, 2) }); _nextTrace += 0.5f; }
            Doors();

            Vector3 feet = _m.Feet;
            AgentWaypoint w = _route[_i];
            Vector3 to = Flat(w.Position - feet); float dist = to.magnitude; Vector3 dir = dist > 1e-4f ? to / dist : Vector3.zero;
            float speed = (float)_p.MovementSpeed, g = (float)_p.Gravity;
            bool jumpLeg = w.Move == "jump";
            float dy = w.Position.y - feet.y;

            // ---- arrival ----
            bool last = _i == _route.Count - 1;
            float near = jumpLeg ? Mathf.Max(0.35f, speed * dt * 1.5f) : last ? 0.4f : Mathf.Max(0.22f, speed * dt * 1.2f);
            if (w.Move == "climb" ? dist < 0.3f && Mathf.Abs(dy) < 0.15f : dist < near && (_top || (!_air && Mathf.Abs(dy) < (_map.Voxels != null ? 1.6f : 0.9f)))) { Arrive(w); return; }

            if (_hopTo.HasValue && !_air && _airTime <= 0)
            {
                _hopTo = null;
                if (!jumpLeg && dist < (float)_p.CharacterRadius + 0.4f && Mathf.Abs(dy) < 0.5f) { Arrive(w); return; }
            }

            // ---- vertical ----
            _dashCd -= dt;
            bool climbing = w.Move == "climb";
            if (climbing)
            {
                Vector3 before = feet;
                Vector3 mv = Mathf.Abs(to.x) > 0.05f ? dir * Mathf.Min(speed * dt, dist) : Vector3.zero;
                mv.y = Mathf.Clamp(dy, -1, 1) * Mathf.Min(speed * 0.6f * dt, Mathf.Abs(dy));
                _m.Move(mv, true, true); _vel = Vector3.zero; _air = true; Result.DistanceTravelled += Vector3.Distance(before, _m.Feet); Progress(dt); return;
            }

            Vector3 wish = dir * speed;
            if (_air || last) wish = dir * Mathf.Min(speed, dist / dt);
            if (_air && _hopTo.HasValue && !jumpLeg) wish = Vector3.ClampMagnitude(Flat(_hopTo.Value - feet) / dt, speed);

            if (jumpLeg && !_air && _airTime <= 0)
            {
                Vector3 ahead = feet + dir * (speed * dt * 1.5f + 0.02f);
                bool go = w.FromSource ? true : !_m.GroundAt(ahead, (float)_p.StepHeight + 0.25f) || (_m.HitSide && dy > _p.StepHeight);
                if (go) Jump(false);
            }
            else if (_air && _dashLeft <= 0 && jumpLeg)
            {
                // apex: spend the next ability only if the ballistic arc no longer reaches the landing point
                float vy = _vel.y;
                if (vy <= 0)
                {
                    float disc = vy * vy - 2 * g * dy;
                    float tl = disc < 0 ? -1 : (vy + Mathf.Sqrt(disc)) / g;
                    bool miss = tl < 0 || dist > speed * tl + 0.02f;
                    if (miss && _p.DoubleJump && !_dbl) Jump(true);
                    else if (miss && !_dashed && _p.DashDistance > 0 && _p.DashInAir && _dashCd <= 0 && dy < 0.2f && dist > 0.3f) Dash(dir);
                }
            }

            if (_dashLeft > 0)
            {
                float use = Mathf.Min(_dashLeft, dt); _dashLeft -= dt;
                Vector3 mv = _dashDir * Mathf.Min((float)_p.DashSpeed() * use, dist);
                _vel = _dashDir * speed; _vel.y = 0;
                MoveBy(mv, dt); return;
            }

            float acc = (float)_p.Acceleration * (_air ? Mathf.Max(0.05f, (float)_p.AirControl) : 1) * dt;
            Vector3 hv = Vector3.MoveTowards(Flat(_vel), wish, acc);
            float vyNow = _top ? 0 : _vel.y;
            if (!_top) vyNow = _air ? vyNow - g * dt : -Mathf.Max(2f, g * dt * 2); // constant push keeps the controller on slopes and stairs
            _vel = _top ? hv : new Vector3(hv.x, vyNow, hv.z);
            Vector3 was = _m.Feet;
            MoveBy(_vel * dt, dt);
            if (Finished) return;

            // ---- ledge hop: walking is blocked by something lower than the jump height ----
            if (!_top && !_air && !jumpLeg && _m.HitSide && Flat(_m.Feet - was).magnitude < speed * dt * 0.35f && wish.magnitude > speed * 0.3f)
            {
                _blocked += dt;
                if (_blocked > 0.06f) { _blocked = 0; Hop(dir); }
            }
            else _blocked = 0;
        }
        private float _blocked;
        private Vector3? _hopTo; // landing point behind a ledge: a corner of the path often lies exactly on the ledge's edge
        private void Hop(Vector3 dir) { Result.Hops++; Result.Jumps--; Jump(false); _hopTo = _route[_i].Position + dir * ((float)_p.CharacterRadius + 0.2f); }

        private void MoveBy(Vector3 mv, float dt)
        {
            Vector3 before = _m.Feet; bool wasAir = _air;
            AgentWaypoint w = _route[_i];
            _m.Move(mv, _air, w.Move == "drop" || (_side && w.Position.y < before.y - 0.3f));
            Vector3 now = _m.Feet;
            Result.DistanceTravelled += Vector3.Distance(before, now);
            if (_m.HitHead && _vel.y > 0) _vel.y = 0;
            if (_m.HitSide && Flat(now - before).magnitude < 0.2f * Flat(mv).magnitude) { _vel = new Vector3(0, _top ? 0 : _vel.y, 0); if (_dashLeft > 0) _dashLeft = 0; }
            if (!_top)
            {
                if (_m.Grounded && _vel.y <= 0)
                {
                    if (wasAir) { Result.MaxDrop = Math.Max(Result.MaxDrop, Num.R(_airStartY - now.y, 2)); }
                    _air = false; _airTime = 0; _dbl = _dashed = false; _airStartY = now.y;
                }
                else
                {
                    if (!_air) { _air = true; if (_vel.y < 0) _vel.y = 0; _airStartY = now.y; }
                    _airTime += dt; _airStartY = Mathf.Max(_airStartY, now.y);
                }
                float floor = Mathf.Min(_source.y, w.Position.y) - (w.Move == "walk" && _map.Platforms == null ? 25f : 4f);
                bool offPlatform = _map.Platforms != null && !_air && w.Move == "jump" && now.y < Mathf.Min(_source.y, w.Position.y) - 1.2f;
                if (now.y < floor || offPlatform) { Fall(w); return; }
            }
            Progress(dt);
        }

        private void Jump(bool second)
        {
            double h = second ? _p.SecondJumpHeight() : _p.JumpHeight;
            _vel.y = Mathf.Sqrt((float)(2 * _p.Gravity * h));
            _air = true; _airTime = 1e-4f;
            if (second) { _dbl = true; Result.DoubleJumps++; } else Result.Jumps++;
        }
        private void Dash(Vector3 dir) { _dashDir = dir; _dashLeft = (float)_p.DashDuration; _dashCd = (float)_p.DashCooldown; _dashed = true; Result.Dashes++; }

        private void Arrive(AgentWaypoint w)
        {
            Result.WaypointsReached++; _source = w.Position; _checkpoint = w.Position; _fallsHere = 0;
            if (++_i < _route.Count) return;
            if (_keyTarget != null)
            {
                Result.KeysCollected.Add(_keyTarget.id); Result.Seconds += 0;
                foreach (string k in new[] { _keyTarget.id, _keyTarget.type, _keyTarget.reference }) if (!string.IsNullOrEmpty(k)) _keys.Add(k);
                foreach (var d in _doors) if (d.edge == _keyTarget.reference && !string.IsNullOrEmpty(d.requires)) _keys.Add(d.requires);
                _keyItems.Remove(_keyTarget);
                if (Plan()) { Vector3 a = _m.Feet; foreach (var q in _route) { Result.RouteLength += Vector3.Distance(a, q.Position); a = q.Position; } Result.Waypoints += _route.Count; }
                return;
            }
            Result.Reached = true; End(null);
        }

        private void Fall(AgentWaypoint w)
        {
            Result.FallCount++; Result.FellAt.Add((w.Label ?? ("waypoint_" + _i)) + "@" + _m.Feet.ToString("F1"));
            if (++_fallsHere >= maxFallsPerJump) { End("fell " + _fallsHere + " times on the way to " + (w.Label ?? "waypoint " + _i)); return; }
            _m.Teleport(_checkpoint + Vector3.up * 0.05f);
            _vel = Vector3.zero; _air = true; _airTime = 0; _dashLeft = 0; _hopTo = null; _probe = 0; _probePos = _m.Feet;
            if (_i > 0 && w.Move == "jump" && _route[_i - 1].Move == "walk") { _i--; Result.WaypointsReached--; }
        }

        private void Progress(float dt)
        {
            _probe += dt;
            if (_probe < 1f) return;
            float moved = Vector3.Distance(_m.Feet, _probePos); _probe = 0; _probePos = _m.Feet;
            if (moved >= 0.3f) return;
            Result.StuckCount++;
            if (Result.StuckCount >= maxStuck) { End("stuck near " + _m.Feet.ToString("F1") + " on the way to " + _route[_i].Position.ToString("F1")); return; }
            if (!_top && !_air) { Vector3 d = Flat(_route[_i].Position - _m.Feet); Hop(d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.zero); }
            if (!_custom && !_side && _map.Platforms == null && Result.StuckCount % 3 == 0) Replan();
        }

        /// <summary>A new path from here; when there is none (standing on a tree, say) the old one goes on.</summary>
        private void Replan()
        {
            var route = _route; int i = _i; var key = _keyTarget;
            if (Plan()) return;
            Finished = false; Result.Failure = null; _route = route; _i = i; _keyTarget = key;
        }

        private void Doors()
        {
            foreach (var d in _doors)
            {
                if (d == null || d.IsOpen) continue;
                var c = d.GetComponent<Renderer>(); if (c == null) continue;
                float reach = (float)_p.CharacterRadius + 1f;
                if (c.bounds.SqrDistance(_m.Feet + (_is2D ? Vector3.zero : Vector3.up)) > reach * reach) continue;
                if (d.TryOpen(k => _keys.Contains(k))) Result.DoorsOpened.Add((d.edge ?? "?") + ":" + d.kind);
            }
        }

        private void End(string failure)
        {
            Finished = true; Result.Failure = failure ?? "";
            if (_m is Motor2D) Result.HazardHits = ((Motor2D)_m).HazardHits;
            Result.FinalDistanceToGoal = Num.R(Vector3.Distance(_m.Feet, _goal), 2);
            Result.Seconds = Num.R(Result.Seconds, 2); Result.DistanceTravelled = Num.R(Result.DistanceTravelled, 2); Result.RouteLength = Num.R(Result.RouteLength, 2);
        }
    }
}
