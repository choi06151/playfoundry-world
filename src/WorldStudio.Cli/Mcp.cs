using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Newtonsoft.Json.Linq;
using WorldStudio.Core;

namespace WorldStudio.Cli;

using Json = WorldStudio.Core.Json; // the schema package has a Json namespace

/// <summary>readonly: look only. generate: also write new artifacts to the studio's own output. full: also write into engine projects.</summary>
public static class McpHost
{
    public static async Task<int> Run(Studio st, string mode)
    {
        if (mode is not ("readonly" or "generate" or "full")) throw new UserException("--mode must be readonly, generate or full"); SpecLoader.LoadStyles(st);
        var b = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = st.Root }); b.Logging.ClearProviders(); b.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace); b.Logging.SetMinimumLevel(LogLevel.Warning); b.Services.AddSingleton(st); b.Services.AddSingleton(new StudioApi(st)); b.Services.AddSingleton(new JobStore(st));
        var m = b.Services.AddMcpServer(o => o.ServerInfo = new Implementation { Name = "worldstudio", Version = StudioPipeline.Version }).WithStdioServerTransport().WithTools<ReadTools>(); if (mode != "readonly") m.WithTools<WriteTools>(); if (mode == "full") m.WithTools<EngineTools>();
        await b.Build().RunAsync(); return 0;
    }

    /// <summary>Expected errors become a readable tool result instead of a generic failure.</summary>
    public static string Try(Func<JToken> f) { try { return f().ToString(); } catch (Exception e) when (e is UserException or SpecException or GenerationException) { throw new ModelContextProtocol.McpException(e.Message); } }
    public static JObject J(object o) => JObject.Parse(Json.WriteCompact(o));
}

[McpServerToolType]
public sealed class ReadTools(Studio st, StudioApi api, JobStore jobs)
{
    [McpServerTool(Name = "create_level_spec", ReadOnly = true), Description("Validate a level specification (JSON) and return it fully resolved, or draft one from a short text brief. Writes nothing. Prefer writing the JSON yourself; the text reader only knows keywords and lists what it assumed.")]
    public string CreateLevelSpec([Description("Level spec JSON; see the level_spec schema via get_schema")] string specJson = null, [Description("Korean or English brief, used when specJson is absent")] string brief = null) => McpHost.Try(() =>
    {
        if (specJson != null) return new JObject { ["spec"] = McpHost.J(SpecLoader.FromJson(st, specJson)) }; if (brief == null) throw new UserException("Give specJson or brief."); var d = SpecLoader.FromText(st, brief); return new JObject { ["assumptions"] = JArray.FromObject(d.Assumptions), ["spec"] = McpHost.J(SpecLoader.Resolve(st, d.Spec)) };
    });
    [McpServerTool(Name = "get_schema", ReadOnly = true), Description("JSON Schema of an input or output: level_spec, player_profile, style_profile, map_data, qa_report, playtest_report, score_card, artifact_manifest, job, asset_catalog, asset_request, performance_budget.")]
    public string GetSchema(string name) => McpHost.Try(() => SchemaTools.All.Any(a => a.file == name) ? JObject.Parse(SchemaTools.Generate(name)) : throw new UserException("Unknown schema. Options: " + string.Join(", ", SchemaTools.All.Select(a => a.file))));
    [McpServerTool(Name = "list_studio", ReadOnly = true), Description("List artifacts, templates, profiles or generators.")]
    public string ListStudio(string what = "artifacts") => McpHost.Try(() => Cli.Catalogue(st, what));
    [McpServerTool(Name = "validate_map", ReadOnly = true), Description("Run structural, navigation, gameplay, visual and performance checks on a map. input: output folder, map_data.json path or artifact id.")]
    public string ValidateMap(string input) => McpHost.Try(() => { var r = api.Evaluate(ArtifactStore.Load(st, input), false); return new JObject { ["passed"] = r.Qa.Passed, ["hard_failures"] = r.Qa.HardFailures, ["warnings"] = r.Qa.Warnings, ["checks"] = JArray.Parse(Json.WriteCompact(r.Qa.Checks)) }; });
    [McpServerTool(Name = "evaluate_map", ReadOnly = true), Description("Score a map (8 weighted metrics; hard failures override the score). A relative index, not a measure of fun.")]
    public string EvaluateMap(string input) => McpHost.Try(() => McpHost.J(api.Evaluate(ArtifactStore.Load(st, input)).Score));
    [McpServerTool(Name = "run_playtest", ReadOnly = true), Description("Play the map with the built-in deterministic bots (simulation, not engine physics).")]
    public string RunPlaytest(string input) => McpHost.Try(() => { var p = api.Evaluate(ArtifactStore.Load(st, input)).Playtest; foreach (var r in p.Runs) { r.Trace = []; if (r.Log.Count > 40) r.Log = r.Log.Take(40).ToList(); } return McpHost.J(p); });
    [McpServerTool(Name = "compare_map_candidates", ReadOnly = true), Description("Rank all maps below a folder. Pass specPath to score them with one spec.")]
    public string Compare(string folder, string specPath = null) => McpHost.Try(() => api.Compare(st.Resolve(folder), specPath).json);
    [McpServerTool(Name = "get_map_preview", ReadOnly = true), Description("Top or side view of a map as a PNG, optionally with playtest paths. look = 1, 2 or 3 shows a map with a stylized or cartoon look from its own camera instead: start, middle of the route, boss or landmark; drawn without an engine.")]
    public ImageContentBlock Preview(string input, bool playtest = false, int size = 900, int look = 0) { try { var l = ArtifactStore.Load(st, input); if (look > 0) { try { var at = LookPreview.Targets(l.Map); return ImageContentBlock.FromBytes(LookPreview.Render(l.Map, at[Math.Clamp(look, 1, at.Count) - 1]), "image/png"); } catch (SpecException e) { throw new UserException(e.Message); } } return ImageContentBlock.FromBytes(PreviewRenderer.Render(l.Map, playtest ? PlaytestRunner.Run(l.Map, l.Spec, l.Map.Seed) : null, Math.Clamp(size, 200, 2000)), "image/png"); } catch (UserException e) { throw new ModelContextProtocol.McpException(e.Message); } }
    [McpServerTool(Name = "get_qa_report", ReadOnly = true), Description("Stored QA report of an artifact, by category (structural, navigation, gameplay, visual, performance, playtest, engine) or complete.")]
    public string QaReport(string input, string category = "qa") => McpHost.Try(() => { if (category is not ("qa" or "structural" or "navigation" or "gameplay" or "visual" or "performance" or "playtest" or "engine")) throw new UserException("Unknown category."); var l = ArtifactStore.Load(st, input); if (l.Folder == null) throw new UserException("This map has no output folder."); return JObject.Parse(Studio.ReadText(Path.Combine(l.Folder, "QA", category + "_report.json"))); });
    [McpServerTool(Name = "get_generation_job_status", ReadOnly = true), Description("State, stage, progress and result of a job. Omit jobId to list jobs.")]
    public string JobStatus(string jobId = null) => McpHost.Try(() => jobId == null ? new JObject { ["jobs"] = JArray.Parse(Json.WriteCompact(jobs.List().Take(20))) } : McpHost.J(jobs.Get(jobId)));
}

