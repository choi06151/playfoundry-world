using System.Collections.Generic;

namespace WorldStudio.Core
{
    public static class MapTypes
    {
        public const string TilemapDungeon = "tilemap_dungeon";
        public const string TilemapWfc = "tilemap_wfc";
        public const string Platformer2D = "platformer_2d";
        public const string Dungeon = "dungeon";
        public const string Cave = "cave";
        public const string BossArena = "boss_arena";
        public const string CombatArena = "combat_arena";
        public const string Voxel = "voxel_world";
        public const string Terrain = "natural_terrain";
        public const string Parkour = "parkour";
        public const string CubeWorld = "cube_world";
    }

    /// <summary>
    /// The contract shared by every agent, generator, validator and adapter. Schema: Schemas/level_spec.schema.json.
    /// Zero / null on a layout number means "let the generator decide from the player profile and map type".
    /// </summary>
    public sealed class LevelSpec
    {
        public string SpecVersion { get; set; } = "1.0";
        public string LevelName { get; set; } = "Untitled";
        public string MapType { get; set; } = MapTypes.Dungeon;
        public string TargetEngine { get; set; } = "unity";
        public string TargetPlatform { get; set; } = "pc";
        public string Dimension { get; set; } = "3D";
        /// <summary>ai_directed | procedural | hybrid</summary>
        public string GenerationMode { get; set; } = "hybrid";
        public long Seed { get; set; } = 1;
        public string ArtStyle { get; set; } = "graybox";
        public string Theme { get; set; } = "neutral";
        /// <summary>Free text: what the player should feel / the purpose of the level. Recorded in reports, never parsed.</summary>
        public string DesignIntent { get; set; }
        public CameraProfile Camera { get; set; } = new CameraProfile();
        /// <summary>Name of a file in Profiles/Player. Resolved by the host before generation; player_profile wins if both exist.</summary>
        public string PlayerProfileRef { get; set; }
        public PlayerProfile PlayerProfile { get; set; }
        public LayoutSpec Layout { get; set; } = new LayoutSpec();
        public GameplaySpec Gameplay { get; set; } = new GameplaySpec();
        public ArenaSpec Arena { get; set; }
        public TilemapSpec Tilemap { get; set; }
        public TerrainSpec Terrain { get; set; }
        public VoxelSpec Voxel { get; set; }
        public ParkourSpec Parkour { get; set; }
        public CubeWorldSpec CubeWorld { get; set; }
        public EnvironmentSpec Environment { get; set; } = new EnvironmentSpec();
        public GenerationSpec Generation { get; set; } = new GenerationSpec();
        /// <summary>Overrides of scoring weights by metric name. Missing entries use the map type's default.</summary>
        public Dictionary<string, double> ScoringWeights { get; set; }
        public PerformanceSpec Performance { get; set; } = new PerformanceSpec();
        public OutputSpec Output { get; set; } = new OutputSpec();
        /// <summary>AI-directed layout: explicit rooms and connections. When present the mission grammar is skipped.</summary>
        public DirectedLayout Directed { get; set; }
    }

    public sealed class LayoutSpec
    {
        /// <summary>Generator id, or null for the map type's default. dungeon: "mission_graph" | "bsp" | "random_walk".</summary>
        public string Algorithm { get; set; }
        /// <summary>Extent in cells (0 = automatic).</summary>
        public int Width { get; set; }
        public int Height { get; set; }
        public double CellSize { get; set; } = 1.0;
        public int RoomCount { get; set; } = 12;
        /// <summary>Rooms on the shortest intended route, start and boss included.</summary>
        public int CriticalPathLength { get; set; }
        public int BranchCount { get; set; } = 3;
        public int LoopCount { get; set; } = 1;
        public int SecretRoomCount { get; set; } = 1;
        public int BossRoomCount { get; set; } = 1;
        public int ShopCount { get; set; } = 1;
        public int TreasureRoomCount { get; set; } = 1;
        public int LockCount { get; set; } = 1;
        public int RoomMin { get; set; }
        public int RoomMax { get; set; }
        public int CorridorWidth { get; set; }
        /// <summary>Largest floor level change between neighbouring rooms, metres. 0 = flat.</summary>
        public double MaxElevationChange { get; set; }
        public double WallHeight { get; set; } = 3.0;
    }

