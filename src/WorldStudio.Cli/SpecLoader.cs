using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using WorldStudio.Core;

namespace WorldStudio.Cli;

using Json = WorldStudio.Core.Json; // the schema package has a Json namespace

public sealed class SpecDraft { public LevelSpec Spec; public List<string> Assumptions = []; }

public static class SpecLoader
{
    private static bool _styles;
    public static void LoadStyles(Studio s)
    {
        if (_styles) return; _styles = true;
        var d = Path.Combine(s.Profiles, "ArtStyle"); if (!Directory.Exists(d)) return;
        foreach (var f in Directory.GetFiles(d, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            var text = File.ReadAllText(f); var err = SchemaTools.Validate("style_profile", text);
            if (err.Count > 0) throw new UserException($"{s.Rel(f)}: {string.Join("; ", err)}");
            Styles.Register(Json.Read<StyleProfile>(text));
        }
    }

    public static LevelSpec FromFile(Studio s, string path) => FromJson(s, Studio.ReadText(File.Exists(path) ? path : FindTemplate(s, path) ?? path), path);

    public static string FindTemplate(Studio s, string id)
    {
        if (!Directory.Exists(s.Templates)) return null;
        return Directory.GetFiles(s.Templates, "*.json", SearchOption.AllDirectories).FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals(id, StringComparison.OrdinalIgnoreCase) && !f.Contains("TileSets"));
    }

    public static LevelSpec FromJson(Studio s, string json, string name = "spec")
    {
        LoadStyles(s);
        var err = SchemaTools.Validate("level_spec", json);
        if (err.Count > 0) throw new UserException($"{name} is not a valid level spec:\n  " + string.Join("\n  ", err));
        var o = Json.Parse(json); o.Remove("$schema");
        return Resolve(s, Json.ReadStrict<LevelSpec>(o.ToString()));
    }

    /// <summary>Replaces references by values so that the resolved spec is self-contained and hashable.</summary>
    public static LevelSpec Resolve(Studio s, LevelSpec spec)
    {
        LoadStyles(s);
        if (spec.PlayerProfile == null && !string.IsNullOrEmpty(spec.PlayerProfileRef)) spec.PlayerProfile = spec.PlayerProfileRef.StartsWith("research:") ? Researched(s, spec.PlayerProfileRef["research:".Length..]) : Profile<PlayerProfile>(s, "Player", spec.PlayerProfileRef, "player_profile");
        spec.PlayerProfile ??= new PlayerProfile();
        spec.Performance ??= new PerformanceSpec();
        if (spec.Performance.Budget == null && !string.IsNullOrEmpty(spec.Performance.TargetHardwareProfile)) spec.Performance.Budget = Profile<PerformanceBudget>(s, "Performance", spec.Performance.TargetHardwareProfile, "performance_budget");
        try { StudioPipeline.CheckSpec(spec); } catch (SpecException e) { throw new UserException(e.Message); }
        return spec;
    }

    private static PlayerProfile Researched(Studio s, string game) => (Adapters.Research(s) ?? throw new UserException("player_profile_ref 'research:' needs adapters.research_lab.root.")).Player(game) ?? throw new UserException($"The research folder has no player profile '{game}'.");

    private static T Profile<T>(Studio s, string kind, string name, string schema)
    {
        if (name.IndexOfAny(['/', '\\', ':']) >= 0 || name.Contains("..")) throw new UserException($"Profile name '{name}' must be a plain name.");
        var f = Path.Combine(s.Profiles, kind, name + ".json");
        if (!File.Exists(f)) throw new UserException($"Profile '{name}' not found in {s.Rel(Path.GetDirectoryName(f))}. Available: {string.Join(", ", Directory.Exists(Path.GetDirectoryName(f)) ? Directory.GetFiles(Path.GetDirectoryName(f), "*.json").Select(Path.GetFileNameWithoutExtension) : [])}");
        var text = File.ReadAllText(f); var err = SchemaTools.Validate(schema, text);
        if (err.Count > 0) throw new UserException($"{s.Rel(f)}: {string.Join("; ", err)}");
        return Json.Read<T>(text);
    }

