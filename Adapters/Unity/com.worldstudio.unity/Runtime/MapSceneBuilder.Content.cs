using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WorldStudio.Core;
using Vignette = UnityEngine.Rendering.Universal.Vignette;

namespace WorldStudio.UnityAdapter
{
    public sealed partial class MapSceneBuilder
    {
        private sealed class Template { public GameObject Go; public float Height, Radius, UserScale; public bool Flat, Builtin; }
        private readonly Dictionary<string, Template> _templates = new Dictionary<string, Template>();
        private readonly PrimitiveProps _props = new PrimitiveProps();

        private Template GetTemplate(string kind, string type)
        {
            string key = kind + "/" + type;
            Template t;
            if (_templates.TryGetValue(key, out t)) return t;
            t = new Template { UserScale = 1 };
            if (_opt.Assets != null)
            {
                float s;
                t.Go = _opt.Assets.Resolve(new AssetRequest { Kind = kind, Type = type, Theme = _map.Theme, ArtStyle = _map.ArtStyle }, out s);
                t.UserScale = s > 0 ? s : 1;
            }
            if (t.Go == null)
            {
                string name = kind == type || string.IsNullOrEmpty(type) ? kind : kind + "_" + type;
                GameObject go;
                if (_res.Is2D)
                {
                    go = new GameObject(name);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = _tiles.Icon(kind, type);
                    sr.sharedMaterial = _mats.Sprite();
                    sr.sortingOrder = 10;
                    t.Height = 1; t.Radius = 0.5f;
                }
                else
                {
                    PropShape shape = _props.Build(kind, type);
                    var mesh = shape.Mesh.ToMesh(name, false);
                    _backend.Own(mesh, "Meshes", "prop_" + name);
                    go = new GameObject(name);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = shape.Flat ? _mats.PaletteFlat() : _mats.Palette();
                    r.shadowCastingMode = shape.NoShadow ? ShadowCastingMode.Off : ShadowCastingMode.On;
                    t.Height = shape.Height; t.Radius = shape.Radius; t.Flat = shape.Flat;
                }
                t.Builtin = true;
                t.Go = _backend.MakeTemplate(go, name, _root);
            }
            _templates[key] = t;
            return t;
        }

        private void BuildPlacements()
        {
            if (_map.Placements == null) return;
            var groups = new Dictionary<string, Transform>();
            var parent = Child(_root, "Placements");
            var puzzleOf = new Dictionary<string, string>();
            foreach (var p in _map.Placements)
            {
                Transform g;
                if (!groups.TryGetValue(p.Kind, out g)) groups[p.Kind] = g = Child(parent, p.Kind);
                Template t = GetTemplate(p.Kind, p.Type ?? p.Kind);
                GameObject go = _backend.Spawn(t.Go, g);
                go.name = p.Id ?? p.Kind;
                if (!t.Builtin && _mats.Look != null)
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { var own = r.sharedMaterials; for (int i = 0; i < own.Length; i++) own[i] = _mats.Restyle(own[i]); r.sharedMaterials = own; }
                go.SetActive(true);
                var tr = go.transform;
                tr.localPosition = Conv.ToScene(_map, p.Position);
                Vector3 scale = Vector3.one * ((float)p.Scale * t.UserScale);
                if (_res.Is2D)
                {
                    float cell = (float)_map.Grid.CellSize;
                    if (t.Builtin) scale = Vector3.one * cell * (p.Kind == Kinds.Boss ? 2f : 1f);
                    if (_map.Grid.Plane == "xz") tr.localPosition += Vector3.down * cell * 0.5f; // icons have their pivot at the feet
                }
                else
                {
                    tr.localRotation = UpAt(p.Position) * Quaternion.Euler(0, (float)p.Yaw, 0);
                    if (t.Builtin && !t.Flat && p.Height > 0)
                    {
                        float sy = (float)p.Height / t.Height;
                        // squat creatures get their real width rather than the height of a person
                        if (p.Kind == Kinds.Enemy && p.Radius > 0) sy = Mathf.Min(sy, (float)p.Radius / t.Radius * 1.5f);
                        float sr = p.Radius > 0 ? Mathf.Clamp((float)p.Radius / t.Radius, sy * 0.65f, sy * 1.5f) : sy;
                        scale = new Vector3(sr, sy, sr);
                    }
                    else if (t.Builtin && t.Flat && p.Radius > 0) scale = Vector3.one * Mathf.Clamp((float)p.Radius / t.Radius, 0.3f, 6f);
                }
                tr.localScale = scale;

                if (p.Blocks && p.Radius > 0) AddBlocker(go, p, scale);
                var m = go.AddComponent<WorldStudioMarker>();
                m.id = p.Id; m.kind = p.Kind; m.type = p.Type; m.room = p.Room; m.reference = p.Ref; m.notes = p.Notes;
                m.radius = (float)p.Radius; m.height = (float)p.Height; m.blocks = p.Blocks;
                if (p.Params != null) foreach (var kv in p.Params) m.parameters.Add(new NamedValue { name = kv.Key, value = kv.Value });
                _backend.Finished(go);
            }
        }

