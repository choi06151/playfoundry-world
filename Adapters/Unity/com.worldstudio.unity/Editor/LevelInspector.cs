using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter.EditorTools
{
    public sealed class SceneCounts
    {
        public int GameObjects { get; set; }
        public int Renderers { get; set; }
        public int Colliders { get; set; }
        public int Triangles { get; set; }
        public int Materials { get; set; }
        public int UniqueMeshes { get; set; }
        public int RealtimeLights { get; set; }
        /// <summary>Upper bound without batching or culling: one per renderer and sub-mesh.</summary>
        public int DrawCallsUnbatched { get; set; }
        /// <summary>Estimate when equal mesh + material pairs are instanced. The play-mode test measures real numbers.</summary>
        public int DrawCallsInstanced { get; set; }
    }

    public sealed class PathStatus
    {
        public string Target { get; set; }
        public string Kind { get; set; }
        public string Status { get; set; }
        public double Length { get; set; }
        public bool Complete { get; set; }
        /// <summary>Where an incomplete path ends.</summary>
        public Vec3? StopsAt { get; set; }
        public int Segments { get; set; }
    }

    public sealed class NavInfo
    {
        /// <summary>False for representations where walking alone is not meant to connect the level.</summary>
        public bool RequiredForGoal { get; set; }
        public string NotApplicable { get; set; }
        public double AreaM2 { get; set; }
        public int Sources { get; set; }
        public int SeamLinks { get; set; }
        public double AgentRadius { get; set; }
        public double AgentHeight { get; set; }
        public double AgentSlope { get; set; }
        public double AgentClimb { get; set; }
        public double VoxelSize { get; set; }
        public PathStatus Goal { get; set; }
        public int NodesComplete { get; set; }
        public int NodesTotal { get; set; }
        public int EnemiesComplete { get; set; }
        public int EnemiesTotal { get; set; }
        /// <summary>Every target that is not completely reachable.</summary>
        public List<PathStatus> Incomplete { get; set; } = new List<PathStatus>();
    }

    public sealed class SpawnInfo
    {
        public bool CapsuleFree { get; set; }
        public List<string> Overlaps { get; set; } = new List<string>();
        public bool GroundBelow { get; set; }
        public double GroundDistance { get; set; }
    }

    /// <summary>Measures a built level with engine queries.</summary>
    public static class LevelInspector
    {
        public static SceneCounts Count(GameObject root)
        {
            var c = new SceneCounts(); var mats = new HashSet<Material>(); var meshes = new HashSet<Mesh>(); var pairs = new HashSet<string>();
            c.GameObjects = root.GetComponentsInChildren<Transform>(true).Length;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                c.Renderers++;
                foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m);
                var f = r.GetComponent<MeshFilter>();
                if (f != null && f.sharedMesh != null)
                {
                    meshes.Add(f.sharedMesh); c.DrawCallsUnbatched += f.sharedMesh.subMeshCount;
                    for (int i = 0; i < f.sharedMesh.subMeshCount; i++) { c.Triangles += (int)f.sharedMesh.GetIndexCount(i) / 3; pairs.Add(f.sharedMesh.GetHashCode() + "/" + i + "/" + (r.sharedMaterial != null ? r.sharedMaterial.GetHashCode() : 0)); }
                }
                else { c.DrawCallsUnbatched++; pairs.Add("r" + r.GetHashCode()); if (r is SpriteRenderer) c.Triangles += 2; }
                var tm = r.GetComponent<UnityEngine.Tilemaps.Tilemap>();
                if (tm != null) { tm.CompressBounds(); foreach (var t in tm.GetTilesBlock(tm.cellBounds)) if (t != null) c.Triangles += 2; }
            }
            foreach (var t in root.GetComponentsInChildren<Terrain>(true)) { int n = t.terrainData.heightmapResolution - 1; c.Triangles += 2 * n * n; c.Renderers++; c.DrawCallsUnbatched += 16; pairs.Add("terrain"); if (t.materialTemplate != null) mats.Add(t.materialTemplate); }
            c.Colliders = root.GetComponentsInChildren<Collider>(true).Length + root.GetComponentsInChildren<Collider2D>(true).Length;
            foreach (var l in root.GetComponentsInChildren<Light>(true)) if (l.enabled) c.RealtimeLights++;
            c.Materials = mats.Count; c.UniqueMeshes = meshes.Count; c.DrawCallsInstanced = pairs.Count;
            return c;
        }

        public static SpawnInfo Spawn(MapData map, bool is2D)
        {
            var s = new SpawnInfo(); var p = map.Player; Vector3 feet = Conv.ToScene(map, map.Spawn);
            float r = (float)p.CharacterRadius, h = Mathf.Max((float)p.CharacterHeight, 2 * r);
            if (is2D)
            {
                Physics2D.SyncTransforms();
                bool top = map.Grid.Plane == "xz";
                var hits = top ? Physics2D.OverlapCircleAll(feet, r * 0.95f) : Physics2D.OverlapBoxAll(new Vector2(feet.x, feet.y + h / 2 + 0.03f), new Vector2(r * 1.9f, h * 0.98f), 0);
                foreach (var c in hits) if (!c.isTrigger) s.Overlaps.Add(c.name);
                var g = Physics2D.Raycast(new Vector2(feet.x, feet.y + 0.3f), Vector2.down, 50);
                s.GroundBelow = top || g.collider != null; s.GroundDistance = top ? 0 : g.collider != null ? Num.R(g.distance - 0.3) : -1;
            }
            else
            {
                Physics.SyncTransforms();
                Vector3 up = Vector3.up;
                if (map.CubeWorld != null) { double d = double.MaxValue; foreach (var q in map.CubeWorld.Slots) { double k = Vec3.Distance(q.Position, map.Spawn); if (k < d) { d = k; up = q.Normal.V(); } } }
                // 4 cm above the floor: standing on something is not an overlap
                foreach (var c in Physics.OverlapCapsule(feet + up * (r + 0.04f), feet + up * (h - r + 0.04f), r * 0.98f, ~0, QueryTriggerInteraction.Ignore)) s.Overlaps.Add(c.name);
                RaycastHit g;
                s.GroundBelow = Physics.Raycast(feet + up * 0.5f, -up, out g, 5f, ~0, QueryTriggerInteraction.Ignore);
                s.GroundDistance = s.GroundBelow ? Num.R(g.distance - 0.5) : -1;
            }
            s.CapsuleFree = s.Overlaps.Count == 0;
            return s;
        }

        public static NavInfo Nav(MapData map, NavBaker.Result bake, bool is2D)
        {
            var n = new NavInfo();
            if (is2D) { n.NotApplicable = "2D map: no NavMesh"; return n; }
            var set = bake.Settings;
            n.Sources = bake.Sources; n.SeamLinks = bake.Links; n.AreaM2 = Num.R(NavBaker.TotalArea(), 1);
            n.AgentRadius = Num.R(set.agentRadius); n.AgentHeight = Num.R(set.agentHeight); n.AgentSlope = Num.R(set.agentSlope); n.AgentClimb = Num.R(set.agentClimb); n.VoxelSize = Num.R(set.voxelSize);
            n.RequiredForGoal = map.Platforms == null || map.Platforms.Count == 0;
            if (map.CubeWorld != null) n.RequiredForGoal = map.CubeWorld.CoreOpen && map.Graph.CriticalPath != null && map.Graph.CriticalPath.Count > 1;
            Vector3 from = map.Spawn.V();
            n.Goal = Check("goal", "goal", from, map.Goal.V());
            foreach (var g in map.Graph.Nodes) { var c = Check(g.Id, "node:" + g.Role, from, g.Center.V()); n.NodesTotal++; if (c.Complete) n.NodesComplete++; else n.Incomplete.Add(c); }
            foreach (var p in map.Placements)
            {
                if (p.Kind != Kinds.Enemy && p.Kind != Kinds.Boss) continue;
                var c = Check(p.Id, p.Kind, from, p.Position.V()); n.EnemiesTotal++; if (c.Complete) n.EnemiesComplete++; else n.Incomplete.Add(c);
            }
            return n;
        }

        private static PathStatus Check(string id, string kind, Vector3 a, Vector3 b)
        {
            var p = NavBaker.Path(a, b);
            return new PathStatus { Target = id, Kind = kind, Status = p.Status, Complete = p.Complete, Length = Num.R(p.Length, 2), StopsAt = p.StopsAt, Segments = p.Segments };
        }
    }
}
