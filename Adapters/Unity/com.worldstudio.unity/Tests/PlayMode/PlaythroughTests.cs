using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter.Tests
{
    /// <summary>
    /// Loads a map (-wsMap file, or every *.json of -wsMap directory), builds it at runtime and walks it with a real character body.
    /// Measured facts go to -wsOut. The environment variables WS_MAP and WS_OUT work too.
    /// </summary>
    public sealed class PlaythroughTests
    {
        public sealed class Measured
        {
            public string Evidence { get; set; } = "engine_measured";
            public string Unity { get; set; } = Application.unityVersion;
            public string Map { get; set; }
            public string MapHash { get; set; }
            public string MapType { get; set; }
            public long Seed { get; set; }
            public double TimeStep { get; set; }
            public double BuildSeconds { get; set; }
            public double NavMeshSeconds { get; set; }
            public WorldStudioTestAgent.Report Agent { get; set; }
            /// <summary>Real milliseconds per simulated frame: scripts and physics only, batch mode draws nothing by itself.</summary>
            public SortedDictionary<string, double> FrameMs { get; set; }
            /// <summary>Real milliseconds of an explicit 1280x720 render from the player camera including read-back.</summary>
            public SortedDictionary<string, double> RenderMs { get; set; }
            /// <summary>Largest value seen in a frame with one such render (profiler counters, all passes including shadows).</summary>
            public SortedDictionary<string, double> RenderPeak { get; set; }
            public List<string> Warnings { get; set; }
            public string Error { get; set; }
        }

        private static string Arg(string name, string env)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < a.Length; i++) if (string.Equals(a[i], name, StringComparison.OrdinalIgnoreCase)) return a[i + 1];
            string v = Environment.GetEnvironmentVariable(env);
            return string.IsNullOrEmpty(v) ? null : v;
        }

        private static SortedDictionary<string, double> Stats(List<double> v)
        {
            if (v.Count == 0) return null;
            v.Sort(); double sum = 0; foreach (double d in v) sum += d;
            return new SortedDictionary<string, double>(StringComparer.Ordinal) { { "mean", Num.R(sum / v.Count, 3) }, { "p50", Num.R(v[v.Count / 2], 3) }, { "p95", Num.R(v[(int)((v.Count - 1) * 0.95)], 3) }, { "max", Num.R(v[v.Count - 1], 3) }, { "samples", v.Count } };
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator SpawnToGoal()
        {
            string path = Arg("-wsMap", "WS_MAP"), outFile = Arg("-wsOut", "WS_OUT");
            if (path == null) Assert.Ignore("No map given (-wsMap file or directory).");
            var files = Directory.Exists(path) ? new List<string>(Directory.GetFiles(path, "*.json")) : new List<string> { path };
            files.Sort(StringComparer.Ordinal);
            var all = new List<Measured>(); const float dt = 1f / 60f;
            Time.captureDeltaTime = dt;
            foreach (string file in files)
            {
                var m = new Measured { Map = Path.GetFullPath(file).Replace('\\', '/'), TimeStep = Num.R(dt) }; all.Add(m);
                var host = new GameObject("Level"); GameObject player = null; RenderTexture rt = null;
                var level = host.AddComponent<WorldStudioRuntimeLevel>(); level.buildOnStart = false;
                WorldStudioTestAgent agent = null;
                try
                {
                    var map = Json.Read<MapData>(File.ReadAllText(file));
                    m.MapHash = map.ContentHash(); m.MapType = map.MapType; m.Seed = map.Seed;
                    level.Build(map);
                    m.BuildSeconds = Num.R(level.Level.Seconds, 3); m.NavMeshSeconds = level.Nav != null ? Num.R(level.Nav.Seconds, 3) : 0; m.Warnings = level.Level.Warnings;
                    player = new GameObject("Player");
                    agent = player.AddComponent<WorldStudioTestAgent>(); agent.autoUpdate = false;
                    agent.Begin(map, level.Level.Root);
                    var rig = level.Level.Camera.GetComponent<WorldStudioCameraRig>(); rig.target = player.transform;
                }
                catch (Exception e) { m.Error = e.ToString(); Debug.LogWarning(e); }
                var counters = new SortedDictionary<string, ProfilerRecorder>(StringComparer.Ordinal);
                foreach (var c in new[] { "Draw Calls Count", "Batches Count", "SetPass Calls Count", "Triangles Count", "Shadow Casters Count" }) counters[c.Replace(" Count", "").Replace(' ', '_').ToLowerInvariant()] = ProfilerRecorder.StartNew(ProfilerCategory.Render, c);
                var peak = new SortedDictionary<string, double>(StringComparer.Ordinal); bool rendered = false;
                var frames = new List<double>(); var renders = new List<double>(); int n = 0;
                if (agent != null)
                {
                    rt = new RenderTexture(1280, 720, 24); var px = new Texture2D(1, 1, TextureFormat.RGB24, false);
                    double last = Time.realtimeSinceStartupAsDouble; bool skip = true;
                    while (!agent.Finished)
                    {
                        try { agent.Step(Time.deltaTime); } catch (Exception e) { m.Error = e.ToString(); break; }
                        yield return null;
                        double now = Time.realtimeSinceStartupAsDouble;
                        if (rendered) foreach (var c in counters) if (c.Value.Valid) { double v, o; v = c.Value.LastValue; if (!peak.TryGetValue(c.Key, out o) || v > o) peak[c.Key] = v; }
                        rendered = false;
                        if (!skip) frames.Add((now - last) * 1000);
                        skip = false;
                        if (++n % 60 == 0 && renders.Count < 60 && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                        {
                            var cam = level.Level.Camera; var sw = System.Diagnostics.Stopwatch.StartNew();
                            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt; px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = null; cam.targetTexture = null;
                            if (n > 60) renders.Add(sw.Elapsed.TotalMilliseconds); // the first one compiles shaders
                            skip = rendered = true; // do not count this frame
                        }
                        last = Time.realtimeSinceStartupAsDouble;
                    }
                    m.Agent = agent.Result; m.FrameMs = Stats(frames); m.RenderMs = Stats(renders); m.RenderPeak = peak.Count > 0 ? peak : null;
                    UnityEngine.Object.Destroy(px); UnityEngine.Object.Destroy(rt);
                }
                foreach (var c in counters.Values) c.Dispose();
                if (player != null) UnityEngine.Object.Destroy(player);
                level.Clear(); UnityEngine.Object.Destroy(host);
                if (outFile != null) File.WriteAllText(outFile, Json.Write(Directory.Exists(path) ? (object)all : m)); // after every map, so a crash loses nothing
                yield return null; yield return null;
            }
            Time.captureDeltaTime = 0;
            var bad = new List<string>();
            foreach (var m in all)
            {
                if (m.Error != null) bad.Add(m.Map + ": " + m.Error);
                else if (!m.Agent.Reached && !m.Agent.Failure.StartsWith("not_applicable")) bad.Add(m.Map + ": " + m.Agent.Failure);
            }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }
    }
}
