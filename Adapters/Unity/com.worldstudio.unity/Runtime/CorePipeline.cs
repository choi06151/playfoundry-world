using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    /// <summary>
    /// Default binding of <see cref="WorldStudioHooks"/> to the generation core, in the editor and in players.
    /// A hook the host has already assigned is left alone.
    /// </summary>
    public static class CorePipeline
    {
        /// <summary>
        /// The studio's "Profiles" folder, used to resolve player_profile_ref and target_hardware_profile. The editor finds it by itself when the
        /// project lies inside a studio; players have none, so give them resolved specs (player_profile written out).
        /// </summary>
        public static string ProfilesFolder { get { return _profiles; } set { _profiles = value; _styles = false; } }
        private static string _profiles; private static bool _styles;
        private static readonly ConditionalWeakTable<MapData, LevelSpec> Specs = new ConditionalWeakTable<MapData, LevelSpec>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Bind()
        {
            if (WorldStudioHooks.Generate == null) WorldStudioHooks.Generate = Generate;
            if (WorldStudioHooks.Validate == null) WorldStudioHooks.Validate = m => Json.Write(Validate(m));
            if (WorldStudioHooks.NavGraph == null) WorldStudioHooks.NavGraph = m => NavFactory.For(m);
            foreach (string id in new[] { "greedy", "marching_cubes", "naive" }) VoxelMeshers.Register(new CoreVoxelMesher(id));
        }

        public static MapData Generate(string specJson, long seed)
        {
            LevelSpec spec = ReadSpec(specJson);
            if (seed >= 0) spec.Seed = seed;
            var r = StudioPipeline.Run(spec);
            if (r.Map == null) throw new InvalidOperationException(r.Message);
            if (!r.Success) Debug.LogWarning("[World Studio] " + r.Message);
            Specs.Remove(r.Map); Specs.Add(r.Map, spec);
            return r.Map;
        }

        /// <summary>Parses a spec and replaces references to profiles by their values.</summary>
        public static LevelSpec ReadSpec(string json)
        {
            var o = Json.Parse(json); o.Remove("$schema");
            var s = Json.ReadStrict<LevelSpec>(o.ToString());
            if (!_styles && ProfilesFolder != null)
            {
                string d = Path.Combine(ProfilesFolder, "ArtStyle");
                if (Directory.Exists(d)) foreach (string f in Directory.GetFiles(d, "*.json").OrderBy(f => f, StringComparer.Ordinal)) Styles.Register(Json.Read<StyleProfile>(File.ReadAllText(f)));
                _styles = true;
            }
            if (s.PlayerProfile == null && !string.IsNullOrEmpty(s.PlayerProfileRef)) s.PlayerProfile = Profile<PlayerProfile>("Player", s.PlayerProfileRef);
            if (s.PlayerProfile == null) s.PlayerProfile = new PlayerProfile();
            if (s.Performance == null) s.Performance = new PerformanceSpec();
            if (s.Performance.Budget == null && !string.IsNullOrEmpty(s.Performance.TargetHardwareProfile)) s.Performance.Budget = Profile<PerformanceBudget>("Performance", s.Performance.TargetHardwareProfile);
            return s;
        }

        private static T Profile<T>(string kind, string name)
        {
            if (name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || name.Contains("..")) throw new SpecException("Profile name '" + name + "' must be a plain name.");
            string f = ProfilesFolder == null ? null : Path.Combine(ProfilesFolder, kind, name + ".json");
            if (f == null || !File.Exists(f)) throw new SpecException("Profile '" + kind + "/" + name + "' not found" + (f == null ? ": no Profiles folder is known here" : " at " + f) + ". Use a resolved spec or set CorePipeline.ProfilesFolder.");
            return Json.Read<T>(File.ReadAllText(f));
        }

        public static QaReport Validate(MapData map)
        {
            LevelSpec spec;
            if (!Specs.TryGetValue(map, out spec)) spec = SpecOf(map);
            return MapValidator.Run(map, spec, !map.Placements.Any(p => Kinds.IsDecoration(p.Kind)));
        }

        /// <summary>Stand-in spec for a map whose own spec is unknown. Room counts are copied from the map, so the comparison with the spec says nothing.</summary>
        private static LevelSpec SpecOf(MapData m)
        {
            var s = new LevelSpec { LevelName = m.LevelName, MapType = m.MapType, Seed = m.Seed, ArtStyle = m.ArtStyle, Theme = m.Theme, PlayerProfile = m.Player, Camera = m.Camera };
            Func<string, int> n = r => m.Graph.Nodes.Count(k => k.Role == r);
            s.Layout.RoomCount = m.Graph.Nodes.Count; s.Layout.BossRoomCount = n(Roles.Boss); s.Layout.ShopCount = n(Roles.Shop); s.Layout.SecretRoomCount = n(Roles.Secret); s.Layout.TreasureRoomCount = n(Roles.Treasure);
            return s;
        }

        /// <summary>Greedy quads, marching cubes and naive faces of the core.</summary>
        private sealed class CoreVoxelMesher : IVoxelChunkMesher
        {
            private static readonly ConditionalWeakTable<VoxelWorld, VoxelVolume> Volumes = new ConditionalWeakTable<VoxelWorld, VoxelVolume>();
            public string Id { get; private set; }
            public CoreVoxelMesher(string id) { Id = id; }

            public void Build(VoxelWorld world, int cx, int cy, int cz, bool liquid, VoxelMesh o)
            {
                VoxelVolume v = Volumes.GetValue(world, w => VoxelVolume.From(w.Data));
                MeshData m = VoxelMesher.Build(Id, v, cx, cy, cz, liquid ? VoxelLayer.Water : VoxelLayer.Solid);
                double size = v.ChunkSize * v.VoxelSize, ox = v.Origin.X + cx * size, oy = v.Origin.Y + cy * size, oz = v.Origin.Z + cz * size;
                // Vertices are shared across materials by marching cubes; colours come from a swatch texture, so a triangle needs its own colour on all corners.
                var copy = new System.Collections.Generic.Dictionary<long, int>();
                for (int t = 0; t < m.Triangles.Length; t++)
                {
                    int i = m.Triangles[t], p = m.TrianglePalette[t / 3], k; long key = ((long)i << 16) | (uint)p;
                    if (!copy.TryGetValue(key, out k))
                    {
                        k = o.Vertices.Count; copy[key] = k;
                        o.Vertices.Add(new Vector3((float)(m.Vertices[3 * i] - ox), (float)(m.Vertices[3 * i + 1] - oy), (float)(m.Vertices[3 * i + 2] - oz)));
                        o.Normals.Add(new Vector3((float)m.Normals[3 * i], (float)m.Normals[3 * i + 1], (float)m.Normals[3 * i + 2]));
                        o.Palette.Add(p);
                    }
                    o.Triangles.Add(k);
                }
            }
        }
    }
}