        private void AddBlocker(GameObject go, Placement p, Vector3 scale)
        {
            float r = (float)p.Radius, h = p.Height > 0 ? (float)p.Height : 2f;
            if (_res.Is2D)
            {
                var c2 = go.AddComponent<CircleCollider2D>();
                c2.radius = r / scale.x; c2.offset = new Vector2(0, r / scale.y);
                return;
            }
            // A capsule whose lower cap is below ground, so that the character meets a vertical wall and never climbs a rounded edge.
            var c = go.AddComponent<CapsuleCollider>();
            float s = Mathf.Max(scale.x, scale.z);
            c.radius = r / s;
            c.height = (h + r) / scale.y;
            c.center = new Vector3(0, (h - r) / 2 / scale.y, 0);
            var mod = go.AddComponent<Unity.AI.Navigation.NavMeshModifier>();
            mod.overrideArea = true; mod.area = NotWalkable;
        }

        /// <summary>Ground orientation: identity, except on cube worlds where up is the normal of the nearest slot.</summary>
        private Quaternion UpAt(Vec3 p)
        {
            if (_map.CubeWorld == null) return Quaternion.identity;
            CubeSlot best = null; double d = double.MaxValue;
            foreach (var s in _map.CubeWorld.Slots) { double k = Vec3.Distance(s.Position, p); if (k < d) { d = k; best = s; } }
            return best == null ? Quaternion.identity : Quaternion.FromToRotation(Vector3.up, best.Normal.V());
        }

        // ------------------------------------------------------------------ lighting

