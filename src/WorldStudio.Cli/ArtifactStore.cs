using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using WorldStudio.Core;

namespace WorldStudio.Cli;

using Json = WorldStudio.Core.Json; // the schema package has a Json namespace

public sealed class LoadedLevel { public MapData Map; public LevelSpec Spec; public string Folder; public string MapPath; public ArtifactManifest Artifact; }

/// <summary>Writes and reads output folders. A folder is never overwritten by different content.</summary>
public static class ArtifactStore
{
    public static string SafeName(string s)
    {
        s = Regex.Replace((s ?? "").Trim(), @"[^\p{L}\p{N}\-]+", "_").Trim('_', '.');
        if (s.Length == 0) s = "Level"; if (s.Length > 60) s = s[..60];
        return Regex.IsMatch(s, "^(con|prn|aux|nul|com\\d|lpt\\d)$", RegexOptions.IgnoreCase) ? s + "_" : s;
    }

    /// <summary>Same content goes back to its own folder (version + 1); anything else gets a new numbered folder.</summary>
    private static string Claim(string root, string name, string mapHash, out ArtifactManifest existing)
    {
        Directory.CreateDirectory(root); existing = null;
        for (int i = 1; ; i++)
        {
            var d = Path.Combine(root, i == 1 ? name : $"{name}_{i}");
            var mf = Path.Combine(d, "artifact.json");
            if (Directory.Exists(d))
            {
                if (!File.Exists(mf)) continue;
                ArtifactManifest a; try { a = Json.Read<ArtifactManifest>(File.ReadAllText(mf)); } catch (Newtonsoft.Json.JsonException) { continue; }
                // edited by hand since: leave it alone
                if (a.MapHash == mapHash && Unchanged(d, a)) { existing = a; return d; }
                continue;
            }
            // the marker file is created exclusively, so two processes cannot take the same new folder
            Directory.CreateDirectory(d);
            try { using var f = new FileStream(mf, FileMode.CreateNew); f.Write("{}"u8); return d; } catch (IOException) { }
        }
    }

    private static bool Unchanged(string dir, ArtifactManifest a) => a.Files.Where(f => f.Path.StartsWith("Source/")).All(f => { var p = Path.Combine(dir, f.Path); return File.Exists(p) && Sha(p) == f.Sha256; });
    public static string Sha(string path) { using var s = File.OpenRead(path); return Convert.ToHexStringLower(SHA256.HashData(s)); }

