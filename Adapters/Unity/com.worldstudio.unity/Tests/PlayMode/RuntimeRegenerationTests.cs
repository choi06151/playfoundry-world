using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter.Tests
{
    /// <summary>
    /// Generates and rebuilds levels in play mode through the real core pipeline: same seed = same map, another seed = another map,
    /// nothing is left behind, NavMesh is there every time. -wsRegenOut writes the measured numbers.
    /// </summary>
    public sealed class RuntimeRegenerationTests
    {
        public sealed class Step
        {
            public string MapType { get; set; }
            public long Seed { get; set; }
            public string MapHash { get; set; }
            public double GenerateAndBuildSeconds { get; set; }
            public double BuildSeconds { get; set; }
            public double NavMeshSeconds { get; set; }
            public double NavMeshAreaM2 { get; set; }
            public int Objects { get; set; }
            public int LevelRoots { get; set; }
            public int Meshes { get; set; }
            public int Materials { get; set; }
            public int Textures { get; set; }
            public bool? GoalPathComplete { get; set; }
        }

        private static string Spec(string type)
        {
            var s = new LevelSpec { LevelName = "Regen_" + type, MapType = type, Seed = 5 };
            s.Generation.CandidateCount = 3; s.Generation.TopK = 1; s.Layout.RoomCount = 8;
            return Json.Write(s);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator SameSeedSameLevelAndNoLeaks()
        {
            var steps = new List<Step>();
            foreach (string type in new[] { MapTypes.Dungeon, MapTypes.Voxel, MapTypes.TilemapDungeon })
            {
                var host = new GameObject("RuntimeLevel"); var level = host.AddComponent<WorldStudioRuntimeLevel>();
                level.buildOnStart = false; level.specJson = new TextAsset(Spec(type));
                var run = new List<Step>(); int built = 0; level.onBuilt.AddListener(() => built++);
                foreach (long seed in new long[] { 11, 11, 12, 11, 11 })
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    level.Regenerate(seed); double all = sw.Elapsed.TotalSeconds;
                    yield return null; yield return null; // Destroy takes effect at the end of the frame
                    yield return Resources.UnloadUnusedAssets();
                    var st = new Step { MapType = type, Seed = seed, MapHash = level.Map.ContentHash(), GenerateAndBuildSeconds = Num.R(all, 3), BuildSeconds = Num.R(level.Level.Seconds, 3), NavMeshSeconds = level.Nav != null ? Num.R(level.Nav.Seconds, 3) : 0 };
                    st.NavMeshAreaM2 = Num.R(NavBaker.TotalArea(), 1);
                    st.Objects = host.GetComponentsInChildren<Transform>(true).Length;
                    st.LevelRoots = UnityEngine.Object.FindObjectsByType<WorldStudioLevelInfo>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
                    st.Meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length; st.Materials = Resources.FindObjectsOfTypeAll<Material>().Length; st.Textures = Resources.FindObjectsOfTypeAll<Texture2D>().Length;
                    if (!level.Level.Is2D) st.GoalPathComplete = NavBaker.Path(level.Map.Spawn.V(), level.Map.Goal.V()).Complete;
                    run.Add(st); steps.Add(st);
                }
                UnityEngine.Object.Destroy(host);
                yield return null; yield return null;
                Write(steps);

                Assert.AreEqual(5, built, type);
                Assert.AreEqual(run[0].MapHash, run[1].MapHash, type + ": the same seed must give the same map");
                Assert.AreEqual(run[0].MapHash, run[3].MapHash, type + ": coming back to a seed must give the same map");
                Assert.AreNotEqual(run[0].MapHash, run[2].MapHash, type + ": another seed must give another map");
                Assert.AreEqual(run[0].Objects, run[4].Objects, type);
                foreach (var s in run) Assert.AreEqual(1, s.LevelRoots, type + ": old levels must be gone");
                // The first build warms engine caches; from the second visit of seed 11 on, asset counts must stand still.
                Assert.AreEqual(run[3].Meshes, run[4].Meshes, type + ": meshes leak");
                Assert.AreEqual(run[3].Materials, run[4].Materials, type + ": materials leak");
                Assert.AreEqual(run[3].Textures, run[4].Textures, type + ": textures leak");
                if (type != MapTypes.TilemapDungeon) foreach (var s in run) { Assert.Greater(s.NavMeshAreaM2, 10, type); Assert.IsTrue(s.GoalPathComplete, type + " seed " + s.Seed + ": NavMesh path to the goal"); }
            }
            Assert.AreEqual(0, NavMesh.CalculateTriangulation().indices.Length, "the NavMesh of a destroyed level must be gone");
        }

        [UnityTest]
        public IEnumerator FinishedMapJsonBuildsWithoutGenerator()
        {
            var map = CorePipeline.Generate(Spec(MapTypes.CombatArena), 3);
            var host = new GameObject("RuntimeLevel"); var level = host.AddComponent<WorldStudioRuntimeLevel>();
            level.mapJson = new TextAsset(Json.Write(map));
            level.Generator = (a, b) => { throw new InvalidOperationException("must not be called"); };
            yield return null; yield return null; // Start builds it
            Assert.IsNotNull(level.Level); Assert.AreEqual(map.ContentHash(), level.Map.ContentHash());
            Assert.IsTrue(NavBaker.Path(map.Spawn.V(), map.Goal.V()).Complete);
            UnityEngine.Object.Destroy(host); yield return null;
        }

        private static void Write(object o)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < a.Length; i++) if (a[i] == "-wsRegenOut") File.WriteAllText(a[i + 1], Json.Write(o));
        }
    }
}
