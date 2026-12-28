using System;
using UnityEngine;
using UnityEngine.Events;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    /// <summary>
    /// Builds a level in play mode or in a player: from a map JSON, or from a spec JSON through <see cref="WorldStudioHooks.Generate"/>.
    /// Regenerate() replaces the previous level and frees its meshes and materials.
    /// </summary>
    public sealed class WorldStudioRuntimeLevel : MonoBehaviour
    {
        [Tooltip("Finished map. Wins over the spec.")] public TextAsset mapJson;
        [Tooltip("Level spec, needs a bound generation hook.")] public TextAsset specJson;
        [Tooltip("Seed for spec based levels. Below zero = the spec's own seed.")] public long seed = -1;
        public bool buildOnStart = true;
        public bool bakeNavMesh = true;
        public bool createCamera = true;
        public WorldStudioAssetCatalog catalog;
        [Tooltip("Referencing the URP Lit, Terrain Lit and Sprite materials here keeps their shaders in player builds.")]
        public Material[] keepShaders;
        public UnityEvent onBuilt = new UnityEvent();

        /// <summary>Overrides the global hook for this component.</summary>
        public Func<string, long, MapData> Generator;
        public MapData Map { get; private set; }
        public BuildResult Level { get; private set; }
        public NavBaker.Result Nav { get; private set; }
        private RuntimeBackend _backend;

        private void Start() { if (buildOnStart && Level == null) Regenerate(); }
        private void OnDestroy() { Clear(); }

        /// <summary>Builds again with the current seed.</summary>
        public BuildResult Regenerate()
        {
            if (mapJson != null) return Build(Json.Read<MapData>(mapJson.text));
            if (specJson == null) throw new InvalidOperationException("WorldStudioRuntimeLevel needs a map JSON or a spec JSON.");
            MapData map = Generator != null ? Generator(specJson.text, seed) : WorldStudioHooks.GenerateOrThrow(specJson.text, seed);
            return Build(map);
        }

        public BuildResult Regenerate(long newSeed) { seed = newSeed; return Regenerate(); }

        public BuildResult Build(MapData map)
        {
            Clear();
            Map = map;
            _backend = new RuntimeBackend();
            Level = MapSceneBuilder.Build(map, new BuildOptions { Backend = _backend, Assets = catalog != null ? catalog : WorldStudioHooks.Assets != null ? WorldStudioHooks.Assets(map) : null, CreateCamera = createCamera }, transform);
            if (bakeNavMesh && !Level.Is2D) Nav = NavBaker.Bake(Level, map);
            foreach (string w in Level.Warnings) Debug.LogWarning("[World Studio] " + w, this);
            onBuilt.Invoke();
            return Level;
        }

        public void Clear()
        {
            if (Level != null && Level.Root != null)
            {
                Level.Root.SetActive(false); // colliders and NavMesh data are gone at once, not at the end of the frame
                if (Application.isPlaying) Destroy(Level.Root); else DestroyImmediate(Level.Root);
            }
            if (_backend != null) _backend.DestroyOwned();
            Level = null; Nav = null; _backend = null; Map = null;
        }
    }
}