[McpServerToolType]
public sealed class WriteTools(Studio st, StudioApi api, JobStore jobs)
{
    private string Submit(string kind, string specJson, params string[] types) => McpHost.Try(() =>
    {
        var s = SpecLoader.FromJson(st, specJson); if (types.Length > 0 && !types.Contains(s.MapType)) throw new UserException($"map_type must be {string.Join(" or ", types)} for this tool, not '{s.MapType}'."); var j = jobs.Submit(kind, new JObject { ["spec"] = McpHost.J(s) }); return new JObject { ["job_id"] = j.JobId, ["status"] = j.Status, ["next"] = "poll get_generation_job_status" };
    });
    [McpServerTool(Name = "generate_graybox", Destructive = false), Description("Start a job that builds structure and gameplay without art. Returns a job id.")]
    public string Graybox(string specJson) => Submit("graybox", specJson);
    [McpServerTool(Name = "generate_map", Destructive = false), Description("Start a full generation job for any map type: candidates, QA, selection, decoration, repair, playtest. Returns a job id.")]
    public string Map(string specJson) => Submit("generate", specJson);
    [McpServerTool(Name = "generate_dungeon", Destructive = false), Description("Like generate_map, for map_type dungeon or cave.")]
    public string Dungeon(string specJson) => Submit("generate", specJson, MapTypes.Dungeon, MapTypes.Cave);
    [McpServerTool(Name = "generate_tilemap", Destructive = false), Description("Like generate_map, for map_type tilemap_dungeon, tilemap_wfc or platformer_2d.")]
    public string Tilemap(string specJson) => Submit("generate", specJson, MapTypes.TilemapDungeon, MapTypes.TilemapWfc, MapTypes.Platformer2D);
    [McpServerTool(Name = "generate_voxel_world", Destructive = false), Description("Like generate_map, for map_type voxel_world.")]
    public string Voxel(string specJson) => Submit("generate", specJson, MapTypes.Voxel);
    [McpServerTool(Name = "generate_terrain", Destructive = false), Description("Like generate_map, for map_type natural_terrain.")]
    public string Terrain(string specJson) => Submit("generate", specJson, MapTypes.Terrain);
    [McpServerTool(Name = "place_assets", Destructive = false), Description("Place environment art and lighting again, optionally in another style profile or look (plain, stylized, cartoon). The checked layout stays. Writes a new artifact.")]
    public string PlaceAssets(string input, string style = null, string look = null) => McpHost.Try(() => api.Summary(api.Decorate(ArtifactStore.Load(st, input), style, look: look)));
    [McpServerTool(Name = "place_encounters", Destructive = false), Description("Place gameplay content (enemies, rewards, traps, checkpoints, puzzles) again with another difficulty (0..1) or seed. Writes a new artifact.")]
    public string PlaceEncounters(string input, double? difficulty = null, long? seed = null) => McpHost.Try(() => api.Summary(api.Repopulate(ArtifactStore.Load(st, input), difficulty, seed)));
    [McpServerTool(Name = "repair_map", Destructive = false), Description("Apply automatic repairs for failed checks. Writes a new artifact; the input stays.")]
    public string Repair(string input) => McpHost.Try(() => api.Summary(api.Repair(ArtifactStore.Load(st, input))));
    [McpServerTool(Name = "control_job", Destructive = false), Description("cancel, retry (start over) or resume (reuse finished candidates) a job.")]
    public string Control(string jobId, string action) => McpHost.Try(() => McpHost.J(action switch { "cancel" => jobs.Cancel(jobId), "retry" => jobs.Restart(jobId, false), "resume" => jobs.Restart(jobId, true), _ => throw new UserException("action must be cancel, retry or resume") }));
}

[McpServerToolType]
public sealed class EngineTools(Studio st, JobStore jobs)
{
    [McpServerTool(Name = "export_unity_scene", Destructive = false), Description("Start a job that builds a new scene, prefabs and NavMesh in the configured Unity project. Existing scenes are never replaced.")]
    public string Export(string input) => McpHost.Try(() => { ArtifactStore.Load(st, input); var j = jobs.Submit("export_unity", new JObject { ["input"] = input }); return new JObject { ["job_id"] = j.JobId, ["status"] = j.Status }; });
}