        private void BuildLighting()
        {
            var parent = Child(_root, "Lighting");
            var l = _map.Lighting ?? new LightingSetup { AmbientColor = new[] { 0.32, 0.35, 0.4 }, SunColor = new[] { 1.0, 0.95, 0.86 }, SunIntensity = 1.1, SunPitch = 50, SunYaw = -35, Saturation = 5, Contrast = 8, Vignette = 0.2, Bloom = 0.3 };
            bool interior = l.TimeOfDay == "interior" || l.TimeOfDay == "night" || (l.TimeOfDay == null && l.SunIntensity < 0.3);

            Color sunColor = Conv.FromLinear(l.SunColor, Color.white);
            var sg = new GameObject("Sun");
            sg.transform.SetParent(parent, false);
            sg.transform.localRotation = Quaternion.Euler((float)l.SunPitch, (float)l.SunYaw, 0);
            var sun = sg.AddComponent<Light>();
            sun.type = LightType.Directional; sun.color = sunColor; sun.intensity = (float)l.SunIntensity;
            sun.shadows = l.SunIntensity > 0.01 ? LightShadows.Soft : LightShadows.None;
            sun.shadowStrength = 0.9f;

            Color ambient = Conv.FromLinear(l.AmbientColor, new Color(0.5f, 0.52f, 0.56f));
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambient;
            RenderSettings.ambientEquatorColor = ambient * 0.85f;
            RenderSettings.ambientGroundColor = ambient * 0.55f;
            RenderSettings.sun = sun;
            Color fog = Conv.FromLinear(l.FogColor, ambient);
            RenderSettings.fog = l.FogDensity > 0;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = (float)l.FogDensity;
            RenderSettings.fogColor = fog;
            RenderSettings.skybox = _res.Is2D || interior ? null : _mats.Sky(fog.linear, Zenith(l), sunColor.linear, -sg.transform.forward);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; // no baked probe: avoid the black default cube map
            RenderSettings.reflectionIntensity = 0;

            var defs = new List<LightDef>(l.Lights ?? new List<LightDef>());
            if (defs.Count > _opt.MaxPointLights)
            {
                _res.Warnings.Add(defs.Count + " point lights in the map, only the " + _opt.MaxPointLights + " strongest were created.");
                var order = new List<KeyValuePair<int, LightDef>>();
                for (int i = 0; i < defs.Count; i++) order.Add(new KeyValuePair<int, LightDef>(i, defs[i]));
                order.Sort((a, b) => { int c = b.Value.Intensity.CompareTo(a.Value.Intensity); return c != 0 ? c : a.Key.CompareTo(b.Key); });
                defs.Clear();
                for (int i = 0; i < _opt.MaxPointLights; i++) defs.Add(order[i].Value);
            }
            int shadowed = 0;
            foreach (var d in defs)
            {
                var g = new GameObject(d.Id ?? "light");
                g.transform.SetParent(parent, false);
                g.transform.localPosition = _res.Is2D ? Conv.ToScene(_map, d.Position) + Vector3.back * 2 : d.Position.V();
                var p = g.AddComponent<Light>();
                p.type = LightType.Point; p.color = Conv.FromLinear(d.Color, new Color(1, 0.7f, 0.4f)); p.intensity = (float)d.Intensity; p.range = (float)d.Range;
                // six shadow faces per point light: keep a handful
                // and none in a stylized map: a lamp above a figure would cut its own pool of light into blocks
                p.shadows = d.Shadows && _mats.Look == null && shadowed++ < 4 ? LightShadows.Soft : LightShadows.None;
            }

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _backend.Own(profile, "Environment", "PostProcess");
            var tone = Add<Tonemapping>(profile); tone.mode.Override(_res.Is2D ? TonemappingMode.None : TonemappingMode.Neutral);
            var bloom = Add<Bloom>(profile); bloom.intensity.Override((float)l.Bloom); bloom.threshold.Override(1.05f); bloom.scatter.Override(0.6f);
            var vig = Add<Vignette>(profile); vig.intensity.Override(Mathf.Clamp01((float)l.Vignette)); vig.smoothness.Override(0.45f);
            var ca = Add<ColorAdjustments>(profile);
            ca.postExposure.Override((float)l.Exposure); ca.contrast.Override(Mathf.Clamp((float)l.Contrast, -100, 100)); ca.saturation.Override(Mathf.Clamp((float)l.Saturation, -100, 100));
            var vg = new GameObject("PostProcess");
            vg.transform.SetParent(parent, false);
            var vol = vg.AddComponent<Volume>();
            vol.isGlobal = true; vol.sharedProfile = profile;
        }

        private T Add<T>(VolumeProfile p) where T : VolumeComponent
        {
            var c = p.Add<T>(false);
            _backend.Own(c, "Environment/PostProcess", typeof(T).Name);
            return c;
        }