    public sealed class GameplaySpec
    {
        public bool CombatEnabled { get; set; } = true;
        public bool ExplorationEnabled { get; set; } = true;
        public bool PuzzleEnabled { get; set; }
        public double TargetPlaytimeMinutes { get; set; }
        /// <summary>0 = relaxed, 1 = brutal.</summary>
        public double Difficulty { get; set; } = 0.5;
        /// <summary>rising | wave | flat</summary>
        public string DifficultyCurve { get; set; } = "wave";
        /// <summary>Enemy archetypes this game has. Null = built-in generic set.</summary>
        public List<EnemyArchetype> Enemies { get; set; }
    }

    public sealed class EnemyArchetype
    {
        public string Id { get; set; }
        /// <summary>melee | ranged | charger | tank | swarm | flyer</summary>
        public string Role { get; set; } = "melee";
        public double Threat { get; set; } = 1;
        public double Health { get; set; } = 50;
        public double DamagePerSecond { get; set; } = 5;
        public double AttackRange { get; set; } = 1.8;
        public double Speed { get; set; } = 3.5;
        public double Radius { get; set; } = 0.4;
        public double SightRange { get; set; } = 10;
        /// <summary>0..1 position in the level before which this enemy must not appear.</summary>
        public double MinProgress { get; set; }
    }

    public sealed class ArenaSpec
    {
        /// <summary>rectangle | circle | cathedral</summary>
        public string Shape { get; set; } = "cathedral";
        public double BossRadius { get; set; } = 1.5;
        public double BossSpeed { get; set; } = 4.5;
        public double BossHealth { get; set; } = 1500;
        public int PillarCount { get; set; } = 8;
        public List<BossAttack> Attacks { get; set; }
    }

    public sealed class BossAttack
    {
        public string Id { get; set; }
        /// <summary>circle (around boss) | cone | line (charge / beam) | ring (safe near the boss)</summary>
        public string Shape { get; set; } = "circle";
        public double Range { get; set; } = 5;
        /// <summary>cone: degrees. line: width in metres. ring: inner safe radius.</summary>
        public double Size { get; set; } = 90;
        public double TelegraphSeconds { get; set; } = 0.8;
        public double ActiveSeconds { get; set; } = 0.2;
        public double Damage { get; set; } = 25;
        public double RecoverSeconds { get; set; } = 1.0;
    }

    public sealed class TilemapSpec
    {
        /// <summary>WFC tile set id in Templates/Tilemaps, or null for built-in.</summary>
        public string TileSet { get; set; }
        /// <summary>wfc | autotile | wang</summary>
        public string Tiling { get; set; } = "autotile";
        public int MaxBacktracks { get; set; } = 2000;
        /// <summary>platformer_2d: number of gaps/sections etc.</summary>
        public int Sections { get; set; } = 6;
    }

    public sealed class TerrainSpec
    {
        /// <summary>mountain_river | island | plains | forest_hills</summary>
        public string Preset { get; set; } = "mountain_river";
        /// <summary>Samples per side, 2^n+1 (Unity terrain requirement).</summary>
        public int Resolution { get; set; } = 257;
        public double SizeMeters { get; set; } = 256;
        public double MaxHeight { get; set; } = 60;
        public double SeaLevel { get; set; } = 8;
        public int ErosionDroplets { get; set; } = 60000;
        public int RiverCount { get; set; } = 1;
        public int LandmarkCount { get; set; } = 3;
        public double VegetationDensity { get; set; } = 1.0;
    }

    public sealed class VoxelSpec
    {
        public int ChunkSize { get; set; } = 16;
        public int ChunksX { get; set; } = 6;
        public int ChunksY { get; set; } = 4;
        public int ChunksZ { get; set; } = 6;
        public double VoxelSize { get; set; } = 1.0;
        public int SeaLevel { get; set; } = 18;
        public double CaveDensity { get; set; } = 0.5;
        /// <summary>greedy | marching_cubes | naive</summary>
        public string Mesher { get; set; } = "greedy";
        /// <summary>Biomes that must all appear (generation fails QA otherwise).</summary>
        public List<string> Biomes { get; set; }
    }

