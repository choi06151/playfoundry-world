using System.Collections;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Json.Schema;
using Newtonsoft.Json.Serialization;
using WorldStudio.Core;

namespace WorldStudio.Cli;

using Json = WorldStudio.Core.Json; // the schema package has a Json namespace

/// <summary>JSON Schemas are generated from the C# contract (types + XML docs), so they cannot drift; a test compares the files.</summary>
public static class SchemaTools
{
    private static readonly SnakeCaseNamingStrategy Snake = new();
    private static readonly Dictionary<string, string[]> Enums = new()
    {
        ["LevelSpec.MapType"] = ["tilemap_dungeon", "tilemap_wfc", "platformer_2d", "dungeon", "cave", "boss_arena", "combat_arena", "voxel_world", "natural_terrain", "parkour", "cube_world"],
        ["LevelSpec.GenerationMode"] = ["ai_directed", "procedural", "hybrid"],
        ["LevelSpec.Dimension"] = ["2D", "3D"],
        ["GameplaySpec.DifficultyCurve"] = ["rising", "wave", "flat"],
        ["CameraProfile.Type"] = ["quarter_view", "top_down", "third_person", "first_person", "side_view"],
        ["ArenaSpec.Shape"] = ["rectangle", "circle", "cathedral"],
        ["BossAttack.Shape"] = ["circle", "cone", "line", "ring"],
        ["TerrainSpec.Preset"] = ["mountain_river", "island", "plains", "forest_hills"],
        ["VoxelSpec.Mesher"] = ["greedy", "marching_cubes", "naive"],
        ["EnemyArchetype.Role"] = ["melee", "ranged", "charger", "tank", "swarm", "flyer"],
        ["EnvironmentSpec.TimeOfDay"] = ["dawn", "day", "dusk", "night", "interior"],
        ["EnvironmentSpec.Weather"] = ["clear", "rain", "snow", "ash", "mist"],
        ["DirectedLink.Kind"] = ["corridor", "secret", "locked"],
        ["QaCheck.Status"] = ["pass", "warn", "fail", "unknown"],
        ["QaCheck.Evidence"] = ["computed", "static_estimate", "simulation", "engine_measured"],
        ["JobRecord.Status"] = ["queued", "running", "succeeded", "failed", "cancelled", "interrupted"],
        ["ArtifactManifest.QaStatus"] = ["passed", "failed", "not_run"],
    };
    private static readonly Dictionary<string, (double? min, double? max, bool exclusiveMin)> Ranges = new()
    {
        ["PlayerProfile.MovementSpeed"] = (0, null, true), ["PlayerProfile.Gravity"] = (0, null, true), ["PlayerProfile.CharacterRadius"] = (0, 3, true), ["PlayerProfile.JumpHeight"] = (0, null, false),
        ["PlayerProfile.DashDistance"] = (0, null, false), ["PlayerProfile.StepHeight"] = (0, null, true), ["PlayerProfile.ReachSafety"] = (0, 1, true), ["PlayerProfile.AirControl"] = (0, 1, false),
        ["LayoutSpec.CellSize"] = (0, null, true), ["LayoutSpec.RoomCount"] = (1, 200, false), ["LayoutSpec.CriticalPathLength"] = (0, 200, false), ["LayoutSpec.BossRoomCount"] = (0, 1, false), ["LayoutSpec.LockCount"] = (0, 8, false),
        ["GameplaySpec.Difficulty"] = (0, 1, false), ["GenerationSpec.CandidateCount"] = (1, 512, false), ["GenerationSpec.TopK"] = (1, 16, false), ["GenerationSpec.MaxRepairIterations"] = (0, 20, false), ["CubeWorldSpec.SlotsPerFace"] = (2, 8, false),
        ["VoxelSpec.ChunkSize"] = (4, 64, false), ["VoxelSpec.ChunksX"] = (1, 32, false), ["VoxelSpec.ChunksY"] = (1, 16, false), ["VoxelSpec.ChunksZ"] = (1, 32, false), ["TerrainSpec.Resolution"] = (33, 1025, false),
    };

    public static readonly (string file, Type type, string title, bool strict)[] All =
    [
        ("level_spec", typeof(LevelSpec), "Level specification (input)", true),
        ("player_profile", typeof(PlayerProfile), "Player ability profile (input)", true),
        ("style_profile", typeof(StyleProfile), "Art style profile (input)", true),
        ("performance_budget", typeof(PerformanceBudget), "Performance budget (input)", true),
        ("map_data", typeof(MapData), "Engine-neutral map (output)", false),
        ("qa_report", typeof(QaReport), "QA report (output)", false),
        ("playtest_report", typeof(PlaytestReport), "Automated playtest report (output)", false),
        ("score_card", typeof(ScoreCard), "Candidate score card (output)", false),
        ("artifact_manifest", typeof(ArtifactManifest), "Provenance of a generated artifact (output)", false),
        ("job", typeof(JobRecord), "Job state (output)", false),
        ("asset_catalog", typeof(AssetCatalog), "Asset catalogue (input)", true),
        ("asset_request", typeof(AssetRequest), "Request for a missing asset (output)", false),
    ];