    public static ArtifactManifest Save(Studio st, LevelSpec spec, PipelineResult r, string jobId = null, string outRoot = null, JObject extraConfig = null)
    {
        var map = r.Map; string hash = map.ContentHash(), dir = Claim(outRoot ?? st.Output, SafeName(spec.LevelName), hash, out var old), now = DateTime.UtcNow.ToString("O");
        void W(string rel, object o) => Studio.WriteAtomic(Path.Combine(dir, rel), o is string s ? s : Json.Write(o));
        W("Source/level_spec.json", spec);
        var cfg = new JObject
        {
            ["studio_version"] = StudioPipeline.Version, ["generator"] = map.Generator.Id, ["generator_version"] = map.Generator.Version, ["seed"] = map.Seed, ["requested_seed"] = spec.Seed, ["candidate_index"] = map.Generator.CandidateIndex,
            ["spec_hash"] = StudioPipeline.SpecHash(spec), ["time_budget_hit"] = r.TimeBudgetHit, ["repair_rounds"] = r.RepairRounds, ["repairs"] = JArray.FromObject(r.Repairs), ["history"] = JArray.FromObject(map.History),
            ["candidates"] = new JArray(r.Candidates.Select(c => new JObject { ["index"] = c.Index, ["seed"] = c.Seed, ["map_hash"] = c.Hash, ["accepted"] = c.Score?.Accepted ?? false, ["score"] = c.Score?.Total ?? 0, ["score_before_gate"] = c.Score?.WeightedBeforeGate ?? 0, ["error"] = c.Error }))
        };
        if (extraConfig != null) cfg.Merge(extraConfig);
        W("Source/generation_config.json", cfg.ToString().Replace("\r\n", "\n"));
        W("Source/layout_graph.json", map.Graph); W("Source/map_data.json", map);
        if (r.Graybox != null) { W("Graybox/graybox_map.json", r.Graybox); if (spec.Output.Preview) File.WriteAllBytes(Path.Combine(dir, "Graybox/graybox.png"), PreviewRenderer.Render(r.Graybox)); }
        W("Gameplay/content.json", new JObject { ["placements"] = Tok(map.Placements.Where(p => !Kinds.IsDecoration(p.Kind))), ["encounters"] = Tok(map.Encounters), ["puzzles"] = Tok(map.Puzzles), ["player_profile"] = Tok(map.Player) }.ToString().Replace("\r\n", "\n"));
        W("Environment/environment.json", new JObject { ["art_style"] = map.ArtStyle, ["theme"] = map.Theme, ["lighting"] = Tok(map.Lighting), ["placements"] = Tok(map.Placements.Where(p => Kinds.IsDecoration(p.Kind))) }.ToString().Replace("\r\n", "\n"));
        W("Navigation/navigation.json", new JObject { ["spawn"] = Tok(map.Spawn), ["goal"] = Tok(map.Goal), ["critical_path"] = Tok(map.Graph.CriticalPath), ["edges"] = Tok(map.Graph.Edges), ["traces"] = r.Playtest == null ? null : new JArray(r.Playtest.Runs.Select(p => new JObject { ["bot"] = p.Bot, ["trace"] = Tok(p.Trace) })) }.ToString(Newtonsoft.Json.Formatting.None));
        if (r.Qa != null) foreach (var c in new[] { "structural", "navigation", "gameplay", "visual", "performance" }) W($"QA/{c}_report.json", r.Qa.Only(c));
        if (r.Qa != null) W("QA/qa_report.json", r.Qa);
        if (r.Playtest != null) W("QA/playtest_report.json", r.Playtest);
        if (r.Score != null) W("QA/score_card.json", r.Score);
        if (spec.Output.Preview) { Directory.CreateDirectory(Path.Combine(dir, "Preview")); File.WriteAllBytes(Path.Combine(dir, "Preview/overview.png"), PreviewRenderer.Render(map)); if (LookPreview.Supports(map)) { var at = LookPreview.Targets(map); for (int i = 0; i < at.Count; i++) File.WriteAllBytes(Path.Combine(dir, $"Preview/look_{i + 1}.png"), LookPreview.Render(map, at[i])); } if (r.Playtest != null) File.WriteAllBytes(Path.Combine(dir, "Preview/playtest.png"), PreviewRenderer.Render(map, r.Playtest)); }
        W("QA/visual_report.md", Reports.Visual(map, spec, r)); W("README.md", Reports.Readme(map, spec, r)); W("QA/report.html", Reports.Html(map, spec, r));
        var requests = Assets.Requests(st, map, spec); if (requests.Count > 0) W("Environment/asset_requests.json", requests);

        var a = new ArtifactManifest
        {
            ArtifactId = old?.ArtifactId ?? "level_" + hash[..16], Version = (old?.Version ?? 0) + 1, Name = spec.LevelName, CreatedAt = old?.CreatedAt ?? now, UpdatedAt = now, Generator = map.Generator.Id, GeneratorVersion = map.Generator.Version, Seed = map.Seed,
            SpecHash = StudioPipeline.SpecHash(spec), MapHash = hash, JobId = jobId, Path = st.Rel(dir), QaStatus = r.Qa == null ? "not_run" : r.Success ? "passed" : "failed", Score = r.Score?.Total ?? 0, HardFailures = r.Qa?.HardFailures ?? 0, Warnings = r.Qa?.Warnings ?? 0
        };
        Seal(dir, a); return a;
    }