        private static Color Zenith(LightingSetup l)
        {
            Color c = l.TimeOfDay == "dusk" ? new Color(0.10f, 0.12f, 0.33f) : l.TimeOfDay == "dawn" ? new Color(0.20f, 0.30f, 0.56f) : new Color(0.12f, 0.30f, 0.66f);
            if (l.Weather == null || l.Weather == "clear") return c;
            Color grey = Conv.FromLinear(l.FogColor, Color.grey).linear; // overcast: the sky takes on the colour of the haze
            return Color.Lerp(c, grey * 0.8f, 0.65f);
        }

        // ------------------------------------------------------------------ camera

        private void BuildCamera()
        {
            var g = new GameObject("WorldStudio Camera");
            g.tag = "MainCamera";
            g.transform.SetParent(_root, false);
            var c = g.AddComponent<Camera>();
#if WORLDSTUDIO_AUDIO
            g.AddComponent<AudioListener>();
#endif
            c.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            ConfigureCamera(c, _map);
            var rig = g.AddComponent<WorldStudioCameraRig>();
            rig.type = _map.Camera.Type; rig.pitch = (float)_map.Camera.PitchDegrees; rig.yaw = (float)_map.Camera.YawDegrees; rig.distance = (float)_map.Camera.Distance;
            rig.fov = (float)_map.Camera.FovDegrees; rig.collision = _map.Camera.Collision; rig.is2D = _res.Is2D; rig.eyeHeight = (float)_map.Player.CharacterHeight * 0.92f;
            Vector3 pos; Quaternion rot;
            WorldStudioCameraRig.Pose(_map.Camera, _res.Is2D, (float)_map.Player.CharacterHeight, Conv.ToScene(_map, _map.Spawn), SpawnYaw(_map), out pos, out rot);
            g.transform.SetPositionAndRotation(pos, rot);
            _res.Camera = c;
        }

        public static void ConfigureCamera(Camera c, MapData map)
        {
            bool is2D = Conv.Is2D(map);
            c.fieldOfView = Mathf.Clamp((float)map.Camera.FovDegrees, 10, 110);
            c.nearClipPlane = 0.1f; c.farClipPlane = 1500;
            c.orthographic = is2D;
            if (is2D) c.orthographicSize = Mathf.Max(3f, (float)(map.Camera.Distance * Math.Tan(map.Camera.FovDegrees * Math.PI / 360)));
            bool sky = RenderSettings.skybox != null;
            c.clearFlags = sky ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            Color bg = is2D ? new Color(0.07f, 0.075f, 0.1f) : map.Lighting != null ? Conv.FromLinear(map.Lighting.FogColor, new Color(0.03f, 0.03f, 0.04f)) : new Color(0.55f, 0.65f, 0.75f);
            if (!sky && !is2D) bg *= 0.45f; // the void around an indoor level stays darker than its walls
            bg.a = 1; c.backgroundColor = bg;
        }

        /// <summary>Yaw that looks from the spawn along the first stretch of the intended route.</summary>
        public static float SpawnYaw(MapData map)
        {
            Vec3 to = map.Goal;
            if (map.Graph != null && map.Graph.CriticalPath != null && map.Graph.CriticalPath.Count > 1)
            {
                var n = map.Graph.Node(map.Graph.CriticalPath[1]);
                if (n != null) to = n.Center;
                foreach (var e in map.Graph.Edges)
                    if (e.Path != null && e.Path.Count > 1 && ((e.From == map.Graph.CriticalPath[0] && e.To == map.Graph.CriticalPath[1]) || (e.To == map.Graph.CriticalPath[0] && e.From == map.Graph.CriticalPath[1])))
                    { to = e.From == map.Graph.CriticalPath[0] ? e.Path[Math.Min(e.Path.Count - 1, 1)] : e.Path[Math.Max(0, e.Path.Count - 2)]; if (Vec3.DistanceXZ(to, map.Spawn) < 1) to = n != null ? n.Center : map.Goal; }
            }
            Vec3 d = to - map.Spawn;
            return d.LengthXZ() < 0.01 ? 0 : Mathf.Atan2((float)d.X, (float)d.Z) * Mathf.Rad2Deg;
        }
    }
}
