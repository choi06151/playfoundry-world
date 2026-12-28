using System;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using WorldStudio.Cli;
using WorldStudio.Core;
using Xunit;

namespace WorldStudio.Tests
{
    using Json = WorldStudio.Core.Json;

    public class AgentTests
    {
        private static readonly Studio St = T.Studio();
        private static JObject Spec() { return JObject.Parse(Json.WriteCompact(T.Spec("dungeon", 5))); }
        private static string Apply(JObject s, string role, string path, JToken v) { return Conductor.Apply(s, role, new SpecChange { Path = path, Value = v, Reason = "test" }); }

        [Fact] public void OnlyTheOwnerMayChangeAValue()
        {
            var s = Spec(); Assert.Null(Apply(s, "level-designer", "/layout/room_count", 11)); Assert.Equal(11, (int)s["layout"]["room_count"]);
            Assert.Contains("belongs to level-designer", Apply(s, "encounter-designer", "/layout/room_count", 3)); Assert.Contains("nobody", Apply(s, "level-designer", "/output/scene", false)); Assert.Contains("pointer", Apply(s, "level-designer", "layout", 1));
            Assert.Equal(11, (int)s["layout"]["room_count"]);
        }

        [Fact] public void InvalidValuesAreRefusedAndLeaveTheSpecUnchanged()
        {
            var s = Spec(); var before = s.ToString(); Assert.NotNull(Apply(s, "level-designer", "/layout/room_count", "many")); Assert.NotNull(Apply(s, "level-designer", "/layout/no_such_field", 1)); Assert.Equal(before, s.ToString());
        }

        [Fact] public void ReplacingAnObjectKeepsThePartsOfOtherRoles()
        {
            // corridor_width belongs to the dungeon generator although it lives below the level designer's /layout
            var s = Spec(); s["layout"]["corridor_width"] = 3; var layout = (JObject)s["layout"].DeepClone(); layout["corridor_width"] = 9; layout["room_count"] = 12;
            Assert.Null(Apply(s, "level-designer", "/layout", layout)); Assert.Equal(12, (int)s["layout"]["room_count"]); Assert.Equal(3, (int)s["layout"]["corridor_width"]);
        }

        [Fact] public void EveryRoleHasADefinitionAndItsSkillsExist()
        {
            foreach (var r in AgentRoles.All)
            {
                var f = Path.Combine(St.Root, ".claude", "agents", r.Id + ".md"); Assert.True(File.Exists(f), f); Assert.Contains("name: " + r.Id, File.ReadAllText(f)); foreach (var k in r.Skills) Assert.True(File.Exists(Path.Combine(St.Root, ".claude", "skills", k, "SKILL.md")), k);
            }
            var owned = AgentRoles.All.SelectMany(r => r.Owns).ToList(); Assert.Equal(owned.Count, owned.Distinct().Count());
        }

        private sealed class Scripted : IAgentRunner
        {
            public string Id => "scripted"; public int Reviews; public int Rework;
            public AgentReply Run(WorkOrder o, string file, CancellationToken c)
            {
                Assert.True(File.Exists(file)); var r = new AgentReply { Runner = Id };
                if (o.Role == "qa-agent") { r.Verdict = Interlocked.Increment(ref Reviews) == 1 ? "rework" : "accept"; if (r.Verdict == "rework") r.Issues.Add(new AgentIssue { Severity = "blocker", OwnerRole = "level-designer", Problem = "too many rooms", Suggestion = "use 13" }); }
                else if (o.Role == "level-designer" && o.Feedback != null) { Interlocked.Increment(ref Rework); r.Changes.Add(new SpecChange { Path = "/layout/room_count", Value = 13, Reason = "feedback" }); }
                else if (o.Role == "encounter-designer") r.Changes.Add(new SpecChange { Path = "/seed", Value = 1, Reason = "not allowed" });
                return r;
            }
        }

        [Fact] public void ARejectedReviewGoesBackToTheOwner()
        {
            var tmp = T.TempDir(); try
            {
                Environment.SetEnvironmentVariable("WORLDSTUDIO_PATHS_OUTPUT", tmp); var st = Studio.Open(T.StudioRoot); var s = T.Spec("dungeon", 5); s.LevelName = "Agent_Test"; s.Generation.CandidateCount = 1; s.Generation.TopK = 1; var r = new Scripted();
                var run = new Conductor(st, r, 2, default).Run("test", s); Assert.Equal("succeeded", run.Status); Assert.Equal(1, r.Rework); Assert.Equal(3, r.Reviews); Assert.Equal(13, (int)run.Spec["layout"]["room_count"]);
                Assert.Contains(run.Steps.Where(k => k.Role == "encounter-designer").SelectMany(k => k.Rejected), x => x.Contains("belongs to world-orchestrator")); Assert.StartsWith(Path.GetFullPath(tmp), Path.GetFullPath(st.Resolve(run.ArtifactPath))); Directory.Delete(Path.Combine(st.Workspace, "Runs", run.RunId), true);
            }
            finally { Environment.SetEnvironmentVariable("WORLDSTUDIO_PATHS_OUTPUT", null); Directory.Delete(tmp, true); }
        }

