using System;
using System.Collections.Generic;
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

    public class HostTests
    {
        private static readonly Studio St = T.Studio();

        [Fact] public void SchemaFilesAreCurrent() { foreach (var s in SchemaTools.All) Assert.Equal(SchemaTools.Generate(s.file), File.ReadAllText(Path.Combine(St.Schemas, s.file + ".schema.json")).Replace("\r\n", "\n")); }
        [Fact] public void OutputsMatchTheirSchemas()
        {
            foreach (var t in new[] { "dungeon", "parkour", "cube_world", "platformer_2d", "natural_terrain", "voxel_world" })
            {
                var s = T.Spec(t, 3); s.Generation.CandidateCount = 1; s.Generation.TopK = 1; var r = StudioPipeline.Run(s);
                foreach (var (n, o) in new (string, object)[] { ("map_data", r.Map), ("qa_report", r.Qa), ("playtest_report", r.Playtest), ("score_card", r.Score), ("level_spec", s) }) Assert.True(SchemaTools.Validate(n, Json.Write(o)).Count == 0, t + "/" + n + ": " + string.Join("; ", SchemaTools.Validate(n, Json.Write(o))));
            }
        }
        [Fact] public void EveryTemplateAndProfileIsValid() { foreach (var f in Directory.GetFiles(Path.Combine(St.Templates, "Specs"))) Assert.NotNull(SpecLoader.FromFile(St, f)); }
        [Theory]
        [InlineData("{\"map_type\":\"dungeon\",\"layuot\":{}}", "unknown property")] [InlineData("{\"map_type\":\"city\"}", "/map_type")] [InlineData("{\"layout\":{\"room_count\":\"many\"}}", "/layout/room_count")] [InlineData("not json", "not valid JSON")] [InlineData("{\"player_profile_ref\":\"../../x\"}", "plain name")]
        public void BadSpecsAreExplained(string json, string part) { var e = Assert.Throws<UserException>(() => SpecLoader.FromJson(St, json)); Assert.Contains(part, e.Message); }

        [Fact] public void KoreanBriefBecomesTheRightSpec()
        {
            var d = SpecLoader.FromText(St, "다크 판타지 스타일의 3D 로그라이트 던전을 만들어줘. 방은 15개 정도이며 보스룸, 상점, 비밀방, 보상방이 필요해. 플레이어는 빠른 대쉬와 근접 공격을 사용해."); var s = d.Spec;
            Assert.Equal("dungeon", s.MapType); Assert.Equal(15, s.Layout.RoomCount); Assert.Equal((1, 1, 1, 1), (s.Layout.BossRoomCount, s.Layout.ShopCount, s.Layout.SecretRoomCount, s.Layout.TreasureRoomCount)); Assert.True(s.PlayerProfile.DashDistance > 0 && s.PlayerProfile.DashDuration <= 0.15); Assert.Contains("dark_fantasy", s.ArtStyle); Assert.Contains(d.Assumptions, a => a.Contains("dash"));
            Assert.Equal("voxel_world", SpecLoader.FromText(St, "마인크래프트 같은 복셀 월드").Spec.MapType); Assert.Equal("parkour", SpecLoader.FromText(St, "a parkour course with double jump").Spec.MapType); Assert.Equal("boss_arena", SpecLoader.FromText(St, "폐허가 된 고대 성당 보스룸").Spec.MapType);
        }

        [Fact] public void ArtifactsAreNeverOverwrittenByOtherContent()
        {
            var tmp = T.TempDir(); try
            {
                var api = new StudioApi(St); Func<long, LevelSpec> spec = seed => { var s = T.Spec("boss_arena", seed); s.LevelName = "X"; s.Generation.CandidateCount = 1; return s; };
                var a = api.Generate(spec(1), outRoot: tmp); var b = api.Generate(spec(2), outRoot: tmp); var c = api.Generate(spec(1), outRoot: tmp); Assert.NotEqual(a.Artifact.Path, b.Artifact.Path); Assert.Equal(a.Artifact.Path, c.Artifact.Path); Assert.Equal(2, c.Artifact.Version); Assert.Equal(a.Artifact.ArtifactId, c.Artifact.ArtifactId); Assert.Equal(a.Artifact.CreatedAt, c.Artifact.CreatedAt);
                foreach (var f in c.Artifact.Files) Assert.Equal(f.Sha256, ArtifactStore.Sha(Path.Combine(tmp, "X", f.Path)));
                // a hand-edited map is left alone
                var p = Path.Combine(tmp, "X", "Source", "map_data.json"); File.WriteAllText(p, File.ReadAllText(p) + " "); var d = api.Generate(spec(1), outRoot: tmp); Assert.NotEqual(a.Artifact.Path, d.Artifact.Path); Assert.EndsWith(" ", File.ReadAllText(p));
                Assert.Empty(SchemaTools.Validate("artifact_manifest", File.ReadAllText(Path.Combine(tmp, "X", "artifact.json"))));
                // evaluate, decorate, repopulate, repair, compare work from the stored files
                var l = ArtifactStore.Load(St, Path.Combine(tmp, "X_2")); Assert.True(api.Evaluate(l).Success); var e = api.Decorate(l, "forest_ruins", tmp); Assert.Contains(e.Result.Map.Placements, k => k.Ref == "env"); Assert.Equal(l.Map.Graph.Nodes.Count, e.Result.Map.Graph.Nodes.Count);
                var r = api.Repopulate(ArtifactStore.Load(St, Path.Combine(tmp, "X_2")), 0.9, null, tmp); Assert.NotNull(r.Result.Map); Assert.True(((JArray)api.Compare(tmp, null).json["ranking"]).Count >= 4);
            }
            finally { Directory.Delete(tmp, true); }
        }

        [Fact] public void JobsRunDetachedAndCanBeCancelledAndResumed()
        {
            var jobs = new JobStore(St); Func<string, string[], int, JobRecord> wait = (id, st, sec) => { for (int i = 0; i < sec * 10; i++) { var j = jobs.Get(id); if (st.Contains(j.Status)) return j; Thread.Sleep(100); } return jobs.Get(id); }; string[] end = { "succeeded", "failed", "cancelled", "interrupted" }; var made = new List<string>();
            try
            {
                var s = T.Spec("dungeon", 5); s.LevelName = "job_test"; s.Generation.CandidateCount = 500; s.Generation.TopK = 1; s.Generation.Parallelism = 2; s.Generation.TimeBudgetSeconds = 300; var j = jobs.Submit("generate", new JObject { ["spec"] = JObject.Parse(Json.WriteCompact(s)) }); made.Add(j.JobId);
                for (int i = 0; i < 200 && jobs.Get(j.JobId).Progress < 0.02; i++) Thread.Sleep(100); jobs.Cancel(j.JobId); j = wait(j.JobId, end, 20); Assert.Equal("cancelled", j.Status);
                int done = File.ReadAllLines(Path.Combine(St.Workspace, "Jobs", j.JobId, "candidates.jsonl")).Length; Assert.InRange(done, 1, 499);
                // killed worker: seen as interrupted, resume keeps the checkpoint
                j = jobs.Restart(j.JobId, true); for (int i = 0; i < 200 && jobs.Get(j.JobId).Pid == 0; i++) Thread.Sleep(50); Thread.Sleep(500); j = jobs.Get(j.JobId); if (j.Status == "running") { System.Diagnostics.Process.GetProcessById(j.Pid).Kill(); Thread.Sleep(300); } j = jobs.Get(j.JobId); Assert.Equal("interrupted", j.Status); Assert.Equal(2, j.Attempt);
                int done2 = File.ReadAllLines(Path.Combine(St.Workspace, "Jobs", j.JobId, "candidates.jsonl")).Length; Assert.True(done2 >= done);
                var bad = jobs.Submit("generate", new JObject { ["spec"] = new JObject { ["map_type"] = "city" } }); made.Add(bad.JobId); bad = wait(bad.JobId, end, 20); Assert.Equal("failed", bad.Status); Assert.Contains("map_type", bad.Error);
                Assert.Throws<UserException>(() => jobs.Get("job_none")); Assert.Throws<UserException>(() => jobs.Get("../x"));
            }
            finally { foreach (var id in made) { try { jobs.Cancel(id); Thread.Sleep(300); Directory.Delete(Path.Combine(St.Workspace, "Jobs", id), true); } catch (Exception) { } } }
        }

        [Fact] public void AdapterTranslatesRequestsWithoutTheOtherStudio()
        {
            Assert.Null(Adapters.AssetSource(St)); var m = T.Decorated(T.Spec("dungeon", 2)); var q = Assets.Requests(St, m, T.Spec("dungeon", 2)); Assert.NotEmpty(q); Assert.Empty(SchemaTools.Validate("asset_request", Json.Write(q[0]))); foreach (var r in q) Assert.Matches("^[A-Z][A-Za-z0-9]*(_[A-Za-z0-9]+)*$", (string)ArtStudioSource.ToSpec(r)["asset_name"]);
        }
    }
}
