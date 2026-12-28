using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter.EditorTools
{
    public sealed class ShotInfo
    {
        public string File { get; set; }
        public string View { get; set; }
        public double MeanLuminance { get; set; }
        /// <summary>Standard deviation of luminance; near zero means an empty picture.</summary>
        public double Contrast { get; set; }
        /// <summary>Share of pure magenta pixels (missing shaders).</summary>
        public double MagentaShare { get; set; }
        /// <summary>One render of this size including read-back. Draw calls are measured by the play-mode test: the editor's statistics stay at zero in batch mode.</summary>
        public double RenderMs { get; set; }
    }

    /// <summary>Renders the map's own camera view to PNG. Needs a graphics device, so not with -nographics.</summary>
    public static class SceneShots
    {
        public static List<ShotInfo> Take(MapData map, BuildResult level, string dir, int width = 1280, int height = 720, int maxTargets = 6)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) throw new InvalidOperationException("Screenshots need a graphics device: do not pass -nographics.");
            Directory.CreateDirectory(dir);
            var list = new List<ShotInfo>();
            bool async = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            var go = new GameObject("ShotCamera") { hideFlags = HideFlags.HideAndDontSave };
            float shadow = UniversalRenderPipeline.asset != null ? UniversalRenderPipeline.asset.shadowDistance : 0;
            bool fog = RenderSettings.fog;
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
                cam.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                MapSceneBuilder.ConfigureCamera(cam, map);
                float tall = (float)map.Player.CharacterHeight;
                Action<string, string> snap = (file, view) => list.Add(Render(cam, Path.Combine(dir, file + ".png"), view, width, height));
                Vector3 pos; Quaternion rot; var used = new HashSet<string>();

                if (map.CubeWorld != null)
                {
                    Vector3 s = map.Spawn.V(), up = Nearest(map, map.Spawn).Normal.V(), side = Vector3.Cross(up, Mathf.Abs(up.x) > 0.5f ? Vector3.forward : Vector3.right).normalized;
                    float d = (float)map.CubeWorld.SlotSize;
                    go.transform.position = s + up * d * 0.7f - side * d * 1.1f; go.transform.rotation = Quaternion.LookRotation(s + side * d * 0.3f - go.transform.position, up);
                    snap("00_spawn", "spawn");
                }
                else
                {
                    WorldStudioCameraRig.Pose(map.Camera, level.Is2D, tall, Conv.ToScene(map, map.Spawn), MapSceneBuilder.SpawnYaw(map), out pos, out rot);
                    go.transform.SetPositionAndRotation(pos, rot);
                    snap("00_spawn", "spawn");
                    int n = 1;
                    Action<string, Vec3, float> target = (name, at, back) =>
                    {
                        if (n > maxTargets || !used.Add(name)) return;
                        Vector3 p = Conv.ToScene(map, at); float yaw = 0;
                        if (!level.Is2D)
                        {
                            Vector3 from = map.Spawn.V() - p; from.y = 0;
                            from = from.sqrMagnitude < 1 ? Vector3.back : from.normalized;
                            if (map.Grid == null && back > 0) { Open(p, from, back, tall, out pos, out rot); go.transform.SetPositionAndRotation(pos, rot); snap(n.ToString("00") + "_" + EditorBackend.Safe(name), name); n++; return; }
                            Vector3 stand = p + from * back;
                            RaycastHit hit; // stand inside the room, not in its wall
                            if (back > 0 && Physics.Raycast(p + Vector3.up * tall, from, out hit, back)) stand = p + from * Mathf.Max(0, hit.distance - 1f);
                            if (map.Camera.Type == "third_person" || map.Camera.Type == "first_person") { yaw = Mathf.Atan2(-from.x, -from.z) * Mathf.Rad2Deg; p = stand; }
                        }
                        WorldStudioCameraRig.Pose(map.Camera, level.Is2D, tall, p, yaw, out pos, out rot);
                        go.transform.SetPositionAndRotation(pos, rot);
                        snap(n.ToString("00") + "_" + EditorBackend.Safe(name), name); n++;
                    };
                    if (map.Grid != null) foreach (var g in map.Graph.Nodes) if (g.Role == Roles.Boss || g.Role == Roles.Landmark) target(g.Role + "_" + g.Id, g.Center, Mathf.Min(10f, (float)Math.Sqrt(Math.Max(16, g.Area)) * 0.4f));
                    foreach (var q in map.Placements) if (q.Kind == Kinds.Landmark) target(q.Id, q.Position, Mathf.Max(12f, (float)q.Height * 1.6f));
                    foreach (string role in new[] { Roles.Shop, Roles.Treasure, Roles.Combat, Roles.Goal }) { var g = map.Graph.First(role); if (g != null) target(role + "_" + g.Id, g.Center, 5f); }
                }
                Overview(cam, map, level);
                snap("99_overview", "overview");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                ShaderUtil.allowAsyncCompilation = async; RenderSettings.fog = fog;
                if (UniversalRenderPipeline.asset != null) UniversalRenderPipeline.asset.shadowDistance = shadow;
            }
            return list;
        }

        /// <summary>Free view of an outdoor object: tries eight directions, starting on the player's side, and takes the one with the fewest things in the way.</summary>
        private static void Open(Vector3 p, Vector3 from, float back, float tall, out Vector3 pos, out Quaternion rot)
        {
            int least = int.MaxValue; pos = p; Vector3 aim = p + Vector3.up * back * 0.3f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 dir = Quaternion.Euler(0, (i % 2 == 0 ? 1 : -1) * (i + 1) / 2 * 45, 0) * from, at = p + dir * back * 1.25f; RaycastHit hit;
                at.y = (Physics.Raycast(at + Vector3.up * 200, Vector3.down, out hit, 500) ? hit.point.y : p.y); at.y = Mathf.Max(at.y, p.y - back * 0.3f) + tall * 1.6f;
                int block = 0;
                foreach (var h in Physics.SphereCastAll(at, 1.2f, (aim - at).normalized, Vector3.Distance(at, aim) * 0.8f)) block += h.collider is TerrainCollider ? 5 : 1;
                if (Physics.CheckSphere(at, 1.5f)) block += 3;
                if (block < least) { least = block; pos = at; }
            }
            rot = Quaternion.LookRotation(aim - pos);
        }

        private static CubeSlot Nearest(MapData m, Vec3 p) { CubeSlot b = m.CubeWorld.Slots[0]; foreach (var s in m.CubeWorld.Slots) if (Vec3.Distance(s.Position, p) < Vec3.Distance(b.Position, p)) b = s; return b; }

        private static void Overview(Camera cam, MapData map, BuildResult level)
        {
            RenderSettings.fog = false;
            Bounds b = MapSceneBuilder.MeasureBounds(level.Root);
            if (!level.Is2D && map.Terrain == null && map.CubeWorld == null && map.Graybox != null && map.Graybox.Count > 0)
            {
                // the structure only: some renderers have bounds far larger than what they draw
                b = new Bounds(map.Graybox[0].Center.V(), Vector3.zero); foreach (var g in map.Graybox) b.Encapsulate(new Bounds(g.Center.V(), g.Size.V()));
            }
            float aspect = 16f / 9f;
            if (level.Is2D)
            {
                cam.transform.SetPositionAndRotation(new Vector3(b.center.x, b.center.y, -30), Quaternion.identity);
                cam.orthographicSize = Mathf.Max(b.extents.y, b.extents.x / aspect) * 1.06f;
                return;
            }
            var rot = Quaternion.Euler(map.Terrain != null ? 38 : map.CubeWorld != null ? 32 : map.Platforms != null ? 40 : 58, 35, 0);
            cam.orthographic = false; cam.fieldOfView = 35;
            // fit all corners of the bounds into the view
            float dist = 0; float ty = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tx = ty * aspect;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)), v = Quaternion.Inverse(rot) * c;
                dist = Mathf.Max(dist, Mathf.Abs(v.x) / tx - v.z, Mathf.Abs(v.y) / ty - v.z);
            }
            cam.transform.SetPositionAndRotation(b.center - rot * Vector3.forward * dist * 1.03f, rot);
            cam.farClipPlane = Mathf.Max(1000, dist * 3);
            if (UniversalRenderPipeline.asset != null) UniversalRenderPipeline.asset.shadowDistance = dist + b.extents.magnitude;
        }

        private static ShotInfo Render(Camera cam, string file, string view, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var s = new ShotInfo { File = file.Replace('\\', '/'), View = view };
            try
            {
                cam.targetTexture = rt;
                cam.Render(); // first pass compiles shaders and uploads meshes
                var sw = System.Diagnostics.Stopwatch.StartNew();
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(false);
                s.RenderMs = Num.R(sw.Elapsed.TotalMilliseconds, 2);
                File.WriteAllBytes(file, tex.EncodeToPNG());
                var px = tex.GetPixels32(); double sum = 0, sq = 0; int mag = 0;
                foreach (var c in px) { double l = (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255; sum += l; sq += l * l; if (c.r > 240 && c.b > 240 && c.g < 20) mag++; }
                double m = sum / px.Length;
                s.MeanLuminance = Num.R(m); s.Contrast = Num.R(Math.Sqrt(Math.Max(0, sq / px.Length - m * m))); s.MagentaShare = Num.R((double)mag / px.Length);
            }
            finally { cam.targetTexture = null; RenderTexture.active = null; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(tex); }
            return s;
        }
    }
}