    private static Dictionary<string, string> _docs;
    private static Dictionary<string, string> Docs()
    {
        if (_docs != null) return _docs;
        var d = new Dictionary<string, string>();
        var f = Path.Combine(AppContext.BaseDirectory, "WorldStudio.Core.xml");
        if (File.Exists(f))
            foreach (var m in XDocument.Load(f).Descendants("member"))
            {
                var s = m.Element("summary"); if (s == null) continue;
                foreach (var see in s.Descendants("see").ToList()) see.ReplaceWith(((string)see.Attribute("cref") ?? "").Split('.').Last());
                d[(string)m.Attribute("name")] = Regex.Replace(s.Value, @"\s+", " ").Trim();
            }
        return _docs = d;
    }

    public static string Generate(string file)
    {
        var e = All.First(a => a.file == file);
        var defs = new JsonObject();
        var root = Object(e.type, defs, e.strict);
        var o = new JsonObject { ["$schema"] = "https://json-schema.org/draft/2020-12/schema", ["$id"] = $"worldstudio:{file}", ["title"] = e.title };
        foreach (var kv in root.ToList()) { root.Remove(kv.Key); o[kv.Key] = kv.Value; }
        // editors add "$schema" to documents
        ((JsonObject)o["properties"])["$schema"] = new JsonObject { ["type"] = "string" };
        if (defs.Count > 0) { var sorted = new JsonObject(); foreach (var kv in defs.OrderBy(k => k.Key, StringComparer.Ordinal).ToList()) { defs.Remove(kv.Key); sorted[kv.Key] = kv.Value; } o["$defs"] = sorted; }
        return o.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Replace("\r\n", "\n") + "\n";
    }

    private static JsonObject Object(Type t, JsonObject defs, bool strict)
    {
        var props = new JsonObject();
        foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite && p.GetCustomAttribute<Newtonsoft.Json.JsonIgnoreAttribute>() == null))
        {
            var s = Schema(p.PropertyType, defs, strict);
            string key = t.Name + "." + p.Name;
            if (Enums.TryGetValue(key, out var en)) { var a = new JsonArray(); foreach (var v in en) a.Add(v); s["enum"] = a; }
            if (Ranges.TryGetValue(key, out var r)) { if (r.min != null) s[r.exclusiveMin ? "exclusiveMinimum" : "minimum"] = r.min; if (r.max != null) s["maximum"] = r.max; }
            if (Docs().TryGetValue($"P:{t.FullName}.{p.Name}", out var doc)) s["description"] = doc;
            props[Snake.GetPropertyName(p.Name, false)] = s;
        }
        var o = new JsonObject { ["type"] = "object" };
        if (Docs().TryGetValue("T:" + t.FullName, out var td)) o["description"] = td;
        o["properties"] = props;
        o["additionalProperties"] = !strict;
        return o;
    }

    private static JsonObject Schema(Type t, JsonObject defs, bool strict)
    {
        t = Nullable.GetUnderlyingType(t) ?? t;
        if (t == typeof(string)) return new() { ["type"] = "string" };
        if (t == typeof(bool)) return new() { ["type"] = "boolean" };
        if (t == typeof(int) || t == typeof(long)) return new() { ["type"] = "integer" };
        if (t == typeof(double)) return new() { ["type"] = "number" };
        if (t == typeof(DateTime)) return new() { ["type"] = "string", ["format"] = "date-time" };
        if (t == typeof(Vec3)) return new() { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "number" }, ["minItems"] = 3, ["maxItems"] = 3 };
        if (t == typeof(RectI)) return new() { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "integer" }, ["minItems"] = 4, ["maxItems"] = 4 };
        if (typeof(Newtonsoft.Json.Linq.JToken).IsAssignableFrom(t) || t == typeof(object)) return new();
        if (t.IsArray) return new() { ["type"] = "array", ["items"] = Schema(t.GetElementType(), defs, strict) };
        if (typeof(IDictionary).IsAssignableFrom(t)) return new() { ["type"] = "object", ["additionalProperties"] = Schema(t.GetGenericArguments()[1], defs, strict) };
        if (typeof(IEnumerable).IsAssignableFrom(t)) return new() { ["type"] = "array", ["items"] = Schema(t.GetGenericArguments()[0], defs, strict) };
        var name = Snake.GetPropertyName(t.Name, false);
        if (!defs.ContainsKey(name)) { defs[name] = new JsonObject(); defs[name] = Object(t, defs, strict); }
        return new() { ["$ref"] = "#/$defs/" + name };
    }

    private static readonly Dictionary<string, JsonSchema> Cache = new();
    /// <summary>Empty list = valid.</summary>
    public static List<string> Validate(string file, string json)
    {
        System.Text.Json.JsonElement node;
        try { node = System.Text.Json.JsonDocument.Parse(json).RootElement; } catch (System.Text.Json.JsonException e) { return ["not valid JSON: " + e.Message]; }
        JsonSchema schema;
        // parsing registers the $id globally, so parse each schema once
        lock (Cache) if (!Cache.TryGetValue(file, out schema)) Cache[file] = schema = JsonSchema.FromText(Generate(file));
        var res = schema.Evaluate(node, new EvaluationOptions { OutputFormat = OutputFormat.List });
        if (res.IsValid) return [];
        var l = new List<string>();
        foreach (var d in res.Details ?? []) if (d.Errors != null) foreach (var er in d.Errors) l.Add($"{(d.InstanceLocation.ToString() == "" ? "/" : d.InstanceLocation.ToString())}: {(er.Value == "All values fail against the false schema" ? "unknown property" : er.Value)}");
        return l.Count == 0 ? ["does not match the schema"] : l.Distinct().Take(12).ToList();
    }
}
