using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter.EditorTools
{
    /// <summary>Entry points the studio's command line and MCP server call. A result file is always written; exit code 0 = success, 1 = not.</summary>
    public static class BatchExport
    {
        public sealed class NavLine { public string From { get; set; } public string To { get; set; } public bool Complete { get; set; } public double Length { get; set; } public string Status { get; set; } /** <summary>Where an incomplete path ends.</summary> */ public Vec3? StopsAt { get; set; } /** <summary>Above 1: one NavMesh.CalculatePath call is cut off by the engine search limit; agents need intermediate targets.</summary> */ public int Segments { get; set; } }

        public sealed class Measures
        {
            public int Objects { get; set; }
            public int Renderers { get; set; }
            public int Triangles { get; set; }
            public int Materials { get; set; }
            public int UniqueMeshes { get; set; }
            public int Colliders { get; set; }
            public int Lights { get; set; }
            public int DrawCallsUnbatched { get; set; }
            public int DrawCallsInstanced { get; set; }
            public int Markers { get; set; }
            public double? NavmeshAreaM2 { get; set; }
            public bool SpawnCapsuleFree { get; set; }
            public bool SpawnGroundBelow { get; set; }
            public long FolderBytes { get; set; }
        }

        public sealed class Result
        {
            public bool Success { get; set; }
            public string Error { get; set; }
            /// <summary>Failed checks. The scene exists even when these make the export unsuccessful.</summary>
            public List<string> Problems { get; set; } = new List<string>();
            public string Evidence { get; set; } = "engine_measured";
            public string UnityVersion { get; set; } = Application.unityVersion;
            public string GraphicsDevice { get; set; } = SystemInfo.graphicsDeviceName + " / " + SystemInfo.graphicsDeviceType;
            public string LevelName { get; set; }
            public string MapType { get; set; }
            public string MapHash { get; set; }
            public string ScenePath { get; set; }
            public string Folder { get; set; }
            public string Package { get; set; }
            public long PackageBytes { get; set; }
            public double BuildSeconds { get; set; }
            public double NavSeconds { get; set; }
            public double SaveSeconds { get; set; }
            public int AssetCount { get; set; }
            public List<string> Warnings { get; set; } = new List<string>();
            /// <summary>Placement types that use a model from the asset catalogue; null without a catalogue.</summary>
            public List<string> CatalogTypesUsed { get; set; }
            /// <summary>Why walking alone does not decide this map; null when the NavMesh paths are binding.</summary>
            public string NavigationNotApplicable { get; set; }
            public List<NavLine> Navigation { get; set; } = new List<NavLine>();
            public Measures Measured { get; set; }
            public List<string> Screenshots { get; set; } = new List<string>();
        }

        /// <summary>-worldstudioMap map.json -worldstudioResult result.json [-worldstudioOverwrite] [-worldstudioPackage out.unitypackage] [-worldstudioShots folder] [-worldstudioCatalog asset_catalog.json]</summary>
        public static void Run()
        {
            var r = new Result();
            Finish(r, () =>
            {
                if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null) ProjectSetup.EnsureUrp();
                string file = Need("-worldstudioMap"); var map = BatchEntry.LoadMap(file);
                var b = new BatchEntry.BuildReport();
                r.LevelName = map.LevelName; r.MapType = map.MapType; r.MapHash = map.ContentHash();
                string catalogFile = Full(BatchEntry.Arg("-worldstudioCatalog"));
                var catalog = catalogFile == null ? null : ModelCatalog.Load(catalogFile, new HashSet<string>(map.Placements.Select(p => p.Type)));
                var e = BatchEntry.Build(b, map, Path.GetFullPath(file), BatchEntry.Has("-worldstudioOverwrite"), null, Full(BatchEntry.Arg("-worldstudioShots")), catalog);
                if (catalog != null) { r.Warnings.AddRange(catalog.Warnings); r.CatalogTypesUsed = catalog.Used.ToList(); }
                r.ScenePath = b.ScenePath; r.Folder = b.Folder; r.BuildSeconds = b.Seconds["build"]; r.NavSeconds = b.Seconds["navmesh"]; r.SaveSeconds = b.Seconds["save"];
                r.Warnings.AddRange(b.Warnings);
                r.AssetCount = AssetDatabase.FindAssets("", new[] { b.Folder }).Distinct().Count();
                var c = b.Counts;
                r.Measured = new Measures
                {
                    Objects = c.GameObjects, Renderers = c.Renderers, Triangles = c.Triangles, Materials = c.Materials, UniqueMeshes = c.UniqueMeshes, Colliders = c.Colliders, Lights = c.RealtimeLights,
                    DrawCallsUnbatched = c.DrawCallsUnbatched, DrawCallsInstanced = c.DrawCallsInstanced, Markers = b.Markers, SpawnCapsuleFree = b.Spawn.CapsuleFree, SpawnGroundBelow = b.Spawn.GroundBelow, FolderBytes = b.FolderBytes,
                    NavmeshAreaM2 = e.Level.Is2D ? (double?)null : b.Nav.AreaM2
                };
                Navigation(map, r, b.Nav);
                if (b.Shots != null) foreach (var s in b.Shots) r.Screenshots.Add(s.File);

                string package = Full(BatchEntry.Arg("-worldstudioPackage"));
                if (package != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(package));
                    AssetDatabase.ExportPackage(b.Folder, package, catalog != null && catalog.Used.Count > 0 ? ExportPackageOptions.Recurse | ExportPackageOptions.IncludeDependencies : ExportPackageOptions.Recurse); // catalogue models live outside the level folder
                    if (!File.Exists(package)) throw new IOException("Unity did not write " + package);
                    r.Package = package; r.PackageBytes = new FileInfo(package).Length;
                }
                // Blocked room centres are a warning as long as the goal can be reached; everything else in Problems is binding.
                foreach (string p in b.Problems) if (p.IndexOf("nav.incomplete", StringComparison.Ordinal) >= 0) r.Warnings.Add(p.Replace(", see nav.incomplete", "")); else r.Problems.Add(p);
                r.Error = r.Problems.Count > 0 ? string.Join(" ", r.Problems) : null;
            });
        }

        private static void Navigation(MapData map, Result r, NavInfo n)
        {
            r.NavigationNotApplicable = n.NotApplicable ?? (n.RequiredForGoal ? null : map.CubeWorld != null ? "Cube world: the route depends on how the slots are turned." : "Platform course: jumps connect the platforms, not the NavMesh.");
            if (n.NotApplicable != null) return;
            r.Navigation.Add(Line("goal", n.Goal));
            var critical = new HashSet<string>(map.Graph.CriticalPath ?? new List<string>());
            foreach (var g in map.Graph.Nodes)
            {
                if (!critical.Contains(g.Id) || g.Id == "goal") continue;
                var p = NavBaker.Path(map.Spawn.V(), g.Center.V());
                r.Navigation.Add(new NavLine { From = "spawn", To = g.Id, Complete = p.Complete, Length = Num.R(p.Length, 2), Status = p.Status, StopsAt = p.StopsAt, Segments = p.Segments });
            }
            // name every unreachable target, so the warning can be acted on
            foreach (var t in n.Incomplete)
                if (!r.Navigation.Any(l => l.To == t.Target)) r.Navigation.Add(Line(t.Target, t));
        }
        private static NavLine Line(string to, PathStatus p) { return new NavLine { From = "spawn", To = to, Complete = p.Complete, Length = p.Length, Status = p.Status, StopsAt = p.StopsAt, Segments = p.Segments }; }

        // ------------------------------------------------------------------ determinism

        public sealed class SpecHash { public string File { get; set; } public string MapHash { get; set; } public string MapType { get; set; } public bool RoundTripStable { get; set; } public double Seconds { get; set; } public string Error { get; set; } }
        public sealed class HashResult
        {
            public bool Success { get; set; }
            public string Error { get; set; }
            public string Runtime { get; set; } = "Unity " + Application.unityVersion + " " + (Type.GetType("Mono.Runtime") != null ? "Mono" : System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
            public string PipelineVersion { get; set; } = StudioPipeline.Version;
            public List<SpecHash> Maps { get; set; } = new List<SpecHash>();
        }

        /// <summary>-worldstudioSpecs folder -worldstudioResult result.json. Runs the core pipeline for every *.json; the caller compares map_hash with its own runtime.</summary>
        public static void VerifyDeterminism()
        {
            var r = new HashResult();
            Finish(r, () =>
            {
                string dir = Need("-worldstudioSpecs"); var files = Directory.GetFiles(dir, "*.json"); Array.Sort(files, StringComparer.Ordinal);
                if (files.Length == 0) throw new FileNotFoundException("No *.json in " + dir);
                foreach (string f in files)
                {
                    var h = new SpecHash { File = Path.GetFileName(f) }; r.Maps.Add(h); var sw = System.Diagnostics.Stopwatch.StartNew();
                    try { var m = CorePipeline.Generate(File.ReadAllText(f), -1); h.MapHash = m.ContentHash(); h.MapType = m.MapType; h.RoundTripStable = m.Clone().ContentHash() == h.MapHash; }
                    catch (Exception e) { h.Error = e.GetType().Name + ": " + e.Message; }
                    h.Seconds = Num.R(sw.Elapsed.TotalSeconds, 2);
                }
                var bad = r.Maps.Where(m => m.Error != null || !m.RoundTripStable).Select(m => m.File + ": " + (m.Error ?? "changes when written and read again")).ToList();
                if (bad.Count > 0) r.Error = string.Join("; ", bad);
            });
        }

        // ------------------------------------------------------------------ plumbing

        private static void Finish(object report, Action work)
        {
            var type = report.GetType(); var error = type.GetProperty("Error"); var success = type.GetProperty("Success"); int code = 1;
            try { Need("-worldstudioResult"); work(); success.SetValue(report, error.GetValue(report) == null); }
            catch (Exception e) { Debug.LogException(e); error.SetValue(report, e.GetType().Name + ": " + e.Message); success.SetValue(report, false); }
            try
            {
                string f = Full(BatchEntry.Arg("-worldstudioResult"));
                if (f != null) { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, Json.Write(report)); if ((bool)success.GetValue(report)) code = 0; }
            }
            catch (Exception e) { Debug.LogException(e); }
            Debug.Log("[World Studio] exit code " + code);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static string Need(string name) { return BatchEntry.Need(name); }
        private static string Full(string p) { return string.IsNullOrEmpty(p) ? null : Path.GetFullPath(p); }
    }
}