    /// <summary>
    /// Keyword reader for Korean and English briefs. It is the no-LLM fallback: an agent that understands the brief should write the spec itself
    /// and only use this as a first draft. Everything it did not find is listed as an assumption.
    /// </summary>
    public static SpecDraft FromText(Studio s, string text)
    {
        var d = new SpecDraft(); var t = text.ToLowerInvariant(); var sp = new LevelSpec { DesignIntent = text.Trim() }; d.Spec = sp;
        bool Has(params string[] w) => w.Any(t.Contains);
        int? Num(string pattern) { var m = Regex.Match(t, pattern); return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null; }

        if (Has("큐브 월드", "큐브월드", "cube world")) sp.MapType = MapTypes.CubeWorld;
        else if (Has("복셀", "voxel", "마인크래프트")) sp.MapType = MapTypes.Voxel;
        else if (Has("파쿠르", "parkour", "점프맵")) sp.MapType = MapTypes.Parkour;
        else if (Has("플랫포머", "platformer", "횡스크롤")) sp.MapType = MapTypes.Platformer2D;
        else if (Has("던전", "dungeon", "로그라이", "rogueli")) sp.MapType = Has("2d", "타일맵", "tilemap") ? MapTypes.TilemapDungeon : MapTypes.Dungeon;
        else if (Has("보스룸", "보스 룸", "보스전", "boss arena", "boss room")) sp.MapType = MapTypes.BossArena;
        else if (Has("아레나", "투기장", "arena")) sp.MapType = MapTypes.CombatArena;
        else if (Has("동굴", "cave")) sp.MapType = MapTypes.Cave;
        else if (Has("타일맵", "tilemap")) sp.MapType = MapTypes.TilemapWfc;
        else if (Has("산", "강", "섬", "자연", "평야", "mountain", "river", "island", "terrain", "nature")) sp.MapType = MapTypes.Terrain;
        else d.Assumptions.Add("map_type: nothing recognisable, using dungeon");
        sp.Dimension = sp.MapType is MapTypes.TilemapDungeon or MapTypes.TilemapWfc or MapTypes.Platformer2D ? "2D" : "3D";
        sp.LevelName = char.ToUpperInvariant(sp.MapType[0]) + sp.MapType[1..];

        if (Has("다크 판타지", "dark fantasy", "고딕", "gothic")) { sp.ArtStyle = "stylized_dark_fantasy"; } else if (Has("숲", "forest")) sp.ArtStyle = "stylized_forest"; else if (Has("네온", "neon", "추상")) sp.ArtStyle = "abstract_neon"; else { sp.ArtStyle = sp.MapType is MapTypes.Terrain or MapTypes.Voxel ? "stylized_nature" : sp.MapType is MapTypes.Parkour or MapTypes.CubeWorld ? "abstract_sky" : "stylized_dark_fantasy"; d.Assumptions.Add("art_style: not stated, using " + sp.ArtStyle); }
        if (Has("카툰", "만화", "셀셰이딩", "셀 셰이딩", "cartoon", "toon", "cel shad", "cel-shad")) sp.Environment.Look = Looks.Cartoon; else if (Has("스타일라이즈", "stylized", "stylised")) sp.Environment.Look = Looks.Stylized;
        else if (Has("실사", "사실적", "realistic", "photoreal")) d.Assumptions.Add("look: generated maps can be drawn plain, stylized or cartoon; realistic places are built from scans, see Docs/Guides/SCENES.md");
        sp.Theme = Has("성당", "cathedral") ? "ruined_cathedral" : Has("숲", "forest") ? "forest_ruins" : Has("설원", "snow") ? "snowfield" : Has("고대", "ancient") ? "ancient_ruins" : "default";

        var p = new PlayerProfile { Name = "from_brief", Source = "assumed" }; sp.PlayerProfile = p;
        if (Has("대쉬", "대시", "dash")) { bool fast = Has("빠른 대쉬", "빠른 대시", "fast dash", "quick dash"); p.DashDistance = 4.5; p.DashDuration = fast ? 0.15 : 0.2; p.DashCooldown = fast ? 0.7 : 1.0; d.Assumptions.Add($"player dash: {p.DashDistance} m in {p.DashDuration} s, cooldown {p.DashCooldown} s (not measured from the game)"); }
        if (Has("더블 점프", "더블점프", "2단 점프", "double jump")) p.DoubleJump = true;
        if (sp.MapType == MapTypes.Parkour && !p.DoubleJump && p.DashDistance == 0) { p.DoubleJump = true; p.DashDistance = 4; d.Assumptions.Add("parkour: double jump and dash assumed"); }
        d.Assumptions.Add($"player speed {p.MovementSpeed} m/s, jump {p.JumpHeight} m, radius {p.CharacterRadius} m: defaults; replace with the game's real values");

        var l = sp.Layout; var rooms = Num(@"방[은이가을]?\s*(?:약\s*)?(\d+)\s*개") ?? Num(@"(\d+)\s*개(?:\s*정도)?의?\s*방") ?? Num(@"(\d+)\s*rooms?");
        if (rooms != null) l.RoomCount = Math.Clamp(rooms.Value, 4, 200); else if (sp.MapType is MapTypes.Dungeon or MapTypes.TilemapDungeon) { l.RoomCount = 15; d.Assumptions.Add("room_count: not stated, using 15"); }
        int Count(int def, params string[] w) { if (!Has(w)) return 0; foreach (var k in w) { var m = Regex.Match(t, Regex.Escape(k) + @"\s*(\d+)\s*개"); if (m.Success) return int.Parse(m.Groups[1].Value); } return def; }
        bool named = Has("보스", "boss", "상점", "shop", "비밀", "secret", "보상", "treasure");
        if (sp.MapType is MapTypes.Dungeon or MapTypes.TilemapDungeon)
        {
            if (named) { l.BossRoomCount = Has("보스", "boss") ? 1 : 0; l.ShopCount = Count(1, "상점", "shop"); l.SecretRoomCount = Count(1, "비밀방", "비밀 방", "비밀", "secret"); l.TreasureRoomCount = Count(1, "보상방", "보상 방", "보상", "보물", "treasure"); } else d.Assumptions.Add("special rooms: not stated, using one boss, shop, secret and treasure room");
            l.LockCount = 1; l.LoopCount = 2; l.BranchCount = Math.Clamp(l.RoomCount / 4, 2, 6);
            if (sp.MapType == MapTypes.TilemapDungeon) { l.Width = l.Height = 64; l.LockCount = 0; l.RoomCount = rooms ?? 10; } else l.MaxElevationChange = 1.5;
            int need = l.LockCount + l.ShopCount + l.TreasureRoomCount; l.CriticalPathLength = sp.MapType == MapTypes.Dungeon ? Math.Clamp((int)Math.Round(l.RoomCount * 0.55), 4, Math.Max(4, l.RoomCount - l.SecretRoomCount - need)) : 0;
        }
        sp.Gameplay.PuzzleEnabled = Has("퍼즐", "puzzle"); sp.Gameplay.CombatEnabled = !Has("전투 없", "no combat"); if (Has("어려", "하드", "hard")) sp.Gameplay.Difficulty = 0.75; else if (Has("쉬운", "쉽게", "easy")) sp.Gameplay.Difficulty = 0.3;
        var min = Num(@"(\d+)\s*분") ?? Num(@"(\d+)\s*min"); if (min != null) sp.Gameplay.TargetPlaytimeMinutes = min.Value;
        if (Has("밤", "night")) sp.Environment.TimeOfDay = "night"; else if (Has("노을", "석양", "dusk", "sunset")) sp.Environment.TimeOfDay = "dusk";
        if (Has("눈 내리", "눈보라", "snowing")) sp.Environment.Weather = "snow"; else if (Has("비 오", "비가", "rain")) sp.Environment.Weather = "rain"; else if (Has("안개", "fog", "mist")) sp.Environment.Weather = "mist";
        if (sp.MapType == MapTypes.Terrain) sp.Terrain = new TerrainSpec { Preset = Has("섬", "island") ? "island" : Has("평야", "plain") ? "plains" : Has("숲", "forest") && !Has("산", "mountain") ? "forest_hills" : "mountain_river" };
        if (Has("언리얼", "unreal")) sp.TargetEngine = "unreal";
        var seed = Num(@"(?:seed|시드)\s*[:=]?\s*(\d+)"); if (seed != null) sp.Seed = seed.Value; else { sp.Seed = (long)(Hash.Fnv64(text.Trim()) % 1000000); d.Assumptions.Add("seed: derived from the text (" + sp.Seed + ")"); }
        return d;
    }
}
