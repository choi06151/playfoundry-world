using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    /// <summary>
    /// Bakes NavMesh with the player's dimensions. NavMeshSurface.BuildNavMesh can only use agent types from the project settings,
    /// so the data is built here and handed to a NavMeshSurface (agent type Humanoid, id 0) which owns it from then on.
    /// </summary>
    public static class NavBaker
    {
        public sealed class Result
        {
            public readonly List<NavMeshSurface> Surfaces = new List<NavMeshSurface>();
            public NavMeshBuildSettings Settings;
            public int Sources, Links;
            public double Seconds;
        }

        public static NavMeshBuildSettings SettingsFor(MapData map)
        {
            var p = map.Player;
            var s = NavMesh.GetSettingsByID(0);
            s.agentTypeID = 0;
            s.agentRadius = (float)p.CharacterRadius;
            s.agentHeight = (float)p.CharacterHeight;
            s.agentSlope = Mathf.Min(60f, (float)p.MaxSlopeDegrees);
            float climb = (float)p.StepHeight;
            // One-voxel ledges are crossed with a hop, not a step.
            if (map.Voxels != null && p.JumpHeight >= map.Voxels.VoxelSize) climb = Mathf.Max(climb, (float)map.Voxels.VoxelSize * 1.05f);
            s.agentClimb = Mathf.Min(climb, s.agentHeight * 0.95f);
            s.minRegionArea = 1f;
            s.overrideVoxelSize = true;
            s.voxelSize = s.agentRadius / (map.Terrain != null ? 2f : 3f);
            s.overrideTileSize = true;
            s.tileSize = 256; // fewer tile borders = fewer polygons = longer searches before the engine gives up
            return s;
        }

        public static Result Bake(BuildResult level, MapData map)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var r = new Result { Settings = SettingsFor(map) };
            if (level.Is2D) return r;
            var sources = Collect(level.Root);
            r.Sources = sources.Count;
            var old = level.Root.transform.Find("Navigation");
            if (old != null) { if (Application.isPlaying) Object.Destroy(old.gameObject); else Object.DestroyImmediate(old.gameObject); }
            var nav = new GameObject("Navigation");
            nav.transform.SetParent(level.Root.transform, false);

            if (level.CubeFaces.Count == 0)
            {
                var b = MapSceneBuilder.MeasureBounds(level.Root); b.Expand(2f);
                r.Surfaces.Add(Surface(nav, "Surface", r.Settings, sources, b, Vector3.zero, Quaternion.identity));
            }
            else
            {
                float edge = (float)(map.CubeWorld.SlotsPerFace * map.CubeWorld.SlotSize);
                foreach (var f in level.CubeFaces)
                    r.Surfaces.Add(Surface(nav, "Surface_" + f.name, r.Settings, sources, new Bounds(new Vector3(0, 1.5f, 0), new Vector3(edge, 5f, edge)), f.transform.position, f.transform.rotation));
                r.Links = Seams(nav, level, map);
            }
            r.Seconds = sw.Elapsed.TotalSeconds;
            return r;
        }

        private static NavMeshSurface Surface(GameObject parent, string name, NavMeshBuildSettings s, List<NavMeshBuildSource> src, Bounds local, Vector3 pos, Quaternion rot)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent.transform, false);
            g.transform.SetPositionAndRotation(pos, rot);
            var surface = g.AddComponent<NavMeshSurface>();
            surface.agentTypeID = 0;
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            var data = NavMeshBuilder.BuildNavMeshData(s, src, local, pos, rot);
            if (data == null) throw new System.InvalidOperationException("NavMesh bake returned no data for " + name + ".");
            data.name = "NavMesh_" + name;
            surface.RemoveData();
            surface.navMeshData = data;
            surface.AddData();
            return surface;
        }

        private static List<NavMeshBuildSource> Collect(GameObject root)
        {
            Physics.SyncTransforms();
            var markups = new List<NavMeshBuildMarkup>();
            foreach (var m in root.GetComponentsInChildren<NavMeshModifier>())
                markups.Add(new NavMeshBuildMarkup { root = m.transform, overrideArea = m.overrideArea, area = m.area, ignoreFromBuild = m.ignoreFromBuild, applyToChildren = m.applyToChildren });
            var list = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(root.transform, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, list);
            foreach (var v in root.GetComponentsInChildren<NavMeshModifierVolume>())
                list.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, transform = Matrix4x4.TRS(v.transform.TransformPoint(v.center), v.transform.rotation, Vector3.one), size = v.size, area = v.area });
            foreach (var w in root.GetComponentsInChildren<WorldStudioNavBlocker>())
            {
                if (w.boxes != null && w.boxes.Length > 0)
                {
                    for (int i = 0; i + 1 < w.boxes.Length; i += 2) list.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, transform = w.transform.localToWorldMatrix * Matrix4x4.Translate(w.boxes[i]), size = w.boxes[i + 1], area = MapSceneBuilder.NotWalkable });
                    continue;
                }
                list.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = w.GetComponent<MeshFilter>().sharedMesh, transform = w.transform.localToWorldMatrix, area = MapSceneBuilder.NotWalkable });
            }
            return list;
        }

        /// <summary>NavMeshLinks over the cube edges where two slots of different faces are connected.</summary>
        private static int Seams(GameObject nav, BuildResult level, MapData map)
        {
            var c = map.CubeWorld; float size = (float)c.SlotSize;
            var by = new Dictionary<string, CubeSlot>();
            foreach (var s in c.Slots) by[s.Id] = s;
            int n = 0;
            foreach (var s in c.Slots)
                for (int k = 0; k < 4; k++)
                {
                    CubeSlot o;
                    if (s.Linked == null || s.Linked[k] == 0 || !by.TryGetValue(s.Neighbors[k], out o) || o.Face <= s.Face) continue;
                    Vector3 a = s.Position.V(), b = o.Position.V();
                    float inset = size / 2 - (float)map.Player.CharacterRadius * 2.5f;
                    var g = new GameObject("Seam_" + s.Id + "_" + o.Id);
                    g.transform.SetParent(nav.transform, false);
                    var l = g.AddComponent<NavMeshLink>();
                    l.agentTypeID = 0;
                    l.startPoint = a + Vector3.ProjectOnPlane(b - a, s.Normal.V()).normalized * inset;
                    l.endPoint = b + Vector3.ProjectOnPlane(a - b, o.Normal.V()).normalized * inset;
                    l.width = 0; l.bidirectional = true;
                    l.UpdateLink();
                    n++;
                }
            return n;
        }

        public static float TotalArea()
        {
            var t = NavMesh.CalculateTriangulation(); float a = 0;
            for (int i = 0; i + 2 < t.indices.Length; i += 3)
                a += Vector3.Cross(t.vertices[t.indices[i + 1]] - t.vertices[t.indices[i]], t.vertices[t.indices[i + 2]] - t.vertices[t.indices[i]]).magnitude * 0.5f;
            return a;
        }

        /// <summary>Segments above 1: a single NavMesh.CalculatePath (and so a NavMeshAgent) needs intermediate targets on this map.</summary>
        public struct PathCheck { public string Status; public int Segments; public float Length, StartOffset, EndOffset; public Vector3[] Corners; public Vec3? StopsAt { get { return Complete || Corners == null || Corners.Length == 0 ? (Vec3?)null : Corners[Corners.Length - 1].ToCore(); } } public bool Complete { get { return Status == "complete"; } } }

        /// <summary>status: complete | partial | invalid | no_navmesh_at_start | no_navmesh_at_target</summary>
        public static PathCheck Path(Vector3 from, Vector3 to, float search = 2f)
        {
            var r = new PathCheck();
            NavMeshHit a, b;
            var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
            if (!NavMesh.SamplePosition(from, out a, search, filter)) { r.Status = "no_navmesh_at_start"; return r; }
            if (!NavMesh.SamplePosition(to, out b, search, filter)) { r.Status = "no_navmesh_at_target"; return r; }
            r.StartOffset = Vector3.Distance(from, a.position); r.EndOffset = Vector3.Distance(to, b.position);
            // CalculatePath also returns true for partial paths: only the status counts. A search is cut off after a fixed number of polygons and
            // then ends "partial" in the middle of a large open map. Continue from there, and if that runs into a dead end, come from the other side.
            r.Corners = Chain(a.position, b.position, filter, out r.Status, out r.Segments);
            if (r.Status == "partial")
            {
                string s; int n; var back = Chain(b.position, a.position, filter, out s, out n);
                if (s == "complete") { System.Array.Reverse(back); r.Corners = back; r.Status = s; r.Segments = n; }
            }
            for (int i = 1; i < r.Corners.Length; i++) r.Length += Vector3.Distance(r.Corners[i - 1], r.Corners[i]);
            return r;
        }

        private static Vector3[] Chain(Vector3 at, Vector3 to, NavMeshQueryFilter filter, out string status, out int segments)
        {
            var p = new NavMeshPath(); var corners = new List<Vector3>(); float left = Vector3.Distance(at, to);
            for (segments = 1; ; segments++)
            {
                NavMesh.CalculatePath(at, to, filter, p);
                status = p.status == NavMeshPathStatus.PathComplete ? "complete" : p.status == NavMeshPathStatus.PathPartial ? "partial" : "invalid";
                var c = p.corners;
                for (int i = corners.Count > 0 ? 1 : 0; i < c.Length; i++) corners.Add(c[i]);
                if (p.status != NavMeshPathStatus.PathPartial || c.Length == 0 || segments >= 32) break;
                at = c[c.Length - 1]; float d = Vector3.Distance(at, to);
                if (d > left - 0.25f) break;
                left = d;
            }
            return corners.ToArray();
        }
    }
}
