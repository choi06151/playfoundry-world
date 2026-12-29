using Newtonsoft.Json.Linq;
using WorldStudio.Core;

namespace WorldStudio.Cli;

using Json = WorldStudio.Core.Json; // the schema package has a Json namespace

public sealed class Outcome { public ArtifactManifest Artifact; public PipelineResult Result; public LevelSpec Spec; }

/// <summary>The one implementation behind CLI, jobs and MCP.</summary>
public sealed class StudioApi(Studio st)
{
    public Studio Studio => st;

    public Outcome Generate(LevelSpec spec, string jobId = null, Action<string, double> progress = null, CancellationToken cancel = default, IReadOnlyList<CandidateSummary> prior = null, Action<CandidateSummary> onCandidate = null, string outRoot = null)
    {
        SpecLoader.LoadStyles(st); PipelineResult r;
        try { r = StudioPipeline.Run(spec, progress, cancel, prior, onCandidate); } catch (SpecException e) { throw new UserException(e.Message); }
        if (r.Map == null) throw new UserException(r.Message);
        return Store(spec, r, jobId, outRoot);
    }

    /// <summary>Structure and gameplay only: what must be approved before any art is placed.</summary>
    public Outcome Graybox(LevelSpec spec, string jobId = null, Action<string, double> progress = null, CancellationToken cancel = default, string outRoot = null)
    {
        SpecLoader.LoadStyles(st); var r = new PipelineResult();
        try { r.Candidates = StudioPipeline.GenerateCandidates(spec, r, progress, cancel); } catch (Exception e) when (Spec(e) is { } se) { throw new UserException(se.Message); }
        var best = r.Candidates.Where(c => c.Score != null).OrderByDescending(c => c.Score.Accepted).ThenBy(c => c.HardFailures).ThenByDescending(c => c.Score.WeightedBeforeGate).ThenBy(c => c.Index).FirstOrDefault() ?? throw new UserException("No candidate could be generated: " + r.Candidates.Select(c => c.Error).FirstOrDefault(e => e != null));
        r.Map = best.Map; r.Map.Generator.SpecHash = StudioPipeline.SpecHash(spec); r.Qa = MapValidator.Run(r.Map, spec, true); r.Playtest = PlaytestRunner.Run(r.Map, spec, best.Seed); r.Score = MapScorer.Score(r.Map, spec, r.Qa, r.Playtest); r.ChosenIndex = best.Index; r.Success = r.Score.Accepted; r.Message = r.Success ? "Graybox accepted" : "Graybox fails: " + string.Join("; ", r.Score.Reasons);
        return Store(spec, r, jobId, outRoot, new JObject { ["stage"] = "graybox" }, "_Graybox");
    }

    private static SpecException Spec(Exception e) => e as SpecException ?? (e as AggregateException)?.Flatten().InnerExceptions.OfType<SpecException>().FirstOrDefault();

    /// <summary>Checks a map as it is now, hand edits included, without changing it.</summary>
    public PipelineResult Evaluate(LoadedLevel l, bool playtest = true)
    {
        bool gray = l.Map.Lighting == null; var r = new PipelineResult { Map = l.Map, Qa = MapValidator.Run(l.Map, l.Spec, gray) }; if (playtest) r.Playtest = PlaytestRunner.Run(l.Map, l.Spec, l.Map.Seed);
        r.Score = MapScorer.Score(l.Map, l.Spec, r.Qa, r.Playtest); r.Success = r.Score.Accepted; r.Message = r.Success ? "Accepted" : "Rejected: " + string.Join("; ", r.Score.Reasons); return r;
    }

    /// <summary>Places environment art again, optionally in another style. Structure and gameplay stay.</summary>
    public Outcome Decorate(LoadedLevel l, string style, string outRoot = null, string look = null)
    {
        SpecLoader.LoadStyles(st); var spec = l.Spec; if (style != null) { spec.Environment.StyleProfile = style; spec.ArtStyle = style; } if (look != null) spec.Environment.Look = look; try { StudioPipeline.CheckSpec(spec); } catch (SpecException e) { throw new UserException(e.Message); }
        var m = l.Map.Clone(); m.ArtStyle = spec.ArtStyle; EnvironmentStage.Clear(m); var gray = m.Clone(); EnvironmentStage.Apply(m, spec, m.Seed); return Finish(new LoadedLevel { Map = m, Spec = spec }, gray, [], 0, "decorate", outRoot);
    }

    public Outcome Repair(LoadedLevel l, string outRoot = null)
    {
        var m = l.Map.Clone(); var log = new List<string>(); int rounds = 0; bool gray = m.Lighting == null; var q = MapValidator.Run(m, l.Spec, gray);
        for (int i = 1; i <= Math.Max(1, l.Spec.Generation.MaxRepairIterations); i++)
        {
            var next = m.Clone(); var did = MapRepair.Apply(next, l.Spec, q, i); if (did.Count == 0) break; var q2 = MapValidator.Run(next, l.Spec, gray);
            if (q2.HardFailures > q.HardFailures || (q2.HardFailures == q.HardFailures && q2.Warnings > q.Warnings)) { log.Add($"round {i} discarded: {string.Join("; ", did)}"); break; } m = next; q = q2; rounds = i; log.AddRange(did); if (q.HardFailures == 0 && q.Warnings == 0) break;
        }
        return Finish(new LoadedLevel { Map = m, Spec = l.Spec }, null, log, rounds, "repair", outRoot);
    }