    /// <summary>Lists every file with its hash and writes artifact.json last.</summary>
    public static void Seal(string dir, ArtifactManifest a)
    {
        a.Files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => (f, rel: Path.GetRelativePath(dir, f).Replace('\\', '/'))).Where(f => f.rel != "artifact.json" && !f.rel.EndsWith(".tmp")).OrderBy(f => f.rel, StringComparer.Ordinal)
            .Select(f => new ArtifactFile { Path = f.rel, Role = f.rel.Contains('/') ? f.rel[..f.rel.IndexOf('/')].ToLowerInvariant() : "readme", Bytes = new FileInfo(f.f).Length, Sha256 = Sha(f.f) }).ToList();
        Studio.WriteAtomic(Path.Combine(dir, "artifact.json"), Json.Write(a));
    }

    private static JToken Tok(object o) => o == null ? JValue.CreateNull() : JToken.Parse(Json.WriteCompact(o));

    /// <summary>Accepts an output folder, a map_data.json, or an artifact id.</summary>
    public static LoadedLevel Load(Studio st, string input, string specPath = null)
    {
        string p = Directory.Exists(input) || File.Exists(input) ? input : File.Exists(st.Resolve(input)) || Directory.Exists(st.Resolve(input)) ? st.Resolve(input) : ById(st, input) ?? throw new UserException($"'{input}' is not a file, folder or known artifact id.");
        var l = new LoadedLevel();
        if (Directory.Exists(p)) { p = l.Folder = Path.GetFullPath(p); l.MapPath = Path.Combine(p, "Source", "map_data.json"); if (!File.Exists(l.MapPath)) l.MapPath = Path.Combine(p, "map_data.json"); }
        else { l.MapPath = Path.GetFullPath(p); var parent = Path.GetDirectoryName(l.MapPath); l.Folder = Path.GetFileName(parent) == "Source" ? Path.GetDirectoryName(parent) : null; }
        var text = Studio.ReadText(l.MapPath);
        try { l.Map = Json.Read<MapData>(text); } catch (Newtonsoft.Json.JsonException e) { throw new UserException($"{l.MapPath} is not map data: {e.Message}"); }
        if (l.Map?.Format != "worldstudio.map") throw new UserException($"{l.MapPath} is not map data (format '{l.Map?.Format}').");
        var af = l.Folder == null ? null : Path.Combine(l.Folder, "artifact.json"); if (af != null && File.Exists(af)) l.Artifact = Json.Read<ArtifactManifest>(File.ReadAllText(af));
        var sp = specPath ?? Path.Combine(Path.GetDirectoryName(l.MapPath), "level_spec.json");
        l.Spec = File.Exists(sp) ? SpecLoader.FromFile(st, sp) : specPath != null ? throw new UserException($"Spec not found: {specPath}") : SpecLoader.Resolve(st, new LevelSpec { LevelName = l.Map.LevelName, MapType = l.Map.MapType, Seed = l.Map.Seed, ArtStyle = l.Map.ArtStyle, Theme = l.Map.Theme, PlayerProfile = l.Map.Player, Camera = l.Map.Camera });
        return l;
    }

    private static string ById(Studio st, string id) => List(st).Where(a => a.ArtifactId == id).Select(a => st.Resolve(a.Path)).FirstOrDefault();

    public static List<ArtifactManifest> List(Studio st)
    {
        var l = new List<ArtifactManifest>(); if (!Directory.Exists(st.Output)) return l;
        foreach (var d in Directory.GetDirectories(st.Output))
        {
            var f = Path.Combine(d, "artifact.json"); if (!File.Exists(f)) continue;
            try { var a = Json.Read<ArtifactManifest>(File.ReadAllText(f)); if (a?.ArtifactId == null) continue; a.Path = st.Rel(d); l.Add(a); } catch (Newtonsoft.Json.JsonException) { }
        }
        return l.OrderByDescending(a => a.UpdatedAt, StringComparer.Ordinal).ToList();
    }
}
