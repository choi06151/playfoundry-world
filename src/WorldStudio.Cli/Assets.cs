using Newtonsoft.Json.Linq;
using WorldStudio.Core;

namespace WorldStudio.Cli;

using Json = WorldStudio.Core.Json; // the schema package has a Json namespace

/// <summary>
/// Optional asset source. Implement it to connect an art pipeline; the studio works with none, using built-in primitives.
/// </summary>
public interface IAssetSource
{
    string Id { get; }
    /// <summary>Human-readable state; ok = false means it cannot be used now.</summary>
    (bool ok, string message) Probe();
    AssetCatalog Catalog();
    /// <summary>Hands over requests. Returns what happened.</summary>
    string Submit(IReadOnlyList<AssetRequest> requests);
}

/// <summary>Optional source of player and genre data.</summary>
public interface IResearchSource
{
    string Id { get; }
    (bool ok, string message) Probe();
    /// <summary>Player profile measured or estimated by research, or null.</summary>
    PlayerProfile Player(string game);
}

/// <summary>Optional receiver of finished artifacts and job changes: the extension point for a future shared Studio Core.</summary>
public interface IStudioCoreSink { string Id { get; } void Publish(JObject evt); }

public static class Assets
{
    public static AssetCatalog Load(Studio st, LevelSpec spec)
    {
        var path = spec.Environment.AssetCatalog; if (string.IsNullOrEmpty(path)) return Adapters.AssetSource(st)?.Catalog();
        var f = st.Resolve(path); if (Directory.Exists(f)) f = Path.Combine(f, "asset_catalog.json");
        var text = Studio.ReadText(f); var err = SchemaTools.Validate("asset_catalog", text); if (err.Count > 0) throw new UserException($"{path}: {string.Join("; ", err)}");
        return Json.Read<AssetCatalog>(text);
    }

    /// <summary>One request per decoration type that no catalogue entry covers.</summary>
    public static List<AssetRequest> Requests(Studio st, MapData map, LevelSpec spec)
    {
        AssetCatalog cat; try { cat = Load(st, spec); } catch (Exception e) when (e is not UserException) { st.Log("assets", "catalogue unavailable: " + e.Message); cat = null; }
        var have = new HashSet<string>(cat?.Assets.Where(a => a.Qa != "failed").Select(a => a.Type) ?? []); var l = new List<AssetRequest>(); string hash = map.ContentHash()[..8];
        foreach (var g in map.Placements.Where(p => p.Kind is Kinds.Prop or Kinds.Vegetation or Kinds.Landmark && !have.Contains(p.Type)).GroupBy(p => p.Type).OrderBy(g => g.Key, StringComparer.Ordinal))
            l.Add(new AssetRequest { RequestId = $"asset_{hash}_{g.Key}", CreatedAt = DateTime.UtcNow.ToString("O"), Type = g.Key, Style = map.ArtStyle, Theme = map.Theme, RadiusM = Math.Round(g.Max(p => p.Radius), 2), HeightM = Math.Round(g.Max(p => p.Height), 2), BlocksMovement = g.Any(p => p.Blocks), Count = g.Count(), MaxTriangles = g.First().Kind == Kinds.Landmark ? 12000 : g.Count() > 40 ? 800 : 3000, RequestedBy = map.LevelName });
        return l;
    }
}
