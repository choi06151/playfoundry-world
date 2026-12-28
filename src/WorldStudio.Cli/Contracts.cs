using WorldStudio.Core;

namespace WorldStudio.Cli;

public sealed class ArtifactFile { public string Path { get; set; } public string Role { get; set; } public long Bytes { get; set; } public string Sha256 { get; set; } }

/// <summary>Written next to every generated level as artifact.json. The only place with timestamps.</summary>
public sealed class ArtifactManifest
{
    public string ManifestVersion { get; set; } = "1.0";
    /// <summary>Unique and stable: derived from the map's content hash.</summary>
    public string ArtifactId { get; set; }
    /// <summary>1 for the first write of this content, +1 for each later rewrite (re-decoration, new QA).</summary>
    public int Version { get; set; } = 1;
    public string Kind { get; set; } = "level";
    public string Name { get; set; }
    public string CreatedAt { get; set; }
    public string UpdatedAt { get; set; }
    public string Studio { get; set; } = "ai-world-level-design-studio";
    public string StudioVersion { get; set; } = StudioPipeline.Version;
    public string Generator { get; set; }
    public string GeneratorVersion { get; set; }
    public long Seed { get; set; }
    public string SpecHash { get; set; }
    public string MapHash { get; set; }
    public string JobId { get; set; }
    /// <summary>Folder, relative to the studio root when inside it.</summary>
    public string Path { get; set; }
    /// <summary>Resolved generation settings live in this file.</summary>
    public string ConfigFile { get; set; } = "Source/generation_config.json";
    public string QaStatus { get; set; } = "not_run";
    public double Score { get; set; }
    public int HardFailures { get; set; }
    public int Warnings { get; set; }
    public List<ArtifactFile> Files { get; set; } = [];
}

public sealed class JobRecord
{
    public string JobId { get; set; }
    /// <summary>generate | graybox | export_unity</summary>
    public string Kind { get; set; }
    public string Status { get; set; } = "queued";
    public string Stage { get; set; }
    public double Progress { get; set; }
    public int Attempt { get; set; }
    public string CreatedAt { get; set; }
    public string StartedAt { get; set; }
    public string FinishedAt { get; set; }
    public int Pid { get; set; }
    /// <summary>Process start time, to tell a live worker from a recycled pid.</summary>
    public string PidStartedAt { get; set; }
    public Newtonsoft.Json.Linq.JObject Request { get; set; }
    public Newtonsoft.Json.Linq.JObject Result { get; set; }
    public string Error { get; set; }
}

/// <summary>Assets this studio may place. Adapters produce it from whatever the asset source offers.</summary>
public sealed class AssetCatalog { public string CatalogVersion { get; set; } = "1.0"; public string Source { get; set; } public List<AssetEntry> Assets { get; set; } = []; }
public sealed class AssetEntry
{
    /// <summary>Placement type this asset fulfils, e.g. "urn".</summary>
    public string Type { get; set; }
    /// <summary>File or engine asset path.</summary>
    public string Path { get; set; }
    public List<string> Styles { get; set; }
    /// <summary>Width, height, depth in metres.</summary>
    public Vec3? Size { get; set; }
    public int Triangles { get; set; }
    public string License { get; set; }
    /// <summary>passed | failed | unknown</summary>
    public string Qa { get; set; } = "unknown";
}
/// <summary>Neutral description of a missing asset. An art pipeline adapter translates it; without one it waits in the outbox.</summary>
public sealed class AssetRequest
{
    public string RequestId { get; set; }
    public string CreatedAt { get; set; }
    /// <summary>requested | in_progress | completed | failed</summary>
    public string Status { get; set; } = "requested";
    public string Type { get; set; }
    public string Style { get; set; }
    public string Theme { get; set; }
    public double RadiusM { get; set; }
    public double HeightM { get; set; }
    public bool BlocksMovement { get; set; }
    public int Count { get; set; }
    public int MaxTriangles { get; set; }
    public string Fallback { get; set; } = "built-in primitive";
    public string RequestedBy { get; set; }
    public string Result { get; set; }
}
