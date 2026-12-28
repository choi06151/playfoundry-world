using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using WorldStudio.Core;

namespace WorldStudio.Cli;

using Json = WorldStudio.Core.Json; // the schema package has a Json namespace

/// <summary>Looks up optional integrations in the configuration. Nothing configured = everything still works.</summary>
public static class Adapters
{
    public static IAssetSource AssetSource(Studio st) { var root = st.Setting("adapters.art_studio.root"); return string.IsNullOrEmpty(root) ? null : new ArtStudioSource(st, st.Resolve(root)); }
    public static IResearchSource Research(Studio st) { var root = st.Setting("adapters.research_lab.root"); return string.IsNullOrEmpty(root) ? null : new ResearchFolder(st, st.Resolve(root)); }

    public static void Publish(Studio st, JObject evt)
    {
        var sink = st.Setting("adapters.event_log"); if (string.IsNullOrEmpty(sink)) return;
        try { evt["studio"] = "ai-world-level-design-studio"; evt["time"] = DateTime.UtcNow.ToString("O"); new JsonLinesSink(st.Resolve(sink)).Publish(evt); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { st.Log("events", e.Message); }
    }
}

/// <summary>Appends events to a file that any other tool can follow.</summary>
public sealed class JsonLinesSink(string path) : IStudioCoreSink
{
    public string Id => "jsonl";
    public void Publish(JObject evt) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.AppendAllText(path, evt.ToString(Newtonsoft.Json.Formatting.None) + "\n"); }
}

/// <summary>
/// Reads finished packages of an art studio that writes Metadata/asset_record.json, and translates our requests to its asset_spec format.
/// File contract only: no code of the other studio is loaded, and nothing is written into its folder.
/// </summary>
public sealed class ArtStudioSource(Studio st, string root) : IAssetSource
{
    public string Id => "art_studio";
    public (bool ok, string message) Probe()
    {
        var f = Path.Combine(root, "STUDIO_MANIFEST.json"); if (!File.Exists(f)) return (false, $"no STUDIO_MANIFEST.json in {root}");
        try { var m = JObject.Parse(File.ReadAllText(f)); return ((string)m["schemas"]?["asset_spec"] != null, $"{m["name"]} {m["version"]}, {Records().Count()} finished packages"); } catch (Exception e) when (e is IOException or Newtonsoft.Json.JsonException) { return (false, e.Message); }
    }

    private IEnumerable<(string dir, JObject rec)> Records()
    {
        foreach (var sub in new[] { "Output/Assets3D", "Output/Assets2D" })
        {
            var d = Path.Combine(root, sub); if (!Directory.Exists(d)) continue;
            foreach (var p in Directory.GetDirectories(d)) { var f = Path.Combine(p, "Metadata", "asset_record.json"); JObject o = null; if (File.Exists(f)) try { o = JObject.Parse(File.ReadAllText(f)); } catch (Newtonsoft.Json.JsonException) { } if (o != null) yield return (p, o); }
        }
    }

    public AssetCatalog Catalog()
    {
        var c = new AssetCatalog { Source = Id };
        foreach (var (dir, r) in Records())
        {
            var name = (string)r["asset_name"]; var file = r["files"]?.Select(f => (string)f["path"]).FirstOrDefault(f => f.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) ?? r["files"]?.Select(f => (string)f["path"]).FirstOrDefault(f => f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)); if (file == null) continue;
            string t = (string)r["qa"]?["technical"], v = (string)r["qa"]?["visual"];
            c.Assets.Add(new AssetEntry { Type = Regex.Replace(name.ToLowerInvariant(), "^ws_", ""), Path = Path.GetFullPath(Path.Combine(dir, file)), Styles = [(string)r["spec"]?["art_style"] ?? "unknown"], License = (string)r["license"], Qa = t == "FAIL" || v == "FAIL" ? "failed" : v == "PASS" ? "passed" : "unknown" });
        }
        return c;
    }

    public static JObject ToSpec(AssetRequest r) => new()
    {
        ["asset_name"] = "WS_" + string.Join("_", r.Type.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w[1..])), ["asset_type"] = r.Type.Contains("pillar") || r.Type.Contains("wall") || r.Type.Contains("arch") ? "environment" : "prop", ["pipeline"] = "3D", ["target_engine"] = "Unity", ["art_style"] = r.Style,
        ["description"] = $"{r.Type.Replace('_', ' ')} for a {r.Theme.Replace('_', ' ')} level. Footprint radius {Fmt.D(r.RadiusM)} m, pivot at the floor centre. {(r.BlocksMovement ? "Blocks movement: compact silhouette, no thin protrusions." : "Does not block movement.")} Placed {r.Count} times.",
        ["model"] = new JObject { ["polygon_budget"] = r.MaxTriangles, ["height"] = Math.Max(0.05, r.HeightM) }, ["export_formats"] = new JArray("FBX", "GLB")
    };

    public string Submit(IReadOnlyList<AssetRequest> requests)
    {
        var dir = Path.Combine(st.Workspace, "AssetRequests", Id); Directory.CreateDirectory(dir);
        foreach (var r in requests) Studio.WriteAtomic(Path.Combine(dir, ToSpec(r)["asset_name"] + ".json"), ToSpec(r).ToString());
        return $"{requests.Count} asset specs written to {st.Rel(dir)}. Start them in the art studio with its own generate command.";
    }
}

/// <summary>Reads player profiles that a research tool exported as &lt;root&gt;/player_profiles/&lt;game&gt;.json in our schema.</summary>
public sealed class ResearchFolder(Studio st, string root) : IResearchSource
{
    public string Id => "research_lab";
    private string Dir => Path.Combine(root, st.Setting("adapters.research_lab.profiles", "player_profiles"));
    public (bool ok, string message) Probe() => Directory.Exists(Dir) ? (true, $"{Directory.GetFiles(Dir, "*.json").Length} player profiles") : (false, $"no folder {Dir}");
    public PlayerProfile Player(string game)
    {
        if (game.IndexOfAny(['/', '\\', ':']) >= 0 || game.Contains("..")) throw new UserException("Game name must be a plain name."); var f = Path.Combine(Dir, game + ".json"); if (!File.Exists(f)) return null;
        var text = File.ReadAllText(f); var err = SchemaTools.Validate("player_profile", text); if (err.Count > 0) throw new UserException($"{f}: {string.Join("; ", err)}"); return Json.Read<PlayerProfile>(text);
    }
}