    /// <summary>Same structure, new gameplay content. Needs a map whose structure was not edited by hand, because content is built on the generator's own structure.</summary>
    public Outcome Repopulate(LoadedLevel l, double? difficulty, long? seed, string outRoot = null)
    {
        var spec = l.Spec; if (difficulty != null) spec.Gameplay.Difficulty = difficulty.Value; try { StudioPipeline.CheckSpec(spec); } catch (SpecException e) { throw new UserException(e.Message); }
        var m = Generators.For(spec).Generate(spec, l.Map.Seed); m.Generator.CandidateIndex = l.Map.Generator.CandidateIndex; bool same = Json.WriteCompact(m.Graph.Nodes.Select(n => new { n.Id, n.Rect, n.Center })) == Json.WriteCompact(l.Map.Graph.Nodes.Select(n => new { n.Id, n.Rect, n.Center }));
        if (!same) throw new UserException("The map's structure differs from what its spec and seed generate (edited, or made by another version), so encounters cannot be placed again automatically. Edit the placements in map_data.json instead.");
        GameplayStage.Apply(m, spec, seed ?? l.Map.Seed); if (m.Grid != null && m.Grid.Tiles == null) AutoTiler.Apply(m.Grid, "blob"); m.Generator.SpecHash = StudioPipeline.SpecHash(spec); var gray = m.Clone(); EnvironmentStage.Apply(m, spec, m.Seed); return Finish(new LoadedLevel { Map = m, Spec = spec }, gray, [], 0, "repopulate", outRoot);
    }

    private Outcome Finish(LoadedLevel l, MapData gray, List<string> log, int rounds, string op, string outRoot) { var r = Evaluate(l); r.Graybox = gray; r.Repairs = log; r.RepairRounds = rounds; return Store(l.Spec, r, null, outRoot, new JObject { ["stage"] = op }); }

    private Outcome Store(LevelSpec spec, PipelineResult r, string jobId, string outRoot, JObject extra = null, string suffix = "")
    {
        string name = spec.LevelName; ArtifactManifest a; try { spec.LevelName = name + suffix; a = ArtifactStore.Save(st, spec, r, jobId, outRoot, extra); } finally { spec.LevelName = name; }
        st.Log("artifact", $"{a.ArtifactId} v{a.Version} {a.QaStatus} {a.Path}"); Adapters.Publish(st, new JObject { ["event"] = "artifact_written", ["artifact_id"] = a.ArtifactId, ["path"] = a.Path, ["qa_status"] = a.QaStatus }); return new Outcome { Artifact = a, Result = r, Spec = spec };
    }

    public JObject Summary(Outcome o) => new()
    {
        ["artifact_id"] = o.Artifact.ArtifactId, ["version"] = o.Artifact.Version, ["path"] = o.Artifact.Path, ["accepted"] = o.Result.Success, ["message"] = o.Result.Message, ["score"] = o.Result.Score.Total, ["hard_failures"] = o.Result.Qa.HardFailures, ["warnings"] = o.Result.Qa.Warnings,
        ["seed"] = o.Result.Map.Seed, ["generator"] = o.Result.Map.Generator.Id, ["candidates"] = o.Result.Candidates.Count, ["candidates_accepted"] = o.Result.Candidates.Count(c => c.Score?.Accepted == true), ["repairs"] = JArray.FromObject(o.Result.Repairs), ["rooms"] = o.Result.Map.Graph.Nodes.Count, ["placements"] = o.Result.Map.Placements.Count,
        ["problems"] = new JArray(o.Result.Qa.Checks.Where(c => c.Status != "pass").Select(c => $"{c.Status}: {c.Id}: {c.Message}")), ["preview"] = File.Exists(Path.Combine(st.Resolve(o.Artifact.Path), "Preview/playtest.png")) ? o.Artifact.Path + "/Preview/playtest.png" : null
    };

    /// <summary>Scores every map below a folder with one spec, so the numbers are comparable.</summary>
    public (JObject json, string html) Compare(string folder, string specPath)
    {
        if (!Directory.Exists(folder)) throw new UserException($"Folder not found: {folder}"); var files = Directory.GetFiles(folder, "map_data.json", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).ToList(); if (files.Count == 0) throw new UserException($"No map_data.json below {folder}");
        var rows = new List<(string name, MapData map, ScoreCard score, QaReport qa)>(); LevelSpec common = specPath == null ? null : SpecLoader.FromFile(st, specPath); var warn = new JArray(); string first = null;
        foreach (var f in files) { var l = ArtifactStore.Load(st, f); var sh = StudioPipeline.SpecHash(new Func<LevelSpec>(() => { var c = Json.Read<LevelSpec>(Json.WriteCompact(l.Spec)); c.Seed = 0; c.LevelName = ""; return c; })()); first ??= sh; if (common == null && sh != first && warn.Count == 0) warn.Add("The maps come from different specs. Pass --spec to score all with the same one."); if (common != null) l.Spec = common; var r = Evaluate(l); rows.Add((Path.GetRelativePath(folder, l.Folder ?? Path.GetDirectoryName(f)).Replace('\\', '/'), l.Map, r.Score, r.Qa)); }
        rows = rows.OrderByDescending(r => r.score.Accepted).ThenByDescending(r => r.score.WeightedBeforeGate).ToList();
        return (new JObject { ["ranking"] = new JArray(rows.Select((r, i) => new JObject { ["rank"] = i + 1, ["name"] = r.name, ["accepted"] = r.score.Accepted, ["score"] = r.score.Total, ["score_before_gate"] = r.score.WeightedBeforeGate, ["metrics"] = JObject.FromObject(r.score.Metrics), ["fails"] = new JArray(r.qa.Checks.Where(c => c.Status == "fail").Select(c => c.Id)) })), ["warnings"] = warn }, Reports.Compare(rows));
    }
}
