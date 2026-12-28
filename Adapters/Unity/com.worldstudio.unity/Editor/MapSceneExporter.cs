using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter.EditorTools
{
    public sealed class ExportOptions
    {
        /// <summary>Replaces an earlier export of the same map. Refused for folders without our marker file.</summary>
        public bool Overwrite;
        public IAssetResolver Assets;
        public bool KeepOpen;
        public string OutputRoot = MapSceneExporter.DefaultRoot;
    }

    public sealed class ExportResult
    {
        public string Folder, ScenePath;
        public Scene Scene;
        public BuildResult Level;
        public NavBaker.Result Nav;
        public double BuildSeconds, NavSeconds, SaveSeconds;
        public int Assets, RuleTileCells, RuleTileMatches;
    }

    /// <summary>Turns a map into a new scene with its own folder of assets. Existing work is never overwritten silently.</summary>
    public static class MapSceneExporter
    {
        public const string DefaultRoot = "Assets/WorldStudio.Generated";
        public const string MarkerFile = "worldstudio.generated.json";

        public static ExportResult Export(MapData map, ExportOptions o = null)
        {
            o = o ?? new ExportOptions();
            if (GraphicsSettings.currentRenderPipeline == null) throw new InvalidOperationException("No render pipeline asset is assigned. Run 'World Studio > Set Up URP Project' (batch: -executeMethod WorldStudio.UnityAdapter.EditorTools.ProjectSetup.Run) first.");
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Leave play mode before exporting a scene.");
            var r = new ExportResult { Folder = PickFolder(map, o) };

            Scene previous = SceneManager.GetActiveScene(), scene;
            bool additive = !Application.isBatchMode;
            if (additive && string.IsNullOrEmpty(previous.path))
            {
                // Unity cannot add a scene next to an untitled one: ask, never discard.
                if (previous.isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new OperationCanceledException("Cancelled: the open scene has unsaved changes.");
                additive = !string.IsNullOrEmpty(SceneManager.GetActiveScene().path);
            }
            scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, additive ? NewSceneMode.Additive : NewSceneMode.Single);
            SceneManager.SetActiveScene(scene); // RenderSettings belong to the active scene
            bool ok = false;
            try
            {
                foreach (string sub in new[] { "Scenes", "Gameplay" }) Directory.CreateDirectory(r.Folder + "/" + sub);
                File.WriteAllText(r.Folder + "/" + MarkerFile, Json.Write(new Marker { MapHash = map.ContentHash(), Seed = map.Seed, MapType = map.MapType, LevelName = map.LevelName }));
                string mapPath = r.Folder + "/Gameplay/map.json";
                File.WriteAllText(mapPath, Json.Write(map));
                AssetDatabase.Refresh();

                var sw = System.Diagnostics.Stopwatch.StartNew();
                var backend = new EditorBackend(r.Folder);
                r.Level = MapSceneBuilder.Build(map, new BuildOptions { Backend = backend, Assets = o.Assets ?? (WorldStudioHooks.Assets != null ? WorldStudioHooks.Assets(map) : null) });
                r.Level.Info.map = AssetDatabase.LoadAssetAtPath<TextAsset>(mapPath);
                if (r.Level.Is2D) RuleTiles(map, r, backend);
                Flags(r.Level.Root);
                r.BuildSeconds = sw.Elapsed.TotalSeconds; sw.Restart();

                if (!r.Level.Is2D)
                {
                    r.Nav = NavBaker.Bake(r.Level, map);
                    Directory.CreateDirectory(r.Folder + "/Navigation");
                    foreach (var s in r.Nav.Surfaces) { AssetDatabase.CreateAsset(s.navMeshData, r.Folder + "/Navigation/" + s.navMeshData.name + ".asset"); EditorUtility.SetDirty(s); }
                }
                r.NavSeconds = sw.Elapsed.TotalSeconds; sw.Restart();

                r.Assets = backend.Assets;
                r.ScenePath = r.Folder + "/Scenes/" + EditorBackend.Safe(map.LevelName) + ".unity";
                AssetDatabase.SaveAssets();
                if (!EditorSceneManager.SaveScene(scene, r.ScenePath)) throw new IOException("Unity could not save " + r.ScenePath);
                r.SaveSeconds = sw.Elapsed.TotalSeconds;
                r.Scene = scene;
                ok = true;
            }
            finally
            {
                if (additive && (!ok || !o.KeepOpen))
                {
                    if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
            return r;
        }

        private sealed class Marker
        {
            public string CreatedBy { get; set; } = "com.worldstudio.unity";
            public string Note { get; set; } = "Generated folder. Deleting this file protects the folder from being overwritten.";
            public string LevelName { get; set; }
            public string MapType { get; set; }
            public long Seed { get; set; }
            public string MapHash { get; set; }
        }

        private static string PickFolder(MapData map, ExportOptions o)
        {
            string root = o.OutputRoot.TrimEnd('/');
            if (!root.StartsWith("Assets/")) throw new ArgumentException("Output root must be inside Assets/.");
            string name = root + "/" + EditorBackend.Safe(map.LevelName) + "_" + map.ContentHash().Substring(0, 8), path = name;
            if (o.Overwrite && Directory.Exists(name))
            {
                if (!File.Exists(name + "/" + MarkerFile)) throw new InvalidOperationException("Refusing to overwrite " + name + ": it has no " + MarkerFile + ", so it was not generated by World Studio.");
                if (!AssetDatabase.DeleteAsset(name)) throw new IOException("Could not delete " + name);
            }
            for (int i = 2; Directory.Exists(path); i++) path = name + "_" + i;
            Directory.CreateDirectory(path);
            return path;
        }

        private static void Flags(GameObject root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                var g = t.gameObject;
                if (g.GetComponent<Renderer>() == null && g.GetComponent<Terrain>() == null) continue;
                if (g.GetComponentInParent<WorldStudioDoor>() != null) continue;
                var m = g.GetComponentInParent<WorldStudioMarker>();
                if (m == null) GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic);
                // Repeated props are not batching-static: combining would duplicate their mesh and defeat instancing.
                else if (Kinds.IsDecoration(m.kind)) GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
            }
        }

        private static void RuleTiles(MapData map, ExportResult r, EditorBackend backend)
        {
            var art = r.Level.Tiles;
            var wall = RuleTileFactory.Wall(art); var floor = RuleTileFactory.Floor(art);
            Directory.CreateDirectory(r.Folder + "/Prefabs");
            AssetDatabase.CreateAsset(wall, r.Folder + "/Prefabs/RuleTile_Wall.asset");
            AssetDatabase.CreateAsset(floor, r.Folder + "/Prefabs/RuleTile_Floor.asset");
            RuleTileFactory.Compare(map.Grid, wall, r.Level.Tilemaps["Walls"], out r.RuleTileCells, out r.RuleTileMatches);
        }
    }
}