        [Fact] public void LoadedMapPathsAreAbsolute()
        {
            // engines start in another working directory
            var d = T.TempDir(); try { new StudioApi(St).Graybox(Small(), outRoot: d); var rel = Path.GetRelativePath(Directory.GetCurrentDirectory(), Directory.GetDirectories(d)[0]); Assert.False(Path.IsPathFullyQualified(rel)); Assert.True(Path.IsPathFullyQualified(ArtifactStore.Load(St, rel).MapPath)); } finally { Directory.Delete(d, true); }
        }
        private static LevelSpec Small() { var s = T.Spec("combat_arena", 1); s.LevelName = "Small"; s.Generation.CandidateCount = 1; s.Generation.TopK = 1; return s; }
    }

    public class AdapterTests
    {
        [Fact] public void OptionalPositionsSurviveARoundTrip()
        {
            var a = new AssetEntry { Type = "urn", Path = "urn.fbx", Size = new Vec3(1, 2, 3) }; var c = new AssetCatalog { Source = "t" }; c.Assets.Add(a); c.Assets.Add(new AssetEntry { Type = "x", Path = "x.fbx" }); var text = Json.Write(c); Assert.Empty(SchemaTools.Validate("asset_catalog", text));
            var b = Json.Read<AssetCatalog>(text); Assert.Equal(a.Size, b.Assets[0].Size); Assert.Null(b.Assets[1].Size);
        }

        [Fact] public void ResearchProfilesAreUsedWhenConfigured()
        {
            var d = T.TempDir(); try
            {
                Directory.CreateDirectory(Path.Combine(d, "player_profiles")); File.WriteAllText(Path.Combine(d, "player_profiles", "my_game.json"), "{\"name\":\"my_game\",\"dash_distance\":7.5,\"source\":\"measured\"}");
                Assert.Throws<UserException>(() => SpecLoader.FromJson(T.Studio(), "{\"map_type\":\"dungeon\",\"player_profile_ref\":\"research:my_game\"}"));
                Environment.SetEnvironmentVariable("WORLDSTUDIO_ADAPTERS_RESEARCH_LAB_ROOT", d); var st = Studio.Open(T.StudioRoot);
                Assert.Equal(7.5, SpecLoader.FromJson(st, "{\"map_type\":\"dungeon\",\"player_profile_ref\":\"research:my_game\"}").PlayerProfile.DashDistance); Assert.Throws<UserException>(() => SpecLoader.FromJson(st, "{\"map_type\":\"dungeon\",\"player_profile_ref\":\"research:../x\"}"));
            }
            finally { Environment.SetEnvironmentVariable("WORLDSTUDIO_ADAPTERS_RESEARCH_LAB_ROOT", null); Directory.Delete(d, true); }
        }
    }

    public class VegetationTests
    {
        [Theory] [InlineData("oak")] [InlineData("pine")] [InlineData("dead")]
        public void TreesAreRepeatableAndGrowUpwards(string kind)
        {
            var a = LSystem.Tree(kind).Grow(new Rng(4)); var b = LSystem.Tree(kind).Grow(new Rng(4)); var c = LSystem.Tree(kind).Grow(new Rng(5));
            Assert.True(a.Segments.Count > 20); Assert.Equal(a.Segments.Select(s => s.B), b.Segments.Select(s => s.B)); Assert.NotEqual(a.Segments.Select(s => s.B), c.Segments.Select(s => s.B));
            Assert.True(a.Segments.Max(s => s.B.Y) > 2); Assert.True(a.Segments.Min(s => s.B.Y) > -0.5); Assert.All(a.Segments, s => Assert.True(s.RadiusB <= s.RadiusA + 1e-9));
        }

        [Fact] public void RunawayRulesStop() { var l = new LSystem { Axiom = "F", Iterations = 40 }; l.Rules.Add(new LRule('F', "FFFF")); Assert.ThrowsAny<Exception>(() => l.Expand(new Rng(1))); }

        [Fact] public void VoronoiCellsBelongToTheNearestSite()
        {
            const int W = 48, H = 32; var cells = VoronoiRegions.Build(W, H, 9, new Rng(7), out var sites, 0); Assert.Equal(W * H, cells.Length); Assert.Equal(9, sites.Count);
            for (int i = 0; i < cells.Length; i++)
            {
                double D(int k) { double dx = sites[k].X - i % W - 0.5, dz = sites[k].Z - i / W - 0.5; return dx * dx + dz * dz; }
                Assert.True(D(cells[i]) <= Enumerable.Range(0, 9).Min(k => D(k)) + 1e-9, "cell " + i);
            }
            Assert.Equal(9, cells.Distinct().Count()); Assert.Equal(cells, VoronoiRegions.Build(W, H, 9, new Rng(7), out _, 0));
        }
    }
}
