using System.Net;
using System.Text;
using WorldStudio.Core;

namespace WorldStudio.Cli;

using Json = WorldStudio.Core.Json; // the schema package has a Json namespace

public static class Reports
{
    private static string F(double v) => Fmt.D(Math.Round(v, 2));

    public static string Readme(MapData m, LevelSpec s, PipelineResult r)
    {
        var b = new StringBuilder();
        b.AppendLine($"# {m.LevelName}\n").AppendLine(string.IsNullOrWhiteSpace(s.DesignIntent) ? "" : "> " + s.DesignIntent.Replace("\n", "\n> ") + "\n");
        b.AppendLine($"| | |\n|---|---|\n| Map type | {m.MapType} |\n| Generator | {m.Generator.Id} {m.Generator.Version} |\n| Seed | {m.Seed} (requested {s.Seed}, candidate {m.Generator.CandidateIndex}) |\n| Style / theme | {m.ArtStyle} / {m.Theme} |\n| QA | {(r.Success ? "accepted" : "NOT accepted")}, {r.Qa?.HardFailures ?? 0} hard failures, {r.Qa?.Warnings ?? 0} warnings |\n| Score | {F(r.Score?.Total ?? 0)} / 100 (relative index, not a measure of fun) |\n");
        b.AppendLine("![overview](Preview/overview.png)\n");
        if (m.Graph.Nodes.Count is > 0 and < 60)
        {
            b.AppendLine("## Rooms and sections\n\n| Id | Role | On critical path | Depth | Notes |\n|---|---|---|---|---|");
            foreach (var n in m.Graph.Nodes) b.AppendLine($"| {n.Id} | {n.Role} | {(n.Critical ? "yes" : "")} | {n.Depth} | {n.Notes} |");
            b.AppendLine();
        }
        b.AppendLine("## Reproduce\n\n```\nworldstudio generate --spec Source/level_spec.json\n```\n\nThe same spec and studio version give the same `map_data.json`, unless `time_budget_hit` is true in `Source/generation_config.json`.");
        b.AppendLine("\n## Edit\n\nChange `Source/map_data.json` and run `worldstudio evaluate --input <this folder>`; or export to an engine and edit there. Regeneration writes a new folder, your edits stay.");
        return b.ToString().Replace("\r\n", "\n");
    }

    public static string Visual(MapData m, LevelSpec s, PipelineResult r)
    {
        var b = new StringBuilder($"# Visual report: {m.LevelName}\n\nAll values below are computed from map data. They say whether the placement rules hold, not whether the level looks good; a person or a vision-capable agent has to look at the images.\n\n![overview](../Preview/overview.png)\n\n");
        foreach (var c in r.Qa?.Checks.Where(c => c.Category == "visual") ?? []) b.Append($"- **{c.Status}** `{c.Id}`: {c.Message}\n");
        b.Append($"\n| Placed | Count |\n|---|---|\n"); foreach (var g in m.Placements.Where(p => Kinds.IsDecoration(p.Kind)).GroupBy(p => p.Type).OrderByDescending(g => g.Count())) b.Append($"| {g.Key} | {g.Count()} |\n");
        var notes = m.Placements.Where(p => !string.IsNullOrEmpty(p.Notes) && Kinds.IsDecoration(p.Kind)).Select(p => $"- {p.Room}: {p.Notes}").Distinct().ToList(); if (notes.Count > 0) b.Append("\n## Environmental storytelling\n\n" + string.Join("\n", notes) + "\n");
        return b.ToString();
    }

    private const string Css = "body{font:15px/1.5 system-ui,sans-serif;margin:0 auto;max-width:1080px;padding:24px;background:#14161a;color:#dfe3ea}h1,h2{font-weight:600}img{max-width:100%;border-radius:6px}table{border-collapse:collapse;width:100%;margin:12px 0}td,th{padding:6px 10px;border-bottom:1px solid #2c313a;text-align:left;vertical-align:top}.pass{color:#79c98b}.warn{color:#e5b95c}.fail{color:#f07b72}.unknown{color:#a3abb8}.muted{color:#98a1af}.bar{background:#2c313a;height:8px;border-radius:4px}.bar i{display:block;height:8px;border-radius:4px;background:#6aa3f0}code{color:#b8c7de}";
    private static string E(string s) => WebUtility.HtmlEncode(s ?? "");

