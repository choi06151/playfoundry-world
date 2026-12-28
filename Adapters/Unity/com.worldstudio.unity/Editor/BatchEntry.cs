using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter.EditorTools
{
    /// <summary>
    /// Entry points for -batchmode -executeMethod. Each writes a JSON result and exits with
    /// 0 = done, 1 = failed (see "errors"), 2 = done but a check failed (see "problems").
    /// </summary>
    public static class BatchEntry
    {
        public sealed class BuildReport
        {
            public string Tool { get; set; } = "com.worldstudio.unity BuildFromMap";
            public string Unity { get; set; } = Application.unityVersion;
            public string GraphicsDevice { get; set; } = SystemInfo.graphicsDeviceName + " / " + SystemInfo.graphicsDeviceType;
            public bool Ok { get; set; }
            public List<string> Errors { get; set; } = new List<string>();
            public List<string> Problems { get; set; } = new List<string>();
            public List<string> Warnings { get; set; } = new List<string>();
            public string Map { get; set; }
            public string MapHash { get; set; }
            public string MapType { get; set; }
            public string LevelName { get; set; }
            public long Seed { get; set; }
            public string ScenePath { get; set; }
            public string SceneFile { get; set; }
            public string Folder { get; set; }
            public long FolderBytes { get; set; }
            public SceneCounts Counts { get; set; }
            /// <summary>Counts after the saved scene was loaded again from disk.</summary>
            public SceneCounts Reloaded { get; set; }
            public int Markers { get; set; }
            public int MarkersReloaded { get; set; }
            public int MissingAssetsReloaded { get; set; }
            public SpawnInfo Spawn { get; set; }
            public NavInfo Nav { get; set; }
            public int? RuleTileCells { get; set; }
            public int? RuleTileMatches { get; set; }
            public List<ShotInfo> Shots { get; set; }
            public SortedDictionary<string, double> Seconds { get; set; } = new SortedDictionary<string, double>(StringComparer.Ordinal);
        }

        /// <summary>-wsMap map.json -wsOut result.json [-wsShots dir] [-wsOverwrite] [-wsAssetRoot Assets/...]</summary>
        public static void BuildFromMap() { Main(o => Build(o, LoadMap(Need("-wsMap")), Path.GetFullPath(Need("-wsMap")))); }

        /// <summary>-wsSpec spec.json [-wsSeed n] and the arguments of BuildFromMap. Needs WorldStudioHooks.Generate.</summary>
        public static void BuildFromSpec()
        {
            Main(o => Build(o, WorldStudioHooks.GenerateOrThrow(File.ReadAllText(Need("-wsSpec")), Seed()), Path.GetFullPath(Need("-wsSpec"))));
        }

        private static void Main(Action<BuildReport> work)
        {
            var r = new BuildReport(); int code = 1; string stage = "arguments";
            try
            {
                Need("-wsOut");
                stage = "build";
                work(r);
                r.Ok = r.Problems.Count == 0; code = r.Ok ? 0 : 2;
            }
            catch (Exception e) { Debug.LogException(e); r.Errors.Add(stage + ": " + e.GetType().Name + ": " + e.Message); }
            Finish(r, code);
        }

        private static void Finish(object report, int code)
        {
            try { string f = Arg("-wsOut"); if (f != null) { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(f))); File.WriteAllText(f, Json.Write(report)); } }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            Debug.Log("[World Studio] exit code " + code);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        public static MapData LoadMap(string file)
        {
            var m = Json.Read<MapData>(File.ReadAllText(file));
            if (m == null || m.Format != "worldstudio.map") throw new InvalidOperationException(file + " is not a World Studio map.");
            return m;
        }

        private static void Build(BuildReport r, MapData map, string source) { Build(r, map, source, Has("-wsOverwrite"), Arg("-wsAssetRoot"), Arg("-wsShots")); }

        internal static ExportResult Build(BuildReport r, MapData map, string source, bool overwrite, string assetRoot, string shots, IAssetResolver assets = null)
        {
            r.Map = source.Replace('\\', '/'); r.MapHash = map.ContentHash(); r.MapType = map.MapType; r.LevelName = map.LevelName; r.Seed = map.Seed;
            var e = MapSceneExporter.Export(map, new ExportOptions { Overwrite = overwrite, KeepOpen = true, Assets = assets, OutputRoot = assetRoot ?? MapSceneExporter.DefaultRoot });
            r.ScenePath = e.ScenePath; r.Folder = e.Folder; r.SceneFile = Path.GetFullPath(e.ScenePath).Replace('\\', '/'); r.Warnings.AddRange(e.Level.Warnings);
            r.Seconds["build"] = Num.R(e.BuildSeconds, 3); r.Seconds["navmesh"] = Num.R(e.NavSeconds, 3); r.Seconds["save"] = Num.R(e.SaveSeconds, 3);
            if (e.Level.Is2D) { r.RuleTileCells = e.RuleTileCells; r.RuleTileMatches = e.RuleTileMatches; }
            r.Counts = LevelInspector.Count(e.Level.Root);
            r.Markers = e.Level.Root.GetComponentsInChildren<WorldStudioMarker>(true).Length;

            // Everything below runs on the scene as it was saved, not on the objects that were just built.
            bool is2D = e.Level.Is2D; var bake = e.Nav;
            EditorSceneManager.OpenScene(e.ScenePath, OpenSceneMode.Single);
            var info = UnityEngine.Object.FindFirstObjectByType<WorldStudioLevelInfo>();
            if (info == null) throw new InvalidOperationException("The saved scene has no level root.");
            var root = info.gameObject;
            r.Reloaded = LevelInspector.Count(root);
            r.MarkersReloaded = root.GetComponentsInChildren<WorldStudioMarker>(true).Length;
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true)) if (f.sharedMesh == null) r.MissingAssetsReloaded++;
            foreach (var x in root.GetComponentsInChildren<Renderer>(true)) if (x.sharedMaterial == null) r.MissingAssetsReloaded++;
            foreach (var t in root.GetComponentsInChildren<Terrain>(true)) if (t.terrainData == null || t.materialTemplate == null || t.terrainData.terrainLayers.Length == 0 || t.terrainData.alphamapTextureCount == 0) r.MissingAssetsReloaded++;
            if (r.MissingAssetsReloaded > 0) r.Problems.Add(r.MissingAssetsReloaded + " renderers lost their mesh or material after saving.");
            if (r.MarkersReloaded != r.Markers) r.Problems.Add("Markers after reload: " + r.MarkersReloaded + " of " + r.Markers + ".");

            var sw = System.Diagnostics.Stopwatch.StartNew();
            r.Spawn = LevelInspector.Spawn(map, is2D);
            r.Nav = LevelInspector.Nav(map, bake, is2D);
            r.Seconds["checks"] = Num.R(sw.Elapsed.TotalSeconds, 3); sw.Restart();
            if (!r.Spawn.CapsuleFree) r.Problems.Add("Player capsule overlaps at spawn: " + string.Join(", ", r.Spawn.Overlaps) + ".");
            if (!r.Spawn.GroundBelow) r.Problems.Add("No ground below the spawn point.");
            if (r.Nav.RequiredForGoal && !r.Nav.Goal.Complete) r.Problems.Add("NavMesh path spawn to goal: " + r.Nav.Goal.Status + ".");
            if (r.Nav.RequiredForGoal && map.CubeWorld == null && r.Nav.Incomplete.Count > 0) r.Problems.Add(r.Nav.Incomplete.Count + " node or enemy targets are not completely reachable, see nav.incomplete.");

            if (shots != null)
            {
                r.Shots = SceneShots.Take(map, new BuildResult { Root = root, Is2D = is2D }, shots);
                r.Seconds["shots"] = Num.R(sw.Elapsed.TotalSeconds, 3);
                foreach (var s in r.Shots)
                {
                    if (s.MagentaShare > 0.01) r.Problems.Add("Missing shader (magenta) in " + s.View + ".");
                    if (s.Contrast < 0.01) r.Problems.Add("Picture " + s.View + " is empty (contrast " + s.Contrast + ").");
                }
            }
            foreach (var f in new DirectoryInfo(e.Folder).GetFiles("*", SearchOption.AllDirectories)) r.FolderBytes += f.Length;
            return e;
        }

        // ------------------------------------------------------------------ determinism

        public sealed class DeterminismReport
        {
            public string Tool { get; set; } = "com.worldstudio.unity VerifyDeterminism";
            public string Runtime { get; set; } = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription + " / Unity " + Application.unityVersion;
            public bool Ok { get; set; }
            public List<string> Errors { get; set; } = new List<string>();
            public List<string> Problems { get; set; } = new List<string>();
            public string Spec { get; set; }
            public long? Seed { get; set; }
            /// <summary>MapData.ContentHash of every run.</summary>
            public List<string> ContentHashes { get; set; } = new List<string>();
            public string ContentHash { get; set; }
            /// <summary>Hash after JSON -> MapData -> JSON on this runtime; differs if number parsing or formatting is not stable.</summary>
            public string RoundTripHash { get; set; }
            public string Expected { get; set; }
            public bool? MatchesExpected { get; set; }
            /// <summary>-wsMap: byte comparison of this runtime's compact JSON with the given map file.</summary>
            public string ReferenceMapHash { get; set; }
            public string FirstDifference { get; set; }
            public List<double> SecondsPerRun { get; set; } = new List<double>();
        }

        /// <summary>
        /// -wsSpec spec.json -wsOut out.json [-wsSeed n] [-wsRepeat 2] [-wsExpect hash] [-wsMap reference.map.json] [-wsMapOut map.json]
        /// Runs WorldStudioHooks.Generate in this editor and compares content hashes. Exit code 2 = a hash differs.
        /// </summary>
        public static void VerifyDeterminism()
        {
            var r = new DeterminismReport(); int code = 1;
            try
            {
                Need("-wsOut");
                string file = Need("-wsSpec"), spec = File.ReadAllText(file); r.Spec = Path.GetFullPath(file).Replace('\\', '/');
                long seed = Seed(); if (seed >= 0) r.Seed = seed;
                int repeat = Math.Max(1, int.Parse(Arg("-wsRepeat") ?? "2", CultureInfo.InvariantCulture));
                MapData map = null;
                for (int i = 0; i < repeat; i++)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    map = WorldStudioHooks.GenerateOrThrow(spec, seed);
                    r.SecondsPerRun.Add(Num.R(sw.Elapsed.TotalSeconds, 3)); r.ContentHashes.Add(map.ContentHash());
                }
                r.ContentHash = r.ContentHashes[0];
                foreach (string h in r.ContentHashes) if (h != r.ContentHash) { r.Problems.Add("Two runs in the same process gave different maps."); break; }
                r.RoundTripHash = map.Clone().ContentHash();
                if (r.RoundTripHash != map.ContentHash()) r.Problems.Add("Reading and writing the map changes it on this runtime.");
                r.Expected = Arg("-wsExpect");
                if (r.Expected != null) { r.MatchesExpected = string.Equals(r.Expected, r.ContentHash, StringComparison.OrdinalIgnoreCase); if (r.MatchesExpected == false) r.Problems.Add("Content hash differs from the expected one."); }
                if (Arg("-wsMapOut") != null) File.WriteAllText(Arg("-wsMapOut"), Json.Write(map));
                string reference = Arg("-wsMap");
                if (reference != null)
                {
                    var o = LoadMap(reference); r.ReferenceMapHash = o.ContentHash();
                    string a = Json.WriteCompact(map), b = Json.WriteCompact(o);
                    if (a != b)
                    {
                        int k = 0; while (k < a.Length && k < b.Length && a[k] == b[k]) k++;
                        int from = Math.Max(0, k - 120);
                        r.FirstDifference = "offset " + k + ": here '" + a.Substring(from, Math.Min(180, a.Length - from)) + "' reference '" + b.Substring(from, Math.Min(180, b.Length - from)) + "'";
                        r.Problems.Add("Map differs from the reference map.");
                    }
                }
                r.Ok = r.Problems.Count == 0; code = r.Ok ? 0 : 2;
            }
            catch (Exception e) { Debug.LogException(e); r.Errors.Add(e.GetType().Name + ": " + e.Message); }
            Finish(r, code);
        }

        // ------------------------------------------------------------------ arguments

        public static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < a.Length; i++) if (string.Equals(a[i], name, StringComparison.OrdinalIgnoreCase)) return a[i + 1];
            return null;
        }
        internal static bool Has(string name) { foreach (string a in Environment.GetCommandLineArgs()) if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase)) return true; return false; }
        internal static string Need(string name) { string v = Arg(name); if (string.IsNullOrEmpty(v)) throw new ArgumentException("Missing argument " + name + "."); return v; }
        private static long Seed() { string s = Arg("-wsSeed"); return s == null ? -1 : long.Parse(s, CultureInfo.InvariantCulture); }
    }
}
