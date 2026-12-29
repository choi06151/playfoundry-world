using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.Rendering;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    /// <summary>
    /// Builds a level under one root object. Works at runtime and in the editor; never touches anything outside that root except
    /// RenderSettings of the active scene (fog, ambient, sky) when <see cref="BuildOptions.CreateLighting"/> is set.
    /// </summary>
    public sealed partial class MapSceneBuilder
    {
        public const int NotWalkable = 1;

        private readonly MapData _map;
        private readonly BuildOptions _opt;
        private readonly IBuildBackend _backend;
        private readonly StylePalette _style;
        private readonly MaterialLibrary _mats;
        private readonly BuildResult _res = new BuildResult();
        private Transform _root;

        private MapSceneBuilder(MapData map, BuildOptions options)
        {
            _map = map;
            _opt = options ?? new BuildOptions();
            _backend = _opt.Backend ?? (_opt.Backend = new RuntimeBackend());
            _style = StylePalette.For(map.Theme, map.ArtStyle);
            var look = Conv.Is2D(map) ? null : map.Look;
            if (look != null) _style.Apply(look);
            _mats = new MaterialLibrary(_style, _backend, look);
            _props.Look = look;
        }

        public static BuildResult Build(MapData map, BuildOptions options = null, Transform parent = null)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (map.Format != "worldstudio.map") throw new InvalidOperationException("Not a World Studio map (format = '" + map.Format + "').");
            if (map.FormatVersion == null || !map.FormatVersion.StartsWith("1.")) throw new InvalidOperationException("Map format " + map.FormatVersion + " is not supported by this adapter (needs 1.x).");
            var b = new MapSceneBuilder(map, options);
            try { return b.Run(parent); }
            catch
            {
                if (b._root != null) { if (Application.isPlaying) UnityEngine.Object.Destroy(b._root.gameObject); else UnityEngine.Object.DestroyImmediate(b._root.gameObject); }
                throw;
            }
        }

        private BuildResult Run(Transform parent)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            _res.Is2D = Conv.Is2D(_map);
            var root = new GameObject("WorldStudio_" + (string.IsNullOrEmpty(_map.LevelName) ? "Level" : _map.LevelName));
            _root = root.transform;
            if (parent != null) _root.SetParent(parent, false);
            _res.Root = root;

            if (_res.Is2D) BuildTilemap();
            else
            {
                BuildGraybox();
                if (_map.Terrain != null) BuildTerrain();
                if (_map.Voxels != null) BuildVoxels();
                if (_map.Platforms != null) BuildPlatforms();
                if (_map.CubeWorld != null) BuildCubeWorld();
                if (_mats.Look != null) BuildDressing();
            }
            BuildPlacements();
            if (_opt.CreateLighting) BuildLighting();
            if (_opt.CreateCamera) BuildCamera();

            var info = root.AddComponent<WorldStudioLevelInfo>();
            info.levelName = _map.LevelName; info.mapType = _map.MapType; info.theme = _map.Theme; info.artStyle = _map.ArtStyle; info.seed = _map.Seed;
            info.generatorId = _map.Generator != null ? _map.Generator.Id : null; info.generatorVersion = _map.Generator != null ? _map.Generator.Version : null;
            info.contentHash = _map.ContentHash();
            info.spawn = Conv.ToScene(_map, _map.Spawn); info.goal = Conv.ToScene(_map, _map.Goal);
            Vector3 lo = Conv.ToScene(_map, _map.BoundsMin), hi = Conv.ToScene(_map, _map.BoundsMax);
            info.bounds = new Bounds((lo + hi) / 2, hi - lo);
            if (info.bounds.size.sqrMagnitude < 0.01f) info.bounds = MeasureBounds(root);
            _res.Info = info;
            _res.Seconds = sw.Elapsed.TotalSeconds;
            return _res;
        }

        public static Bounds MeasureBounds(GameObject root)
        {
            var b = new Bounds(); bool any = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            foreach (var t in root.GetComponentsInChildren<Terrain>()) { var tb = new Bounds(t.transform.position + t.terrainData.size / 2, t.terrainData.size); if (!any) { b = tb; any = true; } else b.Encapsulate(tb); }
            return b;
        }

        /// <summary>Mesh buffer in the look of the level.</summary>
        private MeshBuf NewBuf(Slot? colour = null)
        {
            var b = new MeshBuf { Soft = _mats.Look != null }; if (b.Soft) b.Exaggeration = (float)_mats.Look.Exaggeration;
            if (colour.HasValue) b.PaletteUV = StylePalette.UV(colour.Value);
            return b;
        }

        private static Transform Child(Transform parent, string name)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            return g.transform;
        }

        private GameObject MeshObject(Transform parent, string name, Mesh mesh, Material mat, bool shadows = true)
        {
            _backend.Own(mesh, "Meshes", name);
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return g;
        }

        // ------------------------------------------------------------------ graybox

        private static bool Walkable(string kind) { return kind == "floor" || kind == "stair" || kind == "platform" || kind == "bridge"; }

        private void BuildGraybox()
        {
            if (_map.Graybox == null || _map.Graybox.Count == 0) { if (_map.Grid == null || _map.Grid.Doors == null) return; }
            var geo = Child(_root, "Geometry");
            bool ceilings = _opt.ShowCeilings ?? (_map.Camera.Type == "third_person" || _map.Camera.Type == "first_person");
            var groups = new SortedDictionary<string, List<GrayBox>>(StringComparer.Ordinal);
            var doors = new List<GrayBox>();
            foreach (var b in _map.Graybox)
            {
                if (b.Kind == "door") { doors.Add(b); continue; }
                if (b.Kind == "platform" && _map.Platforms != null) continue; // built from map.Platforms
                string kind = b.Kind == "platform" && b.Room != null && b.Room.StartsWith("bridge") ? "bridge" : b.Kind ?? "wall";
                string room = b.Room ?? "chunk_" + Mathf.FloorToInt((float)b.Center.X / _opt.ChunkSize) + "_" + Mathf.FloorToInt((float)b.Center.Z / _opt.ChunkSize);
                List<GrayBox> l;
                string key = room + "|" + kind;
                if (!groups.TryGetValue(key, out l)) groups[key] = l = new List<GrayBox>();
                l.Add(b);
            }
            var rooms = new Dictionary<string, Transform>();
            foreach (var g in groups)
            {
                string room = g.Key.Substring(0, g.Key.IndexOf('|')), kind = g.Key.Substring(room.Length + 1);
                Transform rt;
                if (!rooms.TryGetValue(room, out rt)) rooms[room] = rt = Child(geo, room);
                var buf = NewBuf();
                foreach (var b in g.Value) buf.WorldBox(b.Center.V(), b.Size.V(), (float)b.Yaw, MaterialLibrary.MetresPerTile, kind == "floor" || kind == "wall" || kind == "stair" || kind == "pillar");
                var go = MeshObject(rt, room + "_" + kind, buf.ToMesh(kind, true), _mats.Ground(kind));
                if (kind == "ceiling" && !ceilings) go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                BoxColliders(go, g.Value);
                if (!Walkable(kind))
                {
                    var m = go.AddComponent<NavMeshModifier>();
                    m.overrideArea = true; m.area = NotWalkable; m.applyToChildren = true;
                }
            }
            BuildDoors(geo, doors);
        }

        private static void BoxColliders(GameObject go, List<GrayBox> boxes)
        {
            foreach (var b in boxes)
            {
                var host = go;
                if (Math.Abs(b.Yaw) > 0.01)
                {
                    host = new GameObject("box");
                    host.transform.SetParent(go.transform, false);
                    host.transform.localPosition = b.Center.V();
                    host.transform.localRotation = Quaternion.Euler(0, (float)b.Yaw, 0);
                }
                var c = host.AddComponent<BoxCollider>();
                c.center = host == go ? b.Center.V() : Vector3.zero;
                c.size = b.Size.V();
            }
        }

        private void BuildDoors(Transform geo, List<GrayBox> boxes)
        {
            var group = Child(geo, "Doors");
            foreach (var b in boxes)
            {
                string kind = "door", requires = null;
                if (_map.Grid != null) foreach (var d in _map.Grid.Doors) if (d.Edge == b.Edge && d.Kind != "gate") { kind = d.Kind ?? kind; requires = requires ?? d.Requires; }
                var e = b.Edge != null ? _map.Graph.Edges.Find(x => x.Id == b.Edge) : null;
                if (e != null) { requires = requires ?? e.Requires; if (kind == "door" && (e.Kind == "locked" || e.Kind == "secret")) kind = e.Kind; }
                AddDoor(group, b.Center.V(), b.Size.V(), (float)b.Yaw, b.Edge, requires, kind, false);
            }
            // Gates have no solid in the map because they only close during an encounter.
            if (_map.Grid == null || _map.Grid.Doors == null) { DropIfEmpty(group); return; }
            var cells = new SortedDictionary<string, List<DoorCell>>(StringComparer.Ordinal);
            foreach (var d in _map.Grid.Doors)
            {
                if (d.Kind != "gate") continue;
                List<DoorCell> l;
                if (!cells.TryGetValue(d.Edge ?? "gate", out l)) cells[d.Edge ?? "gate"] = l = new List<DoorCell>();
                l.Add(d);
            }
            float cs = (float)_map.Grid.CellSize;
            const float h = 2.6f;
            foreach (var kv in cells)
                foreach (var run in Runs(kv.Value))
                {
                    int x0 = int.MaxValue, x1 = int.MinValue, y0 = int.MaxValue, y1 = int.MinValue;
                    foreach (var d in run) { x0 = Math.Min(x0, d.X); x1 = Math.Max(x1, d.X); y0 = Math.Min(y0, d.Y); y1 = Math.Max(y1, d.Y); }
                    Vector3 a = _map.Grid.World(x0, y0).V(), c = _map.Grid.World(x1, y1).V();
                    bool alongX = x1 - x0 >= y1 - y0;
                    AddDoor(group, new Vector3((a.x + c.x) / 2, Mathf.Min(a.y, c.y) + h / 2, (a.z + c.z) / 2),
                        new Vector3(alongX ? (x1 - x0 + 1) * cs : 0.25f, h, alongX ? 0.25f : (y1 - y0 + 1) * cs), 0, kv.Key, run[0].Requires, "gate", true);
                }
            DropIfEmpty(group);
        }

        /// <summary>Splits door cells of one edge into connected runs (an edge can have a gate at both ends).</summary>
        private static List<List<DoorCell>> Runs(List<DoorCell> cells)
        {
            var left = new List<DoorCell>(cells); var all = new List<List<DoorCell>>();
            while (left.Count > 0)
            {
                var run = new List<DoorCell> { left[0] }; left.RemoveAt(0);
                for (int i = 0; i < run.Count; i++)
                    for (int k = left.Count - 1; k >= 0; k--)
                        if (Math.Abs(left[k].X - run[i].X) + Math.Abs(left[k].Y - run[i].Y) <= 1) { run.Add(left[k]); left.RemoveAt(k); }
                all.Add(run);
            }
            return all;
        }

        private void AddDoor(Transform parent, Vector3 center, Vector3 size, float yaw, string edge, string requires, string kind, bool open)
        {
            var buf = NewBuf();
            string look = kind == "secret" ? "wall" : kind == "locked" ? "door_locked" : kind == "gate" ? "door_gate" : "door";
            if (kind == "gate")
            {
                bool x = size.x >= size.z; float len = x ? size.x : size.z; int bars = Mathf.Max(2, Mathf.RoundToInt(len / 0.35f));
                for (int i = 0; i < bars; i++) { float o = -len / 2 + (i + 0.5f) * len / bars; buf.WorldBox(new Vector3(x ? o : 0, 0, x ? 0 : o), new Vector3(0.1f, size.y, 0.1f), 0, MaterialLibrary.MetresPerTile, false); }
                foreach (float y in new[] { -size.y * 0.3f, size.y * 0.35f }) buf.WorldBox(new Vector3(0, y, 0), new Vector3(x ? len : 0.14f, 0.12f, x ? 0.14f : len), 0, MaterialLibrary.MetresPerTile, false);
            }
            else buf.WorldBox(Vector3.zero, size, 0, MaterialLibrary.MetresPerTile, false);
            string name = "door_" + (edge ?? "none") + "_" + parent.childCount;
            var go = MeshObject(parent, name, buf.ToMesh(name, true), _mats.Surface(look));
            go.transform.localPosition = center;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            go.AddComponent<BoxCollider>().size = size;
            var m = go.AddComponent<NavMeshModifier>(); m.ignoreFromBuild = true;
            var d = go.AddComponent<WorldStudioDoor>();
            d.edge = edge; d.requires = requires; d.kind = kind; d.startsOpen = open; d.travel = size.y + 0.05f;
            // An open gate stays visible in the editor, so that designers see where it is; it opens on Awake.
            if (open && Application.isPlaying) d.SetOpen(true);
        }

        private static void DropIfEmpty(Transform t)
        {
            if (t.childCount > 0) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(t.gameObject); else UnityEngine.Object.DestroyImmediate(t.gameObject);
        }

        // ------------------------------------------------------------------ dressing

        /// <summary>Rounded stones over the graybox (core, Dresser). Pictures only: no colliders, so walking is exactly as checked.</summary>
        private void BuildDressing()
        {
            var d = Dresser.Build(_map);
            foreach (string r in d.Dropped) _res.Warnings.Add("Dressing rule '" + r + "' left out: more than " + _mats.Look.DressingTriangles + " triangles.");
            if (_map.Terrain != null) _res.Warnings.Add("The ground of this map keeps the URP terrain shader; only what stands on it is stylized.");
            if (d.Pieces.Count == 0) return;
            var parent = Child(_root, "Dressing"); var bufs = new SortedDictionary<string, MeshBuf>(StringComparer.Ordinal);
            foreach (var p in d.Pieces)
            {
                string key = Mathf.FloorToInt((float)p.Center.X / _opt.ChunkSize) + "_" + Mathf.FloorToInt((float)p.Center.Z / _opt.ChunkSize) + "|" + p.Slot; MeshBuf b;
                if (!bufs.TryGetValue(key, out b)) bufs[key] = b = NewBuf();
                bool foot = p.Rule == "base" || p.Rule == "frame"; b.Add(p.Mesh(_map.Seed), p.Center.V(), (float)p.Yaw, (float)p.Shade, foot, !foot);
            }
            foreach (var kv in bufs)
            {
                string slot = kv.Key.Substring(kv.Key.IndexOf('|') + 1), name = "dress_" + kv.Key.Replace('|', '_');
                var go = MeshObject(parent, name, kv.Value.ToMesh(name, false), slot == "floor" ? _mats.Ground(slot) : _mats.Surface(slot));
            }
        }

        // ------------------------------------------------------------------ platforms

        private void BuildPlatforms()
        {
            var parent = Child(_root, "Platforms");
            foreach (var p in _map.Platforms)
            {
                string look = p.Kind == "start" || p.Kind == "checkpoint" || p.Kind == "goal" || p.Kind == "optional" ? "platform_" + p.Kind : "platform";
                Vector3 size = p.Size.V();
                var buf = NewBuf();
                buf.WorldBox(new Vector3(0, -size.y / 2, 0), size, 0, MaterialLibrary.MetresPerTile, false);
                // a darker keel makes height differences readable from above
                var keel = NewBuf(Slot.StoneDark);
                float kr = Mathf.Min(size.x, size.z) * 0.5f, kh = Mathf.Clamp(kr * 1.1f, 0.6f, 2.2f);
                keel.M = Matrix4x4.Translate(new Vector3(0, -size.y - kh, 0));
                keel.Prism(Vector3.zero, kr * 0.15f, kr * 0.85f, kh, 7);
                var go = MeshObject(parent, p.Id, buf.ToMesh(p.Id, true), _mats.Surface(look));
                go.transform.localPosition = p.Top.V();
                var c = go.AddComponent<BoxCollider>(); c.center = new Vector3(0, -size.y / 2, 0); c.size = size;
                MeshObject(go.transform, p.Id + "_keel", keel.ToMesh(p.Id + "_keel", false), _mats.Palette());
            }
        }

        // ------------------------------------------------------------------ terrain

        private void BuildTerrain()
        {
            var h = _map.Terrain;
            int n = h.Resolution;
            var parent = Child(_root, "Terrain");
            float side = (float)((n - 1) * h.Spacing);
            double top = Math.Max(1, h.MaxHeight);
            foreach (double v in h.Heights) top = Math.Max(top, v);

            var td = new TerrainData();
            _backend.Own(td, "Environment", "TerrainData");
            td.heightmapResolution = n;
            if (td.heightmapResolution != n) _res.Warnings.Add("Terrain resolution " + n + " is not 2^n+1; Unity uses " + td.heightmapResolution + " and heights are resampled.");
            int m = td.heightmapResolution;
            td.size = new Vector3(side, (float)top, side);
            var hs = new float[m, m];
            for (int z = 0; z < m; z++)
                for (int x = 0; x < m; x++)
                {
                    double v = m == n ? h.Heights[z * n + x] : h.Sample(h.Origin.X + x * side / (m - 1), h.Origin.Z + z * side / (m - 1)) - h.Origin.Y;
                    hs[z, x] = Mathf.Clamp01((float)(v / top));
                }
            td.SetHeights(0, 0, hs);

            // layers: biomes, then trail, river bed, cliff
            var names = new List<string>(h.BiomeNames ?? new List<string> { "grass" });
            int biomes = names.Count, trail = names.Count, river = trail + 1, cliff = trail + 2;
            names.Add("trail"); names.Add("river_gravel"); names.Add("cliff_rock");
            var layers = new TerrainLayer[names.Count];
            for (int i = 0; i < names.Count; i++)
            {
                layers[i] = new TerrainLayer { diffuseTexture = _mats.Ground(names[i], names[i] == "sea" ? _style.Natural("sand") : names[i] == "river" ? _style.Natural("gravel") : _style.Natural(names[i]), i == cliff ? 0.7f : 0.38f), tileSize = Vector2.one * (i == cliff ? 9f : 5f), smoothness = 0f, metallic = 0f };
                _backend.Own(layers[i], "Environment", "Layer_" + names[i]);
            }
            td.terrainLayers = layers;
            td.alphamapResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(n - 1), 16, 1024);
            int ar = td.alphamapResolution;
            var a = new float[ar, ar, names.Count];
            var w = new float[names.Count];
            for (int z = 0; z < ar; z++)
                for (int x = 0; x < ar; x++)
                {
                    // bilinear blend of the four surrounding samples keeps biome borders soft
                    float fx = (x + 0.5f) / ar * (n - 1), fz = (z + 0.5f) / ar * (n - 1);
                    int x0 = (int)fx, z0 = (int)fz; float tx = fx - x0, tz = fz - z0;
                    Array.Clear(w, 0, w.Length);
                    float tr = 0, rv = 0, st = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int sx = Math.Min(n - 1, x0 + (k & 1)), sz = Math.Min(n - 1, z0 + (k >> 1)), i = sz * n + sx;
                        float q = ((k & 1) == 0 ? 1 - tx : tx) * ((k >> 1) == 0 ? 1 - tz : tz);
                        w[h.Biomes != null ? Mathf.Clamp(h.Biomes[i], 0, biomes - 1) : 0] += q;
                        if (h.Trail != null && h.Trail[i] != 0) tr += q;
                        if (h.River != null && h.River[i] != 0) rv += q;
                        st += q * Mathf.InverseLerp(36, 50, (float)h.SlopeDegrees(sx, sz));
                    }
                    tr = Mathf.Clamp01(tr * 1.4f); rv = Mathf.Clamp01(rv * 1.6f) * (1 - tr); st *= (1 - tr) * (1 - rv);
                    float rest = (1 - tr) * (1 - rv) * (1 - st), sum = 0;
                    for (int i = 0; i < biomes; i++) w[i] *= rest;
                    w[trail] = tr; w[river] = rv; w[cliff] = st;
                    foreach (float v in w) sum += v;
                    for (int i = 0; i < w.Length; i++) a[z, x, i] = w[i] / sum;
                }
            td.SetAlphamaps(0, 0, a);

            var go = new GameObject("Ground");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = h.Origin.V();
            var t = go.AddComponent<Terrain>();
            t.terrainData = td;
            t.materialTemplate = _mats.Terrain();
            t.heightmapPixelError = 4;
            t.basemapDistance = 400;
            t.drawInstanced = SystemInfo.supportsInstancing;
            t.shadowCastingMode = ShadowCastingMode.On;
            go.AddComponent<TerrainCollider>().terrainData = td;
            t.Flush();

            BuildSea(parent, h, side);
            BuildRiver(parent, h);
        }

        /// <summary>River bed to water surface, the same constant as WorldStudio.Core.RiverCarver.Depth.</summary>
        public const float RiverDepth = 1.2f;

        private void BuildSea(Transform parent, HeightField h, float side)
        {
            double min = double.MaxValue;
            foreach (double v in h.Heights) min = Math.Min(min, v);
            if (h.WaterLevel <= min) return;
            var buf = NewBuf();
            const int k = 8;
            for (int z = 0; z < k; z++) for (int x = 0; x < k; x++)
                {
                    float s = side / k;
                    buf.Quad(new Vector3(x * s, 0, z * s), new Vector3(x * s, 0, (z + 1) * s), new Vector3((x + 1) * s, 0, (z + 1) * s), new Vector3((x + 1) * s, 0, z * s), Vector3.up);
                }
            var go = MeshObject(parent, "Sea", buf.ToMesh("Sea", false), _mats.Water(), false);
            go.transform.localPosition = h.Origin.V() + Vector3.up * (float)h.WaterLevel;
            var vol = new GameObject("DeepWater");
            vol.transform.SetParent(go.transform, false);
            float depth = (float)(h.WaterLevel - min) + 1f;
            var mv = vol.AddComponent<NavMeshModifierVolume>();
            mv.area = NotWalkable; mv.size = new Vector3(side, depth, side); mv.center = new Vector3(side / 2, -depth / 2 - (float)_map.Player.CharacterHeight * 0.3f, side / 2);
        }

        private void BuildRiver(Transform parent, HeightField h)
        {
            if (h.River == null) return;
            int n = h.Resolution;
            var s = new float[n * n]; bool any = false;
            for (int i = 0; i < s.Length; i++) { s[i] = h.River[i] != 0 ? (float)h.Heights[i] + RiverDepth : float.NaN; any |= h.River[i] != 0; }
            if (!any) return;
            for (int pass = 0; pass < 2; pass++)
            {
                var o = (float[])s.Clone();
                for (int z = 0; z < n; z++) for (int x = 0; x < n; x++)
                    {
                        if (!float.IsNaN(s[z * n + x])) continue;
                        float sum = 0; int c = 0;
                        for (int d = 0; d < 8; d++) { int q = x + Dirs.X8[d], r = z + Dirs.Y8[d]; if (q < 0 || r < 0 || q >= n || r >= n || float.IsNaN(s[r * n + q])) continue; sum += s[r * n + q]; c++; }
                        if (c > 0) o[z * n + x] = sum / c;
                    }
                s = o;
            }
            var verts = new List<Vector3>(); var tris = new List<int>(); var idx = new int[n * n];
            float sp = (float)h.Spacing, sea = (float)h.WaterLevel;
            for (int i = 0; i < s.Length; i++) { idx[i] = float.IsNaN(s[i]) ? -1 : verts.Count; if (idx[i] >= 0) verts.Add(new Vector3(i % n * sp, s[i], i / n * sp)); }
            for (int z = 0; z < n - 1; z++) for (int x = 0; x < n - 1; x++)
                {
                    int a = z * n + x, b = a + n, c = b + 1, d = a + 1;
                    if (idx[a] < 0 || idx[b] < 0 || idx[c] < 0 || idx[d] < 0) continue;
                    if (s[a] < sea && s[b] < sea && s[c] < sea && s[d] < sea) continue; // the sea plane covers it
                    tris.Add(idx[a]); tris.Add(idx[b]); tris.Add(idx[c]); tris.Add(idx[a]); tris.Add(idx[c]); tris.Add(idx[d]);
                }
            if (tris.Count == 0) return;
            var m = new Mesh { name = "River" };
            if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(verts); m.SetTriangles(tris, 0); m.RecalculateNormals(); m.RecalculateBounds();
            var go = MeshObject(parent, "River", m, _mats.Water(), false);
            go.transform.localPosition = h.Origin.V();
            go.AddComponent<WorldStudioNavBlocker>();
        }

        // ------------------------------------------------------------------ voxels

        private void BuildVoxels()
        {
            var parent = Child(_root, "Voxels");
            var world = new VoxelWorld(_map.Voxels);
            var v = _map.Voxels;
            var mesher = _opt.VoxelMesher ?? VoxelMeshers.Get(v.Mesher);
            if (_opt.VoxelMesher == null && mesher.Id != v.Mesher) _res.Warnings.Add("Voxel mesher '" + v.Mesher + "' is not registered; used '" + mesher.Id + "'.");
            var colors = new List<Color>(); var glow = new List<bool>();
            foreach (string p in v.Palette) { colors.Add(_style.Natural(p)); glow.Add(p.Contains("lava") || p.Contains("glow") || p.Contains("magma") || p.Contains("crystal")); }
            var mat = _mats.Swatches("Voxel", colors, glow);
            float size = (float)(v.ChunkSize * v.VoxelSize);
            for (int cy = 0; cy < v.ChunksY; cy++) for (int cz = 0; cz < v.ChunksZ; cz++) for (int cx = 0; cx < v.ChunksX; cx++)
                    {
                        string name = "chunk_" + cx + "_" + cy + "_" + cz;
                        Vector3 pos = v.Origin.V() + new Vector3(cx, cy, cz) * size;
                        var solid = new VoxelMesh();
                        mesher.Build(world, cx, cy, cz, false, solid);
                        if (solid.Triangles.Count > 0)
                        {
                            var m = ToMesh(solid, v.Palette.Count);
                            var go = MeshObject(parent, name, m, mat);
                            go.transform.localPosition = pos;
                            go.AddComponent<MeshCollider>().sharedMesh = m;
                            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.TwoSided; // normal bias opens gaps between the big merged faces otherwise
                        }
                        var water = new VoxelMesh();
                        mesher.Build(world, cx, cy, cz, true, water);
                        if (water.Triangles.Count > 0)
                        {
                            var go = MeshObject(parent, name + "_water", ToMesh(water, v.Palette.Count), _mats.Water(), false);
                            go.transform.localPosition = pos + Vector3.down * (0.12f * (float)v.VoxelSize);
                        }
                    }
            WaterVolumes(parent, world, v);
        }

        /// <summary>Keeps the NavMesh off the ground below water. Equal neighbouring columns share one box.</summary>
        private static void WaterVolumes(Transform parent, VoxelWorld w, VoxelData v)
        {
            var boxes = new List<Vector3>(); float s = (float)v.VoxelSize;
            for (int z = 0; z < w.SZ; z++)
            {
                int start = 0, lo = -1, hi = -1;
                for (int x = 0; x <= w.SX; x++)
                {
                    int a = -1, b = -1;
                    if (x < w.SX) for (int y = 0; y < w.SY; y++) { int c = w.Get(x, y, z); if (c != 0 && w.Liquid[c]) { if (a < 0) a = y; b = y; } }
                    if (a == lo && b == hi) continue;
                    if (lo >= 0) { boxes.Add(new Vector3((start + x) * 0.5f, (lo + hi + 1) * 0.5f, z + 0.5f) * s); boxes.Add(new Vector3(x - start, hi - lo + 1 + 0.4f, 1) * s); }
                    start = x; lo = a; hi = b;
                }
            }
            if (boxes.Count == 0) return;
            var g = Child(parent, "WaterVolumes");
            g.localPosition = v.Origin.V();
            g.gameObject.AddComponent<WorldStudioNavBlocker>().boxes = boxes.ToArray();
        }

        private static Mesh ToMesh(VoxelMesh s, int palette)
        {
            var m = new Mesh();
            if (s.Vertices.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            var uv = new List<Vector2>(s.Vertices.Count);
            foreach (int p in s.Palette) uv.Add(new Vector2((p + 0.5f) / Mathf.Max(1, palette), 0.5f));
            m.SetVertices(s.Vertices); m.SetUVs(0, uv); m.SetTriangles(s.Triangles, 0, true);
            if (s.Normals.Count == s.Vertices.Count) m.SetNormals(s.Normals); else m.RecalculateNormals();
            return m;
        }

        // ------------------------------------------------------------------ cube world

        private void BuildCubeWorld()
        {
            var parent = Child(_root, "CubeWorld");
            var c = _map.CubeWorld;
            float size = (float)c.SlotSize, thick = Mathf.Clamp(size * 0.06f, 0.4f, 2f), edge = c.SlotsPerFace * size;
            var pos = new Dictionary<string, Vector3>();
            foreach (var s in c.Slots) pos[s.Id] = s.Position.V();
            var faces = new Transform[6];
            var core = NewBuf(Slot.StoneDark);
            core.Box(Vector3.zero, Vector3.one * (edge - thick * 2f));
            MeshObject(parent, "Core", core.ToMesh("Core", false), _mats.Palette());

            foreach (var s in c.Slots)
            {
                Vector3 up = s.Normal.V().normalized;
                Vector3 fwd = Mathf.Abs(up.z) > 0.9f ? Vector3.up : Mathf.Abs(up.y) > 0.9f ? Vector3.forward : Vector3.up;
                Quaternion q = Quaternion.LookRotation(fwd, up);
                if (faces[s.Face] == null)
                {
                    faces[s.Face] = Child(parent, "Face_" + s.Face);
                    faces[s.Face].localRotation = q;
                    faces[s.Face].localPosition = up * edge / 2;
                    _res.CubeFaces.Add(faces[s.Face].gameObject);
                }
                var tile = NewBuf();
                Color biome = _style.Natural(s.Biome);
                var mat = _mats.Swatches("Biome_" + (s.Biome ?? "none"), new[] { biome, Color.Lerp(biome, Color.black, 0.35f), Color.Lerp(_style.Natural("path"), biome, 0.2f), _style[Slot.GlowDanger] }, new[] { false, false, false, true });
                Func<int, Vector2> uv = i => new Vector2((i + 0.5f) / 4, 0.5f);
                tile.PaletteUV = uv(0);
                tile.Box(new Vector3(0, -thick / 2, 0), new Vector3(size * 0.985f, thick, size * 0.985f));
                float pw = size * 0.16f, ph = 0.06f;
                bool hub = false;
                for (int k = 0; k < 4; k++)
                {
                    if (s.Sockets == null || s.Sockets[k] == 0) continue;
                    hub = true;
                    Vector3 to = Quaternion.Inverse(q) * Vector3.ProjectOnPlane(pos[s.Neighbors[k]] - s.Position.V(), up).normalized;
                    bool linked = s.Linked != null && s.Linked[k] == 1;
                    tile.PaletteUV = uv(2);
                    Vector3 mid = to * (size * 0.25f);
                    bool ax = Mathf.Abs(to.x) > 0.5f;
                    tile.Box(mid + Vector3.up * ph / 2, new Vector3(ax ? size * 0.5f : pw, ph, ax ? pw : size * 0.5f));
                    if (!linked)
                    {
                        tile.PaletteUV = uv(3); // broken connection
                        tile.Box(to * (size * 0.47f) + Vector3.up * 0.1f, new Vector3(ax ? size * 0.03f : pw, 0.2f, ax ? pw : size * 0.03f));
                    }
                }
                if (hub) { tile.PaletteUV = uv(2); tile.Prism(Vector3.zero, pw * 0.95f, pw * 0.95f, ph * 1.05f, 10); }
                Relief(tile, s, size, uv);
                var go = MeshObject(faces[s.Face], s.Id, tile.ToMesh(s.Id, false), mat);
                go.transform.position = _root.TransformPoint(s.Position.V());
                go.transform.rotation = _root.rotation * q;
                var bc = go.AddComponent<BoxCollider>(); bc.center = new Vector3(0, -thick / 2, 0); bc.size = new Vector3(size, thick, size);
                var cs = go.AddComponent<WorldStudioCubeSlot>();
                cs.slotId = s.Id; cs.biome = s.Biome; cs.face = s.Face; cs.u = s.U; cs.v = s.V; cs.sockets = s.Sockets; cs.neighbors = s.Neighbors; cs.hasCoreGate = s.HasCoreGate;
                Fences(go.transform, s, q, pos, size, up);
                if (s.HasCoreGate)
                {
                    var g = NewBuf(c.CoreOpen ? Slot.GlowGoal : Slot.GlowDanger);
                    g.Prism(new Vector3(0, 0.08f, 0), pw * 0.8f, pw * 0.8f, 0.05f, 20);
                    g.PaletteUV = StylePalette.UV(Slot.Stone);
                    for (int i = 0; i < 4; i++) g.Box(new Vector3((i & 1) == 0 ? -pw : pw, 1.6f, (i & 2) == 0 ? -pw : pw), new Vector3(0.6f, 3.2f, 0.6f));
                    MeshObject(go.transform, "CoreGate", g.ToMesh("CoreGate", false), _mats.Palette());
                }
            }
        }

        /// <summary>Slots without a connected path are separated by a fence, so that walking and the layout graph agree.</summary>
        private void Fences(Transform tile, CubeSlot s, Quaternion q, Dictionary<string, Vector3> pos, float size, Vector3 up)
        {
            if (s.Linked == null) return;
            var buf = NewBuf(); var boxes = new List<GrayBox>();
            for (int k = 0; k < 4; k++)
            {
                if (s.Linked[k] == 1) continue;
                Vector3 to = Quaternion.Inverse(q) * Vector3.ProjectOnPlane(pos[s.Neighbors[k]] - s.Position.V(), up).normalized;
                bool ax = Mathf.Abs(to.x) > 0.5f;
                const float t = 0.2f, h = 1.3f;
                Vector3 c = to * (size / 2 - t / 2) + Vector3.up * h / 2, sz = new Vector3(ax ? t : size, h, ax ? size : t);
                buf.WorldBox(c, sz, 0, MaterialLibrary.MetresPerTile, true);
                boxes.Add(new GrayBox { Center = c.ToCore(), Size = sz.ToCore() });
            }
            if (boxes.Count == 0) return;
            var go = MeshObject(tile, s.Id + "_fence", buf.ToMesh("fence", true), _mats.Surface("wall"));
            BoxColliders(go, boxes);
            var m = go.AddComponent<NavMeshModifier>(); m.overrideArea = true; m.area = NotWalkable; m.applyToChildren = true;
        }

        /// <summary>Low hills or blocks in the quadrants between the paths, so that each biome reads at a distance.</summary>
        private static void Relief(MeshBuf b, CubeSlot s, float size, Func<int, Vector2> uv)
        {
            var rng = new Rng((long)(Hash.Fnv64(s.Id + s.Biome) & 0x7fffffff));
            for (int i = 0; i < 4; i++)
            {
                float x = ((i & 1) == 0 ? -1 : 1) * size * (float)rng.Range(0.22, 0.34), z = ((i & 2) == 0 ? -1 : 1) * size * (float)rng.Range(0.22, 0.34), r = size * (float)rng.Range(0.05, 0.1);
                b.PaletteUV = uv(1);
                if (i % 2 == 0) b.Prism(new Vector3(x, 0, z), r, r * 0.35f, r * (float)rng.Range(0.6, 1.4), 6); else b.Box(new Vector3(x, r * 0.35f, z), new Vector3(r * 1.5f, r * 0.7f, r * 1.2f));
            }
        }
    }
}