    /// <summary>Self-contained page; the preview image is embedded.</summary>
    public static string Html(MapData m, LevelSpec s, PipelineResult r)
    {
        var b = new StringBuilder($"<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>{E(m.LevelName)}</title><style>{Css}</style><h1>{E(m.LevelName)}</h1><p class=muted>{E(m.MapType)}, seed {m.Seed}, generator {E(m.Generator.Id)}</p>");
        b.Append($"<p class={(r.Success ? "pass" : "fail")}>{E(r.Message)}</p><img alt=\"Map with playtest paths\" src=\"data:image/png;base64,{Convert.ToBase64String(PreviewRenderer.Render(m, r.Playtest, 1000))}\">");
        if (r.Score != null) { b.Append($"<h2>Score {F(r.Score.Total)}</h2><p class=muted>{E(r.Score.Note)}</p><table>"); foreach (var k in r.Score.Metrics) { r.Score.Weights.TryGetValue(k.Key, out var w); b.Append($"<tr><td>{E(k.Key)}<td style=\"width:45%\"><div class=bar><i style=\"width:{F(Math.Clamp(k.Value <= 1 ? k.Value * 100 : k.Value, 0, 100))}%\"></i></div><td>{F(k.Value)}<td class=muted>weight {F(w)}"); } b.Append("</table>"); }
        if (r.Qa != null) { b.Append("<h2>Checks</h2><table><tr><th>Status<th>Check<th>Result<th>Evidence"); foreach (var c in r.Qa.Checks.OrderBy(c => c.Status switch { "fail" => 0, "unknown" => 1, "warn" => 2, _ => 3 })) b.Append($"<tr><td class={c.Status}>{c.Status}{(c.Hard ? " *" : "")}<td><code>{E(c.Id)}</code><td>{E(c.Message)}<td class=muted>{E(c.Evidence)}"); b.Append("</table><p class=muted>* a failure here rejects the map whatever its score is.</p>"); }
        if (r.Playtest != null) { b.Append("<h2>Playtest bots</h2><table><tr><th>Bot<th>Result<th>Seconds<th>Metres<th>Stuck"); foreach (var p in r.Playtest.Runs) b.Append($"<tr><td>{E(p.Bot)}<td class={(p.Success ? "pass" : "fail")}>{(p.Success ? "finished" : E(p.Failure ?? "failed"))}<td>{F(p.Seconds)}<td>{F(p.Distance)}<td>{p.StuckEvents}"); b.Append("</table>"); }
        return b.Append("</html>").ToString();
    }

    public static string Compare(List<(string name, MapData map, ScoreCard score, QaReport qa)> rows)
    {
        var b = new StringBuilder($"<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>Candidates</title><style>{Css}body{{max-width:1500px}}.g{{display:grid;grid-template-columns:repeat(auto-fill,minmax(320px,1fr));gap:20px}}</style><h1>Candidates</h1><p class=muted>Scores are a relative index for the same spec.</p><div class=g>");
        foreach (var r in rows) b.Append($"<section><h2>{E(r.name)}</h2><img alt=\"\" src=\"data:image/png;base64,{Convert.ToBase64String(PreviewRenderer.Render(r.map, null, 480))}\"><p><b>{F(r.score.Total)}</b> <span class={(r.score.Accepted ? "pass" : "fail")}>{(r.score.Accepted ? "accepted" : "rejected")}</span></p><table>{string.Concat(r.score.Metrics.Select(k => $"<tr><td>{E(k.Key)}<td>{F(k.Value)}"))}</table><p class=muted>{E(string.Join("; ", r.qa.Checks.Where(c => c.Status == "fail").Select(c => c.Message).Take(4)))}</p></section>");
        return b.Append("</div></html>").ToString();
    }
}