    public sealed class ParkourSpec
    {
        public int SectionCount { get; set; } = 5;
        public int PlatformsPerSection { get; set; } = 6;
        /// <summary>Fraction of the safe reach used at the start and at the end.</summary>
        public double StartStretch { get; set; } = 0.45;
        public double EndStretch { get; set; } = 0.9;
        public bool UseDash { get; set; } = true;
        public bool UseDoubleJump { get; set; } = true;
    }

    public sealed class CubeWorldSpec
    {
        public int SlotsPerFace { get; set; } = 3;
        public double SlotSize { get; set; } = 16;
        /// <summary>Layer rotations applied to the solved cube, e.g. 6 random quarter turns.</summary>
        public int ScrambleMoves { get; set; } = 4;
        public double CoreStabilityThreshold { get; set; } = 0.6;
        public List<string> Biomes { get; set; }
    }

    public sealed class EnvironmentSpec
    {
        /// <summary>Profile id in Profiles/ArtStyle. Null = derived from art_style.</summary>
        public string StyleProfile { get; set; }
        /// <summary>plain | stylized | cartoon. Null = the look of the style profile (plain when it has none).</summary>
        public string Look { get; set; }
        /// <summary>dawn | day | dusk | night | interior</summary>
        public string TimeOfDay { get; set; }
        /// <summary>clear | rain | snow | ash | mist</summary>
        public string Weather { get; set; }
        public double PropDensity { get; set; } = 1.0;
        /// <summary>Folder or catalogue JSON of user assets. Null = built-in primitives.</summary>
        public string AssetCatalog { get; set; }
    }

    public sealed class GenerationSpec
    {
        public int CandidateCount { get; set; } = 8;
        public int TopK { get; set; } = 2;
        public int MaxRepairIterations { get; set; } = 4;
        public double TimeBudgetSeconds { get; set; } = 120;
        /// <summary>0 = one worker per core, capped at 8.</summary>
        public int Parallelism { get; set; }
    }

    public sealed class PerformanceSpec
    {
        public int TargetFps { get; set; } = 60;
        public string TargetHardwareProfile { get; set; } = "midrange_pc";
        /// <summary>Resolved from Profiles/Performance by the host; may be given inline.</summary>
        public PerformanceBudget Budget { get; set; }
    }

    public sealed class PerformanceBudget
    {
        public int MaxTriangles { get; set; } = 1500000;
        public int MaxDrawCalls { get; set; } = 1500;
        public int MaxObjects { get; set; } = 8000;
        public int MaxColliders { get; set; } = 4000;
        public int MaxRealtimeLights { get; set; } = 48;
        public double MaxMemoryMb { get; set; } = 1024;
    }

    public sealed class OutputSpec
    {
        public bool Scene { get; set; } = true;
        public bool Prefabs { get; set; } = true;
        public bool MapData { get; set; } = true;
        public bool QaReport { get; set; } = true;
        public bool Preview { get; set; } = true;
    }

    public sealed class DirectedLayout
    {
        public List<DirectedRoom> Rooms { get; set; } = new List<DirectedRoom>();
        public List<DirectedLink> Links { get; set; } = new List<DirectedLink>();
    }

    public sealed class DirectedRoom
    {
        public string Id { get; set; }
        public string Role { get; set; } = "combat";
        /// <summary>Cells. 0 = default for the role.</summary>
        public int Width { get; set; }
        public int Height { get; set; }
        public bool Critical { get; set; }
        /// <summary>Beat written by the level designer; carried into the layout graph and environment storytelling.</summary>
        public string Notes { get; set; }
    }

    public sealed class DirectedLink
    {
        public string From { get; set; }
        public string To { get; set; }
        /// <summary>corridor | secret | locked</summary>
        public string Kind { get; set; } = "corridor";
        /// <summary>Room that holds the key when kind = locked.</summary>
        public string KeyRoom { get; set; }
    }
}
